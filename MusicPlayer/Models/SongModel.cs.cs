namespace MusicPlayer.Models
{
    public class SongModel
    {
        // مسیر کامل فایل
        public string FilePath { get; set; }

        // نام آهنگ (بدون پسوند)
        public string Title { get; set; }

        // برای نمایش در ListBox
        public override string ToString() => Title;

        // Constructor
        public SongModel(string filePath)
        {
            FilePath = filePath;

            // نام آهنگ رو از اسم فایل میگیریم
            Title = System.IO.Path.GetFileNameWithoutExtension(filePath);
        }
    }
}