using CBHK.CustomControl.Container;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;

namespace CBHK.View.Component.DisplayEntitiesAnimation;

/// <summary>主题化模态对话框（文本输入、确认与消息提示）的视图。</summary>
public partial class DisplayEntityDialog : VectorWindow
{
    public DisplayEntityDialog(DisplayEntitiesDialogViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
