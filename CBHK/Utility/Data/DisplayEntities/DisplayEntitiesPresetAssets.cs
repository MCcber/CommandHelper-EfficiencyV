using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CBHK.Utility.Data.Mcdoc;

namespace CBHK.Utility.Data.DisplayEntities;

/// <summary>
/// 预设成员图标/贴图资产解析：优先取 ImageSet 的真实贴图（含少量方块代名回退），
/// 缺失时生成确定性瓦片（与 McdocItemTextures.TileText/TileColor 同一套规则），保证所有原版成员都有可用资产。
/// </summary>
public static class DisplayEntitiesPresetAssets
{
    private static readonly ConcurrentDictionary<string, ImageSource> IconCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly (string Suffix, string Replacement)[] Aliases =
    [
        ("_wall_hanging_sign", "_hanging_sign"),
        ("_wall_sign", "_sign"),
        ("_wall_banner", "_banner"),
        ("_wall_fan", "_fan"),
        ("_wall_torch", "_torch"),
        ("_wall_head", "_head"),
        ("_wall_skull", "_skull"),
        ("_candle_cake", "_candle"),
        ("_wall_coral_fan", "_coral_fan"),
    ];

    /// <summary>取成员图标；真实贴图缺失返回确定性瓦片（绝不为 null）。</summary>
    public static ImageSource GetIcon(string id)
    {
        string key = Normalize(id);
        if (key.Length == 0)
        {
            return CreateTile("?");
        }
        return IconCache.GetOrAdd(key, CreateIcon);
    }

    /// <summary>返回真实贴图文件路径（ImageSet 命中或代名命中），缺失时返回 null。</summary>
    public static string TryGetTexturePath(string id)
    {
        string full = Normalize(id);
        if (full.Length == 0)
        {
            return null;
        }
        foreach (string candidate in Candidates(full))
        {
            try
            {
                string path = McdocItemTextures.ResolvePath(candidate);
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    return path;
                }
            }
            catch (Exception)
            {
            }
        }
        return null;
    }

    private static ImageSource CreateIcon(string key)
    {
        string full = Normalize(key);
        foreach (string candidate in Candidates(full))
        {
            try
            {
                ImageSource image = McdocItemTextures.Get(candidate);
                if (image is not null)
                {
                    return image;
                }
            }
            catch (Exception)
            {
            }
        }
        return CreateTile(full);
    }

    private static IEnumerable<string> Candidates(string fullId)
    {
        yield return fullId;
        string bare = StripNamespace(fullId);
        if (!string.Equals(bare, fullId, StringComparison.Ordinal))
        {
            yield return bare;
        }
        foreach (string alias in GetAliases(bare))
        {
            yield return alias;
            yield return "minecraft:" + alias;
        }
    }

    private static IEnumerable<string> GetAliases(string bareId)
    {
        if (string.IsNullOrEmpty(bareId))
        {
            yield break;
        }
        if (string.Equals(bareId, "attached_melon_stem", StringComparison.OrdinalIgnoreCase))
        {
            yield return "melon_stem";
        }
        else if (string.Equals(bareId, "attached_pumpkin_stem", StringComparison.OrdinalIgnoreCase))
        {
            yield return "pumpkin_stem";
        }
        else if (string.Equals(bareId, "wall_torch", StringComparison.OrdinalIgnoreCase))
        {
            yield return "torch";
        }
        else if (string.Equals(bareId, "soul_wall_torch", StringComparison.OrdinalIgnoreCase))
        {
            yield return "soul_torch";
        }
        else if (string.Equals(bareId, "copper_wall_torch", StringComparison.OrdinalIgnoreCase))
        {
            yield return "copper_torch";
        }
        else if (string.Equals(bareId, "carrots", StringComparison.OrdinalIgnoreCase))
        {
            yield return "carrot";
        }
        else if (string.Equals(bareId, "beetroots", StringComparison.OrdinalIgnoreCase))
        {
            yield return "beetroot";
        }
        else if (string.Equals(bareId, "potatoes", StringComparison.OrdinalIgnoreCase))
        {
            yield return "potato";
        }
        else if (string.Equals(bareId, "bamboo_sapling", StringComparison.OrdinalIgnoreCase))
        {
            yield return "bamboo";
        }
        else if (string.Equals(bareId, "cocoa", StringComparison.OrdinalIgnoreCase))
        {
            yield return "cocoa_beans";
        }
        if (bareId.StartsWith("potted_", StringComparison.OrdinalIgnoreCase))
        {
            string inner = bareId.Substring("potted_".Length);
            yield return inner;
            if (inner.EndsWith("_plant", StringComparison.OrdinalIgnoreCase))
            {
                yield return inner.Substring(0, inner.Length - "_plant".Length);
            }
        }
        foreach ((string suffix, string replacement) in Aliases)
        {
            if (bareId.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                yield return bareId.Substring(0, bareId.Length - suffix.Length) + replacement;
            }
        }
    }

    private static ImageSource CreateTile(string id)
    {
        Color color = McdocItemTextures.TileColor(id);
        string text = McdocItemTextures.TileText(id);
        try
        {
            const int size = 32;
            DrawingVisual visual = new();
            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, size, size));
                FormattedText formatted = new(
                    text,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    14,
                    Brushes.White,
                    1.0);
                context.DrawText(formatted, new Point((size - formatted.Width) / 2, (size - formatted.Height) / 2));
            }
            RenderTargetBitmap bitmap = new(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            byte[] pixels = [color.B, color.G, color.R, 255];
            BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 4);
            bitmap.Freeze();
            return bitmap;
        }
    }

    private static string Normalize(string id)
    {
        string value = (id ?? string.Empty).Trim();
        if (value.StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring("minecraft:".Length);
        }
        return value;
    }

    private static string StripNamespace(string id)
    {
        int colon = id.IndexOf(':');
        return colon >= 0 ? id.Substring(colon + 1) : id;
    }
}
