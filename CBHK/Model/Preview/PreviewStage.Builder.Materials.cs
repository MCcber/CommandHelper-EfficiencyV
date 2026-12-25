using System;
using System.Windows.Media;
using CBHK.Utility.Data;
using DxColor4 = HelixToolkit.Maths.Color4;
using DxDiffuseMaterial = HelixToolkit.Wpf.SharpDX.DiffuseMaterial;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxTextureModel = HelixToolkit.SharpDX.TextureModel;

namespace CBHK.Model.Preview
{
    public sealed partial class PreviewStage
    {
        private sealed partial class Builder
        {
            private static readonly DxMaterial PlaceholderMaterial = CreatePlaceholderMaterial();

            private static DxMaterial CreatePlaceholderMaterial()
            {
                return SharpDxPreviewFactory.CreateUnlitSolidMaterial(new DxColor4(1, 1, 1, 1));
            }

            /// <summary>按方块单位平铺的贴图材质（UV 1 单位 = 1 格 = 1 张完整贴图）。</summary>
            private DxMaterial Texture(string texture, bool emissive = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "tile-em:" : "tile:") + (light is null ? "" : "light:" + light + ":") + texture;
                StagePaint paint = new(StagePaintMode.Texture, texture, 0, 0, 1, 1, Colors.Transparent, emissive, false, light);
                return ResolveMaterial(key, paint, light is not null, 0, 0, 1, 1, false);
            }

            /// <summary>单面整图映射（UV 归一化 0..1，不平铺、不裁剪）。</summary>
            private DxMaterial Face(string texture, bool emissive = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "face-em:" : "face:") + (light is null ? "" : "light:" + light + ":") + texture;
                StagePaint paint = new(StagePaintMode.Face, texture, 0, 0, 1, 1, Colors.Transparent, emissive, false, light);
                return ResolveMaterial(key, paint, light is not null, 0, 0, 1, 1, false);
            }

            /// <summary>裁剪原贴图的一块子矩形（按原图归一化 0..1 的 u0,v0,u1,v1，v 从图像顶部往下）贴到整个面；<paramref name="cutout"/> 为透明抠图面（非发光抠图面并入运行时图集，仅受控发光面走实时材质），<paramref name="light"/> 标出受该灯具等级控制的发光面（实时切换亮/灭材质），<paramref name="live"/> 强制要一张最近邻放大的清晰实时位图（如木柴/蜡烛这类需要亮灭成对切换的外观）。</summary>
            private DxMaterial Crop(string texture, double u0, double v0, double u1, double v1, bool emissive = false, bool cutout = false, PreviewLightKind? light = null, bool live = false)
            {
                string key = (emissive ? "crop-em:" : "crop:") + (live ? "live:" : "") + (cutout ? "cut:" : "") + (light is null ? "" : "light:" + light + ":") + texture + ":"
                    + u0.ToString("R") + ":" + v0.ToString("R") + ":" + u1.ToString("R") + ":" + v1.ToString("R");
                bool isCutout = cutout || (texture != "flower_pot" && texture.StartsWith("flower_", StringComparison.Ordinal));
                StagePaint paint = new(StagePaintMode.Crop, texture, u0, v0, u1, v1, Colors.Transparent, emissive, isCutout, light);
                bool needsBitmap = live || emissive || cutout || isCutout || light is not null;
                // 非发光的透明抠图面（花盆口沿、盆栽植株）不再建实时纹理：像普通面一样只留图集占位，像素由 AddSpriteQuads 直接读取源贴图。
                bool cutoutAtlasOnly = isCutout && light is null;
                return ResolveMaterial(key, paint, needsBitmap && !cutoutAtlasOnly, u0, v0, u1, v1, true);
            }

