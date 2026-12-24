using System;
using System.Collections.Generic;

namespace CBHK.Model.Datapack
{
    /// <summary>
    /// Minecraft 正式版与数据包格式版本的对应表：只保留数据包版本发生变化的正式版，
    /// 同组取最新发布的正式版；快照版本不列入。
    /// </summary>
    public static class DatapackMinecraftVersions
    {
        public static readonly IReadOnlyList<(string Version, string PackFormat)> All =
        [
            ("26.4.1", "129"),
            ("26.3", "121"),
            ("26.2", "107.1"),
            ("26.1.2", "101.1"),
            ("1.21.11", "94.1"),
            ("1.21.10", "88"),
            ("1.21.8", "81"),
            ("1.21.6", "80"),
            ("1.21.5", "71"),
            ("1.21.4", "61"),
            ("1.21.3", "57"),
            ("1.21.1", "48"),
            ("1.20.6", "41"),
            ("1.20.4", "26"),
            ("1.20.2", "18"),
            ("1.20.1", "15"),
            ("1.19.4", "12"),
            ("1.19.3", "10"),
            ("1.18.2", "9"),
            ("1.18.1", "8"),
            ("1.17.1", "7"),
            ("1.16.5", "6"),
            ("1.16.1", "5"),
            ("1.14.4", "4")
        ];

        public static string GetPackFormat(string minecraftVersion)
        {
            if (string.IsNullOrWhiteSpace(minecraftVersion))
            {
                return null;
            }

            foreach ((string version, string packFormat) in All)
            {
                if (string.Equals(version, minecraftVersion.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return packFormat;
                }
            }

            return null;
        }
    }
}
