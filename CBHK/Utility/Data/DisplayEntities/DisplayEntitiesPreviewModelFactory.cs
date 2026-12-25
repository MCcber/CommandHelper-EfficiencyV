using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.Geo;
using CBHK.Utility.Data;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;

namespace CBHK.Utility.Data.DisplayEntities;

/// <summary>单个展示实体节点的预览模型：geo 解析折出的网格、材质与诊断。</summary>
public sealed class DisplayEntitiesPreviewModel
{
    public GeoMeshSet MeshSet { get; init; }
    public DxMaterial Material { get; init; }
    public string Diagnostic { get; init; } = string.Empty;
}

/// <summary>
/// 展示实体预览模型工厂：方块用内置 Bedrock geo 立方体模板、物品用 item_sprite.geo.json，
/// 统一经 <see cref="GeoModelParser"/> 解析、<see cref="GeoMeshBuilder"/> 折成网格，再套上 ImageSet/瓦片材质。
/// </summary>
public static class DisplayEntitiesPreviewModelFactory
{
    private const string BlockCubeGeoJson = """
        {
          "format_version": "1.12.0",
          "minecraft:geometry": [
            {
              "description": { "identifier": "geometry.display_block", "texture_width": 16, "texture_height": 16 },
              "bones": [
                {
                  "name": "body",
                  "pivot": [0, 8, 0],
                  "cubes": [ { "origin": [-8, 0, -8], "size": [16, 16, 16], "uv": [0, 0] } ]
                }
              ]
            }
          ]
        }
        """;

    private const string ItemQuadGeoJson = """
        {
          "format_version": "1.12.0",
          "minecraft:geometry": [
            {
              "description": { "identifier": "geometry.display_item", "texture_width": 8, "texture_height": 8 },
              "bones": [
                {
                  "name": "body",
                  "pivot": [0, 0, 0],
                  "cubes": [ { "origin": [-4, -2, 0], "size": [8, 8, 0], "uv": [0, 0] } ]
                }
              ]
            }
          ]
        }
        """;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, GeoMeshSet> GeometryCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, DxMaterial> MaterialCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> Diagnostics = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, DisplayEntitiesPreviewModel> BlockModelCache = new(StringComparer.Ordinal);

    public static DisplayEntitiesPreviewModel ForNode(DisplayEntitiesNodeSnapshot node, string sceneDirectory)
    {
        if (node is null)
        {
            return null;
        }
        string modelSource = node.ModelSource ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(modelSource))
        {
            DisplayEntitiesPreviewModel sourceModel = TryBuildModelSource(node, sceneDirectory);
            if (sourceModel is not null)
            {
                return sourceModel;
            }
        }

