using System;
using System.Windows.Media;

namespace MusicPlayer.Services
{
    public class AudioService
    {
        // ======== فیلدها ========
        private MediaPlayer _mediaPlayer;
        private bool _isPlaying;

        // ======== Properties ========
        public bool IsPlaying => _isPlaying;

        public double Volume
        {
            get => _mediaPlayer.Volume;
            set => _mediaPlayer.Volume = value;
        }

        public TimeSpan CurrentPosition
        {
            get => _mediaPlayer.Position;
            set => _mediaPlayer.Position = value;
        }

        public TimeSpan? TotalDuration
            => _mediaPlayer.NaturalDuration.HasTimeSpan
               ? _mediaPlayer.NaturalDuration.TimeSpan
               : null;

        // ======== Events ========
        // وقتی آهنگ تموم شد
        public event Action OnMediaEnded;

        // ======== Constructor ========
        public AudioService()
        {
            _mediaPlayer = new MediaPlayer();

            // وقتی آهنگ تموم شد این رویداد فیر میشه
            _mediaPlayer.MediaEnded += (s, e) =>
            {
                _isPlaying = false;
                OnMediaEnded?.Invoke();
            };
        }

        // ======== متدها ========

        // بارگذاری فایل موزیک
        public void Load(string filePath)
        {
            _mediaPlayer.Open(new Uri(filePath));
            _isPlaying = false;
        }

        // پخش
        public void Play()
        {
            _mediaPlayer.Play();
            _isPlaying = true;
        }

        // مکث
        public void Pause()
        {
            _mediaPlayer.Pause();
            _isPlaying = false;
        }

        // توقف کامل
        public void Stop()
        {
            _mediaPlayer.Stop();
            _isPlaying = false;
        }

        // Toggle بین Play و Pause
        public void TogglePlayPause()
        {
            if (_isPlaying)
                Pause();
            else
                Play();
        }
    }
}