using CBHK.CustomControl.Container;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;

namespace CBHK.View.Component.DisplayEntitiesAnimation;

/// <summary>解决方案标签编辑窗口的视图。</summary>
public partial class DisplayEntitiesTagEditorView : VectorWindow
{
    public DisplayEntitiesTagEditorView(DisplayEntitiesTagEditorViewModel editor)
    {
        InitializeComponent();
        DataContext = editor;
    }
}
