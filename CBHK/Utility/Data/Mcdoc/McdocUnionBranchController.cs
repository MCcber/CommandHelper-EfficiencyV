using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MinecraftLanguageModelLibrary.Data;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>
    /// union / any 行的分支状态与切换：选中成员、分支子树重建与镜像、any 分支草稿保值。
    /// 由 <see cref="McdocTreeNode"/> 在首次读写任何分支状态时懒建；节点只保留显示侧的镜像属性
    ///（<see cref="McdocTreeNode.UseSelect"/>、<see cref="McdocTreeNode.AllowCustomValue"/> 等）。
    /// 所有回调仍经节点转发，调用顺序与拆出前一致。
    /// </summary>
    internal sealed class McdocUnionBranchController
    {
        #region Field
        private readonly McdocTreeNode node;
        private EnumMember selectedUnionTypeName;
        private bool suppressUnionRebuild;
        private Dictionary<string, McdocJsonValue> anyBranchDrafts;
        private EnumMember selectedAnyType;
        #endregion

        public McdocUnionBranchController(McdocTreeNode node)
        {
            this.node = node;
        }

        #region Property
        /// <summary>联合类型当前选中的成员（按 JSON 节点挑默认分支；切换分支时由 UI 改成别的成员）。</summary>
        internal McdocType SelectedUnionMember { get; set; }

        /// <summary>
        /// 由 <see cref="McdocTreeBuilder"/> 注入：用"给定成员类型 + 当前 JSON 值"重建一个分支子节点。
        /// 切换分支时靠它重算子树（成员是自包含类型，所以平铺后的列表也能正确切换）。
        /// </summary>
        internal Func<McdocType, McdocJsonValue, McdocType, McdocTreeNode> UnionBranchBuilder { get; set; }

        /// <summary>
        /// 当前选中分支的那个分支节点本体。结构/列表支的子级会被上提进 SelectedUnionChildren，
        /// 分支节点自己不在里面 —— 拿 SelectedUnionChildren[0] 当分支会把 union 的 JSON 写到第一个字段行上
        /// （现场：动态键占位行拿到 {} 后，⊕ 走进重命名分支变空操作，行还被渲染成带 Any 下拉的 Keyed 行）。
        /// </summary>
        internal McdocTreeNode SelectedUnionBranchNode { get; set; }

        /// <summary>
        /// 这次分支选中是**用户在行上选的**（而不是按 JSON 值猜出来的默认支）。
        /// 重建时"按值猜"会在并列时退回第一个成员，把用户的选择顶掉 —— 有了这个标志，显式选择优先。
        /// </summary>
        internal bool UnionSelectionExplicit { get; set; }

        /// <summary>misode AnyHead：先选 JSON 类型（Boolean/Double/String/List/Struct），再给该类型的编辑器。</summary>
        internal ObservableCollection<EnumMember> AnyTypeOptions { get; set; }

        /// <summary>
        /// 当前选中分支的**稳定键**（小写 boolean/double/string/list/struct；哨兵回空）。
        /// 显示名可以大写/本地化，判据（值控件、写回通道、XAML 触发器）一律只看这个键。
        /// </summary>
        internal string AnyTypeKey => McdocTreeNode.AnyTypeKeyOf(selectedAnyType);

        internal bool HasAnyBranchDrafts => anyBranchDrafts is { Count: > 0 };

        internal EnumMember SelectedUnionTypeName
        {
            get => selectedUnionTypeName;
            set
            {
                if (Equals(selectedUnionTypeName, value))
                {
                    return;
                }
                EnumMember previous = selectedUnionTypeName;
                // 切走之前的成员类型：分支子树的 getChange 要拿它当"旧类型"，否则 X↔[X] / {k:X}↔X
                // 的搬运规则永远不成立（旧类型是 union 声明，跟哪个成员都不"同型"）。
                McdocType previousMember = SelectedUnionMember;
                selectedUnionTypeName = value;
                // 切成员只有一条规则：旧成员声明、新成员不声明的键要剪掉。
                // 以前只有 SwitchTo 里做，走下拉/重建这条 setter 路径时旧键会留在文档里（现场：terms 残影）。
                bool changed = McdocUnionSwitch.ResetSelectedBranch(node, previous, value);
                // 先重建再通知：行上的 Head 是按当前分支算的，通知里重算时必须已经能看到新分支
                if (!suppressUnionRebuild)
                {
                    RebuildUnionBranch(previousMember);
                }
                node.OnPropertyChanged(nameof(McdocTreeNode.SelectedUnionTypeName));
                // 分支改写真的动过文档（剪键/补默认结构）→ 必须走值通知：文本同步与"这一支的重建"
                // 都挂在这条通道上。以前这里一声不响，下拉切到 Modifier 支后右侧 JSON 停在 {}、
                // 行也停在上一支（截图现场）。SwitchTo 会压住这条、在自己的收尾里只发一次。
                if (changed)
                {
                    node.RaiseValueChanged();
                }
            }
        }

        internal EnumMember SelectedAnyType
        {
            get => selectedAnyType;
            set
            {
                if (Equals(selectedAnyType, value))
                {
                    return;
                }
                string previousKey = McdocTreeNode.AnyTypeKeyOf(selectedAnyType);
                selectedAnyType = value;
                node.OnPropertyChanged(nameof(McdocTreeNode.SelectedAnyType));
                node.OnPropertyChanged(nameof(McdocTreeNode.AnyTypeKey));
                // （未设置）哨兵：any 行的"没有值"就是这个键不存在（与枚举 / #[id] 下拉同一语义）。
                // 顺序钉死（README「条目的（未设置）」）：静默删键 → 清镜像 → **最后**只发一次值通知。
                // 以前这里直接 return，行上留着一个点了没反应的选项。
                if (McdocUnionSwitch.IsUnsetOption(value))
                {
                    if (node.IsMapEntry)
                    {
                        // UnsetEntryValue 自己会清子级并把 ChildrenBuilt 钉成 true（键不在了，不该再重建）
                        McdocCollectionEditor.Default.UnsetEntryValue(node);
                        node.RaiseValueChanged();
                    }
                    else
                    {
                        McdocCollectionEditor.Default.ApplyEmptyValue(node);
                    }
                    return;
                }
                McdocType type = McdocHelpers.AnyTypeOf(McdocTreeNode.AnyTypeKeyOf(value));
                if (type is null)
                {
                    return;
                }
                // 换 JSON 类型 = 这一行的"值编辑器 + 子级形状"一起换：旧类型建出来的子级必须当场作废。
                // 漏掉这一步，切成 string 之后 struct 才有的「新键」子行还挂在下面（用户现场：
                // "添加出来的子节点求解得不太对，因为交互控件不跟着类型走了"）。
                ForgetChildren();
                McdocCollectionEditor.Default.ApplyValue(node,
                    BranchValue(previousKey, McdocTreeNode.AnyTypeKeyOf(value), type));
                // 值通知只刷摘要、既不重算 Head 也不碰子行：换类型必须抬结构变更，
                // 让宿主按新形状重算这一行的编辑器与子行
                node.StructureChanged?.Invoke(node);
            }
        }
        #endregion

        #region 方法
        /// <summary>撤销分支（成员解不出来时回到 unset）：分支子级与镜像一起清掉。</summary>
        internal void ClearUnionBranch()
        {
            McdocPresenterRegistry.Default.ClearBranch(node);
        }

        /// <summary>
        /// 切换分支的行状态由 UnionNodePresenter 负责（节点不再按类型分派）。
        /// </summary>
        internal void ApplyUnionBranch(McdocTreeNode branchNode)
        {
            McdocPresenterRegistry.Default.ApplyBranch(node, branchNode);
        }

        /// <summary>
        /// 用户切了分支：把文档值转成该分支的形状（标量 ↔ 结构）。
        /// 不做这一步，结构分支上的子字段没有一个合法的落点——编辑会被静静地丢掉
        /// （表现：切到 modifier 支看得见字段，改完保存的却还是 value 支的布尔）。
        /// 形状相同就不动，避免覆盖用户已有数据。
        /// </summary>
        internal void ConvertJsonToSelectedBranch(McdocType previousMember = null, bool replaceWhenUnfit = false)
        {
            List<McdocType> members = node.Type?.Members;
            int index = SelectedUnionMemberIndex();
            if (members is null || index < 0 || index >= members.Count)
            {
                return;
            }
            // 旧类型 = 切走的那个成员（不是 union 声明）：getChange 的四条搬运规则全靠它判"同型"
            McdocJsonValue converted = McdocHelpers.GetChange(members[index],
                previousMember ?? node.DeclaredType ?? node.Type, node.Json);
            if (converted is null)
            {
                return;
            }
            if (node.Json is not null)
            {
                // 形状相同：默认一个字都不动（不替用户改数据）。但**值落不进这一支**时必须转换 ——
                // 否则文档与分支各说一套（[int] 切到 [string] 支，行上一条条"值与类型不符"）。
                if (converted.Kind == node.Json.Kind && !replaceWhenUnfit)
                {
                    return;
                }
                if (replaceWhenUnfit && McdocUnionSwitch.ValueFitsMember(members[index], node.Json, null))
                {
                    return;
                }
            }
            // 顺序与值回写一致：EnsurePath → 改 node.Json → WriteIntoParent（颠倒会把父级 null 写回去）
            McdocCollectionEditor.Default.EnsurePath(node);
            node.Json = converted;
            McdocCollectionEditor.Default.WriteIntoParent(node, converted);
            // 与 misode 一致：onSelect 里就是 makeEdit(getChange(newBranch, oldBranch, node))——
            // 切分支当场把文档整成新分支的形状。文本同步由宿主做（不再触发重建）。
            if (!node.SuppressValueNotifications)
            {
                node.ValueChanged?.Invoke(node);
            }
        }

        /// <summary>
        /// 切支把值写进文档之后，重新派生分支节点与行上的镜像。
        /// 建支那一刻文档里还没有值（分支是用 null JSON 建的），镜像会停在（未设置）；值一落盘必须跟着刷新，
        /// 否则"选了 Enum 支、行上的枚举下拉却显示（未设置）"。
        /// </summary>
        internal void RefreshUnionBranchMirror()
        {
            if (node.Type?.Kind != McdocTypeKind.Union)
            {
                return;
            }
            bool wasSuppressed = node.SuppressValueNotifications;
            node.SuppressValueNotifications = true;   // 这不是用户编辑
            try
            {
                // 结构/列表/any 分支：分支节点有自己的 JSON，派生完再镜像过来。
                // 标量分支（ScalarEditorKind 非空）没有分支子行，镜像落在这个 return 之后的枚举挑选上。
                if (node.ScalarEditorKind is null && SelectedUnionBranchNode is { } branch)
                {
                    if (branch.Json is null && node.Json is not null)
                    {
                        branch.Json = node.Json;
                    }
                    branch.SyncScalarFromJson();
                    node.SelectedEnumOption = branch.SelectedEnumOption;
                    return;
                }
                // bool 分支：切过去时文档里还没有值（分支是用 null 建的），两个按钮都是"没选中"；
                // 值一旦落盘必须回填，否则值通道会把"两个都没选中"当成用户取消选中 →
                // 刚选中的分支立刻被退回（未设置）（现场：attributes 的 bool 条目切不回 Boolean）。
                if (node.ScalarEditorKind == "Bool" && node.Json is { Kind: McdocJsonKind.Boolean } booleanValue)
                {
                    node.SetBoolSilently(booleanValue.BooleanValue);
                    return;
                }
                // 标量分支是镜像到本行的（没有分支子级）：直接按本行的值挑选中项，缺值就回（未设置）
                if (node.EnumOptionList is not { Count: > 0 } options)
                {
                    return;
                }
                string text = node.Json is { Kind: McdocJsonKind.String } value ? value.StringValue : null;
                EnumMember match = text is null
                    ? null
                    : options.FirstOrDefault(option => Convert.ToString(option.Value?.LiteralValue) == text);
                if (match is not null)
                {
                    node.SelectedEnumOption = match;
                }
                else if (node.Json is null)
                {
                    node.SelectedEnumOption = options[0];
                }
            }
            finally
            {
                node.SuppressValueNotifications = wasSuppressed;
            }
        }

        /// <summary>按当前选中的成员名重建分支子树；值不兼容时用 GetChange 尽量保留旧值。</summary>
        private void RebuildUnionBranch(McdocType previousMember)
        {
            List<McdocType> members = node.Type?.Members;
            if (members is null || members.Count == 0 || UnionBranchBuilder is null)
            {
                return;
            }

            int index = SelectedUnionMemberIndex();
            if (index < 0 || index >= members.Count)
            {
                return;
            }
            McdocType member = members[index];

            suppressUnionRebuild = true;
            try
            {
                SelectedUnionMember = member;
                ApplyUnionBranch(UnionBranchBuilder(member, node.Json, previousMember));
            }
            finally
            {
                suppressUnionRebuild = false;
            }
        }

        /// <summary>成员下拉项对应 Type.Members 的下标（Value 里存的就是下标）。</summary>
        private int SelectedUnionMemberIndex()
        {
            object raw = selectedUnionTypeName?.Value?.LiteralValue;
            if (raw is int index)
            {
                return index;
            }
            if (raw is decimal number)
            {
                return (int)number;
            }
            if (raw is string text && int.TryParse(text, out int parsed))
            {
                return parsed;
            }
            return -1;
        }

        /// <summary>重建换了节点实例：把分支草稿搬过去，否则切回原分支只能拿到默认值。</summary>
        internal void AdoptAnyBranchDrafts(McdocUnionBranchController source)
        {
            if (source?.anyBranchDrafts is not { Count: > 0 })
            {
                return;
            }
            anyBranchDrafts ??= new Dictionary<string, McdocJsonValue>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, McdocJsonValue> pair in source.anyBranchDrafts)
            {
                anyBranchDrafts[pair.Key] = pair.Value;
            }
        }

        /// <summary>
        /// 切 any 分支时该落什么值（顺序即优先级）：
        /// ① 现有值在新分支成立 → 原样留（比"是不是对象"更严，list/tuple 连条目一起判）；
        /// ② 现有值是**用户/文档里的真值**（不等于上一支的默认值）→ 先标量互转、再走 getChange 搬运；
        /// ③ 现有值只是上一支的默认壳 → 优先还目标分支的草稿（切走时记下的那一支的值）；
        /// ④ 都没有 → getChange（无搬运规则时它自己就是默认值）/ Resolve 默认值。
        /// 顺序钉死：草稿若排在当前值前面，"刚在别的分支敲的值"会被旧草稿顶掉（现场：String 打 true，切回 Boolean 是 false）。
        /// </summary>
        private McdocJsonValue BranchValue(string previousKey, string nextKey, McdocType nextType)
        {
            McdocJsonValue current = node.Json;
            McdocType previousType = McdocHelpers.AnyTypeOf(previousKey);
            if (current is not null && !string.IsNullOrEmpty(previousKey))
            {
                anyBranchDrafts ??= new Dictionary<string, McdocJsonValue>(StringComparer.Ordinal);
                anyBranchDrafts[previousKey] = current;
            }
            McdocDefaultOptions options = McdocDefaults.Options(node.Runtime);
            McdocJsonValue draft = null;
            bool hasDraft = !string.IsNullOrEmpty(nextKey)
                && anyBranchDrafts is not null
                && anyBranchDrafts.TryGetValue(nextKey, out draft);
            // ① 当前值在新分支成立：原样留（一个字都不改）
            if (current is not null && ValueFitsBranch(nextType, current))
            {
                return current;
            }
            // ② 当前值是"用户/文档里的真值"（不是上一支的默认壳）→ 先转它、再搬它，别被草稿顶掉。
            //    顺序不能反：反了就是"刚在 String 里打 true，切回 Boolean 却是 false"。
            if (current is not null && !IsBranchDefault(previousKey, current))
            {
                if (CoerceScalar(nextType, current) is { } coerced)
                {
                    return coerced;
                }
                if (previousType is not null)
                {
                    return McdocHelpers.GetChange(nextType, previousType, current, options);
                }
            }
            // ③ 当前值只是上一支的默认值（用户没动过）→ 优先用目标分支的草稿，把之前敲的还回去
            if (hasDraft && ValueFitsBranch(nextType, draft))
            {
                return draft;
            }
            // ④ 都没有：getChange（无搬运规则时它自己就是新分支默认值）
            if (current is not null && previousType is not null)
            {
                return McdocHelpers.GetChange(nextType, previousType, current, options);
            }
            return McdocDefaults.Resolve(nextType, node.Runtime);
        }

        /// <summary>
        /// 这个值是不是"上一个分支的默认值"（= 用户没在那一支动过）。
        /// 用来决定切走时"优先转当前值"还是"优先还草稿"：默认壳不该压过用户真正敲过的草稿。
        /// </summary>
        private bool IsBranchDefault(string branchKey, McdocJsonValue value)
        {
            if (value is null || string.IsNullOrEmpty(branchKey))
            {
                return false;
            }
            McdocType type = McdocHelpers.AnyTypeOf(branchKey);
            if (type is null)
            {
                return false;
            }
            McdocJsonValue fallback = McdocDefaults.Resolve(type, node.Runtime);
            return fallback is not null
                && string.Equals(McdocJsonFormatter.Format(fallback), McdocJsonFormatter.Format(value), StringComparison.Ordinal);
        }

        private static bool ValueFitsBranch(McdocType type, McdocJsonValue value)
        {
            return type is not null && value is not null && McdocUnionSwitch.ValueFitsMember(type, value, null);
        }

        /// <summary>
        /// 标量互转：只在"能解析"时返回，不猜（注意会规范化文本形态：`"007"`→`7`、`"1.50"`→`1.5`、
        /// `true`→`1`、`5`→`true`）。
        /// </summary>
        private static McdocJsonValue CoerceScalar(McdocType nextType, McdocJsonValue value)
        {
            if (nextType is null || value is null)
            {
                return null;
            }
            switch (nextType.Kind)
            {
                case McdocTypeKind.Double:
                case McdocTypeKind.Float:
                case McdocTypeKind.Int:
                case McdocTypeKind.Long:
                case McdocTypeKind.Short:
                case McdocTypeKind.Byte:
                    if (value.Kind == McdocJsonKind.Boolean)
                    {
                        return McdocJsonValue.Number(value.BooleanValue ? 1 : 0, true);
                    }
                    if (value.Kind != McdocJsonKind.String)
                    {
                        return null;
                    }
                    return decimal.TryParse(value.StringValue, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out decimal number)
                        ? McdocJsonValue.Number(number, number == decimal.Truncate(number))
                        : null;
                case McdocTypeKind.String:
                    if (value.Kind == McdocJsonKind.Number)
                    {
                        return McdocJsonValue.String(Convert.ToString(value.NumberValue,
                            System.Globalization.CultureInfo.InvariantCulture));
                    }
                    return value.Kind == McdocJsonKind.Boolean
                        ? McdocJsonValue.String(value.BooleanValue ? "true" : "false")
                        : null;
                case McdocTypeKind.Boolean:
                    if (value.Kind == McdocJsonKind.Number)
                    {
                        return McdocJsonValue.Boolean(value.NumberValue != 0m);
                    }
                    return value.Kind == McdocJsonKind.String && bool.TryParse(value.StringValue, out bool flag)
                        ? McdocJsonValue.Boolean(flag)
                        : null;
                default:
                    return null;
            }
        }

        /// <summary>值的形状换了：旧形状的子级一个都不留（残留行既点不动，又违反"键 ↔ 行双射"）。</summary>
        private void ForgetChildren()
        {
            node.Children.Clear();
            node.Items.Clear();
            node.SelectedUnionChildren.Clear();
            node.ChildrenBuilt = false;
        }

        /// <summary>
        /// 可选 any 行的（未设置）哨兵：父级是**建完子节点之后**才写下可选性的（<see cref="McdocTreeNode.IsRequired"/> 默认必选），
        /// 建树期 FillAnyTypeOptions 判"可选"恒为 false —— 候选表里于是没有哨兵，这个键永远清不掉。
        /// 父级定稿后补一次；幂等。
        /// </summary>
        internal void EnsureAnyUnsetOption()
        {
            if (node.IsRequired || AnyTypeOptions is not { Count: > 0 } options)
            {
                return;
            }
            if (McdocUnionSwitch.IsUnsetOption(options[0]))
            {
                return;
            }
            options.Insert(0, new EnumMember
            {
                Name = McdocNodePresenter.UnsetLabel,
                Value = new MetaValue { LiteralValue = -1 }
            });
            // 不在这里预选：json 为 null 的行，FillAnyTypeOptions 建树期就已经把哨兵选好了
            // （那时 IsRequired 还是默认必选，哨兵本来就在候选表里），预选对已有值的行只会把下拉拨回未设置
        }

        /// <summary>建树期直接落选中项（不触发回写）。</summary>
        internal void SetAnyTypeSilently(EnumMember option)
        {
            selectedAnyType = option;
            node.OnPropertyChanged(nameof(McdocTreeNode.SelectedAnyType));
        }

        /// <summary>
        /// 建树期直接落 union 选中项（不触发分支重建）。分支子树必须用"文档里那份 JSON"建，
        /// 走 setter 会经过 GetChange（把值换成默认值），靠同级键的动态索引（[[type]] 之类）就全失效。
        /// </summary>
        internal void SetUnionTypeSilently(EnumMember option)
        {
            selectedUnionTypeName = option;
            node.OnPropertyChanged(nameof(McdocTreeNode.SelectedUnionTypeName));
        }
        #endregion
    }
}
