using CBHK.ViewModel.Generator;

namespace CBHK.View.Generator;

/// <summary>展示实体生成器的窗口外壳。</summary>
public partial class DisplayEntitiesAnimationView
{
    public DisplayEntitiesAnimationView(DisplayEntitiesAnimationViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