            /// <summary>材质缓存查找与回退创建：命中已缓存 key 直接返回；缺图走纯色回退，普通面只留图集占位，受控发光/实时面裁成最近邻位图并登记 paints。</summary>
            private DxMaterial ResolveMaterial(string key, StagePaint paint, bool needsLiveMaterial,
                double u0, double v0, double u1, double v1, bool cropRegion)
            {
                if (materials.TryGetValue(key, out DxMaterial cached))
                {
                    return cached;
                }
                DxMaterial material;
                if (LoadSource(paint.Texture) is null)
                {
                    material = Solid(FallbackColor(paint.Texture), paint.Emissive, paint.Light, paint.Cutout);
                }
                else if (!needsLiveMaterial)
                {
                    material = CreateAtlasStub(paint);
                }
                else
                {
                    PixelBuffer buffer = GetPixels(paint.Texture);
                    int x = 0;
                    int y = 0;
                    int width = buffer.Width;
                    int height = buffer.Height;
                    if (cropRegion)
                    {
                        x = Math.Clamp((int)Math.Round(u0 * buffer.Width), 0, buffer.Width - 1);
                        y = Math.Clamp((int)Math.Round(v0 * buffer.Height), 0, buffer.Height - 1);
                        int x2 = Math.Clamp((int)Math.Round(u1 * buffer.Width), x + 1, buffer.Width);
                        int y2 = Math.Clamp((int)Math.Round(v1 * buffer.Height), y + 1, buffer.Height);
                        width = x2 - x;
                        height = y2 - y;
                    }
                    material = CreateLiveMaterial(buffer, x, y, width, height);
                    paints[material] = paint;
                }
                materials[key] = material;
                return material;
            }

            /// <summary>只占位不建位图的材质：面片最终进运行时图集，几何只拿它作 paints 键，反照率由 GetPixels 直接采原始贴图。</summary>
            private DxMaterial CreateAtlasStub(StagePaint paint)
            {
                DxMaterial stub = SharpDxPreviewFactory.CreateUnlitSolidMaterial(new DxColor4(1, 1, 1, 1));
                paints[stub] = paint;
                return stub;
            }

            /// <summary>把原始像素块（B,G,R,A）裁成独立纹理并生成最近邻采样的无光照实时材质。</summary>
            private DxMaterial CreateLiveMaterial(PixelBuffer buffer, int x, int y, int width, int height)
            {
                byte[] pixels = new byte[width * height * 4];
                for (int row = 0; row < height; row++)
                {
                    int source = ((y + row) * buffer.Width + x) * 4;
                    int target = row * width * 4;
                    for (int column = 0; column < width; column++)
                    {
                        pixels[target] = buffer.Pixels[source];
                        pixels[target + 1] = buffer.Pixels[source + 1];
                        pixels[target + 2] = buffer.Pixels[source + 2];
                        pixels[target + 3] = 255;
                        source += 4;
                        target += 4;
                    }
                }
                DxTextureModel texture = SharpDxPreviewFactory.ToTexture(pixels, width, height);
                return SharpDxPreviewFactory.CreateUnlitMaterial(texture);
            }

            private DxMaterial Solid(Color color, bool emissive = false, PreviewLightKind? light = null, bool cutout = false)
            {
                DxMaterial material = SharpDxPreviewFactory.CreateUnlitSolidMaterial(
                    new DxColor4(color.R / 255f, color.G / 255f, color.B / 255f, 1f));
                paints[material] = new StagePaint(StagePaintMode.Solid, "", 0, 0, 1, 1, color, emissive, cutout, light);
                return material;
            }

