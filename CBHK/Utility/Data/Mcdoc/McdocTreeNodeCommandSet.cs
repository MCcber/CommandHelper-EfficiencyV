using System.Linq;
using System.Windows.Input;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>
    /// 节点命令的懒建宿主：命令**一律到第一次读取时才创建**（1MB 档节点数巨大，
    /// 建树期每节点造一批 McdocCommand 的闭包与事件会成为 GC 的主要来源）。
    /// 外部注入的命令（列表项换位/删除、动态键加入/删除、随机重掷）只存字段，不在这里构造。
    /// 节点本身只在真正访问命令时才创建这个 helper，没有命令引用的节点不多留对象。
    /// </summary>
    internal sealed class McdocTreeNodeCommandSet
    {
        #region Field
        private readonly McdocTreeNode node;
        private ICommand duplicateCommand;
        private ICommand setDefaultCommand;
        private ICommand decreaseCommand;
        private ICommand increaseCommand;
        private ICommand addItemTopCommand;
        private ICommand addItemCommand;
        private ICommand removeItemCommand;
        private ICommand removeFieldCommand;
        #endregion

        public McdocTreeNodeCommandSet(McdocTreeNode node)
        {
            this.node = node;
        }

        #region Property
        /// <summary>右键"复制"：深拷贝本节点的 JSON 值并插到同层（仅列表项有意义）。</summary>
        public ICommand DuplicateCommand
        {
            get => duplicateCommand ??= new McdocCommand(
                () => McdocCollectionEditor.Default.DuplicateItem(node), CanDuplicate);
            set => duplicateCommand = value;
        }

        /// <summary>缺省结构的 ⊕ 设默认值（misode StructHead）。</summary>
        public ICommand SetDefaultCommand
        {
            get => setDefaultCommand ??= new McdocCommand(
                () => McdocCollectionEditor.Default.SetDefault(node, node.Runtime),
                () => node.Json is null && node.Parent is not null);
            set => setDefaultCommand = value;
        }

        /// <summary>数值行的 -/+（模板的数据上下文是节点，不是行）。</summary>
        // 命令按节点缓存：每次读取都新造一个对象的话，WPF 的可用性重问会一直换实例（按钮状态跟着抖）
        public ICommand DecreaseCommand
            => decreaseCommand ??= new McdocCommand(() => McdocCollectionEditor.Default.StepNumber(node, -1m));

        public ICommand IncreaseCommand
            => increaseCommand ??= new McdocCommand(() => McdocCollectionEditor.Default.StepNumber(node, 1m));

        /// <summary>列表头部的 ⊕（插到 0）。</summary>
        public ICommand AddItemTopCommand
        {
            get => addItemTopCommand ??= new McdocCommand(
                () => McdocCollectionEditor.Default.AddItem(node, node.Runtime, atTop: true), CanAppendItems);
            set => addItemTopCommand = value;
        }

        /// <summary>列表的"+"：追加一个默认项。</summary>
        public ICommand AddItemCommand
        {
            get => addItemCommand ??= new McdocCommand(
                () => McdocCollectionEditor.Default.AddItem(node, node.Runtime), CanAppendItems);
            set => addItemCommand = value;
        }

        /// <summary>列表的"−"：删掉最后一项（逐项删除走右键/后续菜单）。</summary>
        public ICommand RemoveItemCommand
        {
            get => removeItemCommand ??= new McdocCommand(
                () => McdocCollectionEditor.Default.RemoveLastItem(node), CanRemoveItem);
            set => removeItemCommand = value;
        }

        /// <summary>可选字段的"移除"（misode 的 unset）：把自己从父对象里删掉。</summary>
        public ICommand RemoveFieldCommand
        {
            get => removeFieldCommand ??= new McdocCommand(
                () => McdocCollectionEditor.Default.RemoveField(node), CanRemoveField);
            set => removeFieldCommand = value;
        }

        /// <summary>列表条目的自身操作（misode ListItem 的 remove / move up / move down）。</summary>
        public ICommand RemoveSelfCommand { get; set; }
        public ICommand MoveUpCommand { get; set; }
        public ICommand MoveDownCommand { get; set; }

        /// <summary>动态键行的"确认"：占位行是新增键，已有行是改名。</summary>
        public ICommand AddEntryCommand { get; set; }

        /// <summary>动态键行的"删除该键"。</summary>
        public ICommand RemoveEntryCommand { get; set; }

        /// <summary>带 #[random] 的字段：重掷随机种子/随机数。</summary>
        public ICommand RegenerateSeedCommand { get; set; }
        #endregion

        #region 方法
        /// <summary>追加可用性：map/struct 的 ⊕ 必须走"起键"（CommitEntry），按追加放行会变成按了没反应。</summary>
        private bool CanAppendItems()
        {
            return node.Type?.IsListLike == true
                || (node.UnionListLike && node.SelectedUnionMember?.IsListLike == true)
                // any 的 list 分支：类型是 any、形状是数组，⊕ 同样要能加项
                || (node.Type?.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe
                    && node.Json?.Kind == McdocJsonKind.Array);
        }

        private bool CanDuplicate()
        {
            return node.Json is not null
                && node.Parent?.Json is { Kind: McdocJsonKind.Array } list
                && list.Items is not null
                // 判据看"有效容器类型"：union 列表支的父级是 union 节点（Type=Union、不带 LengthRange），
                // 以前直接看 Parent.Type 会把定长/元组全部放过去 —— 定长列表上照样出现"复制这一项"
                && !McdocCollectionEditor.Default.IsFixedContainer(node.Parent)
                && !(McdocCollectionEditor.ItemOwnerType(node.Parent)?.LengthRange is { Max: { } max }
                    && list.Items.Count >= max);
        }

        private bool CanRemoveItem()
        {
            return node.Json is { Kind: McdocJsonKind.Array } list && list.Items is { Count: > 0 };
        }

        private bool CanRemoveField()
        {
            return !node.IsRequired
                && node.Parent?.Json is { Kind: McdocJsonKind.Object } parent
                && parent.Properties is not null
                && parent.Properties.Any(pair => pair.Key == node.FieldName);
        }

        /// <summary>
        /// 列表项的可用性变了（Items 增删/移动/重建之后）：WPF 只在 CanExecuteChanged 时重问 CanExecute，
        /// 不通知就会出现"新加进来的项上移按钮一直灰着 / 点了没反应"。
        /// </summary>
        public void RaiseListItemCommandStateChanged()
        {
            (RemoveSelfCommand as McdocCommand)?.RaiseCanExecuteChanged();
            (MoveUpCommand as McdocCommand)?.RaiseCanExecuteChanged();
            (MoveDownCommand as McdocCommand)?.RaiseCanExecuteChanged();
        }
        #endregion
    }
}
