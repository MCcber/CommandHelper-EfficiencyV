using System.Windows;
using CBHK.ViewModel.Generator;

namespace CBHK.View.Generator
{
    /// <summary>
    /// itemView.xaml 的交互逻辑
    /// </summary>
    public partial class ItemView
    { 
        /// <summary>
        /// 以内部工具（模态对话框）方式被调用：运行后把结果交回调用方并关闭窗口。
        /// </summary>
        public bool AsInternalTool { get; set; }

        public ItemView()
        {
            InitializeComponent();
            DataContextChanged += (_, _) => SyncInternalTool();
            Loaded += (_, _) => SyncInternalTool();
        }

        private void SyncInternalTool()
        {
            if (DataContext is ItemViewModel viewModel)
            {
                viewModel.AsInternalTool = AsInternalTool;
            }
        }
    }
}