        DisplayEntitiesDisplayData display = node.Display ?? new DisplayEntitiesDisplayData();
        switch (node.Kind)
        {
            case DisplayEntitiesAnimationNodeKind.ItemDisplayer:
            {
                string item = string.IsNullOrWhiteSpace(display.Item) ? "minecraft:stone" : display.Item.Trim();
                return new DisplayEntitiesPreviewModel
                {
                    MeshSet = GetItemSpriteMeshSet(),
                    Material = GetTextureMaterial("item:" + item, item, true),
                    Diagnostic = ReadDiagnostic("item-sprite"),
                };
            }
            case DisplayEntitiesAnimationNodeKind.BlockDisplayer:
            {
                string block = string.IsNullOrWhiteSpace(display.BlockStateName) ? "minecraft:stone" : display.BlockStateName.Trim();
                DisplayEntitiesPreviewModel blockModel = TryBuildBlockModel(block);
                if (blockModel is not null)
                {
                    return blockModel;
                }
                return new DisplayEntitiesPreviewModel
                {
                    MeshSet = GetBlockCubeMeshSet(),
                    Material = GetBlockFallbackMaterial(block),
                    Diagnostic = DisplayEntitiesBlockTextures.IndexDiagnostic.Length > 0 ? DisplayEntitiesBlockTextures.IndexDiagnostic : "方块面贴图未命中，已用图标平均色回退",
                };
            }
            case DisplayEntitiesAnimationNodeKind.TextDisplayer:
            {
                string text = display.Text ?? string.Empty;
                return new DisplayEntitiesPreviewModel
                {
                    MeshSet = GetItemSpriteMeshSet(),
                    Material = GetTextureMaterial("text:" + text, string.IsNullOrEmpty(text) ? "text" : text, true),
                    Diagnostic = ReadDiagnostic("item-sprite"),
                };
            }
            default:
                return null;
        }
    }

    private static DisplayEntitiesPreviewModel TryBuildModelSource(DisplayEntitiesNodeSnapshot node, string sceneDirectory)
    {
        if (string.IsNullOrWhiteSpace(sceneDirectory))
        {
            return null;
        }
        try
        {
            string fullPath = Path.GetFullPath(Path.Combine(sceneDirectory, node.ModelSource.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
            if (!File.Exists(fullPath))
            {
                return null;
            }
            string json = File.ReadAllText(fullPath);
            string key = "model:" + fullPath;
            GeoMeshSet meshSet = BuildGeoMeshSet(key, json);
            if (meshSet is null || meshSet.Bones.IsDefaultOrEmpty)
            {
                return null;
            }
            string textureKey = Path.GetFileNameWithoutExtension(fullPath);
            return new DisplayEntitiesPreviewModel
            {
                MeshSet = meshSet,
                Material = GetTextureMaterial("model:" + fullPath, textureKey, false),
                Diagnostic = ReadDiagnostic(key),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static GeoMeshSet GetBlockCubeMeshSet()
    {
        lock (Gate)
        {
            if (GeometryCache.TryGetValue("block-cube", out GeoMeshSet cached))
            {
                return cached;
            }
        }
        GeoMeshSet built = BuildGeoMeshSet("block-cube", BlockCubeGeoJson);
        if (built is null || built.Bones.IsDefaultOrEmpty)
        {
            built = CreateFallbackCubeMeshSet();
            lock (Gate)
            {
                GeometryCache["block-cube"] = built;
                Diagnostics["block-cube"] = "方块 geo 模板解析失败，已用简单立方体代用";
            }
        }
        return built;
    }

    private static GeoMeshSet GetItemSpriteMeshSet()
    {
        lock (Gate)
        {
            if (GeometryCache.TryGetValue("item-sprite", out GeoMeshSet cached))
            {
                return cached;
            }
        }
        string path = Path.Combine(AppContext.BaseDirectory, "Resource", "Common", "ArmorStandEquipmentRenderer", "models", "entity", "item_sprite.geo.json");
        string json = null;
        try
        {
            if (File.Exists(path))
            {
                json = File.ReadAllText(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            json = null;
        }
        GeoMeshSet built = json is not null ? BuildGeoMeshSet("item-sprite", json) : null;
        if (built is null || built.Bones.IsDefaultOrEmpty)
        {
            built = BuildGeoMeshSet("item-sprite", ItemQuadGeoJson);
        }
        if (built is null || built.Bones.IsDefaultOrEmpty)
        {
            built = CreateFallbackCubeMeshSet();
            lock (Gate)
            {
                Diagnostics["item-sprite"] = "item_sprite 模型缺失且兜底 quad 解析失败，已用简单立方体代用";
            }
        }
        return built;
    }

    private static GeoMeshSet BuildGeoMeshSet(string cacheKey, string geoJson)
    {
        lock (Gate)
        {
            if (GeometryCache.TryGetValue(cacheKey, out GeoMeshSet cached))
            {
                return cached;
            }
        }
        GeoMeshSet built = null;
        try
        {
            if (GeoModelParser.TryParseAll(geoJson, out ImmutableArray<GeoModel> models, out string error) && !models.IsDefaultOrEmpty)
            {
                built = GeoMeshBuilder.Build(models[0]);
                if (built is null || built.Bones.IsDefaultOrEmpty)
                {
                    built = null;
                    error = "几何里没有可显示的网格";
                }
                lock (Gate)
                {
                    Diagnostics[cacheKey] = error ?? string.Empty;
                }
            }
            else
            {
                lock (Gate)
                {
                    Diagnostics[cacheKey] = "geo 解析失败：" + error;
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException)
        {
            lock (Gate)
            {
                Diagnostics[cacheKey] = "geo 解析异常：" + ex.Message;
            }
            built = null;
        }
        if (built is not null)
        {
            lock (Gate)
            {
                GeometryCache[cacheKey] = built;
            }
        }
        return built;
    }

    private static DxMaterial GetTextureMaterial(string cacheKey, string iconId, bool unlit)
    {
        lock (Gate)
        {
            string lookupKey = unlit ? cacheKey + "|unlit" : cacheKey;
            if (MaterialCache.TryGetValue(lookupKey, out DxMaterial cached))
            {
                return cached;
            }
        }
        BitmapSource bitmap = null;
        try
        {
            ImageSource icon = DisplayEntitiesPresetAssets.GetIcon(iconId);
            bitmap = icon as BitmapSource;
            if (bitmap is null && icon is not null)
            {
                bitmap = new FormatConvertedBitmap(icon as BitmapSource, PixelFormats.Bgra32, null, 0);
            }
        }
        catch (Exception)
        {
            bitmap = null;
        }
        if (bitmap is null)
        {
            bitmap = CreateFallbackTile();
        }
        string effectiveKey = unlit ? cacheKey + "|unlit" : cacheKey;
        DxMaterial material = unlit ? SharpDxPreviewFactory.CreateUnlitMaterial(bitmap) : SharpDxPreviewFactory.CreateLitMaterial(bitmap);
        lock (Gate)
        {
            MaterialCache[effectiveKey] = material;
        }
        return material;
    }

    /// <summary>
    /// 方块按 <see cref="DisplayEntitiesBlockTextures"/> 解析出的四面（侧/顶/底/正面）平面贴图合成 64×16 图集，
    /// 再经逐面 UV geo 折成网格并套受光 Phong 材质（与盔甲架同一套 GeoMeshBuilder + ModelLighting 管线）。
    /// </summary>
    private static DisplayEntitiesPreviewModel TryBuildBlockModel(string block)
    {
        lock (Gate)
        {
            if (BlockModelCache.TryGetValue(block, out DisplayEntitiesPreviewModel cached))
            {
                return cached;
            }
        }
        DisplayEntitiesBlockTextureSet textures;
        try
        {
            textures = DisplayEntitiesBlockTextures.TryCreate(block);
        }
        catch (Exception)
        {
            textures = null;
        }
        if (textures is null || textures.Atlas is null)
        {
            return null;
        }
        string cacheKey = "block-atlas:" + block;
        GeoMeshSet meshSet = BuildGeoMeshSet(cacheKey + ":mesh", textures.GeoJson);
        if (meshSet is null || meshSet.Bones.IsDefaultOrEmpty)
        {
            return null;
        }
        DxMaterial material = SharpDxPreviewFactory.CreateLitMaterial(textures.Atlas);
        DisplayEntitiesPreviewModel model = new()
        {
            MeshSet = meshSet,
            Material = material,
            Diagnostic = ReadDiagnostic(cacheKey + ":mesh"),
        };
        lock (Gate)
        {
            MaterialCache[cacheKey] = material;
            BlockModelCache[block] = model;
        }
        return model;
    }

    private static DxMaterial GetBlockFallbackMaterial(string block)
    {
        string cacheKey = "block-fallback:" + block;
        lock (Gate)
        {
            if (MaterialCache.TryGetValue(cacheKey, out DxMaterial cached))
            {
                return cached;
            }
        }
        DxMaterial fallback = SharpDxPreviewFactory.CreateLitMaterial(CreateAverageColorTile(block));
        lock (Gate)
        {
            MaterialCache[cacheKey] = fallback;
        }
        return fallback;
    }

    private static BitmapSource CreateAverageColorTile(string block)
    {
        try
        {
            if (DisplayEntitiesPresetAssets.GetIcon(block) is BitmapSource icon && icon.PixelWidth > 0 && icon.PixelHeight > 0)
            {
                BitmapSource source = icon.Format == PixelFormats.Bgra32 ? icon : new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0);
                int width = source.PixelWidth;
                int height = source.PixelHeight;
                byte[] pixels = new byte[width * height * 4];
                source.CopyPixels(pixels, width * 4, 0);
                long blue = 0;
                long green = 0;
                long red = 0;
                long weight = 0;
                for (int index = 0; index + 3 < pixels.Length; index += 4)
                {
                    if (pixels[index + 3] < 32)
                    {
                        continue;
                    }
                    blue += pixels[index];
                    green += pixels[index + 1];
                    red += pixels[index + 2];
                    weight++;
                }
                if (weight > 0)
                {
                    byte b = (byte)(blue / weight);
                    byte g = (byte)(green / weight);
                    byte r = (byte)(red / weight);
                    byte[] tilePixels = new byte[16 * 16 * 4];
                    for (int index = 0; index < tilePixels.Length; index += 4)
                    {
                        tilePixels[index] = b;
                        tilePixels[index + 1] = g;
                        tilePixels[index + 2] = r;
                        tilePixels[index + 3] = 255;
                    }
                    BitmapSource tile = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, tilePixels, 16 * 4);
                    tile.Freeze();
                    return tile;
                }
            }
        }
        catch (Exception)
        {
            // 图标不可用时退回单色占位
        }
        return CreateFallbackTile();
    }

    private static string ReadDiagnostic(string key)
    {
        lock (Gate)
        {
            return Diagnostics.TryGetValue(key, out string value) ? value ?? string.Empty : string.Empty;
        }
    }

    private static GeoMeshSet CreateFallbackCubeMeshSet()
    {
        MeshGeometry3D mesh = CreateCubeMesh();
        GeoBoneMesh bone = new("body", new Point3D(0, 0, 0), mesh);
        return new GeoMeshSet(16, 16, [bone], ImmutableArray<string>.Empty);
    }

    private static MeshGeometry3D CreateCubeMesh()
    {
        MeshGeometry3D mesh = new();
        Point3DCollection positions = mesh.Positions;
        PointCollection uvs = mesh.TextureCoordinates;
        Vector3DCollection normals = mesh.Normals;
        Int32Collection indices = mesh.TriangleIndices;
        // x: -0.5..0.5, y: 0..1, z: -0.5..0.5 (与方块立方体模板同尺寸/位置)
        (Point3D[] corners, Vector3D normal)[] faces =
        [
            ([new(-0.5, 0, 0.5), new(0.5, 0, 0.5), new(0.5, 1, 0.5), new(-0.5, 1, 0.5)], new(0, 0, 1)),
            ([new(0.5, 0, -0.5), new(-0.5, 0, -0.5), new(-0.5, 1, -0.5), new(0.5, 1, -0.5)], new(0, 0, -1)),
            ([new(0.5, 0, 0.5), new(0.5, 0, -0.5), new(0.5, 1, -0.5), new(0.5, 1, 0.5)], new(1, 0, 0)),
            ([new(-0.5, 0, -0.5), new(-0.5, 0, 0.5), new(-0.5, 1, 0.5), new(-0.5, 1, -0.5)], new(-1, 0, 0)),
            ([new(-0.5, 1, 0.5), new(0.5, 1, 0.5), new(0.5, 1, -0.5), new(-0.5, 1, -0.5)], new(0, 1, 0)),
            ([new(-0.5, 0, -0.5), new(0.5, 0, -0.5), new(0.5, 0, 0.5), new(-0.5, 0, 0.5)], new(0, -1, 0)),
        ];
        foreach ((Point3D[] corners, Vector3D normal) in faces)
        {
            int start = positions.Count;
            foreach (Point3D corner in corners)
            {
                positions.Add(corner);
                normals.Add(normal);
            }
            uvs.Add(new System.Windows.Point(0, 1));
            uvs.Add(new System.Windows.Point(1, 1));
            uvs.Add(new System.Windows.Point(1, 0));
            uvs.Add(new System.Windows.Point(0, 0));
            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
            indices.Add(start);
            indices.Add(start + 2);
            indices.Add(start + 3);
        }
        return mesh;
    }

    private static BitmapSource CreateFallbackTile()
    {
        Color color = Colors.DimGray;
        byte[] pixels = [color.B, color.G, color.R, 255];
        BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 4);
        bitmap.Freeze();
        return bitmap;
    }
}
