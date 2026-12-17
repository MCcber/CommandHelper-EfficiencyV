using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 盔甲架布尔开关的位。声明顺序即界面复选框顺序，也是命令写出顺序。
    /// </summary>
    [Flags]
    public enum ArmorStandFlag : uint
    {
        None = 0,
        NoAI = 1u << 0,
        Small = 1u << 1,
        Silent = 1u << 2,
        Marker = 1u << 3,
        Glowing = 1u << 4,
        Invisible = 1u << 5,
        NoGravity = 1u << 6,
        ShowArms = 1u << 7,
        NoBasePlate = 1u << 8,
        Invulnerable = 1u << 9,
        LeftHanded = 1u << 10,
    }

    /// <summary>
    /// 生成器里暴露的布尔型 NBT 开关。
    /// <para>
    /// 其中 <see cref="ArmorStandFlag.Invisible"/>、<see cref="ArmorStandFlag.Marker"/>、
    /// <see cref="ArmorStandFlag.NoBasePlate"/>、<see cref="ArmorStandFlag.ShowArms"/>、
    /// <see cref="ArmorStandFlag.Small"/> 是盔甲架自有的，其余六个来自 LivingEntity。
    /// 名字与位的对应只此一份（<see cref="Entries"/>），以前是十一个记录参数 + 十一个 switch 分支 + 十一个 Contains。
    /// </para>
    /// </summary>
    public readonly record struct EntityFlags(ArmorStandFlag Mask)
    {
        /// <summary>名字与位的唯一对照表：顺序即复选框与命令写出顺序。</summary>
        private static readonly (string Name, ArmorStandFlag Flag)[] Entries =
        [
            ("NoAI", ArmorStandFlag.NoAI),
            ("Small", ArmorStandFlag.Small),
            ("Silent", ArmorStandFlag.Silent),
            ("Marker", ArmorStandFlag.Marker),
            ("Glowing", ArmorStandFlag.Glowing),
            ("Invisible", ArmorStandFlag.Invisible),
            ("NoGravity", ArmorStandFlag.NoGravity),
            ("ShowArms", ArmorStandFlag.ShowArms),
            ("NoBasePlate", ArmorStandFlag.NoBasePlate),
            ("Invulnerable", ArmorStandFlag.Invulnerable),
            ("LeftHanded", ArmorStandFlag.LeftHanded),
        ];

        #region Property
        public static EntityFlags None => default;

        /// <summary>十一个开关全开。</summary>
        public static EntityFlags All { get; } =
            new(Entries.Aggregate(ArmorStandFlag.None, (mask, entry) => mask | entry.Flag));

        /// <summary>
        /// 界面上的布尔开关，顺序即复选框顺序，也是命令写出顺序。
        /// 从 <see cref="Entries"/> 派生，不再手抄第二份名单。
        /// </summary>
        public static ImmutableArray<string> Names { get; } = [.. Entries.Select(entry => entry.Name)];
        #endregion

        #region 方法
        /// <summary>这个位开着没有。</summary>
        public bool Has(ArmorStandFlag flag) => (Mask & flag) != 0;

        /// <summary>点亮或熄灭一个位，返回新的开关集合。</summary>
        public EntityFlags With(ArmorStandFlag flag, bool enabled)
        {
            return new(enabled ? Mask | flag : Mask & ~flag);
        }

        /// <summary>
        /// 写出层会不会把这个名字写进命令。NBT 页据此决定复选框能不能勾。
        /// <para>
        /// 语料声明的布尔字段比生成器能写的多（<c>FallFlying</c>、<c>HasVisualFire</c>、<c>OnGround</c> 之类），
        /// 给一个勾了命令也不变的复选框比不给更糟——用户以为开了。名单只此一份：
        /// 界面问 <see cref="CanWrite"/>，门禁也问它。
        /// </para>
        /// </summary>
        public static bool CanWrite(string name) => TryFlagOf(name, out _);

        /// <summary>
        /// 这个开关开着没有。名字不认识就是没开：写出层与回填层问的是同一句话。
        /// </summary>
        public bool IsOn(string name)
        {
            return TryFlagOf(name, out ArmorStandFlag flag) && Has(flag);
        }

        /// <summary>开着的开关，顺序即 <see cref="Names"/> 的顺序。撤销回填与命令写出都数这一份。</summary>
        public ImmutableArray<string> Enabled()
        {
            ImmutableArray<string>.Builder builder = ImmutableArray.CreateBuilder<string>();
            foreach ((string name, ArmorStandFlag flag) in Entries)
            {
                if (Has(flag))
                {
                    builder.Add(name);
                }
            }
            return builder.ToImmutable();
        }

        /// <summary>
        /// 由名字集合反推一份开关。界面上那份集合是唯一真相，写出与回填都经过它，
        /// 名字与位的对应关系只此一份——以前界面按十一个 <c>Contains</c> 手抄一遍，抄漏一个就是静默丢字段。
        /// </summary>
        public static EntityFlags From(IEnumerable<string> names)
        {
            HashSet<string> on = names is null ? [] : [.. names];
            ArmorStandFlag mask = ArmorStandFlag.None;
            foreach ((string name, ArmorStandFlag flag) in Entries)
            {
                if (on.Contains(name))
                {
                    mask |= flag;
                }
            }
            return new EntityFlags(mask);
        }

        private static bool TryFlagOf(string name, out ArmorStandFlag flag)
        {
            flag = ArmorStandFlag.None;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            foreach ((string entryName, ArmorStandFlag entryFlag) in Entries)
            {
                if (!string.Equals(entryName, name, StringComparison.Ordinal))
                {
                    continue;
                }
                flag = entryFlag;
                return true;
            }
            return false;
        }
        #endregion
    }
}
