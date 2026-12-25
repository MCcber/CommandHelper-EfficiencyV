using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书 16 种命名色表：保留声明顺序供最近色匹配，同时提供大小写不敏感的解析查找。</summary>
    public static class WrittenBookNamedColorCatalog
    {
        public static readonly (string Name, Color Color)[] NamedColors =
        [
            ("black", Color.FromRgb(0, 0, 0)),
            ("dark_blue", Color.FromRgb(0, 0, 170)),
            ("dark_green", Color.FromRgb(0, 170, 0)),
            ("dark_aqua", Color.FromRgb(0, 170, 170)),
            ("dark_red", Color.FromRgb(170, 0, 0)),
            ("dark_purple", Color.FromRgb(170, 0, 170)),
            ("gold", Color.FromRgb(255, 170, 0)),
            ("gray", Color.FromRgb(170, 170, 170)),
            ("dark_gray", Color.FromRgb(85, 85, 85)),
            ("blue", Color.FromRgb(85, 85, 255)),
            ("green", Color.FromRgb(85, 255, 85)),
            ("aqua", Color.FromRgb(85, 255, 255)),
            ("red", Color.FromRgb(255, 85, 85)),
            ("light_purple", Color.FromRgb(255, 85, 255)),
            ("yellow", Color.FromRgb(255, 255, 85)),
            ("white", Color.FromRgb(255, 255, 255)),
        ];

        private static readonly Dictionary<string, Color> Lookup = CreateLookup();

        private static Dictionary<string, Color> CreateLookup()
        {
            Dictionary<string, Color> lookup = new(StringComparer.OrdinalIgnoreCase);
            foreach ((string name, Color color) in NamedColors)
            {
                lookup[name] = color;
            }
            return lookup;
        }

        public static bool TryGet(string name, out Color color)
        {
            return Lookup.TryGetValue(name, out color);
        }
    }
}
