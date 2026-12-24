using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.Datapack.HomePage;
using CBHK.ViewModel.Generator;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.View.Component.Datapack.HomePage
{
    public partial class HomePageView : Page
    {
        public HomePageView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateSurface();
            if (Window.GetWindow(this) is DatapackView { DataContext: DatapackViewModel host } window &&
                DataContext is HomePageViewModel home)
            {
                host.Navigation = NavigationService;
                SearchField.Focus();
                await home.InitializeAsync(window);
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.SystemKey == Key.S && Keyboard.Modifiers == ModifierKeys.Alt)
            {
                SearchField.Focus();
                SearchField.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && SearchField.IsKeyboardFocusWithin && SearchField.HasText)
            {
                SearchField.Clear();
                e.Handled = true;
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
                Color surfaceTint = darkText
                    ? ColorTool.Lighten(theme.Color, 0.86f)
                    : ColorTool.Lighten(ColorTool.Darken(theme.Color, 0.72f), 0.14f);
                Surface.Background = new SolidColorBrush(ColorTool.Darken(surfaceTint, darkText ? 0.075f : 0.39f));

                // 搜索模板的输入区和两个图标按钮都从本地资源取色。
                Color searchColor = ColorTool.Darken(theme.Color, 0.08f);
                SearchField.Resources[Theme.CommonBackground] = new SolidColorBrush(searchColor);
                SearchField.Resources[Theme.CommonForeground] = new SolidColorBrush(ColorTool.GetOptimalForeground(searchColor));
                SearchField.LocateLineBrush = theme;
            }
        }
    }
}
