using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 盔甲图集的缓存库：有上限的 LRU，占用满了自动淘汰最久没用的一张，也可以手动清空。
    /// <para>
    /// 以前缓存是 <see cref="ArmorTextureLoader"/> 里的一个无上限静态字典，读失败还把 <c>null</c> 一起缓存住，
    /// 切纹饰/换版本久了只增不减。现在读失败的路径不入库（资源补上后同一路径还能读到）。
    /// </para>
    /// </summary>
    public sealed class ArmorTextureLibrary
    {
        #region Field
        public const int DefaultCapacity = 64;

        private static readonly string[] Extensions = [".png", ".tga"];

        private readonly object gate = new();
        private readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource Image)>> entries =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<(string Key, BitmapSource Image)> order = new();
        #endregion

        public static ArmorTextureLibrary Shared { get; } = new(DefaultCapacity);

        public ArmorTextureLibrary(int capacity = DefaultCapacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            Capacity = capacity;
        }

        #region Property
        public int Capacity { get; }

        public int Count
        {
            get
            {
                lock (gate) return entries.Count;
            }
        }
        #endregion

        #region 方法
        /// <summary>按“不带扩展名的路径”取一张图；两种格式都没有就返回 <c>null</c>，且不缓存这次失败。</summary>
        public BitmapSource TryLoad(string pathWithoutExtension)
        {
            if (string.IsNullOrEmpty(pathWithoutExtension))
            {
                return null;
            }

            lock (gate)
            {
                if (entries.TryGetValue(pathWithoutExtension, out LinkedListNode<(string Key, BitmapSource Image)> hit))
                {
                    order.Remove(hit);
                    order.AddFirst(hit);
                    return hit.Value.Image;
                }
            }

            BitmapSource loaded = LoadFromDisk(pathWithoutExtension);
            if (loaded is null)
            {
                return null;
            }

            lock (gate)
            {
                if (entries.TryGetValue(pathWithoutExtension, out LinkedListNode<(string Key, BitmapSource Image)> raced))
                {
                    order.Remove(raced);
                    order.AddFirst(raced);
                    return raced.Value.Image;
                }

                LinkedListNode<(string Key, BitmapSource Image)> node = new((pathWithoutExtension, loaded));
                order.AddFirst(node);
                entries[pathWithoutExtension] = node;
                while (entries.Count > Capacity)
                {
                    LinkedListNode<(string Key, BitmapSource Image)> last = order.Last;
                    order.RemoveLast();
                    entries.Remove(last.Value.Key);
                }
                return loaded;
            }
        }

        /// <summary>清空整个缓存；下一次读取重新从磁盘解码。</summary>
        public void Clear()
        {
            lock (gate)
            {
                entries.Clear();
                order.Clear();
            }
        }

        private static BitmapSource LoadFromDisk(string pathWithoutExtension)
        {
            foreach (string extension in Extensions)
            {
                string path = pathWithoutExtension + extension;
                if (!File.Exists(path))
                {
                    continue;
                }

                BitmapSource result = extension == ".png" ? ReadPng(path) : ReadTga(path);
                if (result is not null)
                {
                    return result;
                }
            }
            return null;
        }

        private static BitmapSource ReadPng(string path)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);
                BitmapSource frame = decoder.Frames[0];
                BitmapSource source = frame.Format == PixelFormats.Bgra32
                    ? frame
                    : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                source.Freeze();
                return source;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static BitmapSource ReadTga(string path)
        {
            try
            {
                byte[] data = File.ReadAllBytes(path);
                if (!ArmorTextureLoader.TryDecodeTga(data, out byte[] pixels, out int width, out int height))
                {
                    return null;
                }

                BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels,
                    width * 4);
                image.Freeze();
                return image;
            }
            catch (Exception)
            {
                return null;
            }
        }
        #endregion
    }
}
