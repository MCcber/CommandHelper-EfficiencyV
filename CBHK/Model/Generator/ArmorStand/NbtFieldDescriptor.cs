using System;
using CBHK.Utility.Data;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>NBT 字段的形态，决定 NBT 页用哪种通用控件渲染。</summary>
    public enum NbtFieldKind
    {
        /// <summary>布尔开关，界面给复选框。</summary>
        Boolean,
        /// <summary>整数（含位掩码）。</summary>
        Number,
        /// <summary>定长数组。</summary>
        List,
        /// <summary>复合标签。</summary>
        Compound,
    }

    /// <summary>
    /// 一条盔甲架 NBT 声明：名字、类型、默认语义、版本区间、谁声明的。
    /// <para>
    /// 字段来自 mcdoc 语料，不是界面上的手写清单——版本一换，字段集合跟着换。
    /// 类型文本原样保留，方便与语料逐字对照；<see cref="Kind"/> 只用来挑控件。
    /// </para>
    /// <para>
    /// 版本判定借用 <see cref="VersionRangeChecker"/>（纯比较，不碰 WPF），
    /// 这样域模型不必自己再写一份版本口径。
    /// </para>
    /// </summary>
    public sealed record NbtFieldDescriptor(
        string Name,
        string TypeName,
        NbtFieldKind Kind,
        string DefaultValue,
        string Since,
        string Until,
        string DeclaredBy)
    {
        #region Property
        /// <summary>盔甲架自己声明的字段。其余来自 <c>...super::</c> 的继承链。</summary>
        public bool IsOwn => DeclaredBy == "ArmorStand";

        /// <summary>
        /// 这个字段由别处维护：NBT 页只指路，不给勾选框。
        /// <para>
        /// 名称与可见性必须同行（见 <see cref="NameState"/>）：页头的名称编辑器写 <c>CustomName</c>、
        /// 页头的「名称可见性」按钮写 <c>CustomNameVisible</c>。这里再摆一个勾选框就是第二份真相——
        /// 勾了只进 <c>BoolTypeNBT</c>，写出层根本不读它。
        /// </para>
        /// </summary>
        public bool IsEditedElsewhere => Name is "CustomName" or "CustomNameVisible";

        /// <summary>界面给不给复选框：布尔字段，且不由别处维护。</summary>
        public bool CanToggle => Kind == NbtFieldKind.Boolean && !IsEditedElsewhere;

        /// <summary>
        /// 复选框能不能勾：还得写出层认得这个名字。勾不动的行要写明原因，
        /// 不能给一个点了没反应的勾。
        /// </summary>
        public bool IsWritable => CanToggle && EntityFlags.CanWrite(Name);

        /// <summary>可选字段缺席时游戏用的值。语料只写"可选"，语义由类型决定。</summary>
        public string DefaultText => DefaultValue;

        /// <summary>给界面看的一句话版本约束；没有约束时是空串。</summary>
        public string VersionText
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Since) && !string.IsNullOrWhiteSpace(Until))
                {
                    return Since + " 到 " + Until + " 之前";
                }
                if (!string.IsNullOrWhiteSpace(Since))
                {
                    return Since + " 起";
                }
                if (!string.IsNullOrWhiteSpace(Until))
                {
                    return Until + " 之前";
                }
                return "";
            }
        }
        #endregion

        /// <summary>
        /// 这个字段在指定版本里存不存在。
        /// <para>
        /// since 含端点、until 不含端点：语料里 <c>ArmorItems</c> 写 <c>until="1.21.5"</c>、
        /// <c>equipment</c> 写 <c>since="1.21.5"</c>，只有左闭右开才能让两者在 1.21.5 处刚好互斥。
        /// 目标版本认不出时按"存在"处理：宁可多显示一行，也不让字段莫名消失。
        /// </para>
        /// </summary>
        public bool IsAvailableAt(string version)
        {
            // 空区间判定顺带当"版本号认不认得"的探针：解析不了的目标版本一律按存在处理，
            // 否则 since 侧放行、until 侧拦下，同一个认不出的版本会得到自相矛盾的答案。
            if (!VersionRangeChecker.IsInRange("", version))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(Since) && VersionRangeChecker.IsLessThan(version, Since))
            {
                return false;
            }
            if (!string.IsNullOrWhiteSpace(Until) && !VersionRangeChecker.IsLessThan(version, Until))
            {
                return false;
            }
            return true;
        }
    }
}