            private static Color FallbackColor(string texture)
            {
                if (texture.StartsWith("stonebrick", StringComparison.Ordinal))
                {
                    return Color.FromRgb(0x8A, 0x8A, 0x82);
                }
                if (texture.StartsWith("flower_oxeye", StringComparison.Ordinal))
                {
                    return Color.FromRgb(0xE8, 0xE6, 0xDA);
                }
                if (texture.StartsWith("flower_tulip", StringComparison.Ordinal))
                {
                    return Color.FromRgb(0xE8, 0x90, 0x2E);
                }
                if (texture.StartsWith("glazed_terracotta_", StringComparison.Ordinal))
                {
                    return texture switch
                    {
                        "glazed_terracotta_cyan" => Color.FromRgb(0x2E, 0x9E, 0x9E),
                        "glazed_terracotta_yellow" => Color.FromRgb(0xE8, 0xB0, 0x3A),
                        "glazed_terracotta_orange" => Color.FromRgb(0xD8, 0x75, 0x2E),
                        "glazed_terracotta_black" => Color.FromRgb(0x2A, 0x26, 0x28),
                        "glazed_terracotta_red" => Color.FromRgb(0xB2, 0x22, 0x22),
                        _ => Color.FromRgb(0x80, 0x80, 0x80),
                    };
                }
                return texture switch
                {
                    "planks_spruce" => Color.FromRgb(0x6B, 0x4A, 0x2F),
                    "planks_oak" => Color.FromRgb(0xB0, 0x8A, 0x57),
                    "planks_acacia" => Color.FromRgb(0xC4, 0x6A, 0x2E),
                    "stripped_oak_log" => Color.FromRgb(0xC8, 0x9A, 0x67),
                    "stripped_dark_oak_log" => Color.FromRgb(0x4B, 0x3A, 0x26),
                    "stone_andesite_smooth" => Color.FromRgb(0x8E, 0x8E, 0x88),
                    "cobblestone" => Color.FromRgb(0x8A, 0x88, 0x84),
                    "polished_blackstone_bricks" => Color.FromRgb(0x34, 0x30, 0x3C),
                    "bookshelf" => Color.FromRgb(0x7A, 0x56, 0x32),
                    "dark_oak_trapdoor" => Color.FromRgb(0x3E, 0x2C, 0x1B),
                    "trapdoor" => Color.FromRgb(0x9A, 0x74, 0x46),
                    "iron_trapdoor" => Color.FromRgb(0xC4, 0xC6, 0xC8),
                    "hay_block_side" => Color.FromRgb(0xC6, 0xA6, 0x3B),
                    "hay_block_top" => Color.FromRgb(0xD8, 0xBF, 0x4A),
                    "barrel_side" => Color.FromRgb(0x8A, 0x64, 0x38),
                    "barrel_top" => Color.FromRgb(0xA0, 0x7C, 0x4A),
                    "barrel_bottom" => Color.FromRgb(0x7E, 0x5C, 0x34),
                    "decorated_pot_side" => Color.FromRgb(0xB5, 0x6F, 0x5C),
                    "decorated_pot_base" => Color.FromRgb(0x8A, 0x62, 0x52),
                    "campfire_log" => Color.FromRgb(0x6E, 0x4A, 0x2C),
                    "campfire_log_lit" => Color.FromRgb(0xD8, 0x6A, 0x26),
                    "fire_0" => Color.FromRgb(0xFF, 0x9A, 0x3C),
                    "lantern" => Color.FromRgb(0xFF, 0xC9, 0x6B),
                    "torch_on" => Color.FromRgb(0xFF, 0xB0, 0x40),
                    "flower_pot" => Color.FromRgb(0x9A, 0x5F, 0x42),
                    "potted_azalea_bush_plant" => Color.FromRgb(0x5C, 0x8A, 0x3A),
                    "ochre_froglight_side" => Color.FromRgb(0xE8, 0xD2, 0x92),
                    "ochre_froglight_top" => Color.FromRgb(0xF0, 0xE0, 0xA8),
                    "candles/white_candle" => Color.FromRgb(0xE8, 0xE6, 0xDC),
                    "huge_fungus/warped_trapdoor" => Color.FromRgb(0x2E, 0x8E, 0x88),
                    _ => Color.FromRgb(0x80, 0x80, 0x80),
                };
            }

            /// <summary>受控发光面（篝火火焰、蜡烛火苗等）在对应灯具 0 级时切到的压暗材质：把亮材质贴图乘固定暗蓝灰并保持无光照。</summary>
            private static DxMaterial CreateUnlitGlowMaterial(DxMaterial lit)
            {
                DxTextureModel map = null;
                if (lit is DxDiffuseMaterial diffuse)
                {
                    map = diffuse.DiffuseMap;
                }
                Color dim = Color.FromRgb(0x3C, 0x42, 0x54);
                return SharpDxPreviewFactory.CreateUnlitMaterial(map, new DxColor4(dim.R / 255f, dim.G / 255f, dim.B / 255f, 1f));
            }
        }
    }
}
