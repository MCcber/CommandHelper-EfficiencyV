using System;
using System.Collections.Immutable;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CBHK.CustomControl.ThreeD;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using CBHK.Utility.Data;
using HelixToolkit.Wpf;

namespace CBHK.Probe
{
    /// <summary>
    /// 把"盔甲架穿一身带纹饰的盔甲"真的画出来存成 PNG。
    /// <para>
    /// 门禁只能量数据，量不出"看起来对不对"：UV 是否贴在该在的位置、纹饰有没有压在盔甲外面、
    /// 头盔的外层有没有把内层包住——这些只有出图才看得见。窗口摆到屏幕外，不干扰桌面。
    /// </para>
    /// <para>
    /// 图层要能单独出图：一身甲画歪了，先分清是架体、盔甲层还是纹饰层的问题，
    /// 一次只开一层看，比盯着一张混在一起的图猜快得多。
    /// </para>
    /// </summary>
    internal static class ArmorRender
    {
        public static int Run(string outputDirectory, string variant, int width = 520)
        {
            string output = string.IsNullOrEmpty(outputDirectory)
                ? Path.Combine(Path.GetTempPath(), "armor-render")
                : outputDirectory;
            Directory.CreateDirectory(output);

            if (string.IsNullOrEmpty(variant))
            {
                variant = "full";
            }
            bool glow = variant.StartsWith("glow", StringComparison.OrdinalIgnoreCase) || variant.Contains("glow", StringComparison.OrdinalIgnoreCase);
            bool stage = variant.StartsWith("stage", StringComparison.OrdinalIgnoreCase);
            bool stageSmall = stage && variant.Contains("small", StringComparison.OrdinalIgnoreCase);
            bool night = variant.Contains("night", StringComparison.OrdinalIgnoreCase);
            bool glowPose = glow && variant.Contains("pose", StringComparison.OrdinalIgnoreCase);
            bool glowArms = glow && (glowPose || variant.Contains("arms", StringComparison.OrdinalIgnoreCase) || stage);
            bool withArmor = !glow && !string.Equals(variant, "bare", StringComparison.OrdinalIgnoreCase);
            bool withTrim = withArmor && !string.Equals(variant, "armor", StringComparison.OrdinalIgnoreCase);
            bool headOnly = string.Equals(variant, "helmet", StringComparison.OrdinalIgnoreCase);
            if (headOnly)
            {
                withTrim = false;
            }
            TrimSyntax syntax = withTrim ? TrimSyntax.Component : TrimSyntax.None;

            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Resource", "Common", "ArmorStandEquipmentRenderer");
            string trims = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Resource", "Common", "Image", "Trims", "entity");
            string standPath = Path.Combine(root, "models", "entity", "armor_stand.geo.json");

            if (!File.Exists(standPath))
            {
                Console.WriteLine("[错误] 缺架体模型：" + standPath);
                return 1;
            }

            if (!GeoModelParser.TryParse(File.ReadAllText(standPath), out GeoModel stand, out string error))
            {
                Console.WriteLine("[错误] 架体模型解析失败：" + error);
                return 1;
            }

            if (!ArmorRenderer.TryCreate(root, trims, out ArmorRenderer renderer, out error))
            {
                Console.WriteLine("[错误] 盔甲渲染器建不起来：" + error);
                return 1;
            }

            GeoMeshSet meshes = GeoMeshBuilder.Build(stand);
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
            string standTexture = Path.Combine(root, "textures", "entity", "armor_stand");
            BitmapSource atlas = ArmorTextureLoader.TryLoad(standTexture);
            Console.WriteLine("[信息] 架体贴图=" + (atlas is null ? "缺 " + standTexture : atlas.PixelWidth + "x" + atlas.PixelHeight));
            Material baseMaterial = atlas is null
                ? new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)))
                : TextureMaterialFactory.Create(atlas);
            ModelScene scene = new(meshes, binding, baseMaterial, glow ? stand : null);
            PoseState pose = PoseState.Default;
            if (glow)
            {
                scene.SetAppearance(StandAppearance.Default with { Glowing = true, ShowArms = glowArms });
                if (glowPose)
                {
                    pose = PoseState.Default
                        .With(ArmorStandPart.Head, new EulerAngles(30, 20, 0))
                        .With(ArmorStandPart.LeftArm, new EulerAngles(0, 0, -40))
                        .With(ArmorStandPart.RightArm, new EulerAngles(0, 0, 40))
                        .With(ArmorStandPart.LeftLeg, new EulerAngles(35, 0, 0))
                        .With(ArmorStandPart.RightLeg, new EulerAngles(-35, 0, 0));
                }
                scene.ApplyPose(pose);
            }
            else if (stageSmall)
            {
                scene.SetAppearance(StandAppearance.Default with { Small = true });
            }

            Console.WriteLine("[信息] 图层=" + variant + " 架体块=" + scene.Parts.Length);
            foreach (PartVisual part in scene.Parts)
            {
                Console.WriteLine("[信息] 架体 " + part.Part + " / " + part.BoneName + " / "
                    + Format(part.Model.Bounds));
            }

            ImmutableArray<ArmorPiece> pieces = [];
            if (withArmor)
            {
                ItemStack helmet = ItemStack.Of("minecraft:iron_helmet");
                ItemStack chest = ItemStack.Of("minecraft:iron_chestplate");
                EquipmentState equipment = headOnly
                    ? EquipmentState.Empty.With(EquipmentSlot.Head, helmet)
                    : EquipmentState.Empty
                        .With(EquipmentSlot.Head, helmet)
                        .With(EquipmentSlot.Chest, chest)
                        .With(EquipmentSlot.Legs, ItemStack.Of("minecraft:iron_leggings"))
                        .With(EquipmentSlot.Feet, ItemStack.Of("minecraft:iron_boots"));
                ArmorTrim trim = new("silence", "gold");
                TrimState trimState = withTrim
                    ? TrimState.Empty
                        .With(EquipmentSlot.Head, trim)
                        .With(EquipmentSlot.Chest, trim)
                    : TrimState.Empty;

                pieces = renderer.Build(equipment, trimState, syntax, out var notes);
                foreach (ArmorPiece piece in pieces)
                {
                    Console.WriteLine("[信息] 盔甲 " + piece.Part + " / " + piece.BoneName + " / "
                        + Format(piece.Geometry.Bounds));
                }

                PrintQuads(pieces, "Head");

                scene.SetArmor(pieces);
                Console.WriteLine("[信息] 盔甲块=" + scene.ArmorCount + " 提示="
                    + (notes.IsDefaultOrEmpty ? "无" : string.Join(" / ", notes)));
            }

            Console.WriteLine("[信息] 场景包围盒 " + Format(scene.Bounds));

            WindowPerf.EnsureApplication();

            PreviewStage previewStage = null;
            if (stage)
            {
                bool liveStage = variant.Contains("live", StringComparison.OrdinalIgnoreCase);
                previewStage = liveStage
                    ? PreviewStage.CreateDefault(out string stageNote)
                    : PreviewStage.CreateBakedDefault(out stageNote);
                Console.WriteLine("[信息] 小景模型块=" + previewStage.Models.Count + " 贴图=" + previewStage.Textures.Count
                    + " 烘焙=" + previewStage.IsBaked + " 包围盒=" + Format(previewStage.Bounds)
                    + " 提示=" + (string.IsNullOrEmpty(stageNote) ? "无" : stageNote));
                if (variant.Contains("timing", StringComparison.OrdinalIgnoreCase) && previewStage.IsBaked)
                {
                    System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                    previewStage.SetLightLevels(7, 7, 2, 7);
                    stopwatch.Stop();
                    Console.WriteLine("[信息] 混光耗时ms=" + stopwatch.Elapsed.TotalMilliseconds.ToString("F1"));
                    previewStage.SetLightLevels(
                        PreviewStage.TorchMaxLightLevel,
                        PreviewStage.LanternMaxLightLevel,
                        PreviewStage.CandleMaxLightLevel,
                        PreviewStage.FireplaceMaxLightLevel);
                }
            }
            int torchLevel = ParseLightLevel(variant, "torch", PreviewStage.TorchMaxLightLevel, PreviewStage.TorchMaxLightLevel);
            int lanternLevel = ParseLightLevel(variant, "lantern", PreviewStage.LanternMaxLightLevel, PreviewStage.LanternMaxLightLevel);
            int candleLevel = ParseLightLevel(variant, "candle", PreviewStage.CandleMaxLightLevel, PreviewStage.CandleMaxLightLevel);
            int fireplaceLevel = ParseLightLevel(variant, "fireplace", PreviewStage.FireplaceMaxLightLevel, PreviewStage.FireplaceMaxLightLevel);
            ModelViewport viewport = new()
            {
                Scene = scene,
                Stage = previewStage,
                ViewMode = ModelCameraMode.Watch,
                Pose = pose,
                NaturalLightEnabled = !night,
                TorchLightLevel = torchLevel,
                LanternLightLevel = lanternLevel,
                CandleLightLevel = candleLevel,
                FireplaceLightLevel = fireplaceLevel,
            };
            Window window = new()
            {
                Content = viewport,
                Width = width,
                Height = width * 620 / 520,
                Left = -4000,
                Top = -4000,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x33, 0x30)),
            };
            window.Show();
            Pump();
            viewport.ResetCamera();
            Pump();
            Pump();
            if (torchLevel != PreviewStage.TorchMaxLightLevel
                || lanternLevel != PreviewStage.LanternMaxLightLevel
                || candleLevel != PreviewStage.CandleMaxLightLevel
                || fireplaceLevel != PreviewStage.FireplaceMaxLightLevel)
            {
                System.Threading.Thread.Sleep(200);
                Pump();
            }
            Geometry outline = viewport.OutlineGeometry;
            Console.WriteLine("[信息] 轮廓=" + (outline is null ? "无" : $"x={outline.Bounds.Left:F1}..{outline.Bounds.Right:F1} y={outline.Bounds.Top:F1}..{outline.Bounds.Bottom:F1}"));

            PerspectiveCamera measure = new();
            ModelCameraPresets.ApplyLens(measure, window.ActualWidth, window.ActualHeight);
            ModelCameraPresets.For(ModelCameraMode.Watch, scene.Bounds).ApplyTo(measure);
            DumpScreens(scene, pieces, measure, window.ActualWidth, window.ActualHeight);

            int bitmapWidth = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
            int bitmapHeight = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
            RenderTargetBitmap bitmap = new(bitmapWidth, bitmapHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);

            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string path = Path.Combine(output, "armor-" + variant + ".png");
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }
            Console.WriteLine("[信息] 已渲染 " + path + " 尺寸=" + bitmapWidth + "x" + bitmapHeight);

            window.Close();
            Pump();
            return 0;
        }

        private static int ParseLightLevel(string variant, string kind, int fallback, int maxLevel)
        {
            Match match = Regex.Match(variant, kind + @"(\d+)", RegexOptions.IgnoreCase);
            return match.Success && int.TryParse(match.Groups[1].Value, out int level)
                ? Math.Clamp(level, 0, maxLevel)
                : fallback;
        }

        /// <summary>把某个部位的六个面的四个贴图坐标打出来：图集上取样的是哪一块，看得见才对得上。</summary>
        private static void PrintQuads(ImmutableArray<ArmorPiece> pieces, string boneName)
        {
            foreach (ArmorPiece piece in pieces)
            {
                if (!string.Equals(piece.BoneName, boneName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                MeshGeometry3D mesh = piece.Geometry;
                string[] faces = ["north", "south", "east", "west", "up", "down"];
                for (int quad = 0; quad < faces.Length; quad++)
                {
                    int first = quad * 4;
                    if (first + 3 >= mesh.TextureCoordinates.Count)
                    {
                        break;
                    }

                    Console.WriteLine("[信息] UV " + piece.BoneName + "." + faces[quad]
                        + " u=" + mesh.TextureCoordinates[first].X.ToString("F4")
                        + ".." + mesh.TextureCoordinates[first + 1].X.ToString("F4")
                        + " v=" + mesh.TextureCoordinates[first].Y.ToString("F4")
                        + ".." + mesh.TextureCoordinates[first + 3].Y.ToString("F4"));
                }
            }
        }

        /// <summary>把场景里每块网格投到屏幕上：占多大、落在哪，直接量出来，不靠看图猜。</summary>
        private static void DumpScreens(ModelScene scene, ImmutableArray<ArmorPiece> pieces,
            PerspectiveCamera camera, double width, double height)
        {
            Matrix3D root = scene.Root.Transform is null ? Matrix3D.Identity : scene.Root.Transform.Value;
            foreach (PartVisual part in scene.Parts)
            {
                Walk(part.Visual, root, "架体 " + part.Part, pieces, camera, width, height);
            }
        }

        private static void Walk(ModelVisual3D visual, Matrix3D parent, string label,
            ImmutableArray<ArmorPiece> pieces, PerspectiveCamera camera, double width, double height)
        {
            Matrix3D matrix = visual.Transform is null
                ? parent
                : Matrix3D.Multiply(visual.Transform.Value, parent);

            if (visual.Content is Model3D model)
            {
                string name = label;
                if (model is GeometryModel3D shape)
                {
                    foreach (ArmorPiece piece in pieces)
                    {
                        if (ReferenceEquals(piece.Geometry, shape.Geometry))
                        {
                            name = "盔甲 " + piece.Part + "/" + piece.BoneName;
                            break;
                        }
                    }
                }
                Console.WriteLine("[信息] 画面 " + name + " " + ScreenRect(model.Bounds, matrix, camera, width, height));
            }

            foreach (Visual3D child in visual.Children)
            {
                if (child is ModelVisual3D nested)
                {
                    Walk(nested, matrix, label, pieces, camera, width, height);
                }
            }
        }

        private static string ScreenRect(Rect3D bounds, Matrix3D matrix, PerspectiveCamera camera,
            double width, double height)
        {
            if (bounds.IsEmpty)
            {
                return "空";
            }

            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            for (int corner = 0; corner < 8; corner++)
            {
                Point3D point = new(
                    bounds.X + ((corner & 1) == 0 ? 0 : bounds.SizeX),
                    bounds.Y + ((corner & 2) == 0 ? 0 : bounds.SizeY),
                    bounds.Z + ((corner & 4) == 0 ? 0 : bounds.SizeZ));

                Point screen = Project(camera, width, height, matrix.Transform(point));
                if (double.IsNaN(screen.X))
                {
                    return "在相机后面";
                }
                minX = Math.Min(minX, screen.X);
                maxX = Math.Max(maxX, screen.X);
                minY = Math.Min(minY, screen.Y);
                maxY = Math.Max(maxY, screen.Y);
            }

            return $"x={minX:F0}..{maxX:F0} w={maxX - minX:F0} y={minY:F0}..{maxY:F0} h={maxY - minY:F0}";
        }

        private static Point Project(PerspectiveCamera camera, double width, double height, Point3D point)
        {
            Vector3D forward = camera.LookDirection;
            forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection);
            right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward);
            up.Normalize();

            Vector3D offset = point - camera.Position;
            double depth = Vector3D.DotProduct(offset, forward);
            if (depth <= 1e-6)
            {
                return new Point(double.NaN, double.NaN);
            }

            // WPF 的 PerspectiveCamera.FieldOfView 是水平视场角，垂直半角正切按高宽比换算。
            double tanX = Math.Tan(camera.FieldOfView * Math.PI / 360);
            double tanY = tanX * height / width;
            return new Point(
                width / 2 * (1 + Vector3D.DotProduct(offset, right) / (depth * tanX)),
                height / 2 * (1 - Vector3D.DotProduct(offset, up) / (depth * tanY)));
        }

        private static string Format(Rect3D rect)
        {
            if (rect.IsEmpty)
            {
                return "空";
            }

            return $"X={rect.X:F2}..{rect.X + rect.SizeX:F2} Y={rect.Y:F2}..{rect.Y + rect.SizeY:F2} Z={rect.Z:F2}..{rect.Z + rect.SizeZ:F2}";
        }

        private static void Pump()
            => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
