using CBHK.Model.Constant;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CBHK.ViewModel.Generator
{
    public partial class BlockSoundSetViewModel(Resource resource) : McdocGeneratorViewModelBase(resource, "block_sound_set")
    {
        [ObservableProperty]
        public string title = "方块音效集编辑器";
    }
}
