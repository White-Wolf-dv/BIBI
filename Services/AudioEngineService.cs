using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BIBIPlayer.Services;

public sealed class AudioEngineService : IDisposable
{
    private const int TargetSampleRate = 48000;
    private const int TargetChannels = 2;
    private const int ChunkFrames = 960; // 20 ms at 48 kHz
    private const int FloatChunkLength = ChunkFrames * TargetChannels;
    private const int ByteChunkLength = FloatChunkLength * sizeof(float);
    private const int OutputLatencyMs = 140;
    private const int BufferDurationMs = 600;
    private const int LowWaterMs = 200;
    public const int SpectrumBandCount = 30;
    private const int FftSize = 1024;
    private const int FftM = 10; // 2^10 = 1024

    private static readonly WaveFormat CanonicalFormat =
        WaveFormat.CreateIeeeFloatWaveFormat(TargetSampleRate, TargetChannels);

    private readonly AudioDeviceService _deviceService;
    private readonly object _decodeLock = new();
    private readonly object _outputsLock = new();
    private readonly object _syncLock = new();
    private readonly Dictionary<string, OutputSlot> _outputs = new(StringComparer.OrdinalIgnoreCase);

    private readonly Thread _pumpThread;
    private readonly ManualResetEventSlim _wakeSignal = new(false);

    private WaveStream? _reader;
    private ISampleProvider? _pipeline;
    private volatile bool _isPlaying;
    private volatile bool _disposed;
    private bool _endRaised;
    private bool _eofReached;

    private float _targetVolume = 0.75f;
    private float _currentVolume = 0.75f;
    private volatile bool _isMuted;
    private volatile bool _spectrumEnabled = true;

    // Real-time FFT equalizer state
    private readonly object _spectrumLock = new();
    private readonly float[] _fftSampleRing = new float[FftSize];
    private readonly float[] _hannWindow = new float[FftSize];
    private readonly Complex[] _fftComplex = new Complex[FftSize];
    private readonly float[] _latestBands = new float[SpectrumBandCount];
    private readonly int[] _bandBinStarts = new int[SpectrumBandCount];
    private readonly int[] _bandBinEnds = new int[SpectrumBandCount];
    private int _ringWritePos;

    private sealed class OutputSlot : IDisposable
    {
        public required string DeviceId { get; init; }
        public required MMDevice Device { get; init; }
        public required BufferedWaveProvider Buffer { get; init; }
        public required WasapiOut Player { get; init; }

        public void Dispose()
        {
            try { Player.Stop(); } catch { }
            try { Player.Dispose(); } catch { }
            try { Device.Dispose(); } catch { }
        }
    }

    private sealed class StereoDownmixSampleProvider(ISampleProvider source) : ISampleProvider
    {
        private float[] _sourceBuffer = [];

        public WaveFormat WaveFormat { get; } =
            WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            var srcChannels = source.WaveFormat.Channels;
            var framesRequested = count / 2;
            var srcSamplesNeeded = framesRequested * srcChannels;
            if (_sourceBuffer.Length < srcSamplesNeeded)
                _sourceBuffer = new float[srcSamplesNeeded];

            var read = source.Read(_sourceBuffer, 0, srcSamplesNeeded);
            var framesRead = read / srcChannels;
            for (var f = 0; f < framesRead; f++)
            {
                var srcIdx = f * srcChannels;
                buffer[offset + f * 2] = _sourceBuffer[srcIdx];
                buffer[offset + f * 2 + 1] = srcChannels > 1 ? _sourceBuffer[srcIdx + 1] : _sourceBuffer[srcIdx];
            }

