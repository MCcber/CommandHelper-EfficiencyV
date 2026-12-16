using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace CBHK.Probe
{
    /// <summary>
    /// 问 WPF 一件事：贴图坐标 (0,0) 落在图片的哪一角——也就是 Minecraft 的 UV 写进网格前要不要算 1-v。
    /// <para>
    /// 不用按像素取样判断（2×2 这种小图会被线性过滤糊成渐变，量不出方向）。改成一张 64×64 的**楔形**：
    /// 图里越靠下越宽，顶端是一个尖。贴在正对镜头的方片上（v=0 在方片下沿、v=1 在上沿），出图看一眼尖朝哪：
    /// 尖朝上 = v=0 对应图片上排 = WPF 的 V 轴自上而下，与 Minecraft 一致，不翻；
    /// 尖朝下 = v=0 对应图片下排 = V 轴自下而上，写进网格前要算 1-v。
    /// </para>
    /// <para>
    /// 这个符号错一次，图集上每个面都会取到别的部位那一带，看上去像"贴图花了"，
    /// 很容易被误判成材质或几何问题（本仓在 09 的盔甲渲染上就踩过一次）。所以单独留一个可复跑的问句。
    /// </para>
    /// </summary>
    internal static class UvAxis
    {
        private const int Size = 64;

        public static int Run(string outputDirectory, string imagePath = null)
        {
            string output = string.IsNullOrEmpty(outputDirectory)
                ? Path.Combine(Path.GetTempPath(), "uv-axis")
                : outputDirectory;
            Directory.CreateDirectory(output);

            WindowPerf.EnsureApplication();

            // 白楔形落在黑底上：第 y 行只画 x < y 的部分，于是顶端是尖、底端最宽。
            byte[] pixels = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    byte value = x < y ? (byte)0xFF : (byte)0x10;
                    int index = (y * Size + x) * 4;
                    pixels[index] = value;
                    pixels[index + 1] = value;
                    pixels[index + 2] = value;
                    pixels[index + 3] = 0xFF;
                }
            }
            BitmapSource texture = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, pixels,
                Size * 4);

            // 给了一张真图就把方片当"贴图展板"用：图上的内容原样摊在一个平面上，
            // 拿它和图集本身对照，就能分清"材质把图画歪了"和"图本来就这样"。
            if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
            {
                using FileStream stream = File.OpenRead(imagePath);
                texture = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }

            MeshGeometry3D quad = new()
            {
                Positions = [new(-40, -40, 0), new(40, -40, 0), new(40, 40, 0), new(-40, 40, 0)],
                TextureCoordinates = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)],
                TriangleIndices = [0, 1, 2, 0, 2, 3],
            };

            DiffuseMaterial material = new(new ImageBrush(texture));
            Viewport3D viewport = new()
            {
                Camera = new PerspectiveCamera(new Point3D(0, 0, 10), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 60),
            };
            viewport.Children.Add(new ModelVisual3D { Content = new AmbientLight(Colors.White) });
            viewport.Children.Add(new ModelVisual3D { Content = new GeometryModel3D(quad, material) });

            Window window = new()
            {
                Content = viewport,
                Width = 240,
                Height = 240,
                Left = -4000,
                Top = -4000,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            window.Show();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            int width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
            int height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
            RenderTargetBitmap bitmap = new(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);

            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string path = Path.Combine(output, "uv-axis.png");
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }

            window.Close();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            bool appliance = !string.IsNullOrEmpty(imagePath) && File.Exists(imagePath);
            Console.WriteLine("[信息] 已渲染：" + path + " 尺寸=" + width + "x" + height
                + (appliance ? "（贴的是 " + Path.GetFileName(imagePath) + "，用来对照图集本身）" : ""));
            if (!appliance)
            {
                Console.WriteLine("[信息] 请看图：尖朝上 = 不翻；尖朝下（且底部最宽）= 要算 1-v");
            }
            return 0;
        }
    }
}
