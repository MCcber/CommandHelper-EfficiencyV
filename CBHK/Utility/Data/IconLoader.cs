using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Utility.Data
{
    /// <summary>图标文件/字节流解码：文件缺失或图片损坏返回 null，成功结果已冻结可跨线程交给 UI。</summary>
    public static class IconLoader
    {
        public static BitmapImage LoadBitmap(string path, int decodePixelWidth = 0)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }
            try
            {
                BitmapImage bitmap = new();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (decodePixelWidth > 0)
                {
                    bitmap.DecodePixelWidth = decodePixelWidth;
                }
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static BitmapImage LoadBitmap(byte[] data, int decodePixelWidth = 0)
        {
            if (data is null || data.Length == 0)
            {
                return null;
            }
            try
            {
                using MemoryStream stream = new(data, false);
                BitmapImage bitmap = new();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (decodePixelWidth > 0)
                {
                    bitmap.DecodePixelWidth = decodePixelWidth;
                }
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static ImageSource Load(string path, int decodePixelWidth = 0)
        {
            return LoadBitmap(path, decodePixelWidth);
        }
    }
}
