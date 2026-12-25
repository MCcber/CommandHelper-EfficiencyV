using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Editing;
using CBHK.Model.Geo;
using CBHK.Utility.Data;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        private static string CreateTempProbeDirectory(string label)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"cbhk-probe-{label}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDeleteProbeDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (Exception)
            {
            }
        }

        private static bool JsonInt(JsonNode node, out int value)
        {
            value = 0;
            return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
        }

        private static bool JsonDouble(JsonNode node, out double value)
        {
            value = 0;
            return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
        }

        private static bool JsonString(JsonNode node, out string value)
        {
            value = string.Empty;
            return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
        }

        private static DisplayEntitiesSceneNodeData ToSceneNodeData(DisplayEntitiesNodeSnapshot snapshot)
        {
            DisplayEntitiesSceneNodeData data = new()
            {
                Id = snapshot.Id,
                Kind = snapshot.Kind,
                Name = snapshot.Name,
                IsVisible = snapshot.IsVisible,
                IsMerged = snapshot.IsMerged,
                Transform = snapshot.Transform,
                Pivot = snapshot.Pivot,
                Display = snapshot.Display?.Clone() ?? new DisplayEntitiesDisplayData(),
                ModelSource = snapshot.ModelSource,
                RawJson = snapshot.RawJson?.DeepClone() as JsonObject,
            };
            foreach (DisplayEntitiesKeyframe keyframe in snapshot.Keyframes)
            {
                data.Keyframes.Add(keyframe.Clone());
            }
            foreach (DisplayEntitiesNodeSnapshot child in snapshot.Children)
            {
                data.Children.Add(ToSceneNodeData(child));
            }
            return data;
        }

        // ── 阶段 A：场景文档 v2 读写、校验、未知字段保留与原子写失败不改原文件 ──────
        public static int DisplaySceneDocument()
        {
            Checks checks = new();
            string directory = CreateTempProbeDirectory("display-doc");
            try
            {
                string oldPath = System.IO.Path.Combine(directory, "old.mcscene");
                File.WriteAllText(oldPath, @"{
  ""type"": ""item_display"",
  ""unknown_root"": { ""keep"": [1, 2] },
  ""nodes"": [
    {
      ""kind"": ""ItemDisplayer"",
      ""name"": ""Old"",
      ""unknown_node"": { ""nested"": true },
      ""children"": []
    }
  ]
}");
                DisplayEntitiesSceneDocument oldDocument = DisplayEntitiesSceneDocument.Load(oldPath);
                checks.That(oldDocument.Settings.Duration == 100 && !oldDocument.Settings.Loop
                    && oldDocument.Settings.TargetVersion == DisplayEntitiesSceneSettings.DefaultTargetVersion,
                    "旧场景缺省设置补齐（100/false/最高版本）",
                    $"duration={oldDocument.Settings.Duration} loop={oldDocument.Settings.Loop} version={oldDocument.Settings.TargetVersion}");
                List<DisplayEntitiesSceneNodeData> oldNodes = oldDocument.LoadNodes().ToList();
                checks.That(oldNodes.Count == 1 && oldNodes[0].Kind == DisplayEntitiesAnimationNodeKind.ItemDisplayer
                    && oldNodes[0].Name == "Old", "旧场景节点可读", $"count={oldNodes.Count}");
                checks.That(oldNodes.Count == 1 && Equals(oldNodes[0].Transform, DisplayEntitiesTransform.Identity),
                    "旧场景缺省 transform 为恒等", "");
                checks.That(oldNodes.Count == 1 && oldNodes[0].Pivot.LengthSquared < 1e-12, "无模型源旧节点 pivot 缺省原点", "");
                checks.That(oldNodes.Count == 1 && !string.IsNullOrEmpty(oldNodes[0].Id), "旧节点补齐稳定 Id", "");
                checks.That(oldNodes.Count == 1 && oldNodes[0].RawJson?["unknown_node"] is JsonObject unknownNode
                    && unknownNode["nested"] is JsonValue nested && nested.TryGetValue(out bool nestedValue) && nestedValue,
                    "载入保留节点未知字段", "");
                oldDocument.SaveNodes(oldNodes);
                JsonObject savedOld = JsonNode.Parse(File.ReadAllText(oldPath)) as JsonObject;
                checks.That(savedOld?["unknown_root"]?["keep"] is JsonArray keepArray && keepArray.Count == 2
                    && JsonInt(keepArray[1], out int keptValue) && keptValue == 2,
                    "保存保留根对象未知字段", "");
                JsonObject savedOldNode = savedOld?["nodes"]?[0] as JsonObject;
                checks.That(savedOldNode?["unknown_node"] is JsonObject
                    && savedOldNode["transform"] is JsonObject && savedOldNode["pivot"] is JsonArray oldPivot && oldPivot.Count == 3,
                    "保存写回 v2 已知字段并保留节点未知字段", "");

                string newPath = System.IO.Path.Combine(directory, "new.mcscene");
                File.WriteAllText(newPath, @"{
  ""type"": ""block_display"",
  ""duration"": 250,
  ""loop"": true,
  ""target_version"": ""1.21.5"",
  ""root_unknown"": ""keep"",
  ""nodes"": [
    {
      ""id"": ""node-1"",
      ""kind"": ""BlockDisplayer"",
      ""name"": ""Showcase"",
      ""visible"": false,
      ""merged"": true,
      ""transform"": {
        ""translation"": [1, 2, 3],
        ""left_rotation"": [0, 0, 0, 1],
        ""scale"": [-1, 1, 1],
        ""right_rotation"": [0, 0, 0, 1],
        ""unknown_transform"": ""keep""
      },
      ""pivot"": [0.25, 0.5, 0.75],
      ""display"": {
        ""billboard"": ""vertical"",
        ""block_state"": { ""name"": ""minecraft:stone"", ""properties"": { ""facing"": ""north"" }, ""unknown_state"": ""keep"" },
        ""unknown_display"": 7
      },
      ""model_source"": ""models/example.geo.json"",
      ""keyframes"": [
        { ""tick"": 0, ""transform"": { ""translation"": [0, 0, 0], ""left_rotation"": [0, 0, 0, 1], ""scale"": [1, 1, 1], ""right_rotation"": [0, 0, 0, 1] }, ""interpolation"": ""linear"", ""unknown_kf"": ""keep"" },
        { ""tick"": 10, ""transform"": { ""translation"": [0, 1, 0], ""left_rotation"": [0, 0, 0, 1], ""scale"": [1, 1, 1], ""right_rotation"": [0, 0, 0, 1] }, ""interpolation"": ""step"" }
      ],
      ""unknown_node"": { ""deep"": 1 },
      ""children"": []
    }
  ]
}");
                DisplayEntitiesSceneDocument newDocument = DisplayEntitiesSceneDocument.Load(newPath);
                checks.That(newDocument.Settings.Duration == 250 && newDocument.Settings.Loop && newDocument.Settings.TargetVersion == "1.21.5",
                    "新设置字段读取正确",
                    $"{newDocument.Settings.Duration}/{newDocument.Settings.Loop}/{newDocument.Settings.TargetVersion}");
                List<DisplayEntitiesSceneNodeData> newNodes = newDocument.LoadNodes().ToList();
                DisplayEntitiesSceneNodeData showcase = newNodes.Count == 1 ? newNodes[0] : null;
                checks.That(showcase is not null && showcase.Id == "node-1" && !showcase.IsVisible && showcase.IsMerged
                    && showcase.Name == "Showcase", "新节点基本字段读取正确", showcase?.Name ?? "<null>");
                checks.That(showcase is not null && showcase.Transform.Translation == new Vector3D(1, 2, 3)
                    && showcase.Transform.Scale == new Vector3D(-1, 1, 1), "transform 读取正确（含负缩放）", "");
                checks.That(showcase is not null && showcase.Pivot == new Vector3D(0.25, 0.5, 0.75), "pivot 读取正确", "");
                checks.That(showcase is not null && showcase.Display.Billboard == "vertical"
                    && showcase.Display.BlockStateName == "minecraft:stone"
                    && showcase.Display.BlockStateProperties.TryGetValue("facing", out string facing) && facing == "north",
                    "display 读取正确", "");
                checks.That(showcase is not null && showcase.ModelSource == "models/example.geo.json", "model_source 读取正确", "");
                checks.That(showcase is not null && showcase.Keyframes.Count == 2
                    && showcase.Keyframes[0].Tick == 0 && showcase.Keyframes[1].Tick == 10
                    && showcase.Keyframes[1].Interpolation == DisplayEntitiesKeyframeInterpolation.Step,
                    "关键帧读取正确", showcase?.Keyframes.Count.ToString() ?? "<null>");
                checks.That(showcase?.Keyframes[0].RawJson?["unknown_kf"] is JsonValue,
                    "关键帧保留未知键", "");

                newDocument.Save(newDocument.Settings, DisplayEntitiesNodeSnapshot.FromAll(newNodes));
                JsonObject savedNew = JsonNode.Parse(File.ReadAllText(newPath)) as JsonObject;
                JsonObject savedNode = savedNew?["nodes"]?[0] as JsonObject;
                JsonObject savedTransform = savedNode?["transform"] as JsonObject;
                JsonObject savedDisplay = savedNode?["display"] as JsonObject;
                JsonObject savedBlockState = savedDisplay?["block_state"] as JsonObject;
                checks.That(savedNew?["root_unknown"] is JsonValue, "保存保留根未知键", "");
                checks.That(savedTransform?["unknown_transform"] is JsonValue, "保存保留 transform 嵌套未知键", "");
                checks.That(savedDisplay?["unknown_display"] is JsonValue, "保存保留 display 嵌套未知键", "");
                checks.That(savedBlockState?["unknown_state"] is JsonValue
                    && savedBlockState["properties"]?["facing"] is JsonValue, "保存保留 block_state 嵌套未知键并写回属性", "");
                checks.That(savedNode?["keyframes"]?[0]?["unknown_kf"] is JsonValue, "保存保留关键帧未知键", "");
                checks.That(savedNode?["unknown_node"] is JsonObject, "保存保留节点未知键", "");
                checks.That(savedNode?["model_source"] is JsonValue modelSourceValue
                    && modelSourceValue.TryGetValue(out string modelSourceText) && modelSourceText == "models/example.geo.json",
                    "保存写回 model_source", "");
                checks.That(savedNode?["pivot"] is JsonArray pivotArray && pivotArray.Count == 3
                    && JsonDouble(pivotArray[1], out double pivotY) && Math.Abs(pivotY - 0.5) < 1e-9,
                    "保存写回 pivot", "");
                checks.That(savedNode?["transform"]?["scale"] is JsonArray scaleArray
                    && JsonDouble(scaleArray[0], out double scaleX) && Math.Abs(scaleX + 1) < 1e-9,
                    "保存保留负缩放", "");

                DisplayEntitiesSceneDocument reloaded = DisplayEntitiesSceneDocument.Load(newPath);
                List<DisplayEntitiesSceneNodeData> reloadedNodes = reloaded.LoadNodes().ToList();
                checks.That(reloadedNodes.Count == 1 && reloadedNodes[0].Pivot == new Vector3D(0.25, 0.5, 0.75)
                    && reloadedNodes[0].Keyframes.Count == 2 && reloadedNodes[0].Display.BlockStateName == "minecraft:stone",
                    "保存后可重新载入且字段一致", "");

                string[] invalidJsons =
                [
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""BadTransform"", ""transform"": ""nope"" } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""BadQuat"", ""transform"": { ""left_rotation"": [0, 0, 0] } } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""ZeroQuat"", ""transform"": { ""left_rotation"": [0, 0, 0, 0] } } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""BadPivot"", ""pivot"": [1, 2] } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""NegTick"", ""keyframes"": [ { ""tick"": -1, ""transform"": { """": 0 } } ] } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""DupTick"", ""keyframes"": [ { ""tick"": 0, ""transform"": { ""translation"": [0, 0, 0] } }, { ""tick"": 0, ""transform"": { ""translation"": [1, 0, 0] } } ] } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""BadDisplay"", ""display"": 5 } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""NoTransform"", ""keyframes"": [ { ""tick"": 0 } ] } ] }",
                    @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""BadInterp"", ""keyframes"": [ { ""tick"": 0, ""transform"": { ""translation"": [0, 0, 0] }, ""interpolation"": ""cubic"" } ] } ] }",
                ];
                string[] expectedFragments =
                [
                    "transform 必须是对象",
                    "必须恰好包含 4 个数字",
                    "四元数长度为零",
                    "pivot 必须恰好包含 3 个数字",
                    "tick 不能为负数",
                    "tick 0 重复",
                    "display 必须是对象",
                    "关键帧缺少 transform",
                    "interpolation 只能是 linear 或 step",
                ];
                for (int index = 0; index < invalidJsons.Length; index++)
                {
                    string invalidPath = System.IO.Path.Combine(directory, $"bad-{index}.mcscene");
                    File.WriteAllText(invalidPath, invalidJsons[index]);
                    bool rejected = false;
                    string message = string.Empty;
                    try
                    {
                        DisplayEntitiesSceneDocument invalidDocument = DisplayEntitiesSceneDocument.Load(invalidPath);
                        invalidDocument.LoadNodes();
                    }
                    catch (InvalidDataException ex)
                    {
                        rejected = true;
                        message = ex.Message;
                    }
                    checks.That(rejected && message.Contains(expectedFragments[index], StringComparison.Ordinal),
                        $"非法字段被拒绝（{expectedFragments[index]}）", message);
                }

                string badSettingsPath = System.IO.Path.Combine(directory, "bad-settings.mcscene");
                File.WriteAllText(badSettingsPath, @"{ ""type"": ""item_display"", ""duration"": 0, ""nodes"": [] }");
                bool settingsRejected = false;
                string settingsMessage = string.Empty;
                try
                {
                    DisplayEntitiesSceneDocument.Load(badSettingsPath);
                }
                catch (InvalidDataException ex)
                {
                    settingsRejected = true;
                    settingsMessage = ex.Message;
                }
                checks.That(settingsRejected && settingsMessage.Contains("duration 必须大于 0", StringComparison.Ordinal),
                    "非法设置被拒绝（duration=0）", settingsMessage);

                string atomicPath = System.IO.Path.Combine(directory, "atomic.mcscene");
                File.WriteAllText(atomicPath, @"{ ""type"": ""item_display"", ""nodes"": [] }");
                DisplayEntitiesSceneDocument atomicDocument = DisplayEntitiesSceneDocument.Load(atomicPath);
                string atomicBefore = File.ReadAllText(atomicPath);
                bool saveFailed = false;
                try
                {
                    File.SetAttributes(atomicPath, FileAttributes.ReadOnly);
                    atomicDocument.Save(atomicDocument.Settings, Array.Empty<DisplayEntitiesNodeSnapshot>());
                }
                catch (Exception)
                {
                    saveFailed = true;
                }
                finally
                {
                    try
                    {
                        File.SetAttributes(atomicPath, FileAttributes.Normal);
                    }
                    catch (Exception)
                    {
                    }
                }
                checks.That(saveFailed && string.Equals(File.ReadAllText(atomicPath), atomicBefore, StringComparison.Ordinal),
                    "原子写失败不改原文件", saveFailed ? "写入失败" : "写入未失败（环境差异）");

                // 模型源默认轴心：取解析出的几何包围盒中心
                string modelPath = System.IO.Path.Combine(directory, "model.geo.json");
                File.WriteAllText(modelPath, @"{
  ""format_version"": ""1.12.0"",
  ""minecraft:geometry"": [
    {
      ""description"": { ""identifier"": ""geometry.probe"", ""texture_width"": 16, ""texture_height"": 16 },
      ""bones"": [
        { ""name"": ""root"", ""pivot"": [0, 0, 0], ""cubes"": [ { ""origin"": [0, 0, 0], ""size"": [16, 16, 16], ""uv"": [0, 0] } ] }
      ]
    }
  ]
}");
                string modelScenePath = System.IO.Path.Combine(directory, "with-model.mcscene");
                File.WriteAllText(modelScenePath, @"{ ""type"": ""block_display"", ""nodes"": [ { ""kind"": ""BlockDisplayer"", ""name"": ""ModelNode"", ""model_source"": ""model.geo.json"" } ] }");
                bool modelParsed = GeoModelParser.TryParseAll(File.ReadAllText(modelPath), out ImmutableArray<GeoModel> models, out string modelError);
                Vector3D expectedCenter = default;
                bool expectedValid = false;
                if (modelParsed && !models.IsDefaultOrEmpty)
                {
                    Rect3D bounds = GeoMeshBuilder.Build(models[0]).Bounds;
                    if (!bounds.IsEmpty)
                    {
                        expectedCenter = new Vector3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
                        expectedValid = true;
                    }
                }
                DisplayEntitiesSceneDocument modelDocument = DisplayEntitiesSceneDocument.Load(modelScenePath);
                List<DisplayEntitiesSceneNodeData> modelNodes = modelDocument.LoadNodes().ToList();
                checks.That(expectedValid && modelNodes.Count == 1
                    && (modelNodes[0].Pivot - expectedCenter).Length < 1e-6,
                    "旧文件无 pivot 时按模型包围盒中心补齐",
                    expectedValid ? $"pivot={modelNodes[0].Pivot} center={expectedCenter}" : "模型解析失败：" + modelError);

                // 场景元数据与节点 unique_access/scripts 往返 + 未知键保留
                string metadataPath = System.IO.Path.Combine(directory, "metadata.mcscene");
                File.WriteAllText(metadataPath, @"{
  ""type"": ""block_display"",
  ""uid"": ""scene-uid-1"",
  ""parent_scene"": ""base.mcscene"",
  ""dependencies"": [""dep-a.mcscene"", ""dep-b.mcscene""],
  ""unknown_root"": { ""keep"": true },
  ""nodes"": [
    {
      ""kind"": ""Marker"",
      ""name"": ""UniqueNode"",
      ""unique_access"": true,
      ""scripts"": [""scripts/a.mcfunction"", ""scripts/b.mcfunction""],
      ""unknown_node"": { ""nested"": 1 },
      ""children"": []
    }
  ]
}");
                DisplayEntitiesSceneDocument metadataDocument = DisplayEntitiesSceneDocument.Load(metadataPath);
                DisplayEntitiesSceneSettings metadataSettings = metadataDocument.Settings;
                List<DisplayEntitiesSceneNodeData> metadataNodes = metadataDocument.LoadNodes().ToList();
                checks.That(metadataSettings.Uid == "scene-uid-1" && metadataSettings.ParentScene == "base.mcscene"
                    && metadataSettings.Dependencies.Count == 2 && metadataSettings.Dependencies[0] == "dep-a.mcscene",
                    "场景 uid/parent_scene/dependencies 读取",
                    $"uid={metadataSettings.Uid} parent={metadataSettings.ParentScene} deps={string.Join(",", metadataSettings.Dependencies)}");
                checks.That(metadataNodes.Count == 1 && metadataNodes[0].IsUniqueAccess
                    && metadataNodes[0].Scripts.Count == 2 && metadataNodes[0].Scripts[1] == "scripts/b.mcfunction",
                    "节点 unique_access/scripts 读取",
                    $"count={metadataNodes.Count} scripts={string.Join(",", metadataNodes.FirstOrDefault()?.Scripts ?? [])}");
                metadataDocument.SaveNodes(metadataNodes);
                JsonObject metadataSaved = JsonNode.Parse(File.ReadAllText(metadataPath)) as JsonObject;
                checks.That(metadataSaved?["unknown_root"]?["keep"] is JsonValue keepRoot && keepRoot.TryGetValue(out bool keepRootValue) && keepRootValue
                    && metadataSaved?["uid"]?.GetValue<string>() == "scene-uid-1"
                    && metadataSaved?["parent_scene"]?.GetValue<string>() == "base.mcscene"
                    && metadataSaved?["dependencies"] is JsonArray savedDependencies && savedDependencies.Count == 2,
                    "场景元数据保存且保留根未知键", "");
                JsonObject metadataSavedNode = metadataSaved?["nodes"]?.AsArray().FirstOrDefault() as JsonObject;
                checks.That(metadataSavedNode?["unique_access"] is JsonValue uniqueValue && uniqueValue.TryGetValue(out bool uniqueFlag) && uniqueFlag
                    && metadataSavedNode?["scripts"] is JsonArray scriptsArray && scriptsArray.Count == 2
                    && metadataSavedNode?["unknown_node"] is JsonObject,
                    "节点 unique_access/scripts 保存且保留未知键", "");

                // 新场景自动生成 UID，节点子树复制重新生成全部 Id
                string createdScenePath = System.IO.Path.Combine(directory, "created.mcscene");
                DisplayEntitiesAnimationNode sourceNode = new("Source", DisplayEntitiesAnimationNodeKind.Marker) { IsUniqueAccess = true };
                sourceNode.Scripts.Add("x.mcfunction");
                sourceNode.Children.Add(new DisplayEntitiesAnimationNode("Child", DisplayEntitiesAnimationNodeKind.BlockDisplayer));
                DisplayEntitiesNodeSnapshot sourceSnapshot = DisplayEntitiesNodeSnapshot.From(sourceNode);
                IReadOnlyList<DisplayEntitiesNodeSnapshot> copiedSnapshots = DisplayEntitiesNodeTransfer.CloneSnapshots([sourceSnapshot], regenerateIds: true);
                DisplayEntitiesSceneDocument.CreateNew(createdScenePath,
                    DisplayEntitiesSceneKind.Block, new DisplayEntitiesSceneSettings { ParentScene = "" }, copiedSnapshots);
                DisplayEntitiesSceneDocument createdDocument = DisplayEntitiesSceneDocument.Load(createdScenePath);
                List<DisplayEntitiesSceneNodeData> createdNodes = createdDocument.LoadNodes().ToList();
                checks.That(!string.IsNullOrWhiteSpace(createdDocument.Settings.Uid)
                    && createdNodes.Count == 1 && createdNodes[0].IsUniqueAccess && createdNodes[0].Scripts.Count == 1
                    && !string.Equals(createdNodes[0].Id, sourceNode.Id, StringComparison.Ordinal)
                    && createdNodes[0].Children.Count == 1
                    && !string.Equals(createdNodes[0].Children[0].Id, sourceNode.Children[0].Id, StringComparison.Ordinal),
                    "CreateNew 生成 UID 且克隆子树重新生成节点 Id",
                    $"uid={createdDocument.Settings.Uid} nodes={createdNodes.Count}");

                // 解决方案 main_scene 读写与重命名保留
                string solutionPath = System.IO.Path.Combine(directory, "probe.mcsln");
                File.WriteAllText(solutionPath, @"{ ""name"": ""Probe"", ""scenes"": [""a.mcscene""], ""main_scene"": ""a.mcscene"", ""extra"": 7 }");
                DisplayEntitiesSolutionWorkspace probeWorkspace = new(new ProbeSceneWorkspace());
                DisplayEntitiesSolution loadedSolution = probeWorkspace.LoadSolution(solutionPath);
                checks.That(loadedSolution.MainScene == "a.mcscene",
                    "解决方案读取 main_scene", $"main={loadedSolution.MainScene}");
                loadedSolution.MainScene = "b.mcscene";
                probeWorkspace.SaveSolution(loadedSolution);
                JsonObject savedSolution = JsonNode.Parse(File.ReadAllText(solutionPath)) as JsonObject;
                checks.That(savedSolution?["main_scene"]?.GetValue<string>() == "b.mcscene"
                    && savedSolution?["scenes"] is JsonArray,
                    "解决方案保存 main_scene", "");
                string renamePath = System.IO.Path.Combine(directory, "probe-extra.mcsln");
                File.WriteAllText(renamePath, @"{ ""name"": ""Old"", ""scenes"": [], ""main_scene"": ""b.mcscene"", ""extra"": 7 }");
                probeWorkspace.SaveName(renamePath, "Renamed");
                JsonObject renamedSolution = JsonNode.Parse(File.ReadAllText(renamePath)) as JsonObject;
                checks.That(renamedSolution?["name"]?.GetValue<string>() == "Renamed"
                    && renamedSolution?["main_scene"]?.GetValue<string>() == "b.mcscene"
                    && renamedSolution?["extra"]?.GetValue<int>() == 7,
                    "SaveName 保留 main_scene 与未知键", "");

                // 场景关系：父场景/依赖引用与所有者查询
                string relationDir = System.IO.Path.Combine(directory, "relations");
                Directory.CreateDirectory(relationDir);
                File.WriteAllText(System.IO.Path.Combine(relationDir, "base.mcscene"), @"{ ""type"": ""block_display"", ""nodes"": [] }");
                File.WriteAllText(System.IO.Path.Combine(relationDir, "child.mcscene"), @"{ ""type"": ""block_display"", ""parent_scene"": ""base.mcscene"", ""nodes"": [] }");
                File.WriteAllText(System.IO.Path.Combine(relationDir, "dep.mcscene"), @"{ ""type"": ""block_display"", ""dependencies"": [""base.mcscene""], ""nodes"": [] }");
                string baseSceneFull = System.IO.Path.Combine(relationDir, "base.mcscene");
                List<(string SceneRelativePath, string Relation)> owners = DisplayEntitiesSceneRelations.FindOwners(relationDir, ["base.mcscene", "child.mcscene", "dep.mcscene"], baseSceneFull);
                checks.That(owners.Any(owner => owner.SceneRelativePath == "child.mcscene" && owner.Relation == "继承")
                    && owners.Any(owner => owner.SceneRelativePath == "dep.mcscene" && owner.Relation == "依赖")
                    && !owners.Any(owner => owner.SceneRelativePath == "base.mcscene"),
                    "所有者查询识别继承与依赖引用",
                    string.Join(";", owners.Select(owner => owner.SceneRelativePath + ":" + owner.Relation)));
                checks.That(DisplayEntitiesSceneRelations.ReferencesScene(System.IO.Path.Combine(relationDir, "child.mcscene"), baseSceneFull, null, relationDir)
                    && !DisplayEntitiesSceneRelations.ReferencesScene(baseSceneFull, System.IO.Path.Combine(relationDir, "child.mcscene"), null, relationDir),
                    "场景引用方向判断用于防环", "");
            }
            finally
            {
                TryDeleteProbeDirectory(directory);
            }
            return checks.Finish("--case display-scene-document");
        }

        // ── 阶段 A：编辑会话的离散编辑、事务提交/取消、快照撤销/重做、脏标记与回填保护 ──
        public static int DisplaySceneSession()
        {
            Checks checks = new();
            string directory = CreateTempProbeDirectory("display-session");
            try
            {
                string path = System.IO.Path.Combine(directory, "session.mcscene");
                File.WriteAllText(path, @"{ ""type"": ""item_display"", ""nodes"": [ { ""kind"": ""ItemDisplayer"", ""name"": ""Original"", ""children"": [] } ] }");
                DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(path);
                List<DisplayEntitiesSceneNodeData> working = document.LoadNodes().ToList();
                DisplayEntitiesSceneSession session = new(
                    document,
                    () => DisplayEntitiesNodeSnapshot.FromAll(working),
                    snapshot => working = snapshot.Nodes.Select(ToSceneNodeData).ToList());

                checks.That(!session.IsDirty && !session.CanUndo, "初始会话干净且无撤销", "");
                working[0].Name = "Renamed";
                session.NotifyEdited();
                checks.That(session.IsDirty && session.CanUndo && session.UndoCount == 1, "离散编辑记一步并标脏",
                    $"dirty={session.IsDirty} undo={session.UndoCount}");
                checks.That(session.Undo() && working[0].Name == "Original" && !session.IsDirty, "撤销恢复初值并清脏", working[0].Name);
                checks.That(session.CanRedo, "撤销后可重做", "");
                checks.That(session.Redo() && working[0].Name == "Renamed" && session.IsDirty, "重做恢复编辑值", working[0].Name);

                session.BeginTransaction("移动");
                working[0].Transform = new DisplayEntitiesTransform(new Vector3D(1, 2, 3), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1));
                working[0].Name = "Moved";
                session.NotifyEdited();
                session.CommitTransaction();
                checks.That(session.UndoCount == 2 && session.Current.Nodes[0].Name == "Moved"
                    && session.Current.Nodes[0].Transform.Translation == new Vector3D(1, 2, 3),
                    "事务提交合并为一步撤销", $"undo={session.UndoCount}");
                int noopUndo = session.UndoCount;
                session.BeginTransaction("无变化");
                session.CommitTransaction();
                checks.That(session.UndoCount == noopUndo, "无变化事务不产生撤销步", $"undo={session.UndoCount}");

                session.BeginTransaction("取消");
                working[0].Name = "Cancelled";
                session.NotifyEdited();
                session.CancelTransaction();
                checks.That(working[0].Name == "Moved" && session.UndoCount == 2, "取消事务回填起点且不压栈",
                    $"name={working[0].Name} undo={session.UndoCount}");

                session.Undo();
                int redoBefore = session.RedoCount;
                session.BeginTransaction("取消保留重做分支");
                working[0].Name = "Temp";
                session.NotifyEdited();
                session.CancelTransaction();
                checks.That(session.RedoCount == redoBefore && working[0].Name == "Renamed",
                    "取消事务保留重做分支", $"redo={session.RedoCount}/{redoBefore} name={working[0].Name}");
                session.Redo();
                checks.That(working[0].Name == "Moved", "重做回到事务结果", working[0].Name);

                int guardUndo = session.UndoCount;
                bool guardDirty = session.IsDirty;
                using (session.Restoring())
                {
                    working[0].Name = "Ghost";
                    session.NotifyEdited();
                }
                checks.That(session.UndoCount == guardUndo && session.IsDirty == guardDirty,
                    "Restoring 期间属性通知不记新编辑", $"undo={session.UndoCount}/{guardUndo}");
                working[0].Name = "Moved";

                session.Save();
                checks.That(!session.IsDirty, "保存成功清脏", "");
                checks.That(File.ReadAllText(path).Contains("\"Moved\"", StringComparison.Ordinal), "保存写盘含当前内容", "");
                working[0].Name = "AfterSave";
                session.NotifyEdited();
                checks.That(session.IsDirty, "保存后再编辑标脏", "");
                string beforeFailure = File.ReadAllText(path);
                bool failureThrown = false;
                try
                {
                    File.SetAttributes(path, FileAttributes.ReadOnly);
                    session.Save();
                }
                catch (Exception)
                {
                    failureThrown = true;
                }
                finally
                {
                    try
                    {
                        File.SetAttributes(path, FileAttributes.Normal);
                    }
                    catch (Exception)
                    {
                    }
                }
                checks.That(failureThrown && session.IsDirty
                    && string.Equals(File.ReadAllText(path), beforeFailure, StringComparison.Ordinal),
                    "保存失败保持脏状态且不改磁盘", failureThrown ? "" : "未抛出失败（环境差异）");
            }
            finally
            {
                TryDeleteProbeDirectory(directory);
            }
            return checks.Finish("--case display-scene-session");
        }
    }
}