            return framesRead * 2;
        }
    }

    public event Action? TrackEnded;
    public event Action<string, string>? OutputDeviceFaulted;

    public bool IsPlaying => _isPlaying;
    public bool HasLoadedTrack { get { lock (_decodeLock) return _reader is not null; } }
    public int ActiveOutputCount { get { lock (_outputsLock) return _outputs.Count; } }

    public TimeSpan CurrentTime
    {
        get
        {
            lock (_decodeLock)
            {
                if (_reader is null) return TimeSpan.Zero;
                var raw = _reader.CurrentTime;
                var adjusted = raw - TimeSpan.FromMilliseconds(Math.Min(raw.TotalMilliseconds, OutputLatencyMs));
                return adjusted < TimeSpan.Zero ? TimeSpan.Zero : adjusted;
            }
        }
    }

    public TimeSpan TotalTime
    {
        get
        {
            lock (_decodeLock)
            {
                return _reader?.TotalTime ?? TimeSpan.Zero;
            }
        }
    }

    public float Volume
    {
        get => _targetVolume;
        set => _targetVolume = Math.Clamp(value, 0f, 1f);
    }

    public bool IsMuted
    {
        get => _isMuted;
        set => _isMuted = value;
    }

    public bool SpectrumEnabled
    {
        get => _spectrumEnabled;
        set
        {
            _spectrumEnabled = value;
            if (!value) ClearSpectrum();
        }
    }

    public AudioEngineService(AudioDeviceService deviceService)
    {
        _deviceService = deviceService;
        InitializeFftTables();
        _pumpThread = new Thread(PumpLoop)
        {
            IsBackground = true,
            Name = "BIBI-AudioPump",
            Priority = ThreadPriority.AboveNormal
        };
        _pumpThread.Start();
    }

    private void InitializeFftTables()
    {
        for (var i = 0; i < FftSize; i++)
        {
            _hannWindow[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (FftSize - 1)));
        }

        // Logarithmically spaced frequency bands covering ~47 Hz to ~14 kHz
        const double minFreq = 47.0;
        const double maxFreq = 14000.0;
        var freqPerBin = (double)TargetSampleRate / FftSize;
        var ratio = Math.Pow(maxFreq / minFreq, 1.0 / SpectrumBandCount);
        var maxBin = FftSize / 2 - 1;

        for (var b = 0; b < SpectrumBandCount; b++)
        {
            var f0 = minFreq * Math.Pow(ratio, b);
            var f1 = minFreq * Math.Pow(ratio, b + 1);
            var start = Math.Clamp((int)Math.Floor(f0 / freqPerBin), 1, maxBin);
            var end = Math.Clamp((int)Math.Ceiling(f1 / freqPerBin), start + 1, maxBin + 1);
            _bandBinStarts[b] = start;
            _bandBinEnds[b] = end;
        }
    }

    public void CopySpectrumBands(float[] destination)
    {
        var count = Math.Min(destination.Length, SpectrumBandCount);
        lock (_spectrumLock)
        {
            Array.Copy(_latestBands, destination, count);
        }
    }

    private void AnalyzeSpectrum(float[] stereoSamples, int samplesRead)
    {
        var frames = samplesRead / TargetChannels;
        for (var f = 0; f < frames; f++)
        {
            var mono = (stereoSamples[f * 2] + stereoSamples[f * 2 + 1]) * 0.5f;
            _fftSampleRing[_ringWritePos] = mono;
            _ringWritePos = (_ringWritePos + 1) & (FftSize - 1);
        }

        for (var i = 0; i < FftSize; i++)
        {
            var idx = (_ringWritePos + i) & (FftSize - 1);
            _fftComplex[i].X = _fftSampleRing[idx] * _hannWindow[i];
            _fftComplex[i].Y = 0f;
        }

        FastFourierTransform.FFT(true, FftM, _fftComplex);

        var muted = _isMuted;
        lock (_spectrumLock)
        {
            for (var b = 0; b < SpectrumBandCount; b++)
            {
                if (muted)
                {
                    _latestBands[b] = 0f;
                    continue;
                }

                var start = _bandBinStarts[b];
                var end = _bandBinEnds[b];
                var peak = 0f;
                for (var k = start; k < end; k++)
                {
                    var re = _fftComplex[k].X;
                    var im = _fftComplex[k].Y;
                    var mag = MathF.Sqrt(re * re + im * im);
                    if (mag > peak) peak = mag;
                }

                // Musical tilt boost for mids/highs + smooth perceptual compression
                var tilt = 1f + (b / (float)(SpectrumBandCount - 1)) * 1.45f;
                var scaled = peak * 18f * tilt;
                var normalized = scaled <= 0.008f ? 0f : Math.Clamp(MathF.Pow(scaled, 0.58f), 0f, 1f);
                _latestBands[b] = normalized;
            }
        }
    }

    private void ClearSpectrum()
    {
        lock (_spectrumLock)
        {
            Array.Clear(_latestBands, 0, SpectrumBandCount);
            Array.Clear(_fftSampleRing, 0, FftSize);
            _ringWritePos = 0;
        }
    }

    public bool LoadTrack(string filePath, out TimeSpan duration, out string? error)
    {
        duration = TimeSpan.Zero;
        error = null;

        if (!File.Exists(filePath))
        {
            error = "File not found.";
            return false;
        }

        WaveStream? newReader = null;
        try
        {
            try
            {
                newReader = new AudioFileReader(filePath);
            }
            catch
            {
                newReader = new MediaFoundationReader(filePath);
            }

            ISampleProvider provider = newReader.ToSampleProvider();

            if (provider.WaveFormat.Channels == 1)
            {
                provider = new MonoToStereoSampleProvider(provider);
            }
            else if (provider.WaveFormat.Channels > 2)
            {
                provider = new StereoDownmixSampleProvider(provider);
            }

            if (provider.WaveFormat.SampleRate != TargetSampleRate)
            {
                provider = new WdlResamplingSampleProvider(provider, TargetSampleRate);
            }

            lock (_decodeLock)
            {
                _reader?.Dispose();
                _reader = newReader;
                _pipeline = provider;
                _endRaised = false;
                _eofReached = false;
                duration = newReader.TotalTime;
                newReader = null; // Ownership transferred to _reader.
            }

            ClearSpectrum();
            ClearAllOutputBuffers();
            return true;
        }
        catch (Exception ex)
        {
            newReader?.Dispose();
            error = ex.Message;
            return false;
        }
    }

    public void Play()
    {
        lock (_decodeLock)
        {
            if (_reader is null || _pipeline is null) return;
            if (_endRaised || _eofReached)
            {
                _reader.Position = 0;
                _endRaised = false;
                _eofReached = false;
            }
        }

        // Prevent a 20ms unmuted audio blip when starting playback while muted.
        if (_isMuted)
            _currentVolume = 0f;

        lock (_outputsLock)
        {
            foreach (var slot in _outputs.Values)
            {
                try
                {
                    if (slot.Player.PlaybackState != PlaybackState.Playing)
                        slot.Player.Play();
                }
                catch
                {
                    // Handled during next update/error event.
                }
            }
        }

        _isPlaying = true;
        _wakeSignal.Set();
    }

    public void Pause()
    {
        _isPlaying = false;
        ClearSpectrum();
        lock (_outputsLock)
        {
            foreach (var slot in _outputs.Values)
            {
                try
                {
                    if (slot.Player.PlaybackState == PlaybackState.Playing)
                        slot.Player.Pause();
                }
                catch { }
            }
        }
    }

    public void Stop()
    {
        _isPlaying = false;
        ClearSpectrum();
        lock (_decodeLock)
        {
            if (_reader is not null)
            {
                _reader.Position = 0;
                _endRaised = false;
                _eofReached = false;
            }
        }
        ClearAllOutputBuffers();
    }

    public void Seek(TimeSpan position)
    {
        lock (_decodeLock)
        {
            if (_reader is null) return;
            var clamped = position < TimeSpan.Zero
                ? TimeSpan.Zero
                : (position > _reader.TotalTime ? _reader.TotalTime : position);
            _reader.CurrentTime = clamped;
            _endRaised = false;
            _eofReached = false;
        }

        ClearSpectrum();
        ClearAllOutputBuffers();
        _wakeSignal.Set();
    }

    public bool SyncOutputDevices(IEnumerable<string> deviceIds, out string? error)
    {
        lock (_syncLock)
        {
            error = null;
            if (_disposed) return true;

            var desired = new HashSet<string>(deviceIds, StringComparer.OrdinalIgnoreCase);
            var toRemove = new List<OutputSlot>();
            var toAddIds = new List<string>();

            lock (_outputsLock)
            {
                foreach (var existingId in _outputs.Keys.ToList())
                {
                    if (!desired.Contains(existingId))
                    {
                        toRemove.Add(_outputs[existingId]);
                        _outputs.Remove(existingId);
                    }
                }

                foreach (var id in desired)
                {
                    if (!_outputs.ContainsKey(id))
                        toAddIds.Add(id);
                }
            }

            if (toRemove.Count > 0)
            {
                _ = Task.Run(() =>
                {
                    foreach (var slot in toRemove)
                        slot.Dispose();
                });
            }

            var errors = new List<string>();
            foreach (var id in toAddIds)
            {
                if (!TryCreateOutputSlot(id, out var slot, out var err) || slot is null)
                {
                    if (!string.IsNullOrWhiteSpace(err))
                        errors.Add(err);
                    continue;
                }

                var added = false;
                lock (_outputsLock)
                {
                    if (!_disposed && !_outputs.ContainsKey(id))
                    {
                        _outputs[id] = slot;
                        added = true;
                    }
                }

                if (!added)
                {
                    slot.Dispose();
                }
                else if (_isPlaying)
                {
                    try { slot.Player.Play(); } catch { }
                }
            }

            _wakeSignal.Set();
            if (errors.Count > 0)
            {
                error = string.Join(" | ", errors);
                return false;
            }
            return true;
        }
    }

    private bool TryCreateOutputSlot(string deviceId, out OutputSlot? slot, out string? error)
    {
        slot = null;
        error = null;

        var device = _deviceService.TryGetDevice(deviceId);
        if (device is null)
        {
            error = "Device unavailable.";
            return false;
        }

        try
        {
            var buffer = new BufferedWaveProvider(CanonicalFormat)
            {
                BufferDuration = TimeSpan.FromMilliseconds(BufferDurationMs),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };

            var player = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: false, OutputLatencyMs);
            player.Init(buffer);

            var capturedId = deviceId;
            player.PlaybackStopped += (_, args) =>
            {
                if (args.Exception is null || _disposed) return;
                OutputSlot? faulted = null;
                lock (_outputsLock)
                {
                    if (_outputs.TryGetValue(capturedId, out faulted))
                        _outputs.Remove(capturedId);
                }

                if (faulted is not null)
                {
                    _ = Task.Run(faulted.Dispose);
                    OutputDeviceFaulted?.Invoke(capturedId, args.Exception.Message);
                }
            };

            slot = new OutputSlot
            {
                DeviceId = deviceId,
                Device = device,
                Buffer = buffer,
                Player = player
            };
            return true;
        }
        catch (Exception ex)
        {
            device.Dispose();
            error = ex.Message;
            return false;
        }
    }

    private void ClearAllOutputBuffers()
    {
        lock (_outputsLock)
        {
            foreach (var slot in _outputs.Values)
            {
                slot.Buffer.ClearBuffer();
            }
        }
    }

    private void PumpLoop()
    {
        var floatBuffer = new float[FloatChunkLength];
        var byteBuffer = new byte[ByteChunkLength];
        var lowWaterBytes = (int)(CanonicalFormat.AverageBytesPerSecond * (LowWaterMs / 1000.0));
        var activeSlots = new List<OutputSlot>(8);

        while (!_disposed)
        {
            if (!_isPlaying)
            {
                _wakeSignal.Reset();
                if (!_isPlaying && !_disposed)
                    _wakeSignal.Wait();
                continue;
            }

            activeSlots.Clear();
            var minBuffered = int.MaxValue;
            var maxBuffered = 0;
            lock (_outputsLock)
            {
                foreach (var slot in _outputs.Values)
                {
                    activeSlots.Add(slot);
                    var buffered = slot.Buffer.BufferedBytes;
                    if (buffered < minBuffered) minBuffered = buffered;
                    if (buffered > maxBuffered) maxBuffered = buffered;
                }
            }

            if (activeSlots.Count == 0)
            {
                _wakeSignal.Reset();
                if (ActiveOutputCount == 0 && !_disposed)
                    _wakeSignal.Wait();
                continue;
            }

            // Wait until existing buffered audio drains before signaling TrackEnded so song tails aren't cut off.
            if (_eofReached)
            {
                if (maxBuffered > 0)
                {
                    Thread.Sleep(20);
                    continue;
                }

                var fireEnded = false;
                lock (_decodeLock)
                {
                    if (_eofReached && !_endRaised)
                    {
                        _endRaised = true;
                        fireEnded = true;
                    }
                }

                if (fireEnded)
                {
                    _isPlaying = false;
                    ClearSpectrum();
                    TrackEnded?.Invoke();
                }
                continue;
            }

            if (minBuffered >= lowWaterBytes)
            {
                Thread.Sleep(8);
                continue;
            }

            int samplesRead;
            lock (_decodeLock)
            {
                if (_pipeline is null || _reader is null)
                {
                    samplesRead = 0;
                }
                else
                {
                    try
                    {
                        samplesRead = _pipeline.Read(floatBuffer, 0, FloatChunkLength);
                    }
                    catch
                    {
                        samplesRead = 0;
                    }

                    if (samplesRead == 0 && !_eofReached)
                    {
                        _eofReached = true;
                    }
                }
            }

            if (samplesRead > 0)
            {
                // Skip FFT computation entirely when hidden, minimized, or not on Player view.
                if (_spectrumEnabled)
                    AnalyzeSpectrum(floatBuffer, samplesRead);

                // Smooth volume ramping to eliminate zipper clicks.
                var targetGain = _isMuted ? 0f : _targetVolume;
                var startGain = _currentVolume;
                var delta = (targetGain - startGain) / samplesRead;
                var g = startGain;
                for (var i = 0; i < samplesRead; i++)
                {
                    g += delta;
                    var sample = floatBuffer[i] * g;
                    // Gentle soft-clip safety ceiling
                    if (sample > 1f) sample = 1f;
                    else if (sample < -1f) sample = -1f;
                    floatBuffer[i] = sample;
                }
                _currentVolume = targetGain;

                var bytesToWrite = samplesRead * sizeof(float);
                Buffer.BlockCopy(floatBuffer, 0, byteBuffer, 0, bytesToWrite);

                foreach (var slot in activeSlots)
                {
                    try
                    {
                        slot.Buffer.AddSamples(byteBuffer, 0, bytesToWrite);
                    }
                    catch
                    {
                        // Slot may be disposing concurrently.
                    }
                }
            }
            else
            {
                Thread.Sleep(15);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _isPlaying = false;
        _wakeSignal.Set();

        try { _pumpThread.Join(1000); } catch { }

        List<OutputSlot> slots;
        lock (_outputsLock)
        {
            slots = [.. _outputs.Values];
            _outputs.Clear();
        }

        foreach (var slot in slots)
            slot.Dispose();

        lock (_decodeLock)
        {
            _reader?.Dispose();
            _reader = null;
            _pipeline = null;
        }

        _wakeSignal.Dispose();
    }
}
