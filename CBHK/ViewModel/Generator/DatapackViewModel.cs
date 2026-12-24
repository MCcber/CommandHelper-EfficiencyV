using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Navigation;
using CBHK.View.Component.Datapack.EditPage;
using CBHK.View.Component.Datapack.HomePage;
using CBHK.View.Component.Datapack.DatapackInitializationView;

namespace CBHK.ViewModel.Generator
{
    public partial class DatapackViewModel : ObservableObject
    {
        #region Property
        /// <summary>
        /// 分页框架
        /// </summary>
        public NavigationService Navigation { get; set; }
        /// <summary>
        /// 主页
        /// </summary>
        [ObservableProperty]
        private HomePageView homePage = new();
        /// <summary>
        /// 属性设置页
        /// </summary>
        [ObservableProperty]
        private DatapackGenerateSetupPageView datapackGenerateSetupPage = null;
        /// <summary>
        /// 模板选择页
        /// </summary>
        [ObservableProperty]
        private TemplateSelectPageView templateSelectPage = null;
        /// <summary>
        /// 编辑页
        /// </summary>
        [ObservableProperty]
        private EditPageView editPage = null;
        #endregion

    }
}
