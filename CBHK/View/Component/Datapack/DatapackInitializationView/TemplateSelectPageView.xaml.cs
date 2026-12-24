using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.Datapack.DatapackInitializationView;
using CBHK.ViewModel.Generator;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CBHK.View.Component.Datapack.DatapackInitializationView
{
    /// <summary>
    /// TemplateSelectPageView.xaml 的交互逻辑
    /// </summary>
    public partial class TemplateSelectPageView : Page
    {
        public TemplateSelectPageView()
        {
            InitializeComponent();
            DataContext = new TemplateSelectPageViewModel();
            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateSurface();
            if (Window.GetWindow(this) is DatapackView { DataContext: DatapackViewModel host } window && DataContext is TemplateSelectPageViewModel viewModel)
            {
                host.Navigation = NavigationService;
                await viewModel.InitializeAsync(window);
            }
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
