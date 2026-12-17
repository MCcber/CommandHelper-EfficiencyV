using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Domain;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 盔甲层的三维装配：attachable 目录 → 几何 → 网格 → 材质 → 挂到部位上。
        /// <para>
        /// 只量数据与装配，不量外观（外观靠 --render-armor 出图看）。
        /// 资源本体在 Resource\Common\ArmorStandEquipmentRenderer，随发布包分发。
        /// </para>
        /// </summary>
        public static int ArmorStandEquipmentRenderGate()
        {
            Checks checks = new();
            string root = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Resource", "Common", "ArmorStandEquipmentRenderer");
            string trims = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Resource", "Common", "Image", "Trims", "entity");

            #region attachable 目录
            bool loaded = ArmorAttachableCatalog.TryLoad(System.IO.Path.Combine(root, "attachables"),
                out ArmorAttachableCatalog catalog, out string catalogError);
            checks.That(loaded, "读得出盔甲 attachable 目录", catalogError);
            if (!loaded)
            {
                return checks.Finish("armor-stand-equipment-render");
            }

            Console.WriteLine("[信息] attachable 条目=" + catalog.Count + " 跳过=" + catalog.Notes.Length);
            checks.That(catalog.Notes.IsDefaultOrEmpty,
                "humanoid 与 .player 成对出现不算重复定义，目录不再刷一屏提示",
                string.Join(" / ", catalog.Notes));

            checks.That(catalog.TryGet("minecraft:iron_chestplate", out ArmorAttachable chest)
                        && chest.GeometryId == "geometry.player.armor.chestplate",
                "铁胸甲用玩家形态的胸甲几何", chest?.GeometryId);
            checks.That(chest is not null && chest.TexturePath == "textures/models/armor/iron_1",
                "胸甲读第 1 层图集", chest?.TexturePath);
            checks.That(catalog.TryGet("minecraft:iron_leggings", out ArmorAttachable legs)
                        && legs.TexturePath == "textures/models/armor/iron_2",
                "护腿读第 2 层图集", legs?.TexturePath);
            checks.That(catalog.TryGet("minecraft:iron_helmet", out ArmorAttachable helmet)
                        && helmet.GeometryId == "geometry.player.armor.helmet",
                "头盔几何名已从实体形态映射到玩家形态", helmet?.GeometryId);
            checks.That(helmet is not null && helmet.IsPlayerShape, "头盔条目被标成玩家形态");
            string[] wanted =
            [
                "minecraft:leather_helmet", "minecraft:chainmail_chestplate", "minecraft:golden_leggings",
                "minecraft:diamond_boots", "minecraft:netherite_helmet", "minecraft:turtle_helmet",
            ];
            string[] missing = wanted.Where(id => !catalog.TryGet(id, out _)).ToArray();
            checks.That(missing.Length == 0, "六种材质与海龟壳都在目录里", string.Join(",", missing));
            checks.That(!catalog.TryGet("minecraft:stone", out _), "非盔甲物品查不到定义");
            #endregion

            #region 盔甲层几何
            string geometryPath = System.IO.Path.Combine(root, "models", "entity", "player_armor.json");
            checks.That(System.IO.File.Exists(geometryPath), "盔甲层几何在资源包里", geometryPath);

            bool parsed = GeoModelParser.TryParseAll(
                System.IO.File.Exists(geometryPath) ? System.IO.File.ReadAllText(geometryPath) : "",
                out ImmutableArray<GeoModel> models, out string geometryError);
            checks.That(parsed, "player_armor.json 解析得动（旧式根 + 继承）", geometryError);
            if (!parsed)
            {
                return checks.Finish("armor-stand-equipment-render");
            }

            GeoModel Find(string id) => models.FirstOrDefault(each => each.Identifier == id);

            Console.WriteLine("[信息] 几何=" + string.Join(", ", models.Select(each => each.Identifier)));

            string[] expected =
            [
                "geometry.player.armor.base", "geometry.player.armor1", "geometry.player.armor.helmet",
                "geometry.player.armor.chestplate", "geometry.player.armor.boots",
                "geometry.player.armor2", "geometry.player.armor.leggings",
            ];
            checks.That(expected.All(id => Find(id) is not null), "七个几何变体一个不少",
                string.Join(",", expected.Where(id => Find(id) is null)));
            checks.That(models.Length == expected.Length, "没有多出来的几何", "count=" + models.Length);

            GeoModel baseModel = Find("geometry.player.armor.base");
            checks.That(baseModel is not null && baseModel.TextureWidth == 64 && baseModel.TextureHeight == 32,
                "图集尺寸从 texturewidth/textureheight 小写写法读出来",
                baseModel?.TextureWidth + "x" + baseModel?.TextureHeight);
            checks.That(baseModel?.Bones.Length == 9, "基础骨架九根骨骼", "count=" + baseModel?.Bones.Length);
            GeoBone waist = baseModel?.FindBone("waist");
            checks.That(waist is not null && waist.Hidden, "waist 标了 neverRender，折网格时会被跳过");

            GeoModel helmetModel = Find("geometry.player.armor.helmet");
            checks.That(helmetModel?.Bones.Length == 9, "继承不改骨骼数量，只改显示与放大",
                "count=" + helmetModel?.Bones.Length);
            GeoBone hat = helmetModel?.FindBone("hat");
            checks.That(hat is not null && !hat.Hidden && hat.Inflate == 1.5,
                "头盔把 hat 打开并撑到 1.5（外层）", hat?.Inflate.ToString());
            GeoBone helmetHead = helmetModel?.FindBone("head");
            checks.That(helmetHead is not null && helmetHead.Inflate == 1, "头盔的 head 撑 1.0", helmetHead?.Inflate.ToString());
            string[] hiddenInHelmet = ["body", "rightArm", "leftArm", "rightLeg", "leftLeg"];
            checks.That(hiddenInHelmet.All(name => helmetModel?.FindBone(name)?.Hidden == true),
                "头盔把躯干与四肢都 reset 掉",
                string.Join(",", hiddenInHelmet.Where(name => helmetModel?.FindBone(name)?.Hidden != true)));

            GeoModel chestModel = Find("geometry.player.armor.chestplate");
            checks.That(chestModel?.FindBone("body")?.Inflate == 1.01, "胸甲躯干撑 1.01（避免与本体同面）",
                chestModel?.FindBone("body")?.Inflate.ToString());
            checks.That(chestModel?.FindBone("head")?.Hidden == true && chestModel?.FindBone("rightLeg")?.Hidden == true,
                "胸甲不显示头与腿");

            GeoModel leggingsModel = Find("geometry.player.armor.leggings");
            checks.That(leggingsModel?.FindBone("body")?.Inflate == 0.5 && leggingsModel?.FindBone("rightLeg")?.Inflate == 0.49,
                "护腿从 armor2 继承 0.5 的放大",
                leggingsModel?.FindBone("body")?.Inflate + " / " + leggingsModel?.FindBone("rightLeg")?.Inflate.ToString());
            checks.That(leggingsModel?.FindBone("rightArm")?.Hidden == true, "护腿不显示手臂");
            #endregion

            #region 网格与 UV
            GeoMeshSet helmetMeshes = GeoMeshBuilder.Build(helmetModel);
            checks.That(helmetMeshes.Bones.Length == 2, "头盔只折出 head 与 hat 两块", "count=" + helmetMeshes.Bones.Length);
            checks.That(helmetMeshes.Bones.All(bone => bone.HasGeometry), "两块都有几何");

            bool uvInRange = true;
            foreach (GeoBoneMesh bone in helmetMeshes.Bones)
            {
                foreach (Point uv in bone.Geometry.TextureCoordinates)
                {
                    if (uv.X < -0.001 || uv.X > 1.001 || uv.Y < -0.001 || uv.Y > 1.001)
                    {
                        uvInRange = false;
                    }
                }
            }
            checks.That(uvInRange, "UV 全部落在 0–1（图集 64×32 换算正确）");

            GeoMeshSet chestMeshes = GeoMeshBuilder.Build(chestModel);
            checks.That(chestMeshes.Bones.Length == 3, "胸甲折出躯干与两条手臂", "count=" + chestMeshes.Bones.Length);

            GeoMeshSet inflated = GeoMeshBuilder.Build(chestModel, ArmorRenderer.TrimInflate);
            checks.That(inflated.Bones[0].Bounds.SizeX > chestMeshes.Bones[0].Bounds.SizeX,
                "纹饰层比盔甲层大一圈",
                chestMeshes.Bones[0].Bounds.SizeX.ToString("0.###") + " → " + inflated.Bones[0].Bounds.SizeX.ToString("0.###"));
            #endregion

            #region 贴图
            string armorTextures = System.IO.Path.Combine(root, "textures", "models", "armor");
            BitmapSource ironSheet = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(armorTextures, "iron_1"));
            checks.That(ironSheet is not null && ironSheet.PixelWidth == 64 && ironSheet.PixelHeight == 32,
                "铁图集读得出来且是 64×32", ironSheet?.PixelWidth + "x" + ironSheet?.PixelHeight);

            BitmapSource leatherSheet = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(armorTextures, "leather_1"));
            checks.That(leatherSheet is not null && leatherSheet.PixelWidth == 64 && leatherSheet.PixelHeight == 32,
                "皮革只有 TGA，自己解也读得出来", leatherSheet?.PixelWidth + "x" + leatherSheet?.PixelHeight);
            checks.That(ArmorTextureLoader.TryLoad(System.IO.Path.Combine(armorTextures, "没有这张")) is null,
                "缺图返回 null，由上层退回材质色");

            if (leatherSheet is not null)
            {
                int stride = leatherSheet.PixelWidth * 4;
                byte[] pixels = new byte[stride * leatherSheet.PixelHeight];
                leatherSheet.CopyPixels(pixels, stride, 0);
                bool anyOpaque = pixels.Where((_, index) => index % 4 == 3).Any(alpha => alpha > 0);
                checks.That(anyOpaque, "TGA 解出来的像素有不透明的部分");
            }
            #endregion

            #region 渲染器
            checks.That(ArmorRenderer.TryCreate(root, trims, out ArmorRenderer renderer,
                    out string rendererError),
                "渲染器建得起来", rendererError);
            if (renderer is null)
            {
                return checks.Finish("armor-stand-equipment-render");
            }

            checks.That(renderer.AttachableCount == catalog.Count, "渲染器与目录条数一致",
                renderer.AttachableCount + " / " + catalog.Count);
            checks.That(renderer.GeometryIdentifiers.Length == 7, "渲染器收下七个几何",
                "count=" + renderer.GeometryIdentifiers.Length);

            ImmutableArray<ArmorPiece> none = renderer.Build(EquipmentState.Empty, TrimState.Empty, TrimSyntax.Component, out _);
            checks.That(none.IsDefaultOrEmpty, "没有装备时不产出任何盔甲块");

            EquipmentState helmetOnly = EquipmentState.Empty.With(EquipmentSlot.Head, ItemStack.Of("minecraft:iron_helmet"));
            ImmutableArray<ArmorPiece> hatPieces = renderer.Build(helmetOnly, TrimState.Empty, TrimSyntax.Component, out ImmutableArray<string> hatNotes);
            checks.That(hatPieces.Length == 1,
                "铁头盔只画内层一块：hat 外层图集全是透明纹素，按 alpha 裁掉后不留几何（以前那圈透明壳会挡住近处的胸甲与木架）",
                "count=" + hatPieces.Length);
            checks.That(hatPieces.All(piece => piece.Part == ArmorStandPart.Head), "这块挂在头部");

            EquipmentState chestplate = EquipmentState.Empty.With(EquipmentSlot.Chest,
                ItemStack.Of("minecraft:iron_chestplate"));
            ImmutableArray<ArmorPiece> chestPieces = renderer.Build(chestplate, TrimState.Empty, TrimSyntax.Component, out _);
            checks.That(chestPieces.Length == 3, "铁胸甲画出躯干与两臂", "count=" + chestPieces.Length);
            checks.That(chestPieces.Count(piece => piece.Part == ArmorStandPart.Body) == 1, "躯干只有一块");

            EquipmentState boots = EquipmentState.Empty.With(EquipmentSlot.Feet, ItemStack.Of("minecraft:iron_boots"));
            ImmutableArray<ArmorPiece> bootPieces = renderer.Build(boots, TrimState.Empty, TrimSyntax.Component, out _);
            checks.That(bootPieces.Length == 2 && bootPieces.All(piece => piece.Part is ArmorStandPart.LeftLeg or ArmorStandPart.RightLeg),
                "靴子只画两条腿", "count=" + bootPieces.Length);

            EquipmentState leggings = EquipmentState.Empty.With(EquipmentSlot.Legs, ItemStack.Of("minecraft:iron_leggings"));
            ImmutableArray<ArmorPiece> legPieces = renderer.Build(leggings, TrimState.Empty, TrimSyntax.Component, out _);
            checks.That(legPieces.Length == 3, "护腿画腰与两条腿", "count=" + legPieces.Length);

            EquipmentState stone = EquipmentState.Empty.With(EquipmentSlot.Head, ItemStack.Of("minecraft:stone"));
            ImmutableArray<ArmorPiece> stonePieces = renderer.Build(stone, TrimState.Empty, TrimSyntax.Component, out ImmutableArray<string> stoneNotes);
            checks.That(stonePieces.IsDefaultOrEmpty, "头上放石头不画盔甲");
            checks.That(stoneNotes.Any(note => note.Contains("没有盔甲渲染定义")), "并且说清楚为什么不画",
                string.Join(" / ", stoneNotes));
            #endregion

            #region 纹饰层
            ItemStack bareHelmet = ItemStack.Of("minecraft:iron_helmet");
            EquipmentState trimmed = EquipmentState.Empty.With(EquipmentSlot.Head, bareHelmet);
            ArmorTrim silenceGold = new("silence", "gold");
            TrimState headTrim = TrimState.Empty.With(EquipmentSlot.Head, silenceGold);

            checks.That(headTrim.TryGet(EquipmentSlot.Head, out ArmorTrim probeTrim) && probeTrim.IsComplete,
                "门禁自检：状态里的纹饰读得回来");
            checks.That(headTrim.Get(EquipmentSlot.Head)?.Equals(silenceGold) == true,
                "门禁自检：状态里存的就是选的那份纹饰");

            ImmutableArray<ArmorPiece> withTrim = renderer.Build(trimmed, headTrim, TrimSyntax.Component,
                out ImmutableArray<string> trimNotes);
            checks.That(withTrim.Length == 2, "带纹饰时头盔多出一层（1 块 → 2 块）", "count=" + withTrim.Length);
            checks.That(trimNotes.IsDefaultOrEmpty, "纹饰层没有缺料", string.Join(" / ", trimNotes));

            ImmutableArray<ArmorPiece> noTrimLayer = renderer.Build(trimmed, headTrim, TrimSyntax.None, out _);
            checks.That(noTrimLayer.Length == 1, "语法是 None 时不画纹饰层", "count=" + noTrimLayer.Length);

            // 单一真相：物品数据里残留纹饰文本、状态没有纹饰时，视口也不画纹饰层。
            ItemStack residueTrim = ArmorTrimCodec.Apply(ItemStack.Of("minecraft:iron_helmet"), silenceGold,
                TrimSyntax.Component);
            ImmutableArray<ArmorPiece> residueOnly = renderer.Build(
                EquipmentState.Empty.With(EquipmentSlot.Head, residueTrim), TrimState.Empty, TrimSyntax.Component, out _);
            checks.That(residueOnly.Length == 1, "物品数据里残留纹饰但状态没有时，不画纹饰层",
                "count=" + residueOnly.Length);

            TrimState badTrimState = TrimState.Empty.With(EquipmentSlot.Head, new ArmorTrim("没有这个花纹", "gold"));
            ImmutableArray<ArmorPiece> missingMask = renderer.Build(
                EquipmentState.Empty.With(EquipmentSlot.Head, bareHelmet), badTrimState, TrimSyntax.Component,
                out ImmutableArray<string> maskNotes);
            checks.That(missingMask.Length == 1 && maskNotes.Any(note => note.Contains("纹饰遮罩缺")),
                "遮罩缺失时只画盔甲并说明原因", "count=" + missingMask.Length + " / " + string.Join(" / ", maskNotes));
            #endregion

            #region 场景装配
            string standPath = System.IO.Path.Combine(root, "models", "entity", "armor_stand.geo.json");
            checks.That(System.IO.File.Exists(standPath), "资源包自带架体模型", standPath);
            if (System.IO.File.Exists(standPath)
                && GeoModelParser.TryParse(System.IO.File.ReadAllText(standPath), out GeoModel stand, out _))
            {
                GeoMeshSet standMeshes = GeoMeshBuilder.Build(stand);
                ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(standMeshes);
                checks.That(binding.IsComplete, "架体模型六个部位全绑上", string.Join(" / ", binding.Notes));
                checks.That(binding.Notes.Length == 0,
                    "架体没有任何构建提示：底盘固定不动不报，hat 是盔甲挂载锚点，waist/leftitem/rightitem 这些空骨骼也不报",
                    string.Join(" / ", binding.Notes));

                string standTexture = System.IO.Path.Combine(root, "textures", "entity", "armor_stand");
                BitmapSource atlas = ArmorTextureLoader.TryLoad(standTexture);
                checks.That(atlas is not null && atlas.PixelWidth == stand.TextureWidth && atlas.PixelHeight == stand.TextureHeight,
                    "架体图集读得出来，尺寸与模型的 texture_width/height 一致",
                    atlas is null ? "缺 " + standTexture : atlas.PixelWidth + "x" + atlas.PixelHeight);
                Material standMaterial = atlas is null ? null : TextureMaterialFactory.Create(atlas);
                checks.That(standMaterial is DiffuseMaterial { Brush: ImageBrush },
                    "架体材质用的是这张图集，不是纯灰");
                checks.That(standMaterial is DiffuseMaterial { Brush: ImageBrush { ViewportUnits: BrushMappingMode.Absolute } },
                    "贴图按 0..1 的图集坐标取（ViewportUnits=Absolute）；默认的 RelativeToBoundingBox 会把整张图缩进每块网格自己的框里",
                    standMaterial is DiffuseMaterial { Brush: ImageBrush viewportBrush } ? viewportBrush.ViewportUnits.ToString() : "无图片笔刷");

                ModelScene scene = new(standMeshes, binding, standMaterial);
                checks.That(scene.Root.Children.Count == 7,
                    "六个部位 + 底盘挂到根上；帽子层是盔甲锚点，不画（否则透明面会留线框）",
                    scene.Root.Children.Count.ToString());
                EquipmentState full = EquipmentState.Empty
                    .With(EquipmentSlot.Head, bareHelmet)
                    .With(EquipmentSlot.Chest, ItemStack.Of("minecraft:iron_chestplate"))
                    .With(EquipmentSlot.Legs, ItemStack.Of("minecraft:iron_leggings"))
                    .With(EquipmentSlot.Feet, ItemStack.Of("minecraft:iron_boots"));

                ImmutableArray<ArmorPiece> all = renderer.Build(full, headTrim, TrimSyntax.Component, out _);
                int relativeBrush = 0;
                foreach (ArmorPiece piece in all)
                {
                    if (piece.Material is DiffuseMaterial { Brush: ImageBrush pieceBrush }
                        && pieceBrush.ViewportUnits != BrushMappingMode.Absolute)
                    {
                        relativeBrush++;
                    }
                }
                checks.That(relativeBrush == 0, "盔甲层与纹饰层的图片材质也都按绝对图集坐标取", "相对坐标的块数=" + relativeBrush);
                scene.SetArmor(all);
                checks.That(scene.ArmorCount == all.Length, "整身盔甲都挂进场景",
                    scene.ArmorCount + " / " + all.Length);
                checks.That(scene.ArmorCount == 10, "整身是 1+3+3+2 加头盔纹饰 1 块共 10（头盔的透明外层已裁掉）", "count=" + scene.ArmorCount);

                scene.SetArmor(ImmutableArray<ArmorPiece>.Empty);
                checks.That(scene.ArmorCount == 0, "换空装备时旧盔甲被摘干净");
            }
            #endregion

            #region 透明纹素裁切（m03430 1：WPF 没有 alpha-test，透明纹素不能留几何）
            {
                BitmapSource cutSheet = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(armorTextures, "iron_1"));
                GeoMeshSet cutHelmet = ArmorCutout.Cut(helmetMeshes, cutSheet);
                GeoBoneMesh cutHead = cutHelmet.Find("head");
                GeoBoneMesh cutHat = cutHelmet.Find("hat");
                checks.That(cutHead is not null && cutHead.HasGeometry && cutHat is not null && !cutHat.HasGeometry,
                    "按图集 alpha 裁头盔：不透明的 head 留下，整块透明的 hat 外层裁到没有几何",
                    "head 顶点=" + (cutHead?.Geometry?.Positions.Count ?? 0) + " hat 顶点=" + (cutHat?.Geometry?.Positions.Count ?? 0));

                int width = cutSheet?.PixelWidth ?? 0;
                int height = cutSheet?.PixelHeight ?? 0;
                byte[] sheetPixels = [];
                if (cutSheet is not null)
                {
                    int stride = width * 4;
                    sheetPixels = new byte[stride * height];
                    cutSheet.CopyPixels(sheetPixels, stride, 0);
                }

                int triangles = 0;
                int transparentCentroids = 0;
                HashSet<long> coveredTexels = [];
                if (cutHead is not null && cutHead.HasGeometry)
                {
                    MeshGeometry3D geometry = cutHead.Geometry;
                    for (int index = 0; index + 2 < geometry.TriangleIndices.Count; index += 3)
                    {
                        int i0 = geometry.TriangleIndices[index];
                        int i1 = geometry.TriangleIndices[index + 1];
                        int i2 = geometry.TriangleIndices[index + 2];
                        triangles++;
                        double u = (geometry.TextureCoordinates[i0].X + geometry.TextureCoordinates[i1].X + geometry.TextureCoordinates[i2].X) / 3;
                        double v = (geometry.TextureCoordinates[i0].Y + geometry.TextureCoordinates[i1].Y + geometry.TextureCoordinates[i2].Y) / 3;
                        int tx = Math.Clamp((int)(u * width), 0, width - 1);
                        int ty = Math.Clamp((int)(v * height), 0, height - 1);
                        coveredTexels.Add(((long)ty << 32) | (uint)tx);
                        if (sheetPixels[((ty * width) + tx) * 4 + 3] < ArmorCutout.OpaqueThreshold)
                        {
                            transparentCentroids++;
                        }
                    }
                }
                checks.That(triangles > 0 && transparentCentroids == 0,
                    "裁出来的每个三角形中心都落在不透明纹素上（图集里 alpha=0 的纹素不再有面）",
                    "三角形=" + triangles + " 透明=" + transparentCentroids + " 纹素=" + coveredTexels.Count);

                int quads = cutHead?.Geometry is null ? 0 : cutHead.Geometry.Positions.Count / 4;
                int misalignedQuads = 0;
                if (cutHead?.Geometry is not null && width > 0 && height > 0)
                {
                    MeshGeometry3D cutGeometry = cutHead.Geometry;
                    double texelU = 1.0 / width;
                    double texelV = 1.0 / height;
                    for (int quad = 0; quad < quads; quad++)
                    {
                        double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
                        for (int corner = 0; corner < 4; corner++)
                        {
                            Point uv = cutGeometry.TextureCoordinates[(quad * 4) + corner];
                            minU = Math.Min(minU, uv.X);
                            maxU = Math.Max(maxU, uv.X);
                            minV = Math.Min(minV, uv.Y);
                            maxV = Math.Max(maxV, uv.Y);
                        }
                        if (Math.Abs((maxU - minU) - texelU) > 1e-9 || Math.Abs((maxV - minV) - texelV) > 1e-9)
                        {
                            misalignedQuads++;
                            continue;
                        }
                        int tx = (int)Math.Round(minU * width);
                        int ty = (int)Math.Round(minV * height);
                        if (tx < 0 || tx >= width || ty < 0 || ty >= height
                            || sheetPixels[((ty * width) + tx) * 4 + 3] < ArmorCutout.OpaqueThreshold)
                        {
                            misalignedQuads++;
                        }
                    }
                }
                checks.That(quads > 0 && misalignedQuads == 0 && quads >= coveredTexels.Count,
                    "每个四边形正好是一个纹素的大小、四角落在纹素角上，且对应的纹素不透明",
                    "四边形=" + quads + " 纹素=" + coveredTexels.Count + " 错位=" + misalignedQuads);
                checks.That(ReferenceEquals(ArmorCutout.Cut(helmetMeshes, null), helmetMeshes),
                    "没有图集时原样返回网格（纯色材质不裁）");
                checks.That(withTrim.All(piece => piece.CreateVisual().Content is GeometryModel3D { BackMaterial: null }),
                    "盔甲网格单面渲染：从镂空处看进去没有内壁挡着");
            }
            #endregion

            #region 架体贴图按版本换（m03430 2：Java 1.14/18w43a 换木纹、1.18/pre5 换底盘石纹）
            {
                checks.That(ArmorStandTextureSet.FileNameFor("1.12.2") == ArmorStandTextureSet.OldWood
                    && ArmorStandTextureSet.FileNameFor("1.13.2") == ArmorStandTextureSet.OldWood,
                    "1.14 之前用旧橡木板纹理的架体图集", ArmorStandTextureSet.FileNameFor("1.13.2"));
                checks.That(ArmorStandTextureSet.FileNameFor("1.14") == ArmorStandTextureSet.OldStone
                    && ArmorStandTextureSet.FileNameFor("1.14.4") == ArmorStandTextureSet.OldStone
                    && ArmorStandTextureSet.FileNameFor("1.17.1") == ArmorStandTextureSet.OldStone,
                    "1.14–1.17 木纹已换新橡木板、底盘仍是旧平滑石台阶", ArmorStandTextureSet.FileNameFor("1.17.1"));
                checks.That(ArmorStandTextureSet.FileNameFor("1.18") == ArmorStandTextureSet.Modern
                    && ArmorStandTextureSet.FileNameFor("1.21.4") == ArmorStandTextureSet.Modern
                    && ArmorStandTextureSet.FileNameFor("26.3") == ArmorStandTextureSet.Modern,
                    "1.18 起木纹与底盘都是新版", ArmorStandTextureSet.FileNameFor("26.3"));
                checks.That(ArmorStandTextureSet.FileNameFor("") == ArmorStandTextureSet.Modern
                    && ArmorStandTextureSet.FileNameFor("认不出") == ArmorStandTextureSet.Modern
                    && ArmorStandTextureSet.TryParse("1.21.4", out int parsedMajor, out int parsedMinor)
                    && parsedMajor == 1 && parsedMinor == 21
                    && !ArmorStandTextureSet.TryParse("", out _, out _),
                    "版本号认不出时用现代档，不抛异常");

                BitmapSource modernSheet = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(root, "textures", "entity", ArmorStandTextureSet.Modern));
                BitmapSource oldStoneSheet = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(root, "textures", "entity", ArmorStandTextureSet.OldStone));
                BitmapSource oldWoodSheet = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(root, "textures", "entity", ArmorStandTextureSet.OldWood));
                checks.That(modernSheet is not null && oldStoneSheet is not null && oldWoodSheet is not null
                    && modernSheet.PixelWidth == 64 && modernSheet.PixelHeight == 64
                    && oldStoneSheet.PixelWidth == 64 && oldStoneSheet.PixelHeight == 64
                    && oldWoodSheet.PixelWidth == 64 && oldWoodSheet.PixelHeight == 64,
                    "三档架体图集都在资源里且是 64×64");

                if (modernSheet is not null && oldStoneSheet is not null && oldWoodSheet is not null)
                {
                    static byte[] PixelsOf(BitmapSource sheet)
                    {
                        byte[] pixels = new byte[sheet.PixelWidth * sheet.PixelHeight * 4];
                        sheet.CopyPixels(pixels, sheet.PixelWidth * 4, 0);
                        return pixels;
                    }

                    static int CountDiff(byte[] left, byte[] right, int x0, int x1, int y0, int y1)
                    {
                        int count = 0;
                        for (int y = y0; y < y1; y++)
                        {
                            for (int x = x0; x < x1; x++)
                            {
                                int index = ((y * 64) + x) * 4;
                                if (left[index] != right[index] || left[index + 1] != right[index + 1]
                                    || left[index + 2] != right[index + 2] || left[index + 3] != right[index + 3])
                                {
                                    count++;
                                }
                            }
                        }
                        return count;
                    }

                    byte[] modernPixels = PixelsOf(modernSheet);
                    byte[] oldStonePixels = PixelsOf(oldStoneSheet);
                    byte[] oldWoodPixels = PixelsOf(oldWoodSheet);
                    checks.That(CountDiff(modernPixels, oldWoodPixels, 0, 32, 0, 16) > 0,
                        "现代档与 1.14 前的木纹确实是两套图",
                        "差异像素=" + CountDiff(modernPixels, oldWoodPixels, 0, 32, 0, 16));
                    checks.That(CountDiff(modernPixels, oldStonePixels, 12, 24, 32, 44) > 0,
                        "现代档与 1.14–1.17 档的底盘石纹确实是两套图",
                        "差异像素=" + CountDiff(modernPixels, oldStonePixels, 12, 24, 32, 44));
                    checks.That(CountDiff(modernPixels, oldStonePixels, 0, 64, 0, 32) == 0
                        && CountDiff(modernPixels, oldStonePixels, 0, 64, 45, 64) == 0,
                        "混合档只在底盘那一条（y32..44）与现代表不同，木纹沿用现代的");
                    checks.That(CountDiff(oldStonePixels, oldWoodPixels, 12, 24, 32, 44) == 0,
                        "旧木档的底盘沿用旧平滑石台阶");
                }
            }
            #endregion

            #region 版本切换接线（源码扫描）
            {
                string repositoryRoot = null;
                for (System.IO.DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory);
                    directory is not null; directory = directory.Parent)
                {
                    if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                    {
                        repositoryRoot = directory.FullName;
                        break;
                    }
                }
                checks.That(repositoryRoot is not null, "找得到 CBHK.sln 以便扫描源码");
                if (repositoryRoot is not null)
                {
                    string viewModel = System.IO.File.ReadAllText(System.IO.Path.Combine(
                        repositoryRoot, "CBHK", "ViewModel", "Generator", "ArmorStandViewModel.cs"));
                    int versionChanged = viewModel.IndexOf("partial void OnSelectedVersionChanged", StringComparison.Ordinal);
                    int refreshMethod = viewModel.IndexOf("private void RefreshStandTexture()", StringComparison.Ordinal);
                    int refreshCall = viewModel.IndexOf("RefreshStandTexture();", StringComparison.Ordinal);
                    checks.That(versionChanged >= 0 && refreshMethod > versionChanged && refreshCall > versionChanged && refreshCall < refreshMethod,
                        "切版本之后调用 RefreshStandTexture 换架体贴图");
                    string assetsSource = System.IO.File.ReadAllText(System.IO.Path.Combine(
                        repositoryRoot, "CBHK", "Utility", "Data", "ArmorStandPreviewAssets.cs"));
                    checks.That(viewModel.Contains("ArmorStandTextureSet.FileNameFor(version)", StringComparison.Ordinal)
                        && viewModel.Contains("PreviewScene.SetStandMaterial(material)", StringComparison.Ordinal)
                        && viewModel.Contains("ArmorStandPreviewAssets.LoadStandMaterial(version, out string textureNote)", StringComparison.Ordinal)
                        && assetsSource.Contains("StandTextureDirectory + style", StringComparison.Ordinal),
                        "视图模型按版本选图集并把材质换到场景上（候选路径在预览素材服务里）");

                    string sceneSource = System.IO.File.ReadAllText(System.IO.Path.Combine(
                        repositoryRoot, "CBHK", "Model", "Preview", "ModelScene.cs"));
                    checks.That(sceneSource.Contains("public void SetStandMaterial(Material material)", StringComparison.Ordinal)
                        && sceneSource.Contains("standModels.Add(", StringComparison.Ordinal),
                        "场景把架体各块记下来，换版本时一起换材质");

                    string pieceSource = System.IO.File.ReadAllText(System.IO.Path.Combine(
                        repositoryRoot, "CBHK", "Model", "Preview", "ArmorPiece.cs"));
                    checks.That(!pieceSource.Contains("BackMaterial", StringComparison.Ordinal),
                        "盔甲块不放 BackMaterial（BackMaterial 源码里已删）");
                    checks.That(System.IO.File.Exists(System.IO.Path.Combine(repositoryRoot, "CBHK", "Model", "Preview", "ArmorCutout.cs"))
                        && System.IO.File.Exists(System.IO.Path.Combine(repositoryRoot, "CBHK", "Model", "Preview", "ArmorStandTextureSet.cs")),
                        "裁切与版本选图两个模块都在");
                }
            }
            #endregion

            #region 铜甲渲染定义（m04739：1.21.9 起注册表有 copper_*，资源包原来缺 attachable）
            {
                string[] copperSlots = ["helmet", "chestplate", "leggings", "boots"];
                string[] copperGeometry =
                [
                    "geometry.player.armor.helmet", "geometry.player.armor.chestplate",
                    "geometry.player.armor.leggings", "geometry.player.armor.boots",
                ];
                string[] copperTexture =
                [
                    "textures/models/armor/copper_1", "textures/models/armor/copper_1",
                    "textures/models/armor/copper_2", "textures/models/armor/copper_1",
                ];
                for (int index = 0; index < copperSlots.Length; index++)
                {
                    string itemId = "minecraft:copper_" + copperSlots[index];
                    bool copperFound = catalog.TryGet(itemId, out ArmorAttachable copperEntry);
                    checks.That(copperFound && copperEntry.GeometryId == copperGeometry[index]
                        && copperEntry.TexturePath == copperTexture[index] && copperEntry.IsPlayerShape,
                        "铜甲「" + copperSlots[index] + "」有玩家形态的渲染定义（几何与图集都对得上）",
                        copperFound ? copperEntry.GeometryId + " / " + copperEntry.TexturePath : "查不到");
                }

                EquipmentState copperFull = EquipmentState.Empty
                    .With(EquipmentSlot.Head, ItemStack.Of("minecraft:copper_helmet"))
                    .With(EquipmentSlot.Chest, ItemStack.Of("minecraft:copper_chestplate"))
                    .With(EquipmentSlot.Legs, ItemStack.Of("minecraft:copper_leggings"))
                    .With(EquipmentSlot.Feet, ItemStack.Of("minecraft:copper_boots"));
                ImmutableArray<ArmorPiece> copperPieces = renderer.Build(copperFull, TrimState.Empty,
                    TrimSyntax.Component, out ImmutableArray<string> copperNotes);
                checks.That(copperNotes.IsDefaultOrEmpty, "整身铜甲不再报「没有盔甲渲染定义」",
                    string.Join(" / ", copperNotes));
                Console.WriteLine("[信息] 铜甲块数=" + copperPieces.Length + " 部位="
                    + string.Join(",", copperPieces.Select(piece => piece.Part)));
                checks.That(copperPieces.Length == 9, "整身铜甲画出 1+3+3+2 共 9 块",
                    "count=" + copperPieces.Length);

                RegistryDataService deployed = new(AppDomain.CurrentDomain.BaseDirectory);
                IReadOnlyList<string> registryItems = deployed.GetIds("item", "26.3");
                string[] armorSuffixes = ["_helmet", "_chestplate", "_leggings", "_boots"];
                List<string> armorItems = [.. registryItems.Where(id =>
                    armorSuffixes.Any(suffix => id.EndsWith(suffix, StringComparison.Ordinal)))];
                List<string> orphanArmor = [.. armorItems.Where(id => !catalog.TryGet("minecraft:" + id, out _))];
                checks.That(armorItems.Count > 0 && orphanArmor.Count == 0,
                    "26.3 注册表里全部可穿盔甲（" + armorItems.Count + " 件）都有渲染定义",
                    string.Join(",", orphanArmor));
            }
            #endregion

            #region 皮革染色（灰度图 × 皮革材质色 #A06540；非皮革不动、alpha 保留）
            {
                static byte[] BgraPixels(BitmapSource image)
                {
                    int stride = image.PixelWidth * 4;
                    byte[] pixels = new byte[stride * image.PixelHeight];
                    image.CopyPixels(pixels, stride, 0);
                    return pixels;
                }

                static BitmapSource BrushImageOf(ImmutableArray<ArmorPiece> pieces)
                {
                    foreach (ArmorPiece piece in pieces)
                    {
                        if (piece.Material is DiffuseMaterial { Brush: ImageBrush { ImageSource: BitmapSource image } })
                        {
                            return image;
                        }
                    }
                    return null;
                }

                EquipmentState leatherHead = EquipmentState.Empty.With(EquipmentSlot.Head,
                    ItemStack.Of("minecraft:leather_helmet"));
                ImmutableArray<ArmorPiece> leatherPieces = renderer.Build(leatherHead, TrimState.Empty,
                    TrimSyntax.Component, out ImmutableArray<string> leatherNotes);
                checks.That(leatherNotes.IsDefaultOrEmpty, "皮革头盔的图集与几何都齐", string.Join(" / ", leatherNotes));
                checks.That(leatherPieces.Length == 1,
                    "皮革头盔仍画 1 块（head 骨骼）", "count=" + leatherPieces.Length);

                BitmapSource rawLeather = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(armorTextures, "leather_1"));
                BitmapSource leatherImage = BrushImageOf(leatherPieces);
                checks.That(rawLeather is not null && leatherImage is not null,
                    "皮革头盔的材质笔刷带着图集图像",
                    leatherImage is null ? "没有 ImageBrush 图像" : leatherImage.PixelWidth + "x" + leatherImage.PixelHeight);
                if (rawLeather is not null && leatherImage is not null)
                {
                    int scale = leatherImage.PixelWidth / rawLeather.PixelWidth;
                    bool integerScale = scale >= 1
                        && leatherImage.PixelWidth == rawLeather.PixelWidth * scale
                        && leatherImage.PixelHeight == rawLeather.PixelHeight * scale;
                    checks.That(integerScale, "皮革材质图像是原图集的整数倍清晰采样",
                        rawLeather.PixelWidth + "x" + rawLeather.PixelHeight + " → "
                        + leatherImage.PixelWidth + "x" + leatherImage.PixelHeight);

                    if (integerScale)
                    {
                        byte[] raw = BgraPixels(rawLeather);
                        byte[] shown = BgraPixels(leatherImage);
                        int shownStride = leatherImage.PixelWidth * 4;
                        int opaqueChecked = 0;
                        int tintMismatches = 0;
                        int alphaMismatches = 0;
                        string sample = "";
                        string firstMismatch = "";
                        for (int y = 0; y < rawLeather.PixelHeight; y++)
                        {
                            for (int x = 0; x < rawLeather.PixelWidth; x++)
                            {
                                int from = (y * rawLeather.PixelWidth + x) * 4;
                                int to = (y * scale * shownStride) + (x * scale * 4);
                                byte alpha = raw[from + 3];
                                byte expectedAlpha = alpha == 0 ? (byte)0 : (byte)255;
                                if (shown[to + 3] != expectedAlpha)
                                {
                                    alphaMismatches++;
                                }
                                if (alpha == 0)
                                {
                                    continue;
                                }

                                byte sourceB = raw[from];
                                byte sourceG = raw[from + 1];
                                byte sourceR = raw[from + 2];
                                int expectedB = (sourceB * 0x40 + 127) / 255;
                                int expectedG = (sourceG * 0x65 + 127) / 255;
                                int expectedR = (sourceR * 0xA0 + 127) / 255;
                                opaqueChecked++;
                                if (sample.Length == 0 && alpha >= 128)
                                {
                                    sample = "首个不透明像素(" + x + "," + y + ") 原 BGRA=" + sourceB + "/"
                                        + sourceG + "/" + sourceR + "/" + alpha + " → 渲染 BGRA=" + shown[to] + "/"
                                        + shown[to + 1] + "/" + shown[to + 2] + "/" + shown[to + 3]
                                        + "，期望 BGR=" + expectedB + "/" + expectedG + "/" + expectedR;
                                }
                                if (shown[to] != expectedB || shown[to + 1] != expectedG || shown[to + 2] != expectedR)
                                {
                                    tintMismatches++;
                                    if (firstMismatch.Length == 0)
                                    {
                                        firstMismatch = "(" + x + "," + y + ") 原=" + sourceB + "/" + sourceG + "/"
                                            + sourceR + " 实际=" + shown[to] + "/" + shown[to + 1] + "/" + shown[to + 2]
                                            + " 期望=" + expectedB + "/" + expectedG + "/" + expectedR;
                                    }
                                }
                            }
                        }

                        if (sample.Length > 0)
                        {
                            Console.WriteLine("[信息] 皮革头盔染色样例：" + sample);
                        }
                        checks.That(opaqueChecked > 0 && tintMismatches == 0,
                            "皮革头盔材质图像逐像素乘 #A06540（B=(gray×0x40+127)/255、G=(gray×0x65+127)/255、R=(gray×0xA0+127)/255）",
                            "检查像素=" + opaqueChecked + " 不符=" + tintMismatches
                            + (firstMismatch.Length == 0 ? "" : "；首个不符 " + firstMismatch));
                        checks.That(alphaMismatches == 0,
                            "盔甲图集的 alpha 归成 0/255：皮革缝线（alpha=1）抬到 255，透明保持 0",
                            "alpha 不符=" + alphaMismatches);
                    }
                }

                if (leatherPieces.Length > 0 && leatherPieces[0].Geometry is MeshGeometry3D leatherMesh)
                {
                    double topY = leatherMesh.Bounds.Y + leatherMesh.Bounds.SizeY;
                    bool centerTop = false;
                    foreach (Point3D point in leatherMesh.Positions)
                    {
                        if (Math.Abs(point.X) < 1e-6 && Math.Abs(point.Y - topY) < 1e-6)
                        {
                            centerTop = true;
                            break;
                        }
                    }
                    checks.That(centerTop, "皮革头盔顶面中缝没被裁掉（顶面中心仍有几何）",
                        "topY=" + topY.ToString("0.####") + " 点数=" + leatherMesh.Positions.Count);
                }

                EquipmentState ironHead = EquipmentState.Empty.With(EquipmentSlot.Head, ItemStack.Of("minecraft:iron_helmet"));
                ImmutableArray<ArmorPiece> ironHelmetPieces = renderer.Build(ironHead, TrimState.Empty,
                    TrimSyntax.Component, out _);
                BitmapSource rawIron = ArmorTextureLoader.TryLoad(System.IO.Path.Combine(armorTextures, "iron_1"));
                BitmapSource ironImage = BrushImageOf(ironHelmetPieces);
                bool ironUntouched = false;
                int ironMismatches = -1;
                if (rawIron is not null && ironImage is not null)
                {
                    int scale = ironImage.PixelWidth / rawIron.PixelWidth;
                    ironUntouched = scale >= 1
                        && ironImage.PixelWidth == rawIron.PixelWidth * scale
                        && ironImage.PixelHeight == rawIron.PixelHeight * scale;
                    if (ironUntouched)
                    {
                        byte[] raw = BgraPixels(rawIron);
                        byte[] shown = BgraPixels(ironImage);
                        int shownStride = ironImage.PixelWidth * 4;
                        ironMismatches = 0;
                        for (int y = 0; y < rawIron.PixelHeight; y++)
                        {
                            for (int x = 0; x < rawIron.PixelWidth; x++)
                            {
                                int from = (y * rawIron.PixelWidth + x) * 4;
                                int to = (y * scale * shownStride) + (x * scale * 4);
                                if (raw[from] != shown[to] || raw[from + 1] != shown[to + 1]
                                    || raw[from + 2] != shown[to + 2] || raw[from + 3] != shown[to + 3])
                                {
                                    ironMismatches++;
                                }
                            }
                        }
                    }
                }
                checks.That(ironUntouched && ironMismatches == 0,
                    "非皮革（铁头盔）不染色：材质图像与原图集逐像素一致",
                    ironMismatches < 0 ? "图像或笔刷缺失" : "不符像素=" + ironMismatches);
            }
            #endregion
            return checks.Finish("armor-stand-equipment-render");
        }
    }
}
