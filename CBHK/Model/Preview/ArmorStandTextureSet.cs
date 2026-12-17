using System;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 盔甲架架体贴图按版本分三档：木纹在 Java 1.14（18w43a）从旧橡木板换成新橡木板，
    /// 底盘石纹在 Java 1.18（Pre-release 5）从旧平滑石台阶换成新平滑石。
    /// 三档的 64×64 盒式 UV 布局相同，只是同一批 UV 区域对应的像素不同。
    /// </summary>
    public static class ArmorStandTextureSet
    {
        #region Field
        /// <summary>1.18 起：新橡木木板 + 新平滑石底盘。</summary>
        public const string Modern = "armor_stand";

        /// <summary>1.14 – 1.17：新橡木木板 + 旧平滑石台阶底盘。</summary>
        public const string OldStone = "armor_stand_old_stone";

        /// <summary>1.14 之前：旧橡木木板（老告示牌那种暖色木纹）+ 旧平滑石台阶底盘。</summary>
        public const string OldWood = "armor_stand_old_wood";
        #endregion

        #region 方法
        /// <summary>版本名 → 架体贴图文件名（不带扩展名）。认不出的版本按现代档。</summary>
        public static string FileNameFor(string version)
        {
            if (!TryParse(version, out int major, out int minor))
            {
                return Modern;
            }
            if (major > 1 || (major == 1 && minor >= 18))
            {
                return Modern;
            }
            if (major == 1 && minor >= 14)
            {
                return OldStone;
            }
            return OldWood;
        }

        /// <summary>解析 "1.21.4"、"26.3" 这类版本名的前两段。</summary>
        public static bool TryParse(string version, out int major, out int minor)
        {
            major = 0;
            minor = 0;
            if (string.IsNullOrWhiteSpace(version))
            {
                return false;
            }

            string[] parts = version.Trim().Split('.');
            if (parts.Length == 0 || !int.TryParse(parts[0], out major))
            {
                return false;
            }
            if (parts.Length > 1)
            {
                int.TryParse(parts[1], out minor);
            }
            return true;
        }
        #endregion
    }
}
