using CommunityToolkit.Mvvm.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.CustomControl.Input
{
    public class SearchBox : VectorTextBox
    {
        #region Property
        public Geometry ClearSearchButtonIcon
        {
            get { return (Geometry)GetValue(ClearSearchButtonIconProperty); }
            set { SetValue(ClearSearchButtonIconProperty, value); }
        }

        public static readonly DependencyProperty ClearSearchButtonIconProperty =
            DependencyProperty.Register(nameof(ClearSearchButtonIcon), typeof(Geometry), typeof(SearchBox), new PropertyMetadata(default(Geometry)));

        public Geometry SearchIcon
        {
            get { return (Geometry)GetValue(SearchIconProperty); }
            set { SetValue(SearchIconProperty, value); }
        }
        public static readonly DependencyProperty SearchIconProperty =
            DependencyProperty.Register(nameof(SearchIcon), typeof(Geometry), typeof(SearchBox), new PropertyMetadata(default(Geometry)));

        public Brush SearchIconBrush
        {
            get { return (Brush)GetValue(SearchIconBrushProperty); }
            set { SetValue(SearchIconBrushProperty, value); }
        }

        public static readonly DependencyProperty SearchIconBrushProperty =
            DependencyProperty.Register(nameof(SearchIconBrush), typeof(Brush), typeof(SearchBox), new PropertyMetadata(default(Brush)));

        public double SearhIconHeight
        {
            get { return (double)GetValue(SearhIconHeightProperty); }
            set { SetValue(SearhIconHeightProperty, value); }
        }

        public static readonly DependencyProperty SearhIconHeightProperty =
            DependencyProperty.Register(nameof(SearhIconHeight), typeof(double), typeof(SearchBox), new PropertyMetadata(default(double)));

        public double SearhIconWidth
        {
            get { return (double)GetValue(SearhIconWidthProperty); }
            set { SetValue(SearhIconWidthProperty, value); }
        }

        public static readonly DependencyProperty SearhIconWidthProperty =
            DependencyProperty.Register(nameof(SearhIconWidth), typeof(double), typeof(SearchBox), new PropertyMetadata(default(double)));

        public Thickness SearchIconMargin
        {
            get { return (Thickness)GetValue(SearchIconMarginProperty); }
            set { SetValue(SearchIconMarginProperty, value); }
        }

        public static readonly DependencyProperty SearchIconMarginProperty =
            DependencyProperty.Register(nameof(SearchIconMargin), typeof(Thickness), typeof(SearchBox), new PropertyMetadata(default(Thickness)));

        public IRelayCommand SearchClick
        {
            get { return (IRelayCommand)GetValue(SearchClickProperty); }
            set { SetValue(SearchClickProperty, value); }
        }

        public static readonly DependencyProperty SearchClickProperty =
            DependencyProperty.Register(nameof(SearchClick), typeof(IRelayCommand), typeof(SearchBox), new PropertyMetadata(default(IRelayCommand)));

        public IRelayCommand ClearSearchClick
        {
            get { return (IRelayCommand)GetValue(ClearSearchClickProperty); }
            set { SetValue(ClearSearchClickProperty, value); }
        }

        public static readonly DependencyProperty ClearSearchClickProperty =
            DependencyProperty.Register(nameof(ClearSearchClick), typeof(IRelayCommand), typeof(SearchBox), new PropertyMetadata(default(IRelayCommand)));
        #endregion

        #region Method
        public SearchBox()
        {
            Loaded += SearchBox_Loaded;
        }
        #endregion

        #region Event
        private void SearchBox_Loaded(object sender, RoutedEventArgs e)
        {
            PreviewKeyDown -= SearchBox_PreviewKeyDown;
            PreviewKeyDown += SearchBox_PreviewKeyDown;
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.Enter)
            {
                SearchClick?.Execute(null);
            }
        }
        #endregion
    }
}
