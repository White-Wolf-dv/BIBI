using Microsoft.Win32;
using MusicPlayer.Models;
using MusicPlayer.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;

namespace MusicPlayer
{
    public partial class MainWindow : Window
    {
        // ======== فیلدها ========
        private AudioService _audioService;
        private List<SongModel> _playlist;
        private int _currentIndex = -1;

        // تایمر برای آپدیت Slider و زمان
        private DispatcherTimer _timer;

        // ======== Constructor ========
        public MainWindow()
        {
            InitializeComponent();
            InitializePlayer();
        }

        // ======== راه‌اندازی اولیه ========
        private void InitializePlayer()
        {
            // ساخت سرویس و لیست
            _audioService = new AudioService();
            _playlist = new List<SongModel>();

            // وقتی آهنگ تموم شد، بعدی رو پخش کن
            _audioService.OnMediaEnded += PlayNext;

            // تایمر هر 500 میلی‌ثانیه آپدیت میکنه
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(500);
            _timer.Tick += Timer_Tick;
        }

        // ======== تایمر ========
        private void Timer_Tick(object sender, EventArgs e)
        {
            // اگه آهنگ داره پخش میشه
            if (_audioService.IsPlaying && _audioService.TotalDuration.HasValue)
            {
                var current = _audioService.CurrentPosition;
                var total = _audioService.TotalDuration.Value;

                // آپدیت Slider
                // IsUserDragging چک میکنیم که کاربر داره Slider رو میکشه یا نه
                if (!sliderProgress.IsMouseCaptureWithin)
                {
                    sliderProgress.Value = current.TotalSeconds / total.TotalSeconds * 100;
                }

                // آپدیت زمان‌ها
                txtCurrentTime.Text = FormatTime(current);
                txtTotalTime.Text = FormatTime(total);
            }
        }

        // ======== فرمت زمان ========
        private string FormatTime(TimeSpan time)
        {
            // اگه بیشتر از یه ساعت بود H:MM:SS نشون بده
            if (time.Hours > 0)
                return time.ToString(@"h\:mm\:ss");

            return time.ToString(@"m\:ss");
        }

        // ======== دکمه افزودن آهنگ ========
        private void btnAddSong_Click(object sender, RoutedEventArgs e)
        {
            // OpenFileDialog برای انتخاب فایل موزیک
            var dialog = new OpenFileDialog
            {
                Title = "انتخاب فایل موزیک",
                Filter = "فایل‌های موزیک|*.mp3;*.wav;*.wma;*.flac;*.m4a|همه فایل‌ها|*.*",
                Multiselect = true  // چند فایل همزمان
            };

            if (dialog.ShowDialog() == true)
            {
                foreach (var filePath in dialog.FileNames)
                {
                    var song = new SongModel(filePath);
                    _playlist.Add(song);
                    listBoxSongs.Items.Add(song);
                }

                // اگه اولین آهنگه، آماده‌اش کن
                if (_currentIndex == -1 && _playlist.Count > 0)
                {
                    LoadSong(0);
                }
            }
        }

        // ======== بارگذاری آهنگ ========
        private void LoadSong(int index)
        {
            if (index < 0 || index >= _playlist.Count)
                return;

            _currentIndex = index;
            var song = _playlist[index];

            // بارگذاری در سرویس
            _audioService.Load(song.FilePath);

            // آپدیت UI
            txtSongName.Text = song.Title;
            txtArtistName.Text = "Unknown Artist";
            sliderProgress.Value = 0;
            txtCurrentTime.Text = "0:00";
            txtTotalTime.Text = "0:00";

            // هایلایت در ListBox
            listBoxSongs.SelectedIndex = index;

            // دکمه رو Pause نشون بده چون داره بارگذاری میشه
            btnPlayPause.Content = "▶";
        }

        // ======== دکمه Play/Pause ========
        private void btnPlayPause_Click(object sender, RoutedEventArgs e)
        {
            // اگه پلی‌لیست خالیه
            if (_playlist.Count == 0)
            {
                MessageBox.Show("ابتدا آهنگ اضافه کنید",
                                "پلیر موزیک",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
                return;
            }

            // Toggle بین Play و Pause
            _audioService.TogglePlayPause();

            if (_audioService.IsPlaying)
            {
                btnPlayPause.Content = "⏸";
                _timer.Start();
            }
            else
            {
                btnPlayPause.Content = "▶";
                _timer.Stop();
            }
        }

        // ======== دکمه بعدی ========
        private void btnNext_Click(object sender, RoutedEventArgs e)
        {
            PlayNext();
        }

        // ======== دکمه قبلی ========
        private void btnPrevious_Click(object sender, RoutedEventArgs e)
        {
            PlayPrevious();
        }

        // ======== پخش آهنگ بعدی ========
        private void PlayNext()
        {
            if (_playlist.Count == 0) return;

            // اگه به آخر رسیدیم برگرد اول
            int nextIndex = (_currentIndex + 1) % _playlist.Count;
            LoadSong(nextIndex);

            // اگه داشت پخش میشد ادامه بده
            _audioService.Play();
            btnPlayPause.Content = "⏸";
            _timer.Start();
        }

        // ======== پخش آهنگ قبلی ========
        private void PlayPrevious()
        {
            if (_playlist.Count == 0) return;

            // اگه به اول رسیدیم برو آخر
            int prevIndex = (_currentIndex - 1 + _playlist.Count) % _playlist.Count;
            LoadSong(prevIndex);

            _audioService.Play();
            btnPlayPause.Content = "⏸";
            _timer.Start();
        }

        // ======== دابل کلیک روی آهنگ ========
        private void listBoxSongs_MouseDoubleClick(object sender,
            System.Windows.Input.MouseButtonEventArgs e)
        {
            if (listBoxSongs.SelectedIndex >= 0)
            {
                LoadSong(listBoxSongs.SelectedIndex);
                _audioService.Play();
                btnPlayPause.Content = "⏸";
                _timer.Start();
            }
        }
    }
}