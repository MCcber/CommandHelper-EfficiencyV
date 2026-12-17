using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using CBHK.Utility.Data;
using CBHK.ViewModel.Component.Item;
using CBHK.ViewModel.Generator;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 整改清单（m06887）的回归门禁：解析器坏类型、物品文本 id/oldID、纹饰裁切去重、开关位掩码、
        /// 命名空间值对象、槽位表、姿态编辑器、预览素材服务、历史状态机复位、图集缓存上限、ItemOutputMode。
        /// </summary>
        public static int RefactorGate()
        {
            Checks checks = new();

            #region GeoModelParser 坏类型不抛异常

            static bool SafeParse(string json, out string error)
            {
                try
                {
                    bool ok = GeoModelParser.TryParse(json, out _, out error);
                    if (ok)
                    {
                        error = "";
                    }
                    return ok;
                }
                catch (Exception exception)
                {
                    error = "THREW:" + exception.GetType().Name;
                    return false;
                }
            }

            string validJson = ArmorStandFixtures.ArmorStand;
            bool validParsed = SafeParse(validJson, out string validError);
            checks.That(validParsed && validError.Length == 0, "GeoModelParser：正常 geo.json 仍能解析", validError);

            string[] badDocuments =
            [
                "{\"format_version\":{},\"minecraft:geometry\":[{\"description\":{\"identifier\":\"geo.a\",\"texture_width\":16,\"texture_height\":16},\"bones\":[]}]}",
                "{\"format_version\":\"1.12.0\",\"minecraft:geometry\":[{\"description\":{\"identifier\":\"geo.a\",\"texture_width\":1e30,\"texture_height\":16},\"bones\":[]}]}",
                "{\"format_version\":\"1.12.0\",\"minecraft:geometry\":[{\"description\":{\"identifier\":\"geo.a\",\"texture_width\":16,\"texture_height\":16},\"bones\":[{\"name\":{},\"pivot\":[0,0,0]}]}]}",
                "{\"format_version\":\"1.12.0\",\"minecraft:geometry\":[{\"description\":{\"identifier\":\"geo.a\",\"texture_width\":16,\"texture_height\":16},\"bones\":[{\"name\":\"body\",\"mirror\":\"yes\",\"pivot\":[0,0,0]}]}]}",
                "{not json",
            ];
            string[] badLabels = ["对象当 format_version", "texture_width 数字溢出", "对象当骨头名", "字符串当 mirror", "非法 JSON"];
            List<string> badErrors = [];
            bool allRejected = true;
            for (int i = 0; i < badDocuments.Length; i++)
            {
                bool parsed = SafeParse(badDocuments[i], out string error);
                if (parsed || error.Length == 0 || error.StartsWith("THREW:", StringComparison.Ordinal))
                {
                    allRejected = false;
                }
                badErrors.Add(badLabels[i] + "=" + (parsed ? "通过" : error));
            }
            checks.That(allRejected, "GeoModelParser 把坏字段类型/溢出/非法 JSON 转成 error 返回，不往外抛异常", string.Join(" | ", badErrors));

            #endregion

            #region 物品文本 id 优先于 oldID

            bool firstOrder = ItemStackTextParser.TryParse("give @p minecraft:stone{oldID:\"minecraft:dirt\",id:\"minecraft:gold_ingot\",Count:3b}", out ItemStack firstItem);
            checks.That(firstOrder && firstItem.ItemId == "minecraft:gold_ingot" && firstItem.Count == 3 && !firstItem.Components.Contains("oldID", StringComparison.Ordinal) && !firstItem.Components.Contains("id:", StringComparison.Ordinal), "物品文本：oldID 在前、id 在后，取 id 且剥掉两个键", firstOrder ? firstItem.ItemId + " ×" + firstItem.Count + " [" + firstItem.Components + "]" : "解析失败");
            bool secondOrder = ItemStackTextParser.TryParse("give @p minecraft:stone{id:\"minecraft:gold_ingot\",oldID:\"minecraft:dirt\",Count:2b}", out ItemStack secondItem);
            checks.That(secondOrder && secondItem.ItemId == "minecraft:gold_ingot" && secondItem.Count == 2, "物品文本：id 在前、oldID 在后，同样取 id", secondOrder ? secondItem.ItemId + " ×" + secondItem.Count : "解析失败");
            bool oldOnly = ItemStackTextParser.TryParse("give @p minecraft:stone{oldID:\"minecraft:dirt\",Count:5b}", out ItemStack oldItem);
            checks.That(oldOnly && oldItem.ItemId == "minecraft:dirt" && oldItem.Count == 5, "物品文本：只有 oldID 时才回退到 oldID", oldOnly ? oldItem.ItemId + " ×" + oldItem.Count : "解析失败");
            bool plain = ItemStackTextParser.TryParse("give @p minecraft:stone 4", out ItemStack plainItem);
            checks.That(plain && plainItem.ItemId == "minecraft:stone" && plainItem.Count == 4, "物品文本：无 NBT 的 give 仍按物品 id 解析", plain ? plainItem.ItemId + " ×" + plainItem.Count : "解析失败");

            #endregion

            #region 纹饰裁切：同一纹素只发一个四边形

            static MeshGeometry3D Quad()
            {
                return new MeshGeometry3D
                {
                    Positions = new Point3DCollection { new Point3D(0, 0, 0), new Point3D(0, 0, 1), new Point3D(0, 1, 1), new Point3D(0, 1, 0) },
                    TextureCoordinates = new PointCollection { new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0) },
                    TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 },
                };
            }

            BitmapSource oneTexel = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0x80, 0x80, 0x80, 0xFF }, 4);
            oneTexel.Freeze();
            MeshGeometry3D cutOnce = ArmorCutout.Cut(Quad(), oneTexel);
            int onceTriangles = cutOnce.TriangleIndices.Count / 3;
            checks.That(onceTriangles == 2, "纹饰裁切：共享对角线的两个三角形落在同一纹素上，只发一个小四边形（旧实现发两个，半透明纹饰叠亮）", "三角形=" + onceTriangles);

            BitmapSource twoTexels = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0x80, 0x80, 0x80, 0xFF, 0x80, 0x80, 0x80, 0xFF }, 8);
            twoTexels.Freeze();
            MeshGeometry3D cutBoth = ArmorCutout.Cut(Quad(), twoTexels);
            int bothTriangles = cutBoth.TriangleIndices.Count / 3;
            checks.That(bothTriangles == 4, "纹饰裁切：不同纹素各发一个小四边形（去重不误伤）", "三角形=" + bothTriangles);

            #endregion

            #region EntityFlags 位掩码 / MinecraftId / 槽位表

            ArmorStandFlag[] flagValues = Enum.GetValues<ArmorStandFlag>();
            bool uniqueBits = flagValues.Length == 12 && flagValues.All(value =>
            {
                uint bits = (uint)value;
                return bits == 0 || (bits & (bits - 1)) == 0;
            });
            checks.That(uniqueBits, "EntityFlags：ArmorStandFlag 是 11 个互不相同的位（加 None 共 12 个值）", "个数=" + flagValues.Length);

            EntityFlags allFlags = EntityFlags.From(EntityFlags.Names);
            EntityFlags noneFlags = EntityFlags.None;
            checks.That(EntityFlags.Names.Length == 11 && allFlags.Enabled().Length == 11 && allFlags.IsOn("Small") && allFlags.IsOn("LeftHanded") && !noneFlags.IsOn("ShowArms") && noneFlags.Enabled().Length == 0, "EntityFlags：Names/Enabled/IsOn 走同一份名字-位对照表", "全开数=" + allFlags.Enabled().Length + " 全关数=" + noneFlags.Enabled().Length);

            EntityFlags twoOn = EntityFlags.From(["Small", "Glowing"]);
            EntityFlags toggled = twoOn.With(ArmorStandFlag.Small, false).With(ArmorStandFlag.Invisible, true);
            checks.That(string.Join(",", twoOn.Enabled()) == "Small,Glowing" && string.Join(",", toggled.Enabled()) == "Glowing,Invisible" && !EntityFlags.CanWrite("FallFlying") && EntityFlags.CanWrite("NoBasePlate"), "EntityFlags：From / With / Enabled 顺序稳定，未知名字写不进", "twoOn=" + string.Join(",", twoOn.Enabled()) + " toggled=" + string.Join(",", toggled.Enabled()));

            checks.That(MinecraftId.WithNamespace("stone") == "minecraft:stone" && MinecraftId.WithNamespace("minecraft:stone") == "minecraft:stone" && MinecraftId.WithNamespace("mod:stone") == "mod:stone" && MinecraftId.WithNamespace("") == "", "MinecraftId.WithNamespace：无冒号补默认命名空间、已带冒号原样、空值原样");
            checks.That(MinecraftId.StripNamespace("minecraft:stone") == "stone" && MinecraftId.StripNamespace("minecraft:mod:stone") == "mod:stone" && MinecraftId.StripNamespace("mod:stone") == "mod:stone" && MinecraftId.StripNamespace(null) is null, "MinecraftId.StripNamespace：只剥 Ordinal 的 minecraft: 一个前缀，其它命名空间与 null 不动");
            checks.That(MinecraftId.NormalizeItemId(" ") == "minecraft:air" && MinecraftId.NormalizeItemId(" iron_ingot ") == "minecraft:iron_ingot" && MinecraftId.NormalizeItemId("mod:thing") == "mod:thing", "MinecraftId.NormalizeItemId：空白回退 air、去空白后补全命名空间");
            MinecraftId parsedId = MinecraftId.Parse("dirt");
            checks.That(parsedId.Value == "minecraft:dirt" && parsedId.Short == "dirt", "MinecraftId 值对象：Parse 补全、Short 去前缀", parsedId.Value + " / " + parsedId.Short);

            checks.That(string.Join(",", EquipmentSlots.CanonicalOrder) == "Head,Chest,Legs,Feet,MainHand,OffHand" && EquipmentSlots.TitleOf(EquipmentSlot.Head) == "头部" && EquipmentSlots.TitleOf(EquipmentSlot.Chest) == "身体" && EquipmentSlots.TitleOf(EquipmentSlot.Legs) == "腿部" && EquipmentSlots.TitleOf(EquipmentSlot.Feet) == "脚部" && EquipmentSlots.TitleOf(EquipmentSlot.MainHand) == "主手" && EquipmentSlots.TitleOf(EquipmentSlot.OffHand) == "副手", "EquipmentSlots：唯一一份六槽位顺序与界面标题表", string.Join(",", EquipmentSlots.CanonicalOrder));

            Type trimCodecType = typeof(ArmorTrimCodec);
            const BindingFlags AnyMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            checks.That(trimCodecType.GetMethod("Project", AnyMember) is null && trimCodecType.GetMethod("HasAnyTrimKey", AnyMember) is null && trimCodecType.GetMethod("WithNamespace", AnyMember) is null && trimCodecType.GetMethod("StripNamespace", AnyMember) is null, "ArmorTrimCodec：Project / HasAnyTrimKey 与私有的前缀拷贝已删除");

            #endregion

            #region 姿态编辑器（PoseEditor）

            ArmorStandPoseEditor poseEditor = new();
            poseEditor.HeadX = 30f;
            checks.That(Math.Abs(poseEditor.PreviewPose[ArmorStandPart.Head].X - 30) < 1e-4 && !poseEditor.IsSyncing, "PoseEditor：改轴属性会同步 PreviewPose（视口与滑块读同一份）", "Head.X=" + poseEditor.PreviewPose[ArmorStandPart.Head].X);
            poseEditor.PreviewPose = PoseState.Default.With(ArmorStandPart.Body, new EulerAngles(0, 45, 0));
            checks.That(Math.Abs(poseEditor.BodyY - 45) < 1e-4, "PoseEditor：视口写 PreviewPose 会摊回十八个轴属性", "BodyY=" + poseEditor.BodyY);
            PoseState applied = PoseState.Default.With(ArmorStandPart.RightLeg, new EulerAngles(12, 34, 56));
            poseEditor.Apply(applied);
            checks.That(poseEditor.BuildPose() == applied && !poseEditor.IsSyncing && ArmorStandPoseEditor.PoseAxisNames.Count == 18, "PoseEditor：Apply 后 BuildPose 往返一致、同步标记归位", "轴数=" + ArmorStandPoseEditor.PoseAxisNames.Count);
            checks.That(ArmorStandPoseEditor.PartKeyOf("HeadX") == "Head" && ArmorStandPoseEditor.PartKeyOf("LArmZ") == "LArm" && ArmorStandPoseEditor.PartKeyOf("RLegY") == "RLeg", "PoseEditor：合并键取到部位一级");
            checks.That(typeof(ArmorStandPoseEditor).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Where(field => field.FieldType == typeof(bool)).Select(field => field.Name).SequenceEqual(["syncing"]), "PoseEditor：没有未使用的 *Value 布尔字段");
            checks.That(typeof(ArmorStandViewModel).GetProperty("HeadX") is null && typeof(ArmorStandViewModel).GetProperty("PoseEditor") is not null, "ArmorStandViewModel：十八个轴属性已搬进 PoseEditor，视图模型只暴露 PoseEditor");

            #endregion

            #region 预览素材服务 / 编辑历史复位 / 图集缓存

            ArmorStandPreviewAssets assets = new();
            bool modelLoaded = ArmorStandPreviewAssets.TryLoadModel(out GeoModel loadedModel, out string relativeModel, out string modelError);
            checks.That(modelLoaded && loadedModel is not null && !string.IsNullOrEmpty(relativeModel) && GeoMeshBuilder.Build(loadedModel).Bones.Length > 0, "预览素材服务：从编译目录读得到盔甲架模型并解析出骨骼", relativeModel + " " + modelError);
            Material standMaterial = ArmorStandPreviewAssets.LoadStandMaterial("1.20.1", out string materialNote);
            checks.That(standMaterial is not null, "预览素材服务：读得到架体贴图", materialNote);
            bool rendererOk = assets.TryCreateRenderer(out string rendererNote);
            checks.That(rendererOk && assets.Renderer is not null, "预览素材服务：建得起盔甲渲染器", rendererNote);
            ImmutableArray<ArmorPiece> noArmor = assets.BuildArmor(EquipmentState.Empty, TrimState.Empty, TrimSyntax.None, out ImmutableArray<string> noNotes);
            EquipmentState oneHelmet = EquipmentState.Empty.With(EquipmentSlot.Head, new ItemStack("minecraft:leather_helmet", 1, ""));
            ImmutableArray<ArmorPiece> oneArmor = assets.BuildArmor(oneHelmet, TrimState.Empty, TrimSyntax.None, out ImmutableArray<string> oneNotes);
            checks.That(noArmor.IsDefaultOrEmpty && oneArmor.Length == 1, "预览素材服务：BuildArmor 空装备给空、皮革头盔给 1 件", "空=" + noArmor.Length + " 头盔=" + oneArmor.Length + " " + string.Join(";", oneNotes));

            ArmorStandEditHistory history = new();
            ArmorStandState s0 = ArmorStandState.Empty;
            ArmorStandState s1 = s0 with { Pose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(10, 0, 0)) };
            ArmorStandState s2 = s0 with { Pose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(20, 0, 0)) };
            ArmorStandState s3 = s0 with { Pose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(30, 0, 0)) };
            history.Reset(s0);
            history.Record(s1);
            history.Record(s2, "Head");
            history.BeginDrag();
            history.Record(s3);
            IDisposable restoreScope = history.Restoring();
            history.Reset(s0);
            restoreScope.Dispose();
            bool cleanAfterReset = history.Current == s0 && !history.IsDragging && !history.IsRestoring && !history.HasPendingChange
                && !history.CanUndo && !history.CanRedo && history.UndoCount == 0 && history.RedoCount == 0
                && !history.Undo() && !history.Redo() && !history.EndDrag();
            checks.That(cleanAfterReset, "编辑历史 Reset 完整复位状态机：拖拽/合并窗口/批量/回填层数与撤销重做栈全部清零", "undo=" + history.UndoCount + " redo=" + history.RedoCount + " dragging=" + history.IsDragging + " restoring=" + history.IsRestoring);
            bool recordsAfterReset = history.Record(s1) && history.CanUndo && history.Undo() && history.Current == s0;
            checks.That(recordsAfterReset, "编辑历史 Reset 之后还能正常记录与撤销");

            ArmorStandEditHistory batchHistory = new();
            batchHistory.Reset(s0);
            bool blockedInBatch;
            using (batchHistory.Batch())
            {
                batchHistory.Record(s1);
                blockedInBatch = !batchHistory.CanUndo && !batchHistory.CanRedo && !batchHistory.Undo() && !batchHistory.Redo();
            }
            checks.That(blockedInBatch && batchHistory.UndoCount == 1 && batchHistory.Undo() && batchHistory.Current == s0, "编辑历史 Batch：批内撤销/重做不可用，最外层收尾合为一步", "批后步数=" + batchHistory.UndoCount);

            string armorDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Common", "ArmorStandEquipmentRenderer", "textures", "models", "armor");
            string t1 = System.IO.Path.Combine(armorDir, "chain_1");
            string t2 = System.IO.Path.Combine(armorDir, "chain_2");
            string t3 = System.IO.Path.Combine(armorDir, "chainmail_baby");
            ArmorTextureLibrary library = new(2);
            BitmapSource first = library.TryLoad(t1);
            BitmapSource second = library.TryLoad(t2);
            BitmapSource again = library.TryLoad(t1);
            BitmapSource third = library.TryLoad(t3);
            checks.That(library.Capacity == 2 && ArmorTextureLibrary.Shared.Capacity == ArmorTextureLibrary.DefaultCapacity && ArmorTextureLibrary.DefaultCapacity == 64, "图集缓存库：默认上限 64、实例容量按构造参数", "实例=" + library.Capacity + " 共享=" + ArmorTextureLibrary.Shared.Capacity);
            checks.That(first is not null && second is not null && again is not null && third is not null && library.Count == 2, "图集缓存库：插入第三张时淘汰最久没用的，数量不超过上限", "数量=" + library.Count);
            library.Clear();
            checks.That(library.Count == 0, "图集缓存库：Clear 清空后可重新载入", "数量=" + library.Count);

            // 不用 Path.GetTempPath()：这台机器的 E:\Temp 对当前用户受限，建子目录会被拒。用探针自己的临时目录。
            string tempDir = System.IO.Path.Combine(Environment.CurrentDirectory, ".probe-tmp",
                "refactor-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                string fresh = System.IO.Path.Combine(tempDir, "fresh");
                BitmapSource missing = library.TryLoad(fresh);
                checks.That(missing is null && library.Count == 0, "图集缓存库：读失败的路径不进缓存", "数量=" + library.Count);
                System.IO.File.Copy(t1 + ".png", fresh + ".png");
                System.IO.File.SetAttributes(fresh + ".png", System.IO.FileAttributes.Normal);
                BitmapSource recovered = library.TryLoad(fresh);
                checks.That(recovered is not null && library.Count == 1, "图集缓存库：补上文件后同一路径能读到（失败没被缓存住）", "数量=" + library.Count);
            }
            finally
            {
                // 清理失败不该把门禁判红。
                try { System.IO.Directory.Delete(tempDir, true); } catch (System.IO.IOException) { } catch (System.UnauthorizedAccessException) { }
            }

            #endregion

            #region 枚举与源码接线扫描

            checks.That(string.Join(",", Enum.GetNames<ItemOutputMode>()) == "ShowResult,CopyToClipboard,Silent", "ItemOutputMode：三个枚举值替代两个零碎布尔参数", string.Join(",", Enum.GetNames<ItemOutputMode>()));

            string repositoryRoot = null;
            for (System.IO.DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            checks.That(repositoryRoot is not null, "找得到仓库根（源码扫描需要）", repositoryRoot ?? "<未找到>");
            if (repositoryRoot is not null)
            {
                string Source(params string[] parts) => System.IO.File.ReadAllText(System.IO.Path.Combine([repositoryRoot, .. parts]));

                string parserSource = Source("CBHK", "Utility", "Data", "GeoModelParser.cs");
                checks.That(parserSource.Contains("exception is FormatException or InvalidCastException") && parserSource.Contains("or OverflowException or ArgumentException)"), "GeoModelParser：坏类型异常在解析入口统一转 error");

                string itemTextSource = Source("CBHK", "Utility", "Data", "ItemStackTextParser.cs");
                checks.That(itemTextSource.Contains("itemId = idValue ?? oldIdValue ?? itemId;") && itemTextSource.Contains("MinecraftId.WithNamespace(key)"), "ItemStackTextParser：id 优先于 oldID，补前缀走 MinecraftId");

                string cutoutSource = Source("CBHK", "Model", "Preview", "ArmorCutout.cs");
                checks.That(cutoutSource.Contains("HashSet<(int X, int Y)> emitted") && Regex.IsMatch(cutoutSource, @"if\s*\(!emitted\.Add\(\(tx, ty\)\)\)\s*\{\s*continue;\s*\}"), "ArmorCutout：同一纹素只发一个四边形（去重集合）");

                string flagsSource = Source("CBHK", "Model", "Generator", "ArmorStand", "EntityFlags.cs");
                checks.That(flagsSource.Contains("readonly record struct EntityFlags(ArmorStandFlag Mask)") && flagsSource.Contains("enum ArmorStandFlag : uint") && flagsSource.Contains("private static readonly (string Name, ArmorStandFlag Flag)[] Entries") && !flagsSource.Contains("bool NoAI"), "EntityFlags：位掩码 record struct + 唯一名字表（不再十一个参数/十一个分支）");

                string slotSource = Source("CBHK", "Model", "Generator", "ArmorStand", "EquipmentSlot.cs");
                string equipmentStateSource = Source("CBHK", "Model", "Generator", "ArmorStand", "EquipmentState.cs");
                string trimStateSource = Source("CBHK", "Model", "Generator", "ArmorStand", "TrimState.cs");
                checks.That(slotSource.Contains("public static class EquipmentSlots") && slotSource.Contains("public static string TitleOf(EquipmentSlot slot)") && equipmentStateSource.Contains("EquipmentSlots.CanonicalOrder") && trimStateSource.Contains("EquipmentSlots.CanonicalOrder") && !equipmentStateSource.Contains("CanonicalOrder =") && !trimStateSource.Contains("CanonicalOrder ="), "槽位顺序只此一份：TrimState / EquipmentState 直接用 EquipmentSlots.CanonicalOrder");

                string trimCodecSource = Source("CBHK", "Utility", "Data", "ArmorTrimCodec.cs");
                string iconSource = Source("CBHK", "Utility", "Data", "TrimIconComposer.cs");
                checks.That(trimCodecSource.Contains("MinecraftId.WithNamespace(trim.Material)") && trimCodecSource.Contains("MinecraftId.StripNamespace(SnbtEditor.Unquote(pattern))") && !trimCodecSource.Contains("Project(") && iconSource.Contains("return MinecraftId.StripNamespace(id);"), "纹饰与图标：补/剥前缀都走 MinecraftId，ArmorTrimCodec.Project 已删");

                string rendererSource = Source("CBHK", "Utility", "Data", "ArmorRenderer.cs");
                string writerSource = Source("CBHK", "Utility", "Data", "ArmorStandCommandWriter.cs");
                string loaderSource = Source("CBHK", "Utility", "Data", "ArmorTextureLoader.cs");
                checks.That(rendererSource.Contains("MinecraftId.StripNamespace(itemId)") && writerSource.Contains("MinecraftId.NormalizeItemId(written.ItemId)") && loaderSource.Contains("ArmorTextureLibrary.Shared.TryLoad(pathWithoutExtension)") && !loaderSource.Contains("new Dictionary<string, BitmapSource>"), "渲染器/写出/贴图读取：前缀与缓存都走统一实现，ArmorTextureLoader 不再自带静态字典");
                checks.That(rendererSource.Contains("CutMeshLimit = 256") && rendererSource.Contains("cutMeshes.Clear();"), "ArmorRenderer：裁切缓存有上限 256，超限清空");

                string viewModelSource = Source("CBHK", "ViewModel", "Generator", "ArmorStandViewModel.cs");
                checks.That(viewModelSource.Contains("public ArmorStandPoseEditor PoseEditor { get; } = new();") && viewModelSource.Contains("PoseEditor.Apply(state.Pose);") && !viewModelSource.Contains("private float headX"), "ArmorStandViewModel：姿态走 PoseEditor，旧十八轴字段已删");
                checks.That(viewModelSource.Contains("return MinecraftId.StripNamespace(itemId);") && !viewModelSource.Contains("itemId[Prefix.Length..]"), "ArmorStandViewModel：装备行的 ShortId 转发 MinecraftId");
                checks.That(viewModelSource.Contains("textStyleEditor is null || textStyleEditor.IsCurrentItemDefault ? \"\" : textStyleEditor.GetCurrentItemJson().Trim()"), "ArmorStandViewModel：BuildState 仅在用户改过名称成员时写 CustomName");
                checks.That(viewModelSource.Contains("public bool CanClearEditHistory =>") && viewModelSource.Contains("private void ClearEditHistory()") && viewModelSource.Contains("editHistory.Reset(BuildState());") && viewModelSource.Contains("OnPropertyChanged(nameof(CanClearEditHistory));") && viewModelSource.Contains("ClearEditHistoryCommand.NotifyCanExecuteChanged();"), "清空操作缓存：命令可用性跟随撤销/重做/待落步，Reset 后回填并刷新按钮");
                checks.That(viewModelSource.Contains("ArmorStandPreviewAssets.TryLoadModel(") && viewModelSource.Contains("ArmorStandPreviewAssets.LoadStandMaterial(version, out string textureNote)") && viewModelSource.Contains("previewAssets.TryCreateRenderer(") && viewModelSource.Contains("previewAssets.BuildArmor("), "ArmorStandViewModel：模型/贴图/渲染器/盔甲合成全部委托 ArmorStandPreviewAssets");

                string viewSource = Source("CBHK", "View", "Generator", "ArmorStandView.xaml");
                checks.That(viewSource.Contains("Command=\"{Binding ClearEditHistoryCommand}\"") && viewSource.Contains("IsEnabled=\"{Binding CanClearEditHistory}\"") && viewSource.Contains("Text=\"清空操作缓存\""), "ArmorStandView.xaml：重做按钮右侧有「清空操作缓存」按钮并绑定命令/可用性");

                string styleEditorSource = Source("CBHK", "CustomControl", "Input", "TextStyleEditor.cs");
                string styleItemSource = Source("CBHK", "Model", "Data", "TextStyleEditorItem.cs");
                checks.That(styleItemSource.Contains("public bool IsDefault { get; set; }") && styleEditorSource.Contains("DataList[^1].IsDefault = true;") && styleEditorSource.Contains("public bool IsCurrentItemDefault"), "名称成员：只给预设列表首个打默认标记，另有 IsCurrentItemDefault 查询");

                string itemPageSource = Source("CBHK", "ViewModel", "Component", "Item", "ItemPageViewModel.cs");
                string itemSource = Source("CBHK", "ViewModel", "Generator", "ItemViewModel.cs");
                string fireworkSource = Source("CBHK", "ViewModel", "Generator", "FireworkRocketViewModel.cs");
                checks.That(itemPageSource.Contains("public Task<string> Run(ItemOutputMode mode)") && itemPageSource.Contains("ItemOutputMode.ShowResult : ItemOutputMode.CopyToClipboard") && !itemPageSource.Contains("Run(bool showResult") && itemSource.Contains("Run(ItemOutputMode.CopyToClipboard)") && itemSource.Contains("Run(AsInternalTool ? ItemOutputMode.Silent : ItemOutputMode.CopyToClipboard)") && !fireworkSource.Contains("ItemOutputMode"), "ItemOutputMode：物品页 Run 只收枚举，调用点 ShowResult/CopyToClipboard/Silent 齐全");

            }

            #endregion

            return checks.Finish("refactor");
        }
    }
}
