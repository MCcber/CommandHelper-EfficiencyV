using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using MinecraftLanguageModelLibrary.Data;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>
    /// 行集合：WPF 的 ListCollectionView 拒绝多元素 Add/Remove（"不支持范围操作"），
    /// 所以拼接一律"改集合 + 单次 Reset"。虚拟化下 Reset 只重建可见的几十个容器。
    /// </summary>
    public sealed class McdocRowCollection : ObservableCollection<McdocRow>
    {
        public void SetAll(IReadOnlyList<McdocRow> rows)
        {
            CheckReentrancy();
            foreach (var row in Items) row.Detach();
            Items.Clear();
            foreach (var row in rows) Items.Add(row);
            RaiseReset();
        }

        public void InsertRange(int index, IReadOnlyList<McdocRow> rows)
        {
            if (rows.Count == 0)
            {
                return;
            }
            CheckReentrancy();
            for (var i = 0; i < rows.Count; i++) Items.Insert(index + i, rows[i]);
            RaiseReset();
        }

        public void RemoveRange(int index, int count)
        {
            if (count <= 0)
            {
                return;
            }
            CheckReentrancy();
            for (var i = 0; i < count; i++) Items.RemoveAt(index);
            RaiseReset();
        }

        private void RaiseReset()
        {
            OnPropertyChanged(new PropertyChangedEventArgs("Count"));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    /// <summary>
    /// 一行 = 一个可见节点。视图只认识行：展开/折叠/结构变更都只动行列表，
    /// 不重建容器（misode 的"整体重渲染"在 WPF 里做不动，这里换成行级拼接）。
    /// </summary>
    public sealed class McdocRow : INotifyPropertyChanged
    {
        private readonly McdocRowProjector projector;

        public McdocRow(McdocTreeNode node, int depth, McdocRowProjector project, int index, bool listChild,
            McdocRowKind? kindOverride = null)
        {
            McdocTreeNode.EnsureNumberCommitHook();
            Node = node;
            Depth = depth;
            projector = project;
            Index = index;
            IsListChild = listChild;

            this.kindOverride = kindOverride;
            editorShape = EditorShape();
            node.PropertyChanged += OnNodePropertyChanged;
        }

        public McdocTreeNode Node { get; }
        private McdocNodeHead head;

        #region Property
        /// <summary>
        /// misode 的 Head 是"每次渲染重算"的纯函数；这里缓存，但必须能被刷新
        /// （union 切分支后编辑器种类/分支选项都变了，不刷新就表现为"切换没反应"）。
        /// </summary>
        /// <summary>
        /// union 行不走缓存：分支切换会改 ScalarEditorKind/分支列表，而 Head 是构造时求值的；
        /// 缓存住就会出现"切分支后编辑器不回来"。非 union 行仍按节点缓存（Describe 是纯函数）。
        /// </summary>
        public McdocNodeHead Head
            => Node.Type?.Kind == McdocTypeKind.Union
                ? McdocPresenterRegistry.Default.Describe(Node)
                : head ??= McdocPresenterRegistry.Default.Describe(Node);
        public int Depth { get; }
        public int Index { get; }
        public bool IsListChild { get; }
        #endregion
        #region Field
        private readonly McdocRowKind? kindOverride;

        /// <summary>上一次算 Head 时的形状快照：只用来判"编辑器种类是不是换代了"。</summary>
        private string editorShape;
        #endregion

        #region Property
        /// <summary>
        /// 行的形状跟着 Head 走（union 的 Head 每次重算，切分支后 RowKind 会变）。
        /// 只在构造时定死的话，行拼接复用旧行对象时模板会停在旧形状（"加了键，下一个兄弟模板垮掉"）。
        /// </summary>
        public McdocRowKind Kind => kindOverride ?? Head.RowKind;

        /// <summary>投影层显式指定的形状（More/AddTail 这类伪行）；为空表示跟随 Head。</summary>
        public McdocRowKind? KindOverride => kindOverride;
        #endregion

        #region Field
        /// <summary>
        /// 每层缩进一整个按钮列宽：层距比这更窄时（早先是 16px），子行的 ⊖/展开按钮会压到父行的键格下面，
        /// 层级看着就"塌"成同一层。34 与行模板前两列的 ColumnDefinition 同宽，竖线也落在按钮列中间。
        /// </summary>
        private const double IndentUnit = 34.0;

        /// <summary>键已被占用时的行上提示前缀（重名提交被拒后留在这一行，改名成功后收回）。</summary>
        private const string KeyTakenPrefix = "键已被占用：";
        #endregion

        #region Property
        public Thickness Indent => new(Depth * IndentUnit, 0, 0, 0);

        /// <summary>
        /// 祖先竖线的总宽度：每层占 16px（与 <see cref="Indent"/> 的层宽一致），
        /// 行容器按这个宽度铺一条节距 16px 的竖线画刷，就得到"逐层一条竖线"的效果。
        /// <para>
        /// AddTail / More（列表末尾的 ⊕ 行、"再多显示"行）要**少画最深那一格**：
        /// 那一格竖线在它旁边没有东西可连（它下面就是行尾），看着像根悬空的孤儿线；
        /// 而父级那条一直延伸下来的竖线要留着，否则整条分支在这里突然断掉。
        /// </para>
        /// </summary>
        public double AncestorLineWidth
            => Kind is McdocRowKind.AddTail or McdocRowKind.More
                ? Math.Max(0, Depth - 1) * IndentUnit
                : Depth * IndentUnit;

        /// <summary>
        /// 子级连线的横坐标：下一层竖线在"自己这一格"的右边一格（每格 16px，线在格中 7.5~8.5）。
        /// 父行亲自画"中线 → 行底"这半截，子行那条竖线才像是从父行中线接出来的，而不是凭空从行边界长出来。
        /// </summary>
        public Thickness ChildGuideMargin => new(Depth * IndentUnit + IndentUnit / 2 - 0.5, 0, 0, 0);

        /// <summary>
        /// 子级连线只在"真的展开、且下面确实有子行"时画；折叠态下面什么都没有，不能留半截悬空的线。
        /// AddTail/More 是列表末尾的入口伪行 —— 它们借的是父列表节点的 Node（本身当然"有子级且展开"），
        /// 所以要显式排除，否则最后那行 ⊕ 底下会多出半截线。
        /// </summary>
        public Visibility ChildGuideVisibility
            => Kind is McdocRowKind.AddTail or McdocRowKind.More
                ? Visibility.Hidden
                : (IsExpanded && HasChildren ? Visibility.Visible : Visibility.Hidden);
        public string Label => IsListChild
            ? McdocPresenterRegistry.Default.ChildLabel(Node.Parent, Index)
            : Head.Label;

        /// <summary>展示用标签：动态键/未知字段保持原样，普通字段走 misode 的 formatIdentifier。</summary>
        public string DisplayLabel
        {
            get
            {
                var text = Head.IsRawKey ? Label : McdocHelpers.FormatIdentifier(Label);
                // union 的列表/元组分支以子行形态挂在同名父行下：加后缀区分，避免看着像空壳
                return string.IsNullOrEmpty(Node.UnionBranchKind) ? text : text + "（" + Node.UnionBranchKind + "）";
            }
        }
        public string Tooltip
        {
            get
            {
                var text = string.IsNullOrEmpty(Head.Documentation) ? Node.Key : Head.Documentation;
                if (Head.IsRawKey)
                {
                    text = (text + "（动态键）").Trim();
                }
                if (Head.Diagnostics is { Count: > 0 })
                {
                    text = (text + "\n⚠ " + string.Join("\n⚠ ", Head.Diagnostics)).Trim();
                }
                return text;
            }
        }
        /// <summary>
        /// 展开按钮的判据 = "真的有子节点"：先看已建出来的子级（union 分支 / 列表 / struct 统一走 presenter 的
        /// Children），建过且确实空的就不再猜；只有还没建的懒建节点才按"能装 + 文档里有位置"预测，
        /// 免得可选空字段挂一个点不开的死箭头。
        /// </summary>
        public bool HasChildren
        {
            get
            {
                // 保留区合成容器：没有 JSON、也不参与求值，箭头只看它真的收着几个残留键
                if (Node.IsPreservedGroup)
                {
                    return Node.Children.Count > 0;
                }
                // 文档里没有这个键、也不是必选：只有一行 ⊕，不许有展开按钮（缺省字段不摊开子级）
                if (!Node.IsRequired && Node.Json is null)
                {
                    return false;
                }
                var presenter = McdocPresenterRegistry.Default;
                // 必选却还没有值：这一行没有编辑器、也没有 ⊕，展开是它**唯一**的入口 ——
                // 按声明摊开子字段行（缺值的子行各自挂"缺少必填键"）。
                // 但"能不能摊开"仍要问表现器：union 行只跟**当前选中分支**走，
                // 标量支 / unset 摊开什么都没有，不能挂一个点了没反应的箭头（display.title / description 现场）。
                if (Node.Json is null)
                {
                    return presenter.CanHaveChildren(Node);
                }
                if (presenter.Children(Node).Count > 0)
                {
                    return true;
                }
                // 建过且确实空的节点不再猜"可能能装"，免得留一个点不开的死箭头
                return !Node.ChildrenBuilt && presenter.CanHaveChildren(Node);
            }
        }
        /// <summary>
        /// 没有子级时收起（Collapsed）而不是 Hidden：Hidden 的元素照样参与布局与命中测试，
        /// 每行白留一颗看不见的按钮（用户在视觉树里点名要清的就是这种占位）。
        /// 列宽是固定 34，收起不会让同一层的行左右错位。
        /// </summary>
        public Visibility ExpanderVisibility => HasChildren ? Visibility.Visible : Visibility.Collapsed;
        #endregion

        private bool isOverflowOpen;

        #region Property
        /// <summary>
        /// 行尾溢出菜单（⋮）是否展开。不常用的动作（加一项 / 设默认值 / 上移 / 下移 / 复制 / 删这一项）
        /// 都收在这里：以前它们各自是一颗常驻按钮，哪怕 Visibility 是 Collapsed 也算一个实例 + 一套绑定。
        /// 菜单内容是 DataTemplate，Popup 没展开之前一颗按钮都不会被实例化。
        /// </summary>
        public bool IsOverflowOpen
        {
            get => isOverflowOpen;
            set
            {
                if (isOverflowOpen == value)
                {
                    return;
                }
                isOverflowOpen = value;
                OnPropertyChanged();
            }
        }

        public System.Windows.Input.ICommand ToggleOverflowCommand
            => new McdocCommand(() => IsOverflowOpen = !IsOverflowOpen);

        /// <summary>
        /// 可收动作的颗数：换位是一对（上移 + 下移），算两颗。
        /// 用户口径：只剩一颗时**就地常驻**（"在顶部新增"这种高频动作藏进菜单要多点一次），两颗以上才收进 ⋮。
        /// 两种形态共用同一颗按钮，行内不许留第二颗占位。
        /// </summary>
        private int OverflowActionCount
            => (SetDefaultVisibility == Visibility.Visible ? 1 : 0)
                + (MoveVisibility == Visibility.Visible ? 2 : 0)
                + (DuplicateVisibility == Visibility.Visible ? 1 : 0)
                + (RemoveSelfVisibility == Visibility.Visible ? 1 : 0);

        /// <summary>这一行一项可收的动作都没有时，连按钮都不出现（不留一个点开是空白的菜单）。</summary>
        public Visibility OverflowVisibility
            => OverflowActionCount > 0 ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>两颗以上走菜单；只剩一颗时这颗按钮直接执行那个动作。</summary>
        public bool HasOverflowMenu => OverflowActionCount > 1;

        public System.Windows.Input.ICommand OverflowButtonCommand
            => HasOverflowMenu ? ToggleOverflowCommand : SoleCommand;

        public Geometry OverflowButtonIcon
            => HasOverflowMenu ? RowGeometry("MdocMoreGeometry") : SoleGeometry;

        public string OverflowButtonToolTip => HasOverflowMenu ? "更多动作" : SoleLabel;

        /// <summary>只剩一颗时的那个动作，顺序与菜单项一致。</summary>
        private System.Windows.Input.ICommand SoleCommand
            => SetDefaultVisibility == Visibility.Visible ? SetDefaultCommand
                : DuplicateVisibility == Visibility.Visible ? DuplicateCommand
                : RemoveSelfVisibility == Visibility.Visible ? RemoveSelfCommand
                : null;

        private string SoleLabel
            => SetDefaultVisibility == Visibility.Visible ? "设默认值"
                : DuplicateVisibility == Visibility.Visible ? "复制这一项"
                : RemoveSelfVisibility == Visibility.Visible ? "删除这一项"
                : null;

        private Geometry SoleGeometry
            => SetDefaultVisibility == Visibility.Visible
                ? RowGeometry("TreeNodePlusGeometry")
                : DuplicateVisibility == Visibility.Visible ? RowGeometry("MdocDuplicateGeometry")
                : RemoveSelfVisibility == Visibility.Visible ? RowGeometry("TreeNodeMinusGeometry")
                : null;
        #endregion

        #region 方法
        private static Geometry RowGeometry(string key) => Application.Current?.TryFindResource(key) as Geometry;

        /// <summary>菜单项：先收起菜单再执行原命令，菜单不会停在行上挡着看结果。</summary>
        private System.Windows.Input.ICommand Overflow(System.Windows.Input.ICommand command)
            => new McdocCommand(() =>
            {
                IsOverflowOpen = false;
                if (command?.CanExecute(null) == true)
                {
                    command.Execute(null);
                }
            });
        #endregion

        #region Property
        public System.Windows.Input.ICommand OverflowSetDefaultCommand => Overflow(SetDefaultCommand);
        public System.Windows.Input.ICommand OverflowMoveUpCommand => Overflow(MoveUpCommand);
        public System.Windows.Input.ICommand OverflowMoveDownCommand => Overflow(MoveDownCommand);
        public System.Windows.Input.ICommand OverflowDuplicateCommand => Overflow(DuplicateCommand);
        public System.Windows.Input.ICommand OverflowRemoveSelfCommand => Overflow(RemoveSelfCommand);

        /// <summary>
        /// 名称底色板只给"字段名"用：新键输入行（占位行）那一格显示的是"要新建的键"，旁边就是键输入框，
        /// 再套一层圆角底板既没意义、又把可编辑的格式和只读的字段名混成一种样子。
        /// </summary>
        public Visibility KeyPlateVisibility
            => Kind == McdocRowKind.Placeholder ? Visibility.Collapsed : Visibility.Visible;

        /// <summary>
        /// 名称底板要跨几列：**没有编辑器**的行（结构/容器字段）右边那一列是空的（只占 2px 错误框），
        /// 不跨过去的话底板右沿到最近那颗按钮之间会白出 10px，看着像"没接上"。
        /// 跨列之后底板的右沿正好落在动作列开头。
        /// </summary>
        public int KeyPlateColumnSpan
            => Head.EditorKind == McdocEditorKind.None ? 2 : 1;

        /// <summary>
        /// 动作组左边那 4px 间距：前面有编辑器时是"编辑器 ↔ 按钮"的间隔；
        /// 前面什么都没有（无编辑器的行）时不留，否则底板的右沿仍旧接不上按钮。
        /// </summary>
        public Thickness ActionGroupMargin
            => Head.EditorKind == McdocEditorKind.None ? new Thickness(0) : new Thickness(4, 0, 0, 0);

        /// <summary>展开/折叠：行内模板按钮绑这个（控件自身不该带选中态逻辑）。</summary>
        public System.Windows.Input.ICommand ToggleExpandedCommand
            => new McdocCommand(() => IsExpanded = !IsExpanded);

        public bool IsExpanded
        {
            get => Node.IsExpanded;
            set
            {
                if (Node.IsExpanded == value)
                {
                    return;
                }
                Node.IsExpanded = value;
                McdocExpandState.Set(Node.JsonPath, value);
                OnPropertyChanged();
                // 子级连线的可见性跟着折叠态走（半截线不能留在折叠的父行下面）
                OnPropertyChanged(nameof(ChildGuideVisibility));
                projector?.SpliceExpansion(this);
            }
        }

        /// <summary>列表行判据只认声明（presenter 的 IsListLikeFor），不走 registry 里 UnionListLike 镜像兜底的那条路。</summary>
        public bool IsListLike => McdocPresenterRegistry.Default.For(Node)?.IsListLikeFor(Node) == true;

        /// <summary>列表行才显示 ⊕/⊖（misode 的 ListHead）；具体能不能加由 head 的能力位决定（tuple/定长两侧都 false）。</summary>
        public Visibility ListButtonsVisibility
            => IsListLike && (Head.CanAddTop || Head.CanAddBottom) ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>条目删除优先用 map 条目的命令，其次用字段移除（unset）。</summary>
        /// <summary>是否启用延迟实化（false 时所有行一开始就用真编辑器，便于对照测量）。</summary>
        /// <summary>默认关闭：实测摘要行更矮 → 视口物化更多容器，首屏反而更慢（668 vs 481 ms）。</summary>
        public static bool DeferEditors { get; set; } = false;
        #endregion

        private bool isEditorActive = !DeferEditors;

        #region Property
        /// <summary>行内编辑器是否已"实化"：未激活时只显示只读摘要，避免每行都造一套 Vector 控件。</summary>
        public bool IsEditorActive
        {
            get => isEditorActive;
            private set
            {
                if (isEditorActive == value)
                {
                    return;
                }
                isEditorActive = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(EditorContent));
            }
        }

        /// <summary>ContentControl 的内容：未激活传行本身（选择只读摘要模板），激活后传节点（真编辑器）。</summary>
        public object EditorContent
            => !IsEditorActive || Kind == McdocRowKind.Placeholder ? (object)this : Node;
        #endregion

        public void ActivateEditor() => IsEditorActive = true;

        #region Property
        /// <summary>只读摘要的文本（未激活时显示）。</summary>
        public string PreviewText
        {
            get
            {
                var value = Node.Value;
                if (value is not null)
                {
                    return Convert.ToString(value);
                }
                if (Node.Json is null)
                {
                    return "";
                }
                return Node.Json.Kind switch
                {
                    McdocJsonKind.String => Node.Json.StringValue,
                    McdocJsonKind.Number => Node.Json.NumberValue.ToString(),
                    McdocJsonKind.Boolean => Node.Json.BooleanValue ? "true" : "false",
                    _ => "",
                };
            }
        }

        public bool IsInlineTuple => Head.IsInlineTuple;

        /// <summary>任意 JSON 的推断类型提示（misode selectAnyType）。</summary>
        public string TypeHint => Head.TypeHint;

        public string Category => Head.Category;

        /// <summary>
        /// 行尾角标：诊断 / 颜色（error 压制 warning 之后还有内容才显示）。
        /// 版本更迭后遗留的键不在这里挂第二颗"!"：它行首已经有专门的黄色感叹号。
        /// </summary>
        public Visibility DiagnosticBadgeVisibility
            => !Node.IsUnknownField && Diagnostics.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// 版本更迭后遗留的键（schema 里没有这个键）：行首永远给删除入口 ——
        /// 键还在文档里就删键；换版本时已经被清掉了，就删这一行（幽灵行不该点不掉）。
        /// </summary>
        public Visibility UnknownDeleteVisibility
            => (Node.IsUnknownField || IsGhostRow) && Node.Parent is not null
                ? Visibility.Visible
                : Visibility.Collapsed;

        /// <summary>
        /// 幽灵行：行上还挂着值，文档里那个键已经没了（切 union 剪键 / 右侧删键之后投影没跟上）。
        /// 这类行四个删除出口全都不成立（节点的 Json 还在、键不在文档里），没有这条判据就是
        /// "文档里没有、行上却点不掉" —— 现场：切分支后残留的那一行怎么都删不掉。
        /// </summary>
        public bool IsGhostRow
            => !Node.IsUnknownField && Node.Json is not null && Node.Parent is not null
               && !string.IsNullOrEmpty(Node.FieldName)
               && Node.Parent.Json is { Kind: McdocJsonKind.Object } parent
               && parent.Get(Node.FieldName) is null;

        /// <summary>
        /// 遗留键的删除入口。三种现场分开走：
        /// ① 键还在活文档里 → 由文档按路径解析活父容器后删键（缓存父级可能已经换代）；
        /// ② 键已经不在文档里（幽灵行） → 从**活父级**摘掉这一行；
        /// ③ 父容器实例已换代/找不到 → 请求宿主整篇重载，别在旧壳上做无效手术。
        /// 都不能走"父级重建"：那会按 JSON 重亲子级，把同一父级下其它幽灵行一起清走。
        /// </summary>
        public System.Windows.Input.ICommand UnknownDeleteCommand => new McdocCommand(() =>
        {
            var document = projector?.Document;
            McdocTreeNode liveParent = null;
            var outcome = document is null
                ? LegacyDeleteOutcome.NotFound
                : document.TryRemoveLegacyOrGhost(Node, out liveParent);
            McdocWriteTrace.Trace("unknown-delete", "path=" + (Node.JsonPath ?? "?")
                + " outcome=" + outcome
                + " removeField=" + (Node.RemoveFieldCommand?.CanExecute(null) == true)
                + " field=" + (Node.FieldName ?? "<空>")
                + " liveParent=" + (liveParent?.JsonPath ?? "<null>"));
            if (outcome == LegacyDeleteOutcome.Notified && liveParent is not null)
            {
                // 活父级是当前这一代：走正常结构刷新（投影/诊断/文本都由管线收口）
                (liveParent.StructureChanged ?? document.NodeStructureChanged)?.Invoke(liveParent);
                return;
            }
            if (outcome == LegacyDeleteOutcome.NeedsReload)
            {
                if (projector?.RequestReload is { } reload)
                {
                    reload();
                    return;
                }
            }
            // 没有 document 的旧测试/兜底：保持原有两条路（键还在 → RemoveField；键没了 → 只摘行）
            if (Node.RemoveFieldCommand?.CanExecute(null) == true)
            {
                Node.RemoveFieldCommand.Execute(null);
                return;
            }
            var parent = Node.Parent;
            if (parent is null)
            {
                return;
            }
            parent.Children.Remove(Node);
            parent.Items.Remove(Node);
            parent.SelectedUnionChildren.Remove(Node);
            // 只重拼"父行自己的子树"（RefreshAround 会去刷父行的父级，这里刷不到）
            if (projector?.Find(parent) is { } parentRow)
            {
                projector.SpliceSubtree(parentRow);
            }
        });

        /// <summary>
        /// 行尾的黄色感叹号：当前版本不存在该节点（管线不解析、不渲染它的子级）。
        /// 载入时就存在的版本外键（<see cref="McdocTreeNode.IsQuietUnknown"/>）不挂牌 ——
        /// 打开一份老文档满屏黄点不是诊断，是噪音；用户自己切分支切掉的才挂牌。
        /// </summary>
        public Visibility UnknownBadgeVisibility
            => Node.IsUnknownField && !Node.IsQuietUnknown ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ColorBadgeVisibility => Head.IsColorPicker || Head.IsColorEnum ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// 行尾最右的红色感叹号：必填字段还没有值（null / 空数组）。
        /// 空串**算有值**（用户明确口径：空字符串也是值，不起牌）。
        /// 与上面那颗黄色感叹号不是一回事：那颗讲这个键在当前版本不存在，这颗讲这个必填项还空着。
        /// </summary>
        public Visibility RequiredBadgeVisibility
            => Node is { IsRequired: true } && IsValueEmpty() ? Visibility.Visible : Visibility.Collapsed;
        #endregion

        private bool IsValueEmpty()
        {
            var json = Node.Json;
            if (json is null)
            {
                return true;
            }
            return json.Kind switch
            {
                McdocJsonKind.Array => (json.Items?.Count ?? 0) == 0,
                _ => false,
            };
        }

        #region Property
        /// <summary>ToolTip 摘要：不截断（弹层里也要看全部）。</summary>
        public string DiagnosticSummary => Diagnostics.Count > 0 ? string.Join("\n", Diagnostics) : "";

        /// <summary>Ctrl+点击展开按钮：整棵子树展开/折叠（misode 的 expand_all / collapse_all）。</summary>
        public System.Windows.Input.ICommand ExpandAllCommand => new McdocCommand(() =>
        {
            McdocExpandState.SetAll(true);
            SetExpandedDeep(true);
        });

        public System.Windows.Input.ICommand CollapseAllCommand => new McdocCommand(() =>
        {
            McdocExpandState.SetAll(false);
            SetExpandedDeep(false);
        });
        #endregion

        private void SetExpandedDeep(bool expanded)
        {
            void Walk(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                node.IsExpanded = expanded;
                node.EnsureChildren();
                // 摊开子级会改集合（RefreshChildren 的 Clear、结构通知的重建）：先快照再走
                foreach (var child in McdocPresenterRegistry.Default.Children(node).ToArray()) Walk(child);
            }
            Walk(Node);
            projector?.SpliceSubtree(this);
        }

        /// <summary>颜色字段：用"色块 + 十六进制 + 随机"编辑器。</summary>
        public bool IsColor => Head.ColorKind is "hex_rgb" or "named" or "composite_rgb" or "composite_argb" or "dec_rgb";

        private static readonly Dictionary<string, Color> NamedColors = new(StringComparer.OrdinalIgnoreCase)
        {
            ["white"] = Color.FromRgb(0xF9, 0xFF, 0xFE), ["orange"] = Color.FromRgb(0xF9, 0x80, 0x1D),
            ["magenta"] = Color.FromRgb(0xC7, 0x4E, 0xBD), ["light_blue"] = Color.FromRgb(0x3A, 0xB3, 0xDA),
            ["yellow"] = Color.FromRgb(0xFE, 0xD8, 0x3D), ["lime"] = Color.FromRgb(0x80, 0xC7, 0x19),
            ["pink"] = Color.FromRgb(0xF3, 0x8D, 0xAA), ["gray"] = Color.FromRgb(0x47, 0x4F, 0x52),
            ["light_gray"] = Color.FromRgb(0x9D, 0x9D, 0x97), ["cyan"] = Color.FromRgb(0x16, 0x9C, 0x9C),
            ["purple"] = Color.FromRgb(0x89, 0x32, 0xB2), ["blue"] = Color.FromRgb(0x3C, 0x44, 0xAA),
            ["brown"] = Color.FromRgb(0x83, 0x54, 0x32), ["green"] = Color.FromRgb(0x5E, 0x7C, 0x16),
            ["red"] = Color.FromRgb(0xB0, 0x2E, 0x26), ["black"] = Color.FromRgb(0x1D, 0x1D, 0x21),
        };

        /// <summary>
        /// 色块与提示里的当前颜色原文：hex/命名色先取 Node.Value；命名色枚举行的 Value 可能为空，
        /// 依次回落到选中的枚举值与 JSON 字符串，保证枚举颜色行也能显示当前颜色。
        /// </summary>
        public string ColorSwatchTooltip
        {
            get
            {
                var text = Convert.ToString(Node.Value)?.Trim();
                if (string.IsNullOrEmpty(text) && Node.SelectedEnumOption is { } selected)
                {
                    text = Convert.ToString(selected.Value?.LiteralValue ?? selected.Name)?.Trim();
                }
                if (string.IsNullOrEmpty(text) && Node.Json?.Kind == McdocJsonKind.String)
                {
                    text = Node.Json.StringValue?.Trim();
                }
                return text ?? "";
            }
        }

        /// <summary>色块用：hex 直接解析，named 查 16 色表，dec_rgb 由整数拆 RGB；composite_* 给中性灰。</summary>
        public Brush ColorSwatchBrush
        {
            get
            {
                var text = ColorSwatchTooltip;
                if (string.IsNullOrEmpty(text))
                {
                    return Brushes.Transparent;
                }
                if (text.StartsWith("#", StringComparison.Ordinal))
                {
                    return ParseHex(text);
                }
                if (NamedColors.TryGetValue(text, out var named))
                {
                    return new SolidColorBrush(named);
                }
                if (Head.ColorKind == "dec_rgb" && int.TryParse(text, out var packed))
                {
                    return new SolidColorBrush(Color.FromRgb((byte)((packed >> 16) & 0xFF), (byte)((packed >> 8) & 0xFF), (byte)(packed & 0xFF)));
                }
                if (Head.ColorKind is "composite_rgb" or "composite_argb")
                {
                    return new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
                }
                return Brushes.Transparent;
            }
        }

        private static Brush ParseHex(string text)
        {
            try
            {
                return (Brush)new BrushConverter().ConvertFromString(text);
            }
            catch
            {
                return Brushes.Transparent;
            }
        }

        #region Property
        public Brush ColorBrush
        {
            get
            {
                var text = Convert.ToString(Node.Value)?.Trim();
                if (string.IsNullOrEmpty(text) || !text.StartsWith("#", StringComparison.Ordinal))
                {
                    return Brushes.Transparent;
                }
                try
                {
                    return (Brush)new BrushConverter().ConvertFromString(text);
                }
                catch
                {
                    return Brushes.Transparent;
                }
            }
        }

        public System.Windows.Input.ICommand RandomColorCommand => new McdocCommand(() =>
        {
            var random = new Random();
            var hex = "#" + random.Next(0, 0x1000000).ToString("X6");
            Node.Value = hex;
        });

        /// <summary>More 行：还有多少项没展示。</summary>
        public int MoreRemaining => Math.Max(0, McdocPresenterRegistry.Default.Children(Node).Count - Node.ItemsShown);
        public string MoreLabel => "还有 " + MoreRemaining + " 项";
        #endregion
        // 同样是"读一次就造一个"的死角：WPF 的可用性重问会把 getter 叫很多次
        private System.Windows.Input.ICommand showMoreCommand;
        public System.Windows.Input.ICommand ShowMoreCommand => showMoreCommand ??= new McdocCommand(() =>
        {
            Node.ItemsShown += Math.Max(1, McdocRowProjector.PageSize);
            projector?.SpliceSubtree(OwnerRow());
        });
        private System.Windows.Input.ICommand showAllCommandRow;
        public System.Windows.Input.ICommand ShowAllCommandRow => showAllCommandRow ??= new McdocCommand(() =>
        {
            Node.ItemsShown = int.MaxValue;
            projector?.SpliceSubtree(OwnerRow());
        });
        /// <summary>More 行对应的"列表行"：重投影要落在它身上（深度才对）。</summary>
        private McdocRow OwnerRow()
            => projector?.Rows.FirstOrDefault(row => ReferenceEquals(row.Node, Node) && row.Kind != McdocRowKind.More) ?? this;

        #region Property
        public IReadOnlyList<McdocTreeNode> Items => Node.Items;

        public System.Windows.Input.ICommand AddBottomCommand => Node.AddItemCommand;
        public System.Windows.Input.ICommand AddTopCommand => Node.AddItemTopCommand;
        public System.Windows.Input.ICommand SetDefaultCommand
        {
            get
            {
                if (setDefaultCommand is not null)
                {
                    return setDefaultCommand;
                }
                return setDefaultCommand = new McdocCommand(() =>
                {
                    var command = Node.SetDefaultCommand;
                    // 结构通知可能被管线延后/局部刷新覆盖不到：命令执行后至少把这一行的 Head 重算，
                    // 保证 Properties 从“添加”立刻变成“删除”（否则按钮可见但命令已不可用）。
                    if (command?.CanExecute(null) == true)
                    {
                        command.Execute(null);
                    }
                    RefreshHead();
                    // SetDefault 是结构手势：WPF 行容器在局部 Splice 后可能仍复用旧 Head
                    // （现场：子结构已出现，Properties 的 ⊕ 还停在"添加且不可用"，改一次子值才恢复）。
                    // 这里做一次结构对账，让新 Head/按钮从当前文档重新生成。
                    if (projector?.Document is { } document)
                    {
                        projector.Reset(document.ProjectionRoots);
                    }
                    McdocWriteTrace.Trace("row-set-default", "path=" + (Node.JsonPath ?? "?")
                        + " json=" + (Node.Json?.Kind.ToString() ?? "<null>")
                        + " clear=" + ClearVisibility + " add=" + SetDefaultVisibility);
                }, () => Node.SetDefaultCommand?.CanExecute(null) == true);
            }
        }
        #endregion
        private System.Windows.Input.ICommand setDefaultCommand;
        #region Property
        public System.Windows.Input.ICommand RemoveSelfCommand => Node.RemoveSelfCommand;
        public System.Windows.Input.ICommand MoveUpCommand => Node.MoveUpCommand;
        public System.Windows.Input.ICommand MoveDownCommand => Node.MoveDownCommand;
        /// <summary>列表/tuple 子行的"复制这一项"（Node.DuplicateCommand → DuplicateItem）。
        /// 模板绑的就是这个名字：少这个属性时按钮可见但 Command 为 null，点了什么也不发生（绑错属性不抛异常）。</summary>
        public System.Windows.Input.ICommand DuplicateCommand => Node.DuplicateCommand;

        public Visibility ListAddVisibility => Head.CanAddBottom ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ListAddTopVisibility => Head.CanAddTop ? Visibility.Visible : Visibility.Collapsed;
        /// <summary>可选且文档里还没有这个键：只给一个 ⊕（添加）。</summary>
        public Visibility SetDefaultVisibility => Head.CanSetDefault ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// 可选且已经有值、且编辑器**自己清不空**（容器 / 颜色选择器 / Raw）：给「清空」把键从文档里去掉。
        /// 能靠编辑器清空的（文本框 / 数字 / 布尔 / 枚举下拉的（未设置）/ union 分支下拉）不再出行尾按钮 ——
        /// 可选字段的 unset 只有一条出口，行上不留第二个删除入口。
        /// </summary>
        public Visibility ClearVisibility
            => !Node.IsRequired && !Node.IsUnknownField && Node.Json is not null
               // map 条目与列表项各有自己的删除入口（RemoveEntry / ⊖）：行上不许再出现第二个
               // （README §三：可选字段的 unset 只有一条出口）。现场：加出来的 map 条目同时显示
               // "删除条目"和"清空"两把垃圾桶。
               && !Node.IsMapEntry && !IsListChild
               && !McdocNodePresenter.HasSelfClearGesture(Node)
                ? Visibility.Visible
                : Visibility.Collapsed;

        public System.Windows.Input.ICommand ClearCommand => Node.RemoveFieldCommand;
        /// <summary>
        /// 列表项的 ▲▼⊖ 只在**真正的元素行**上出现：More / AddTail 行也是 listChild，
        /// 它们的 Command 全挂在列表节点上（null），渲染出来就是"看得见、点了什么都不发生"的四颗空按钮。
        /// </summary>
        public Visibility ItemActionsVisibility
            => IsListChild && Kind is not (McdocRowKind.More or McdocRowKind.AddTail)
                ? Visibility.Visible
                : Visibility.Collapsed;

        public System.Windows.Input.ICommand RemoveEntryCommand => Node.RemoveEntryCommand;

        /// <summary>动态键条目（map 里的已有键）删除。</summary>
        /// <summary>
        /// map 条目行的删除入口：与"可选字段清空"不是一回事，放在**行首**（行尾那格留给加入/重命名）。
        /// 值被（未设置）清掉后键已经不在文档里、这一行还在 —— 那时点它就是摘掉这一行。
        /// </summary>
        public Visibility RemoveEntryVisibility
            => Node.IsMapEntry && Node.Parent is not null ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>misode ListBody 尾部的 add_bottom：一条"追加"行。</summary>
        public System.Windows.Input.ICommand AddTailCommand => Node.AddItemCommand;
        public Visibility AddTailVisibility => Head.CanAddBottom ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>misode ErrorIndicator：点开看诊断明细。</summary>
        public System.Windows.Input.ICommand ToggleDiagnosticsCommand
            => new McdocCommand(() => IsDiagnosticsOpen = !IsDiagnosticsOpen);
        #endregion

        private bool isDiagnosticsOpen;
        #region Property
        public bool IsDiagnosticsOpen
        {
            get => isDiagnosticsOpen;
            set
            {
                if (isDiagnosticsOpen == value)
                {
                    return;
                }
                isDiagnosticsOpen = value;
                OnPropertyChanged();
            }
        }

        /// <summary>misode Key 的 doc 面板：点标签打开。</summary>
        public System.Windows.Input.ICommand ToggleDocCommand
            => new McdocCommand(() => IsDocOpen = !IsDocOpen, () => HasDocumentation);
        #endregion

        private bool isDocOpen;
        #region Property
        public bool IsDocOpen
        {
            get => isDocOpen;
            set
            {
                if (isDocOpen == value)
                {
                    return;
                }
                isDocOpen = value;
                OnPropertyChanged();
            }
        }

        public bool HasDocumentation => !string.IsNullOrEmpty(Head.Documentation);
        public string Documentation => Head.Documentation ?? "";

        /// <summary>
        /// 展示用诊断（misode ErrorIndicator 的规则，McdocRenderer.tsx:1250-1282）：
        /// 1) 有 error 就只留 error（warning 被压制）；2) 必填缺键的空壳行不挂标记；
        /// 3) 条目不截断（弹层要显示全部）；4) 去掉 "(rule: xxx)" 后缀。
        /// 规则本体（哪条算 error）由求值层产出，这里只按消息前缀区分。
        /// </summary>
        public IReadOnlyList<string> Diagnostics
        {
            get
            {
                var raw = Head.Diagnostics;
                if (raw is null || raw.Count == 0)
                {
                    return [];
                }
                if (IsMissingKeyShell())
                {
                    return [];
                }
                var errors = new List<string>();
                var warnings = new List<string>();
                foreach (var text in raw)
                {
                    if (string.IsNullOrEmpty(text))
                    {
                        continue;
                    }
                    var line = StripRuleSuffix(text);
                    if (IsErrorLine(text))
                    {
                        errors.Add(line);
                    }
                    else
                    {
                        warnings.Add(line);
                    }
                }
                return errors.Count > 0 ? errors : warnings;
            }
        }
        #endregion

        #region 方法
        /// <summary>必填缺键的空壳行：唯一的诊断就是"缺少必填键"，且这一行本身没有值（misode 不挂 ! 标记）。</summary>
        private bool IsMissingKeyShell()
        {
            if (Node.Json is not null)
            {
                return false;
            }
            var raw = Head.Diagnostics;
            if (raw is null || raw.Count == 0)
            {
                return false;
            }
            foreach (var text in raw)
            {
                if (text is null || !text.StartsWith("缺少必填键", StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>求值层的 error 级消息前缀（warning：未声明键 / 列表长度 / 属性取值域）。</summary>
        private static bool IsErrorLine(string text)
            => text is not null && (text.StartsWith("缺少必填键", StringComparison.Ordinal)
                || text.StartsWith("未解析的类型引用", StringComparison.Ordinal)
                || text.StartsWith("值与类型不符", StringComparison.Ordinal)
                || text.StartsWith("必选字段", StringComparison.Ordinal));

        /// <summary>去掉 misode 会 strip 的 "(rule: xxx)" 后缀。</summary>
        private static string StripRuleSuffix(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? "";
            }
            var start = text.LastIndexOf("(rule:", StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return text;
            }
            var close = text.IndexOf(')', start);
            if (close < 0)
            {
                return text;
            }
            return (text.Substring(0, start) + text.Substring(close + 1)).Trim();
        }
        #endregion

        #region Property
        /// <summary>
        /// misode ItemIdPreview：有真实纹理就画图（McdocItemTextures 从 Resource/Textures/item 取），
        /// 没有就用"确定性瓷砖"（id 的稳定 hash → 色相 + 首字母），ToolTip 仍是完整 id。
        /// </summary>
        public bool ShowItemPreview => Head.IsIconSelect;
        public string ItemId => Convert.ToString(Node.Value) ?? "";
        public System.Windows.Media.ImageSource ItemTexture => ShowItemPreview ? McdocItemTextures.Get(ItemId) : null;
        public Visibility ItemImageVisibility => ItemTexture is not null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ItemTileVisibility => ItemTexture is null ? Visibility.Visible : Visibility.Collapsed;
        public Brush ItemTileBrush => new SolidColorBrush(McdocItemTextures.TileColor(ItemId));
        public string ItemPreviewText => McdocItemTextures.TileText(ItemId);

        /// <summary>misode Errors：错误红 / 警告琥珀（缺必填键算错误）。</summary>
        public Brush ErrorBrush
            => Head.Diagnostics is { Count: > 0 } diagnostics
                && diagnostics.Any(text => text is not null && text.StartsWith("缺少必填键", StringComparison.Ordinal))
                ? new SolidColorBrush(Color.FromRgb(0xD9, 0x53, 0x4F))
                : new SolidColorBrush(Color.FromRgb(0xF0, 0xAD, 0x4E));

        /// <summary>misode .node-error ~ input：有诊断时编辑器外框用错误色，否则透明。</summary>
        public Brush ErrorBorderBrush
            => Head.Diagnostics is { Count: > 0 } ? ErrorBrush : Brushes.Transparent;

        /// <summary>
        /// 可输入下拉（misode 的 &lt;input list=datalist&gt;，白名单外 #[id]）的手输值：
        /// 写回只有一条出口 —— Node.Value → ValueChanged → McdocCollectionEditor.ApplyNodeValue。
        /// 不往 SelectedItem 里塞候选外的值（那会被"稳定实例"限制弹回空白）。
        /// </summary>
        public string CustomSelectText
        {
            get => Convert.ToString(Node.Value) ?? "";
            set
            {
                var text = value ?? "";
                if (string.Equals(Convert.ToString(Node.Value) ?? "", text, StringComparison.Ordinal))
                {
                    return;
                }
                if (text.Length == 0)
                {
                    // 空串 = unset：可选字段直接把键删掉（misode 的 unset 语义），必选字段就写空串
                    Node.Value = "";
                    if (!Node.IsRequired && Node.RemoveFieldCommand?.CanExecute(null) == true)
                    {
                        Node.RemoveFieldCommand.Execute(null);
                    }
                    OnPropertyChanged();
                    return;
                }
                Node.Value = text;
                OnPropertyChanged();
            }
        }

        public Visibility DuplicateVisibility
            => Node.DuplicateCommand?.CanExecute(null) == true ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// ▲▼ 的可见性：定长容器（元组 / #[length=N]）里换位就是改坏形状，整排收起来；
        /// 真列表里仍然常显，只是首/末项那颗由命令 CanExecute 置灰。
        /// </summary>
        public Visibility MoveVisibility
            => ItemActionsVisibility == Visibility.Visible
                && !McdocCollectionEditor.Default.IsFixedContainer(Node.Parent)
                ? Visibility.Visible
                : Visibility.Collapsed;

        /// <summary>列表/tuple 子行的"删掉这一项"（Node.RemoveSelfCommand → RemoveItemAt）。</summary>
        public Visibility RemoveSelfVisibility
        {
            get
            {
                if (ItemActionsVisibility != Visibility.Visible)
                {
                    return Visibility.Collapsed;
                }
                // 定长容器里删一项就是改长度：直接收起来，不必走下面那条"命令说不能"的日志
                if (McdocCollectionEditor.Default.IsFixedContainer(Node.Parent))
                {
                    return Visibility.Collapsed;
                }
                if (Node.RemoveSelfCommand?.CanExecute(null) == true)
                {
                    return Visibility.Visible;
                }
                // 是列表子行、文档里也有值，却拿不到删除命令：这排按钮上一轮就是这么永久塌掉的。
                // 让它自己进日志（只在 trace 打开时写），用户点一次即可由 --check-trace 判定。
                if (Node.Json is not null)
                {
                    McdocWriteTrace.Trace("self-delete-hidden", "path=" + (Node.JsonPath ?? "?")
                        + " isListChild=" + IsListChild + " command=" + (Node.RemoveSelfCommand is null ? "<null>" : "cannot"));
                }
                return Visibility.Collapsed;
            }
        }

        public Visibility DiagnosticsVisibility => DiagnosticBadgeVisibility;

        public IReadOnlyList<EnumMember> UnionOptions => Head.BranchOptions;

        public EnumMember SelectedUnionOption
        {
            get
            {
                // 必须回「候选列表里的那一个实例」：ItemsSource 是 Head.BranchOptions，
                // 每次投影都是新对象，直接返回节点上那个旧实例会让下拉找不到选中项，
                // 于是把自己的值再推回 setter（同一支、不同对象）→ 又切一次分支 → JSON 抖动。
                var current = Node.SelectedUnionTypeName;
                foreach (var option in UnionOptions)
                {
                    if (McdocUnionSwitch.IsSameOption(option, current))
                    {
                        return option;
                    }
                }
                return current;
            }
            set
            {
                // 分支切换的节点级语义收在 McdocUnionSwitch（unset / 同支 / 展开 / getChange 改写文档）
                if (!McdocUnionSwitch.SwitchTo(Node, value))
                {
                    return;
                }
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsExpanded));
                // 先让 Head 跟上新分支，再整行重建：ContentControl 只有换内容才会重新选编辑器模板
                RefreshHead();
                if (projector is not null)
                {
                    projector.ReplaceRow(this);
                }
                NotifyLayout();
            }
        }
        #endregion

        private bool renamingKey;

        #region Property
        /// <summary>
        /// 键编辑框只给"新键占位"行；条目行的键已经是文档里的真实键，
        /// 常驻文本框既没用又会把键名盖成空白。要改名就点行上的「重命名」显式进入编辑。
        /// </summary>
        public bool IsRenamingKey
        {
            get => renamingKey;
            set
            {
                if (renamingKey == value)
                {
                    return;
                }
                renamingKey = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(KeyTextVisibility));
                OnPropertyChanged(nameof(KeyLabelVisibility));
                OnPropertyChanged(nameof(AddEntryVisibility));
            }
        }

        public Visibility KeyTextVisibility
            => !Node.UseKeySelect && (IsRenamingKey || (Node.IsDynamicKey && !Node.IsMapEntry))
                ? Visibility.Visible
                : Visibility.Collapsed;

        /// <summary>键以只读标签显示（条目行）：键编辑框与候选下拉都收起时必须有东西顶上去，否则整行没有键名。</summary>
        public Visibility KeyLabelVisibility
            => KeyTextVisibility == Visibility.Visible || KeyComboVisibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;

        /// <summary>"加入"按钮只在需要提交键时才有意义：新键占位行，或条目行正在重命名。</summary>
        public Visibility AddEntryVisibility
            => !Node.IsMapEntry || IsRenamingKey ? Visibility.Visible : Visibility.Collapsed;

        public System.Windows.Input.ICommand RenameKeyCommand => new McdocCommand(() => IsRenamingKey = true);



        /// <summary>
        /// 改名入口只给"自由键"的条目行（<see cref="McdocTreeNode.UseKeySelect"/> 为假：键是随便起的名字，例如
        /// item_type 页加出来的 my_tag）。有候选表的键不再挂铅笔：下拉常显，选中另一个成员即改名 ——
        /// 铅笔和下位下拉摆在同一格里，等于给同一件事两个入口（用户原话「不应该出现铅笔按钮」）。
        /// </summary>
        public Visibility RenameVisibility
            => Node.IsMapEntry && !Node.UseKeySelect ? Visibility.Visible : Visibility.Collapsed;
        /// <summary>
        /// 条目行（映射里已经有键的那种）的键已经落进文档，再摆候选下拉只是给"换键"多开一个入口 ——
        /// 一律按普通字段的只读键名标签走（用户要求：这种地方不要下拉框，直接写 FieldName 的文本）。
        /// 键空间开不开放都一样；要换键就删了重加，加新键的占位行仍在下拉里完成。
        /// </summary>
        private bool StaticKeyLabel => Node.IsMapEntry && Node.UseKeySelect;

        /// <summary>
        /// 键下拉只留在"新键占位行"上；条目行一律只读标签（<see cref="StaticKeyLabel"/>）。
        /// 没有候选表的自由键是文本框（或只读标签 + 铅笔）。
        /// </summary>
        public Visibility KeyComboVisibility
            => Node.UseKeySelect && !StaticKeyLabel ? Visibility.Visible : Visibility.Collapsed;

        public IReadOnlyList<EnumMember> KeyOptions => Node.KeyOptionList;

        public EnumMember SelectedKey
        {
            get => Node.SelectedKey;
            set
            {
                if (ReferenceEquals(Node.SelectedKey, value))
                {
                    return;
                }
                var previous = Node.SelectedKey;
                Node.SelectedKey = value;
                OnPropertyChanged();
                if (CommitKeySelection(value))
                {
                    return;
                }
                // 提交没成（键已被占用）：行不许停在新键上 —— 文档才是唯一事实，下位下拉显示的和文档里存的
                // 必须是同一个键（现场：行上写 monster、文档里还是 ambient，一条提示都没有）。
                Node.SelectedKey = previous;
                OnPropertyChanged();
            }
        }
        #endregion

        #region 方法
        /// <summary>
        /// 条目行在下拉里换了成员 ⇒ 就地改名。下拉是常显的，没有"点铅笔再选"那一步，选中即提交。
        /// 与文档里的键相同（含首次绑定、重建后回填）不算手势，直接放过。
        /// </summary>
        private bool CommitKeySelection(EnumMember value)
        {
            if (!Node.UseKeySelect || !Node.IsMapEntry)
            {
                return true;
            }
            if (value is null || string.Equals(value.Name, Node.FieldName, StringComparison.Ordinal))
            {
                return true;
            }
            var previousKey = Node.EditingKey;
            Node.EditingKey = value.Name;
            if (!McdocCollectionEditor.Default.CanCommitEntry(Node.Parent, Node))
            {
                // 提交原语对重名是静默返回的（见 CommitEntry）：先问 CanCommitEntry，把"没成"变成看得见的提示，
                // 而不是让下拉把行上的键改掉、文档却原地不动。
                Node.EditingKey = previousKey;
                Node.Error = KeyTakenPrefix + value.Name;
                return false;
            }
            McdocCollectionEditor.Default.CommitEntry(Node.Parent, Node, Node.Runtime);
            if (Node.Error is not null && Node.Error.StartsWith(KeyTakenPrefix, StringComparison.Ordinal))
            {
                Node.Error = null;
            }
            return true;
        }

        public void NotifyLayout()
        {
            OnPropertyChanged(nameof(HasChildren));
            OnPropertyChanged(nameof(ExpanderVisibility));
            OnPropertyChanged(nameof(IsExpanded));
        }

        /// <summary>
        /// 行模板与值编辑器模板都是按"形状"选的，而内容控件只在 Content 换实例时重选模板
        /// —— 光抬 Head 通知换不掉已经生成的编辑器（现场：union 回到（未设置）后 False/True 还挂着）。
        /// 形状真的变了就换一个行实例（与切分支同一条规则）；没变只刷 Head，别把正在输入的编辑器换掉。
        /// </summary>
        public void RefreshEditorShape()
        {
            RefreshHead();
            var now = EditorShape();
            var before = editorShape;
            editorShape = now;
            if (before is null || string.Equals(before, now, StringComparison.Ordinal))
            {
                return;
            }
            projector?.ReplaceRow(this);
        }

        private string EditorShape()
        {
            var head = Head;
            return string.Concat(((int)Kind).ToString(CultureInfo.InvariantCulture), "/",
                ((int)head.EditorKind).ToString(CultureInfo.InvariantCulture), "/",
                head.IsColorPicker ? "1" : "0", "/", head.IsIconSelect ? "1" : "0", "/", head.ColorKind ?? "");
        }

        /// <summary>重算 Head（union 切分支 / 结构变化后必须调用），并通知所有绑定重读。</summary>
        public void RefreshHead()
        {
            head = McdocPresenterRegistry.Default.Describe(Node);
            OnPropertyChanged(nameof(Kind));
            OnPropertyChanged(nameof(Head));
            OnPropertyChanged(string.Empty);
        }

        /// <summary>
        /// 值编辑后的轻量刷新：更新诊断与值摘要快照，**不**重发 Kind/Head/空属性。
        /// 标量值变化不会改变行形状或编辑器种类；整轮 Head 通知会让 ContentControl 重新求值模板，
        /// 把正在输入的数字/文本编辑器换掉（"每敲一个字符就丢焦点"）。
        /// </summary>
        public void RefreshDiagnosticsOnly()
        {
            head = McdocPresenterRegistry.Default.Describe(Node);
            OnPropertyChanged(nameof(Diagnostics));
            OnPropertyChanged(nameof(DiagnosticSummary));
            OnPropertyChanged(nameof(DiagnosticBadgeVisibility));
            OnPropertyChanged(nameof(DiagnosticsVisibility));
            OnPropertyChanged(nameof(Tooltip));
            OnPropertyChanged(nameof(ErrorBrush));
            OnPropertyChanged(nameof(ErrorBorderBrush));
            // 值/键存在性会改这几个只读摘要的结论，但它们不参与行模板选择，可以安全重读。
            OnPropertyChanged(nameof(PreviewText));
            OnPropertyChanged(nameof(ColorSwatchBrush));
            OnPropertyChanged(nameof(ColorSwatchTooltip));
            OnPropertyChanged(nameof(SetDefaultVisibility));
            OnPropertyChanged(nameof(ClearVisibility));
            OnPropertyChanged(nameof(RequiredBadgeVisibility));
        }

        /// <summary>行被丢弃时退订，避免节点长期持有已死行。</summary>
        public void Detach() => Node.PropertyChanged -= OnNodePropertyChanged;

        private void OnNodePropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(McdocTreeNode.Json))
            {
                // JSON 是“添加/删除/清空”按钮的唯一真相：只刷值摘要，不重发 Kind/Head/空属性，
                // 避免把正在输入的编辑器换掉；结构子行仍由管线的 StructureChanged 负责。
                RefreshDiagnosticsOnly();
                return;
            }
            if (args.PropertyName == nameof(McdocTreeNode.SelectedEnumOption))
            {
                // 命名色枚举行靠选中项决定行尾色块；Value 可能一直为空，必须在这里单独刷新色块与提示
                OnPropertyChanged(nameof(PreviewText));
                OnPropertyChanged(nameof(ColorSwatchBrush));
                OnPropertyChanged(nameof(ColorSwatchTooltip));
            }
            if (args.PropertyName == nameof(McdocTreeNode.SelectedEnumOption) && Node.AllowCustomValue)
            {
                // （未设置）哨兵永不落盘：它代表"这个键不存在"，写 -1 进文档是错的（节点自己已经走删键出口）
                if (McdocUnionSwitch.IsUnsetOption(Node.SelectedEnumOption))
                {
                    return;
                }
                // 从候选里选了一项：把值同步到 Node.Value（同一个写回出口），输入框才不会"弹回"
                var text = Convert.ToString(Node.SelectedEnumOption?.Value?.LiteralValue)
                    ?? Convert.ToString(Node.SelectedEnumOption?.Name) ?? "";
                if (!string.Equals(Convert.ToString(Node.Value) ?? "", text, StringComparison.Ordinal))
                {
                    Node.Value = text;
                }
                OnPropertyChanged(nameof(CustomSelectText));
                return;
            }
            if (args.PropertyName == nameof(McdocTreeNode.Value))
            {
                // 值变了：预览格（纹理/瓷砖）与手输框都要重读
                OnPropertyChanged(nameof(ItemId));
                OnPropertyChanged(nameof(ItemTexture));
                OnPropertyChanged(nameof(ItemImageVisibility));
                OnPropertyChanged(nameof(ItemTileVisibility));
                OnPropertyChanged(nameof(ItemTileBrush));
                OnPropertyChanged(nameof(ItemPreviewText));
                OnPropertyChanged(nameof(CustomSelectText));
                return;
            }
            if (string.IsNullOrEmpty(args.PropertyName))
            {
                // 节点级"整体变了"（union 切分支）：Head 是构造时缓存的，必须按新分支重算，
                // 否则切回标量支后行上还是旧 Head，编辑器不回来。
                RefreshHead();
                NotifyLayout();
                return;
            }
            if (args.PropertyName != nameof(McdocTreeNode.IsExpanded))
            {
                return;
            }
            OnPropertyChanged(nameof(IsExpanded));
            OnPropertyChanged(nameof(HasChildren));
            OnPropertyChanged(nameof(ExpanderVisibility));
        }
        #endregion

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
