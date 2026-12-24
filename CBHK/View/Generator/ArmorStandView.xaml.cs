using CBHK.Utility;
using CBHK.ViewModel.Generator;
using System.Windows;

namespace CBHK.View.Generator
{
    /// <summary>
    /// ArmorStandView.xaml 的交互逻辑
    /// </summary>
    public partial class ArmorStandView
    {
        public ArmorStandView()
        {
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            InitializeComponent();
            ArmorStandViewModel.MarkStartup("InitializeComponent " + watch.ElapsedMilliseconds + "ms");

            // XAML 默认最大化启动，VectorWindow 构造函数里按钮字形初始仍是「最大化」，按实际窗口状态同步。
            if (WindowState == WindowState.Maximized)
            {
                MaximizeButtonPathData = RestorePathData;
            }

            // 视口只报"按下/抬起"，一次拖拽算几步由视图模型说了算（见 ArmorStandEditHistory）。
            // 这两个事件是 Action 而不是 EventHandler，行为绑不上 CallMethodAction，只能在这里订阅。
            ModelViewer.DragStarted += OnPartDragStarted;
            ModelViewer.DragCompleted += OnPartDragCompleted;
        }

        private void OnPartDragStarted()
        {
            if (DataContext is ArmorStandViewModel viewModel)
            {
                viewModel.BeginPoseDrag();
            }
        }

        private void OnPartDragCompleted()
        {
            if (DataContext is ArmorStandViewModel viewModel)
            {
                viewModel.EndPoseDrag();
            }
        }
    }
}
