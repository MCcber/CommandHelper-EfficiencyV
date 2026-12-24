using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using CBHK.ViewModel.Component.Datapack.DatapackInitializationView;
using Prism.Ioc;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CBHK.View.Component.Datapack.DatapackInitializationView
{
    /// <summary>
    /// DatapackGenerateSetupPageView.xaml 的交互逻辑
    /// </summary>
    public partial class DatapackGenerateSetupPageView : Page
    {
        public DatapackGenerateSetupPageView()
        {
            InitializeComponent();
            DataContext = new DatapackGenerateSetupPageViewModel(ContainerLocator.Container.Resolve<Resource>());
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateSurface();
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (IsLoaded && (e.Property == BackgroundProperty || e.Property == ForegroundProperty))
            {
                UpdateSurface();
            }
        }

        private void UpdateSurface()
        {
            if (Background is SolidColorBrush theme && Foreground is SolidColorBrush text)
            {
                bool darkText = ColorTool.IsDarkColor(text.Color.ToString());
                Color surfaceTint = darkText ? ColorTool.Lighten(theme.Color, 0.86f) : ColorTool.Lighten(ColorTool.Darken(theme.Color, 0.72f), 0.14f);
                Surface.Background = new SolidColorBrush(ColorTool.Darken(surfaceTint, darkText ? 0.075f : 0.39f));
            }
        }
    }
}
