using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把 <see cref="EquipmentState"/> 变成视口里的盔甲层。
    /// <para>
    /// 数据链只有一条：物品 id → attachable 定义 → 几何标识 + 图集路径 → 折好的网格 + 材质。
    /// 本类不认识"铁胸甲"，只认识 attachable 里写的名字；换材质、加模组盔甲都不用改代码。
    /// </para>
    /// <para>
    /// 纹饰是同一份几何再撑出去 0.25 像素的第二层，材质取 <c>Trims\entity\humanoid*</c> 的遮罩按
    /// 纹饰材质着色。两层分开画的好处是纹饰可以只在花纹像素上出现，不必把盔甲图集切成两张。
    /// </para>
    /// </summary>
    public sealed class ArmorEquipmentRenderer
    {
        /// <summary>盔甲层几何所在的文件（玩家形态与盔甲架身形一致）。</summary>
        private const string GeometryFile = "player_armor.json";

        /// <summary>纹饰层比盔甲层多撑出的像素。太小会与盔甲面同深度闪烁，太大看得出悬空。</summary>
        public const double TrimInflate = 0.25;

        /// <summary>裁切结果缓存的上限：纹饰组合很多，不能无限攒着。</summary>
        private const int CutMeshLimit = 256;

        /// <summary>四个吃盔甲的槽位，顺序即渲染顺序（同部位时后者盖前者）。</summary>
        private static readonly EquipmentSlot[] ArmorSlots =
        [
            EquipmentSlot.Feet, EquipmentSlot.Legs, EquipmentSlot.Chest, EquipmentSlot.Head,
        ];

        /// <summary>没有图集时按材质上色。键是物品 id 里那个材质词，不是盔甲的完整 id。</summary>
        private static readonly Dictionary<string, Color> MaterialColors = new(StringComparer.OrdinalIgnoreCase)
        {
            ["leather"] = Color.FromRgb(0xA0, 0x65, 0x40),
            ["chainmail"] = Color.FromRgb(0xA8, 0xA8, 0xB0),
            ["chain"] = Color.FromRgb(0xA8, 0xA8, 0xB0),
            ["iron"] = Color.FromRgb(0xD8, 0xD8, 0xD8),
            ["golden"] = Color.FromRgb(0xDE, 0xB1, 0x2D),
            ["gold"] = Color.FromRgb(0xDE, 0xB1, 0x2D),
            ["diamond"] = Color.FromRgb(0x6E, 0xEB, 0xD2),
            ["netherite"] = Color.FromRgb(0x62, 0x58, 0x59),
            ["copper"] = Color.FromRgb(0xB4, 0x68, 0x4D),
            ["turtle"] = Color.FromRgb(0x3F, 0x8F, 0x5F),
            ["cloth"] = Color.FromRgb(0xE8, 0xE8, 0xE8),
        };

        private static readonly Color FallbackColor = Color.FromRgb(0xB4, 0xB4, 0xB4);

        private readonly string rootDirectory;
        private readonly string trimDirectory;
        private readonly ArmorAttachableCatalog catalog;
        private readonly Dictionary<string, GeoModel> models = new(StringComparer.Ordinal);
        private readonly Dictionary<string, GeoMeshSet> meshes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, GeoMeshSet> inflatedMeshes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (Material Material, BitmapSource Mask)> trimLayers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GeoMeshSet> cutMeshes = new(StringComparer.Ordinal);

        private ArmorEquipmentRenderer(string rootDirectory, string trimDirectory, ArmorAttachableCatalog catalog)
        {
            this.rootDirectory = rootDirectory;
            this.trimDirectory = trimDirectory;
            this.catalog = catalog;
        }

        public int AttachableCount => catalog.Count;

        public ImmutableArray<string> Notes => catalog.Notes;

        public ImmutableArray<string> GeometryIdentifiers => [.. models.Keys];

        /// <param name="rootDirectory">盔甲渲染资源包根目录（含 models/ 与 attachables/）。</param>
        /// <param name="trimDirectory">纹饰遮罩目录（<c>...\Trims\entity</c>）。可为空：为空就不画纹饰层。</param>
        public static bool TryCreate(string rootDirectory, string trimDirectory, out ArmorEquipmentRenderer renderer,
            out string error)
        {
            renderer = null;

            string geometryPath = Path.Combine(rootDirectory, "models", "entity", GeometryFile);
            if (!File.Exists(geometryPath))
            {
                error = "缺少盔甲层几何：" + geometryPath;
                return false;
            }

            if (!GeoModelParser.TryParseAll(File.ReadAllText(geometryPath), out ImmutableArray<GeoModel> parsed,
                    out string geometryError))
            {
                error = "盔甲层几何解析失败：" + geometryError;
                return false;
            }

            if (!ArmorAttachableCatalog.TryLoad(Path.Combine(rootDirectory, "attachables"),
                    out ArmorAttachableCatalog catalog, out error))
            {
                return false;
            }

            ArmorEquipmentRenderer result = new(rootDirectory, trimDirectory, catalog);
            foreach (GeoModel model in parsed)
            {
                result.models[model.Identifier] = model;
            }
            if (result.models.Count == 0)
            {
                error = "盔甲层几何文件里没有任何几何：" + geometryPath;
                return false;
            }

            renderer = result;
            error = "";
            return true;
        }

        /// <summary>
        /// 按当前装备与纹饰状态装配盔甲层。没有任何装备时返回空表。
        /// 纹饰从 <paramref name="trims"/> 读，不看物品数据里有没有纹饰文本——和命令写出层同一个真相。
        /// </summary>
        public ImmutableArray<ArmorPiece> Build(EquipmentState equipment, TrimState trims, TrimSyntax syntax,
            out ImmutableArray<string> notes)
        {
            List<string> messages = [];
            List<ArmorPiece> pieces = [];

            if (equipment is not null && !equipment.IsEmpty)
            {
                foreach (EquipmentSlot slot in ArmorSlots)
                {
                    ItemStack item = equipment.Get(slot);
                    if (item is null) continue;

                    AppendPiece(slot, item, trims?.Get(slot), syntax, pieces, messages);
                }
            }

            notes = [.. messages];
            return [.. pieces];
        }

        private void AppendPiece(EquipmentSlot slot, ItemStack item, ArmorTrim trim, TrimSyntax syntax,
            List<ArmorPiece> pieces, List<string> messages)
        {
            string label = LabelOf(slot);

            if (!catalog.TryGet(item.ItemId, out ArmorAttachable attachable))
            {
                messages.Add(label + " 的「" + ShortId(item.ItemId) + "」没有盔甲渲染定义，视口里不画它");
                return;
            }

            GeoModel model = FindGeometry(attachable.GeometryId);
            if (model is null)
            {
                messages.Add(label + " 的几何「" + attachable.GeometryId + "」不在资源包里");
                return;
            }

            Material material = MaterialOf(attachable, item.ItemId, label, messages, out BitmapSource atlas);
            GeoMeshSet body = MeshesOf(model, model.Identifier, false);
            // 有图集就按 alpha 裁掉透明纹素：WPF 没有 alpha-test，透明面会照样挡住宿主后面的东西。
            if (atlas is not null)
            {
                body = CutMeshesOf(body, model.Identifier + "|base|" + attachable.TexturePath, atlas);
            }
            AppendBones(body, material, pieces);

            if (syntax == TrimSyntax.None || trim is null || !trim.IsComplete) return;

            Material trimMaterial = TrimMaterialOf(slot, trim, label, messages, out BitmapSource mask);
            if (trimMaterial is null) return;
            GeoMeshSet layer = MeshesOf(model, model.Identifier, true);
            if (mask is not null)
            {
                // 纹饰遮罩同样只有花纹像素不透明：裁掉其余部分，第二层就只剩纹饰本身。
                layer = CutMeshesOf(layer, model.Identifier + "|trim|" + slot + "|" + trim.Pattern + "|" + trim.Material, mask);
            }
            AppendBones(layer, trimMaterial, pieces);
        }

        private static void AppendBones(GeoMeshSet set, Material material, List<ArmorPiece> pieces)
        {
            if (set is null || set.Bones.IsDefaultOrEmpty) return;

            foreach (GeoBoneMesh bone in set.Bones)
            {
                ArmorStandPart? part = ArmorPartMap.PartOf(bone.Name);
                if (part is null) continue;
                if (bone.Geometry is null || bone.Geometry.Bounds.IsEmpty) continue;

                pieces.Add(new ArmorPiece(part.Value, bone.Name, bone.Geometry, material));
            }
        }

        /// <summary>几何名容错：老 attachable 用 Bedrock 原生名，资源包给的是玩家形态，两者一一对应。</summary>
        private GeoModel FindGeometry(string geometryId)
        {
            if (string.IsNullOrEmpty(geometryId)) return null;
            if (models.TryGetValue(geometryId, out GeoModel found)) return found;

            string normalized = ArmorAttachableCatalog.NormalizeGeometry(geometryId);
            return models.TryGetValue(normalized, out GeoModel converted) ? converted : null;
        }

        private GeoMeshSet MeshesOf(GeoModel model, string identifier, bool trimmed)
        {
            Dictionary<string, GeoMeshSet> cache = trimmed ? inflatedMeshes : meshes;
            if (cache.TryGetValue(identifier, out GeoMeshSet cached)) return cached;

            GeoMeshSet built = GeoMeshBuilder.Build(model, trimmed ? TrimInflate : 0);
            cache[identifier] = built;
            return built;
        }

        /// <summary>裁过 alpha 的网格按 几何 + 贴图层 缓存：同一身装备反复换纹饰不必重裁。</summary>
        private GeoMeshSet CutMeshesOf(GeoMeshSet set, string key, BitmapSource image)
        {
            if (cutMeshes.TryGetValue(key, out GeoMeshSet cached)) return cached;

            if (cutMeshes.Count >= CutMeshLimit) cutMeshes.Clear();
            GeoMeshSet cut = ArmorCutout.Cut(set, image);
            cutMeshes[key] = cut;
            return cut;
        }

        private Material MaterialOf(ArmorAttachable attachable, string itemId, string label, List<string> messages,
            out BitmapSource image)
        {
            string path = Path.Combine(rootDirectory,
                attachable.TexturePath.Replace('/', Path.DirectorySeparatorChar));
            image = ArmorTextureLoader.TryLoad(path);
            if (image is not null)
            {
                // 皮革图集是灰度漫反射图，只有乘上染色色才不是灰白。
                if (IsLeather(itemId)) image = ArmorTextureLoader.Tint(image, ColorOf(itemId));
                // 皮革的缝线/搭扣纹素 alpha 只有 1：归成 0/255 后裁切与材质都把它当实体；别的图集本来就是 0/255，原样返回。
                image = ArmorTextureLoader.NormalizeAlpha(image);
                return TexturedMaterial(image);
            }

            messages.Add(label + " 的图集缺 " + attachable.TexturePath + "（png/tga），改用材质色");
            return SolidMaterial(ColorOf(itemId));
        }

        /// <summary>纹饰材质：遮罩按材质色着色后当半透明材质用，盔甲本体照旧从下面透出来。</summary>
        private Material TrimMaterialOf(EquipmentSlot slot, ArmorTrim trim, string label, List<string> messages,
            out BitmapSource mask)
        {
            mask = null;
            if (string.IsNullOrEmpty(trimDirectory))
            {
                messages.Add("没有纹饰遮罩目录，视口里不画纹饰");
                return null;
            }

            // 护腿用另一套 UV：两条腿的图案在 humanoid_leggings 里，混用会把腿涂到腰上。
            string folder = slot == EquipmentSlot.Legs ? "humanoid_leggings" : "humanoid";
            string key = folder + "|" + trim.Pattern + "|" + trim.Material;
            if (trimLayers.TryGetValue(key, out (Material Material, BitmapSource Mask) cached))
            {
                mask = cached.Mask;
                return cached.Material;
            }

            string path = Path.Combine(trimDirectory, folder, trim.Pattern + ".png");
            if (!File.Exists(path))
            {
                messages.Add(label + " 的纹饰遮罩缺 " + path);
                return null;
            }

            BitmapSource composed = TrimIconComposer.Render(null, path, TrimIconComposer.TintOf(trim.Material));
            if (composed is null)
            {
                messages.Add(label + " 的纹饰遮罩读不出来：" + path);
                return null;
            }

            Material material = TexturedMaterial(composed);
            mask = composed;
            trimLayers[key] = (material, composed);
            return material;
        }

        /// <summary>把一张图集做成单面贴图材质（背面剔除，盔甲与架体都走这里，保证两处着色一致）。</summary>
        public static Material TexturedMaterial(BitmapSource image)
        {
            ImageBrush brush = new(CrispSamplingImage(image))
            {
                Stretch = Stretch.Fill,
                TileMode = TileMode.None,
                // WPF 的默认值 RelativeToBoundingBox 会把整张图缩放到“这块网格的贴图坐标包围盒”里：
                // 每个立方体只用到图集的一小块，结果每块都贴成整张图的缩略版（脸、花纹全错位）。
                // 贴图坐标是图集上的像素比例，必须按绝对值解释，0..1 才对得上整张图。
                ViewportUnits = BrushMappingMode.Absolute,
            };
            brush.Freeze();

            DiffuseMaterial material = new(brush);
            material.Freeze();
            return material;
        }

        /// <summary>交给材质前把像素块先放大到不超过这个边长；再大只是白占显存。</summary>
        private const int MaxSamplingEdge = 512;

        /// <summary>最多放大这么多倍；像素图一般 16~64 像素宽，8 倍足够盖住双线性过渡带。</summary>
        private const int MaxCrispScale = 8;

        /// <summary>
        /// WPF 3D 的贴图采样固定走双线性过滤，<c>RenderOptions.BitmapScalingMode</c> 对三维材质无效：
        /// 64 像素宽的图集放到屏幕上，相邻像素之间被插值成一片糊。
        /// 这里把原图按整块复制放大再交给材质：双线性只在放大的块之间过渡，原图的像素边界就重新清楚了。
        /// </summary>
        private static BitmapSource CrispSamplingImage(BitmapSource image)
        {
            int width = image.PixelWidth;
            int height = image.PixelHeight;
            if (width <= 0 || height <= 0) return image;

            int scale = Math.Min(MaxCrispScale, Math.Max(1, MaxSamplingEdge / Math.Max(width, height)));
            if (scale <= 1) return image;

            BitmapSource source = image.Format == PixelFormats.Bgra32
                ? image
                : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);

            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            source.CopyPixels(pixels, stride, 0);

            int scaledStride = width * scale * 4;
            byte[] scaled = new byte[scaledStride * height * scale];
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int offset = row + x * 4;
                    for (int dy = 0; dy < scale; dy++)
                    {
                        int target = (y * scale + dy) * scaledStride + x * scale * 4;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            scaled[target] = pixels[offset];
                            scaled[target + 1] = pixels[offset + 1];
                            scaled[target + 2] = pixels[offset + 2];
                            scaled[target + 3] = pixels[offset + 3];
                            target += 4;
                        }
                    }
                }
            }

            BitmapSource result = BitmapSource.Create(width * scale, height * scale, 96, 96,
                PixelFormats.Bgra32, null, scaled, scaledStride);
            result.Freeze();
            return result;
        }

        private static Material SolidMaterial(Color color)
        {
            DiffuseMaterial material = new(new SolidColorBrush(color));
            material.Freeze();
            return material;
        }

        private static bool IsLeather(string itemId)
        {
            string id = ShortId(itemId);
            int underscore = id.IndexOf('_');
            string material = underscore > 0 ? id[..underscore] : id;
            return string.Equals(material, "leather", StringComparison.OrdinalIgnoreCase);
        }

        private static Color ColorOf(string itemId)
        {
            string id = ShortId(itemId);
            int underscore = id.IndexOf('_');
            string material = underscore > 0 ? id[..underscore] : id;
            return MaterialColors.TryGetValue(material, out Color color) ? color : FallbackColor;
        }

        private static string ShortId(string itemId)
        {
            return string.IsNullOrEmpty(itemId) ? "" : MinecraftId.StripNamespace(itemId);
        }

        private static string LabelOf(EquipmentSlot slot)
        {
            return slot switch
            {
                EquipmentSlot.Head => "头部",
                EquipmentSlot.Chest => "身体",
                EquipmentSlot.Legs => "腿部",
                EquipmentSlot.Feet => "脚部",
                _ => slot.ToString(),
            };
        }
    }
}
