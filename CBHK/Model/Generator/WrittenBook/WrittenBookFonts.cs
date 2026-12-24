using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书编辑区与预览区使用的内嵌字体（粗体/斜体由 WPF 按同目录字体家族自动选面）。</summary>
    public static class WrittenBookFonts
    {
        public const string FontFolderUri = "pack://application:,,,/CBHK;component/Resource/Configs/WrittenBook/Font/";
        public const string CommonFontFolderUri = "pack://application:,,,/CBHK;component/Resource/Common/Fonts/";
        public const string EditorFamilyUri = FontFolderUri + "#Source Code Pro";
        public const string PreviewFamilyUri = FontFolderUri + "#Minecraft Default";
        // MinecraftAE.ttf 的 name 表为 Family="Minecraft AE"、Subfamily="Pixel"，WPF 在 pack 字体枚举中按全名将其识别为家族 "Minecraft AE Pixel"。
        public const string PreviewChineseFamilyUri = CommonFontFolderUri + "#Minecraft AE Pixel";

        /// <summary>预览正文基准字号（DIP）：按游戏内书页截图的中文字形大小校准（游戏 8 GUI px）。</summary>
        public const double PreviewBaseFontSize = 32;

        /// <summary>预览中像素字体独占片段（拉丁字形）相对基准字号的放大比：游戏内拉丁字形 6 GUI px、中文字形 8 GUI px，故为 8/6。</summary>
        public const double PreviewPixelFontScale = 1.375;

        /// <summary>预览行距与基准字号之比：按游戏内书页截图的固定行距（9 GUI px ≈ 33.3 DIP）校准。</summary>
        public const double PreviewLineHeightRatio = 33.3 / 32;

        /// <summary>预览文档顶边留白（DIP）：放大后的像素字体最高重音字形（如 À，上伸 36.7 DIP）在 33.3 DIP 块行高下超出约 9.7 DIP，留白 12 DIP 留出抗锯齿余量避免被文档顶边裁切。</summary>
        public const double PreviewTopLeading = 12;

        /// <summary>预览文档底边留白（DIP）：放大后的像素字体深降部字形（如 Ç，下伸 7.3 DIP）在 33.3 DIP 块行高下超出约 1 DIP，留白 3 DIP 避免被文档底边裁切。</summary>
        public const double PreviewBottomLeading = 3;

        private static readonly FontFamily EditorFamily = CreateFamily(FontFolderUri, "Source Code Pro");
        private static readonly FontFamily PreviewFamily = CreateFamily(FontFolderUri, "Minecraft Default");
        private static readonly FontFamily PreviewChineseFamily = CreateFamily(CommonFontFolderUri, "Minecraft AE Pixel");
        private static readonly Dictionary<(FontWeight, FontStyle), GlyphTypeface> PreviewGlyphFaces = LoadPreviewGlyphFaces();

        public static FontFamily Editor => EditorFamily;

        public static FontFamily Preview => PreviewFamily;

        /// <summary>预览中文等回退字形使用的内嵌字体家族（Resource/Common/Fonts/MinecraftAE.ttf，家族名 Minecraft AE）。</summary>
        public static FontFamily PreviewChinese => PreviewChineseFamily;

        /// <summary>预览像素字体不含该片段里的字形（例如中文）时返回 true；这类片段改用 Minecraft AE 字体并按基准字号排版，像素字体独占片段则按放大字号排版。</summary>
        public static bool PreviewUsesFallbackGlyphs(string text, FontWeight weight, FontStyle style)
        {
            if (string.IsNullOrEmpty(text) || PreviewGlyphFaces.Count == 0)
            {
                return false;
            }
            if (!TryGetPreviewFace(weight, style, out GlyphTypeface face))
            {
                return false;
            }
            foreach (Rune rune in text.EnumerateRunes())
            {
                if (PreviewRuneUsesChineseFont(rune, face))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>预览像素字体不含该字符的字形（例如中文）时返回 true，应改用 Minecraft AE 字体；控制字符不算缺失。</summary>
        public static bool PreviewRuneUsesChineseFont(Rune rune, FontWeight weight, FontStyle style)
        {
            if (PreviewGlyphFaces.Count == 0 || !TryGetPreviewFace(weight, style, out GlyphTypeface face))
            {
                return false;
            }
            return PreviewRuneUsesChineseFont(rune, face);
        }

        private static bool PreviewRuneUsesChineseFont(Rune rune, GlyphTypeface face)
        {
            if (Rune.IsControl(rune))
            {
                return false;
            }
            return !face.CharacterToGlyphMap.ContainsKey(rune.Value);
        }

        private static bool TryGetPreviewFace(FontWeight weight, FontStyle style, out GlyphTypeface face)
        {
            return PreviewGlyphFaces.TryGetValue((weight, style), out face)
                || PreviewGlyphFaces.TryGetValue((FontWeights.Normal, FontStyles.Normal), out face);
        }

        /// <summary>预览段落行高（DIP）：固定行距的块行高，避免像素字体自然行距过小裁掉回退字形，也避免自动行距撑开版面。</summary>
        public static double GetPreviewLineHeight(double fontSize)
        {
            return fontSize * PreviewLineHeightRatio;
        }

        private static FontFamily CreateFamily(string folderUri, string familyName)
        {
            return new FontFamily(new Uri(folderUri, UriKind.Absolute), "./" + "#" + familyName);
        }

        private static Dictionary<(FontWeight, FontStyle), GlyphTypeface> LoadPreviewGlyphFaces()
        {
            Dictionary<(FontWeight, FontStyle), GlyphTypeface> faces = [];
            try
            {
                foreach (Typeface typeface in PreviewFamily.GetTypefaces())
                {
                    if (typeface.TryGetGlyphTypeface(out GlyphTypeface glyphTypeface))
                    {
                        faces[(typeface.Weight, typeface.Style)] = glyphTypeface;
                    }
                }
            }
            catch (Exception)
            {
            }
            return faces;
        }

    }
}
