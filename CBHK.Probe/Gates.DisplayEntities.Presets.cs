using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Media3D;
using CBHK.Model.Constant;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data.DisplayEntities;
using CBHK.Utility.Data.Mcdoc;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        // ── 预设目录：覆盖原版全部方块/物品成员，点击单个成员实例化为对应的 block_display / item_display ──
        public static int DisplayPresetGroups()
        {
            Checks checks = new();
            string directory = CreateTempProbeDirectory("display-presets");
            try
            {
                Resource resource = new();
                int loaded = resource.LoadRegistries(System.IO.Path.Combine(AppContext.BaseDirectory, "Resource", "Registries"));
                checks.That(loaded > 0, "注册表资产可用", $"files={loaded}");
                string version = "26.3";
                IReadOnlyList<string> expectedBlocks = resource.GetIds("block", version);
                IReadOnlyList<string> expectedItems = resource.GetIds("item", version);
                DisplayEntitiesPresetCatalog catalog = DisplayEntitiesPresetGroupCatalog.Load(resource, version);
                DisplayEntitiesPresetGroup blockGroup = catalog.Find(DisplayEntitiesPresetGroupCatalog.BlockGroupId);
                DisplayEntitiesPresetGroup itemGroup = catalog.Find(DisplayEntitiesPresetGroupCatalog.ItemGroupId);
                checks.That(blockGroup is not null && itemGroup is not null, "两组原版预设组可加载",
                    $"groups={catalog.Groups.Count}");
                checks.That(blockGroup is not null && blockGroup.Members.Count == expectedBlocks.Count
                    && blockGroup.Members.Select(member => member.BareId).SequenceEqual(expectedBlocks, StringComparer.OrdinalIgnoreCase),
                    "方块组包含注册表全部原版方块成员",
                    $"members={blockGroup?.Members.Count} registry={expectedBlocks.Count}");
                checks.That(itemGroup is not null && itemGroup.Members.Count == expectedItems.Count
                    && itemGroup.Members.Select(member => member.BareId).SequenceEqual(expectedItems, StringComparer.OrdinalIgnoreCase),
                    "物品组包含注册表全部原版物品成员",
                    $"members={itemGroup?.Members.Count} registry={expectedItems.Count}");
                checks.That(expectedBlocks.Count > 1000 && expectedItems.Count > 1000, "成员规模覆盖完整原版注册表",
                    $"blocks={expectedBlocks.Count} items={expectedItems.Count}");
                checks.That(blockGroup is not null && blockGroup.Members.All(member =>
                        member.Kind == DisplayEntitiesAnimationNodeKind.BlockDisplayer && member.DisplayName == member.BareId
                        && member.CreateDisplay().BlockStateName == "minecraft:" + member.BareId),
                    "方块成员均为 BlockDisplayer 且 block_state 指向对应方块", "");
                checks.That(itemGroup is not null && itemGroup.Members.All(member =>
                        member.Kind == DisplayEntitiesAnimationNodeKind.ItemDisplayer
                        && member.CreateDisplay().Item == "minecraft:" + member.BareId
                        && member.CreateDisplay().ItemTransform == DisplayEntitiesDisplayData.DefaultItemTransform),
                    "物品成员均为 ItemDisplayer 且 item 指向对应物品", "");

                DisplayEntitiesPresetMember stoneMember = blockGroup?.Members.FirstOrDefault(member => member.BareId == "stone");
                DisplayEntitiesPresetMember swordMember = itemGroup?.Members.FirstOrDefault(member => member.BareId == "diamond_sword");
                checks.That(stoneMember is not null && swordMember is not null, "按原版 id 找到 stone / diamond_sword 成员", "");

                string probeTfm = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar)).Name;
                string probeConfig = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar)).Parent?.Name ?? "Debug";
                string textureRoot = McdocItemTextures.Root;
                if (string.IsNullOrEmpty(textureRoot) || !Directory.Exists(textureRoot))
                {
                    string fallbackTextureRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                        AppContext.BaseDirectory, "..", "..", "..", "..", "CBHK", "bin", probeConfig, probeTfm, "Resource", "ImageSet"));
                    if (Directory.Exists(fallbackTextureRoot))
                    {
                        McdocItemTextures.Reload();
                        McdocItemTextures.Root = fallbackTextureRoot;
                    }
                }
                checks.That(!string.IsNullOrEmpty(McdocItemTextures.Root) && Directory.Exists(McdocItemTextures.Root),
                    "ImageSet 资产目录可用", McdocItemTextures.Root ?? "");
                checks.That(DisplayEntitiesPresetAssets.GetIcon("minecraft:stone") is not null
                    && DisplayEntitiesPresetAssets.GetIcon("minecraft:diamond_sword") is not null,
                    "已有贴图成员可解析图标资产", "");
                checks.That(DisplayEntitiesPresetAssets.GetIcon("minecraft:black_concrete_slab") is not null
                    && DisplayEntitiesPresetAssets.GetIcon("minecraft:camel_husk_spawn_egg") is not null,
                    "缺失贴图成员有确定性瓦片资产兜底", "");
                checks.That(!string.IsNullOrEmpty(DisplayEntitiesPresetAssets.TryGetTexturePath("minecraft:stone")),
                    "ImageSet 真实贴图路径可命中", DisplayEntitiesPresetAssets.TryGetTexturePath("minecraft:stone") ?? "");

                DisplayEntitiesPresetCatalog tiny = DisplayEntitiesPresetGroupCatalog.LoadFromIds(
                    ["stone", "minecraft:stone", "dirt"], ["diamond_sword"], "probe");
                checks.That(tiny.Find(DisplayEntitiesPresetGroupCatalog.BlockGroupId)?.Members.Count == 2
                    && tiny.Find(DisplayEntitiesPresetGroupCatalog.ItemGroupId)?.Members.Count == 1,
                    "LoadFromIds 规范化去重并过滤命名空间", "");

                string scenePath = System.IO.Path.Combine(directory, "preset.mcscene");
                File.WriteAllText(scenePath, @"{ ""type"": ""block_display"", ""nodes"": [] }");
                DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(scenePath);
                DisplayEntitiesSceneTab tab = new(scenePath, "preset", null, document.Kind, document, _ => { });
                DisplayEntitiesSceneEditor editor = new();
                editor.Activate(tab);

                DisplayEntitiesAnimationNode blockNode = editor.InsertPresetMember(stoneMember);
                checks.That(editor.SceneNodes.Count == 1 && blockNode is not null
                    && blockNode.Kind == DisplayEntitiesAnimationNodeKind.BlockDisplayer
                    && blockNode.Name == "stone" && blockNode.Display.BlockStateName == "minecraft:stone"
                    && ReferenceEquals(editor.SelectedNode, blockNode),
                    "点击方块成员实例化为 BlockDisplayer（stone）", $"kind={blockNode?.Kind} display={blockNode?.Display?.BlockStateName}");
                checks.That(tab.Session.UndoCount == 1 && tab.IsDirty, "预设成员实例化为一步撤销且标脏",
                    $"undo={tab.Session.UndoCount} dirty={tab.IsDirty}");
                checks.That(blockNode is not null && blockNode.Pivot.LengthSquared < 1e-12
                    && (blockNode.Transform.Translation - new Vector3D(0, 0.5, 0)).Length < 1e-9,
                    "单个预设节点带默认变换与轴心", $"{blockNode?.Transform.Translation}");

                tab.Session.Undo();
                checks.That(editor.SceneNodes.Count == 0 && !tab.IsDirty, "撤销预设成员实例化后场景恢复为空", "");
                tab.Session.Redo();
                checks.That(editor.SceneNodes.Count == 1 && editor.SceneNodes[0].Kind == DisplayEntitiesAnimationNodeKind.BlockDisplayer,
                    "重做恢复对应 BlockDisplayer", "");

                checks.That(editor.AddNodeCommand.CanExecute(DisplayEntitiesAnimationNodeKind.Root), "编辑器可添加节点命令", "");
                editor.AddNodeCommand.Execute(DisplayEntitiesAnimationNodeKind.Root);
                DisplayEntitiesAnimationNode parent = editor.SelectedNode;
                int undoBefore = tab.Session.UndoCount;
                DisplayEntitiesAnimationNode itemNode = editor.InsertPresetMember(swordMember);
                checks.That(itemNode is not null && ReferenceEquals(itemNode.Parent, parent)
                    && parent is not null && parent.Children.Contains(itemNode)
                    && itemNode.Kind == DisplayEntitiesAnimationNodeKind.ItemDisplayer
                    && itemNode.Display.Item == "minecraft:diamond_sword",
                    "有选中节点时物品成员实例化到其下为 ItemDisplayer（diamond_sword）",
                    $"parent={parent?.Name} kind={itemNode?.Kind} item={itemNode?.Display?.Item}");
                checks.That(tab.Session.UndoCount == undoBefore + 1, "实例化选中节点下的物品成员为一步撤销",
                    $"undo={tab.Session.UndoCount} before={undoBefore}");

                DisplayEntitiesCommandResult command = DisplayEntitiesCommandWriter.Generate(
                    tab.Session.Current, version, DisplayEntitiesCommandMode.CurrentTime, 0, "preset");
                string blockLine = command.Commands.FirstOrDefault(line => line.StartsWith("summon minecraft:block_display", StringComparison.Ordinal)) ?? string.Empty;
                string itemLine = command.Commands.FirstOrDefault(line => line.StartsWith("summon minecraft:item_display", StringComparison.Ordinal)) ?? string.Empty;
                checks.That(command.Success
                    && blockLine.Contains("block_state:{Name:\"minecraft:stone\"}", StringComparison.Ordinal)
                    && itemLine.Contains("item:{id:\"minecraft:diamond_sword\",count:1}", StringComparison.Ordinal),
                    "实例化出的节点写出为对应 block_display / item_display",
                    $"block={blockLine} item={itemLine}");
            }
            finally
            {
                TryDeleteProbeDirectory(directory);
            }
            return checks.Finish("--case display-preset-groups");
        }
    }
}
