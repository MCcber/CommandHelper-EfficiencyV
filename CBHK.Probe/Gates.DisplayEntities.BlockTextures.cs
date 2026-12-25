using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data.DisplayEntities;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        public static int DisplayBlockTextures()
        {
            Checks checks = new();
            DisplayEntitiesBlockTextureSet acacia = DisplayEntitiesBlockTextures.TryCreate("minecraft:acacia_log");
            checks.That(acacia is not null && acacia.Side == "log_acacia" && acacia.Top == "log_acacia_top"
                && acacia.Bottom == "log_acacia_top" && acacia.Front == "log_acacia",
                "acacia_log 解析为侧面原木贴图 + 顶部年轮贴图",
                $"side={acacia?.Side} top={acacia?.Top} bottom={acacia?.Bottom} front={acacia?.Front}");
            checks.That(acacia is not null && acacia.Atlas is not null && acacia.Atlas.PixelWidth == 64 && acacia.Atlas.PixelHeight == 16,
                "方块面贴图拼成 64×16 图集（不再是 64×64 等轴图标）",
                $"atlas={acacia?.Atlas?.PixelWidth}x{acacia?.Atlas?.PixelHeight}");
            checks.That(acacia is not null && acacia.GeoJson.Contains("\"texture_width\":64", StringComparison.Ordinal)
                && acacia.GeoJson.Contains("\"up\":{\"uv\":[16,0]", StringComparison.Ordinal)
                && acacia.GeoJson.Contains("\"north\":{\"uv\":[48,0]", StringComparison.Ordinal),
                "逐面 UV：顶面取 top 贴图、正面取 front 贴图、侧面取 side 贴图",
                acacia?.GeoJson ?? "<null>");

            DisplayEntitiesNodeSnapshot blockNode = new()
            {
                Id = "block-acacia",
                Kind = DisplayEntitiesAnimationNodeKind.BlockDisplayer,
                Name = "acacia_log",
                Display = new DisplayEntitiesDisplayData { BlockStateName = "minecraft:acacia_log" },
            };
            DisplayEntitiesPreviewModel model = DisplayEntitiesPreviewModelFactory.ForNode(blockNode, null);
            MeshGeometry3D mesh = model?.MeshSet?.Bones.FirstOrDefault(bone => bone.HasGeometry)?.Geometry;
            checks.That(mesh is not null && mesh.Positions.Count == 24 && mesh.TriangleIndices.Count == 36
                && mesh.TextureCoordinates.Count == 24 && string.IsNullOrEmpty(model.Diagnostic),
                "方块展示实体经 geo 逐面 UV 管线生成 6 面 24 顶点网格并带受光材质",
                $"positions={mesh?.Positions.Count} triangles={mesh?.TriangleIndices.Count} uvs={mesh?.TextureCoordinates.Count} diag={model?.Diagnostic}");
            checks.That(model?.Material is not null && model.MeshSet.TextureWidth == 64 && model.MeshSet.TextureHeight == 16,
                "方块模型材质来自 64×16 面贴图图集",
                $"texture={model?.MeshSet?.TextureWidth}x{model?.MeshSet?.TextureHeight}");

            string[] samples = ["oak_planks", "diamond_block", "glass", "stone", "oak_log", "cherry_planks", "red_wool", "copper_block"];
            string sampleDetail = string.Join("; ", samples.Select(id =>
            {
                bool ok = DisplayEntitiesBlockTextures.TryResolveFaces(id, out string s, out string t, out string b, out string f);
                return $"{id}={(ok ? s : "MISS")}";
            }));
            checks.That(samples.All(id => DisplayEntitiesBlockTextures.TryResolveFaces(id, out _, out _, out _, out _)),
                "常见方块（木板/矿物块/玻璃/石头/原木/樱桃木/羊毛/铜块）都能解析到平面面贴图",
                sampleDetail);

            string registryPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Resource", "Registries", "26.3.json");
            int total = 0;
            int resolved = 0;
            string[] missing = [];
            if (System.IO.File.Exists(registryPath))
            {
                using JsonDocument document = JsonDocument.Parse(System.IO.File.ReadAllText(registryPath));
                string[] ids = document.RootElement.GetProperty("block").EnumerateArray()
                    .Select(element => element.GetString() ?? string.Empty)
                    .Where(id => id.Length > 0)
                    .ToArray();
                total = ids.Length;
                missing = ids.Where(id => !DisplayEntitiesBlockTextures.TryResolveFaces(id, out _, out _, out _, out _)).ToArray();
                resolved = total - missing.Length;
            }
            checks.That(total >= 1200 && resolved >= total * 95 / 100,
                "26.3 注册表方块面贴图覆盖率 ≥ 95%",
                $"resolved={resolved}/{total} indexed={DisplayEntitiesBlockTextures.IndexedTextureCount} missing={string.Join(",", missing.Take(40))} diag={DisplayEntitiesBlockTextures.IndexDiagnostic}");

            DisplayEntitiesBlockTextureSet missingBlock = DisplayEntitiesBlockTextures.TryCreate("minecraft:cactus");
            checks.That(missingBlock is null,
                "贴图包缺失的方块返回 null，由预览工厂回退平均色平铺",
                $"cactus={(missingBlock is null ? "null" : missingBlock.Side)}");

            return checks.Finish("--case display-block-textures");
        }
    }
}
