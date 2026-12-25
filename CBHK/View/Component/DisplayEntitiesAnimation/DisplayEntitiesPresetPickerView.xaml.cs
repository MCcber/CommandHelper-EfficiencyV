using CBHK.CustomControl.Container;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;

namespace CBHK.View.Component.DisplayEntitiesAnimation;

/// <summary>原版方块/物品预设组选择弹窗的视图。</summary>
public partial class DisplayEntitiesPresetPickerView : VectorWindow
{
    public DisplayEntitiesPresetPickerView(DisplayEntitiesPresetPickerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Title = viewModel.Title;
    }
}
