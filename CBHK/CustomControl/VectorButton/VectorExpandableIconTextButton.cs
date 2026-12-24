using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace CBHK.CustomControl.VectorButton
{
    [ContentProperty(nameof(Content))]
    public class VectorExpandableIconTextButton : Control, ICommandSource
    {
        #region Field
        private Popup popup;
        private Button mainButton;
        private Button expandButton;
        private UIElement popupChild;
        private RoutedEventHandler popupClickHandler;
        private KeyEventHandler popupKeyHandler;
        #endregion

        #region Property
        public Geometry Icon
        {
            get { return (Geometry)GetValue(IconProperty); }
            set { SetValue(IconProperty, value); }
        }

        public static readonly DependencyProperty IconProperty =
            DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Geometry)));

        public double IconWidth
        {
            get { return (double)GetValue(IconWidthProperty); }
            set { SetValue(IconWidthProperty, value); }
        }

        public static readonly DependencyProperty IconWidthProperty =
            DependencyProperty.Register(nameof(IconWidth), typeof(double), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(double)));

        public double IconHeight
        {
            get { return (double)GetValue(IconHeightProperty); }
            set { SetValue(IconHeightProperty, value); }
        }

        public static readonly DependencyProperty IconHeightProperty =
            DependencyProperty.Register(nameof(IconHeight), typeof(double), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(double)));

        public Brush IconFillBrush
        {
            get { return (Brush)GetValue(IconFillBrushProperty); }
            set { SetValue(IconFillBrushProperty, value); }
        }

        public static readonly DependencyProperty IconFillBrushProperty =
            DependencyProperty.Register(nameof(IconFillBrush), typeof(Brush), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Brush)));

        public Brush IconStrokeBrush
        {
            get { return (Brush)GetValue(IconStrokeBrushProperty); }
            set { SetValue(IconStrokeBrushProperty, value); }
        }

        public static readonly DependencyProperty IconStrokeBrushProperty =
            DependencyProperty.Register(nameof(IconStrokeBrush), typeof(Brush), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Brush)));

        public double IconStrokeThickness
        {
            get { return (double)GetValue(IconStrokeThicknessProperty); }
            set { SetValue(IconStrokeThicknessProperty, value); }
        }

        public static readonly DependencyProperty IconStrokeThicknessProperty =
            DependencyProperty.Register(nameof(IconStrokeThickness), typeof(double), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(double)));

        public Thickness IconMargin
        {
            get { return (Thickness)GetValue(IconMarginProperty); }
            set { SetValue(IconMarginProperty, value); }
        }

        public static readonly DependencyProperty IconMarginProperty =
            DependencyProperty.Register(nameof(IconMargin), typeof(Thickness), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Thickness)));

        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(string)));

        public bool IsExpanded
        {
            get { return (bool)GetValue(IsExpandedProperty); }
            set { SetValue(IsExpandedProperty, value); }
        }

        public static readonly DependencyProperty IsExpandedProperty =
            DependencyProperty.Register(nameof(IsExpanded), typeof(bool), typeof(VectorExpandableIconTextButton), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnIsExpandedChanged));

        public object Content
        {
            get { return GetValue(ContentProperty); }
            set { SetValue(ContentProperty, value); }
        }

        public static readonly DependencyProperty ContentProperty =
            DependencyProperty.Register(nameof(Content), typeof(object), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(object)));

        public DataTemplate ContentTemplate
        {
            get { return (DataTemplate)GetValue(ContentTemplateProperty); }
            set { SetValue(ContentTemplateProperty, value); }
        }

        public static readonly DependencyProperty ContentTemplateProperty =
            DependencyProperty.Register(nameof(ContentTemplate), typeof(DataTemplate), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(DataTemplate)));

        public DataTemplateSelector ContentTemplateSelector
        {
            get { return (DataTemplateSelector)GetValue(ContentTemplateSelectorProperty); }
            set { SetValue(ContentTemplateSelectorProperty, value); }
        }

        public static readonly DependencyProperty ContentTemplateSelectorProperty =
            DependencyProperty.Register(nameof(ContentTemplateSelector), typeof(DataTemplateSelector), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(DataTemplateSelector)));

        public string ContentStringFormat
        {
            get { return (string)GetValue(ContentStringFormatProperty); }
            set { SetValue(ContentStringFormatProperty, value); }
        }

        public static readonly DependencyProperty ContentStringFormatProperty =
            DependencyProperty.Register(nameof(ContentStringFormat), typeof(string), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(string)));

        public PlacementMode Placement
        {
            get { return (PlacementMode)GetValue(PlacementProperty); }
            set { SetValue(PlacementProperty, value); }
        }

        public static readonly DependencyProperty PlacementProperty =
            DependencyProperty.Register(nameof(Placement), typeof(PlacementMode), typeof(VectorExpandableIconTextButton), new PropertyMetadata(PlacementMode.Bottom));

        public double HorizontalOffset
        {
            get { return (double)GetValue(HorizontalOffsetProperty); }
            set { SetValue(HorizontalOffsetProperty, value); }
        }

        public static readonly DependencyProperty HorizontalOffsetProperty =
            DependencyProperty.Register(nameof(HorizontalOffset), typeof(double), typeof(VectorExpandableIconTextButton), new PropertyMetadata(0d));

        public double VerticalOffset
        {
            get { return (double)GetValue(VerticalOffsetProperty); }
            set { SetValue(VerticalOffsetProperty, value); }
        }

        public static readonly DependencyProperty VerticalOffsetProperty =
            DependencyProperty.Register(nameof(VerticalOffset), typeof(double), typeof(VectorExpandableIconTextButton), new PropertyMetadata(0d));

        public bool StaysOpen
        {
            get { return (bool)GetValue(StaysOpenProperty); }
            set { SetValue(StaysOpenProperty, value); }
        }

        public static readonly DependencyProperty StaysOpenProperty =
            DependencyProperty.Register(nameof(StaysOpen), typeof(bool), typeof(VectorExpandableIconTextButton), new PropertyMetadata(false));

        public bool CloseOnContentClick
        {
            get { return (bool)GetValue(CloseOnContentClickProperty); }
            set { SetValue(CloseOnContentClickProperty, value); }
        }

        public static readonly DependencyProperty CloseOnContentClickProperty =
            DependencyProperty.Register(nameof(CloseOnContentClick), typeof(bool), typeof(VectorExpandableIconTextButton), new PropertyMetadata(true));

        public object ExpandButtonToolTip
        {
            get { return GetValue(ExpandButtonToolTipProperty); }
            set { SetValue(ExpandButtonToolTipProperty, value); }
        }

        public static readonly DependencyProperty ExpandButtonToolTipProperty =
            DependencyProperty.Register(nameof(ExpandButtonToolTip), typeof(object), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(object)));

        public ICommand Command
        {
            get { return (ICommand)GetValue(CommandProperty); }
            set { SetValue(CommandProperty, value); }
        }

        public static readonly DependencyProperty CommandProperty =
            DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(ICommand)));

        public object CommandParameter
        {
            get { return GetValue(CommandParameterProperty); }
            set { SetValue(CommandParameterProperty, value); }
        }

        public static readonly DependencyProperty CommandParameterProperty =
            DependencyProperty.Register(nameof(CommandParameter), typeof(object), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(object)));

        public IInputElement CommandTarget
        {
            get { return (IInputElement)GetValue(CommandTargetProperty); }
            set { SetValue(CommandTargetProperty, value); }
        }

        public static readonly DependencyProperty CommandTargetProperty =
            DependencyProperty.Register(nameof(CommandTarget), typeof(IInputElement), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(IInputElement)));

        public Brush ThemeBackground
        {
            get { return (Brush)GetValue(ThemeBackgroundProperty); }
            set { SetValue(ThemeBackgroundProperty, value); }
        }

        public static readonly DependencyProperty ThemeBackgroundProperty =
            DependencyProperty.Register(nameof(ThemeBackground), typeof(Brush), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Brush)));

        public Brush LeftTopBorderBrush
        {
            get { return (Brush)GetValue(LeftTopBorderBrushProperty); }
            set { SetValue(LeftTopBorderBrushProperty, value); }
        }

        public static readonly DependencyProperty LeftTopBorderBrushProperty =
            DependencyProperty.Register(nameof(LeftTopBorderBrush), typeof(Brush), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Brush)));

        public Brush RightBottomBorderBrush
        {
            get { return (Brush)GetValue(RightBottomBorderBrushProperty); }
            set { SetValue(RightBottomBorderBrushProperty, value); }
        }

        public static readonly DependencyProperty RightBottomBorderBrushProperty =
            DependencyProperty.Register(nameof(RightBottomBorderBrush), typeof(Brush), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Brush)));

        public Brush BorderCornerBrush
        {
            get { return (Brush)GetValue(BorderCornerBrushProperty); }
            set { SetValue(BorderCornerBrushProperty, value); }
        }

        public static readonly DependencyProperty BorderCornerBrushProperty =
            DependencyProperty.Register(nameof(BorderCornerBrush), typeof(Brush), typeof(VectorExpandableIconTextButton), new PropertyMetadata(default(Brush)));
        #endregion

        #region Method
        /// <summary>按扁平按钮的公式由主题背景色重新计算九宫格伪 3D 倒角颜色。</summary>
        public void UpdateBorderColorByBackgroundColor()
        {
            if (ThemeBackground is SolidColorBrush themeBrush)
            {
                Background = new SolidColorBrush(themeBrush.Color);
                LeftTopBorderBrush = new SolidColorBrush(ColorTool.Lighten(themeBrush.Color, 0.2f));
                RightBottomBorderBrush = new SolidColorBrush(ColorTool.Darken(themeBrush.Color, 0.2f));
                BorderCornerBrush = new SolidColorBrush(ColorTool.Desaturate(themeBrush.Color, 0.4f));
            }
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == ThemeBackgroundProperty)
            {
                UpdateBorderColorByBackgroundColor();
            }
        }

        public VectorExpandableIconTextButton()
        {
            SetResourceReference(ThemeBackgroundProperty, Theme.CommonBackground);
            IsEnabledChanged += OnIsEnabledChanged;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            popupClickHandler = PopupChild_Click;
            popupKeyHandler = PopupChild_PreviewKeyDown;
        }

        public override void OnApplyTemplate()
        {
            DetachTemplateHandlers();
            base.OnApplyTemplate();
            popup = GetTemplateChild("PART_Popup") as Popup;
            mainButton = GetTemplateChild("PART_MainButton") as Button;
            expandButton = GetTemplateChild("PART_ExpandButton") as Button;
            if (mainButton is not null)
            {
                mainButton.Click += MainButton_Click;
            }
            if (expandButton is not null)
            {
                expandButton.Click += ExpandButton_Click;
            }
            if (popup is not null)
            {
                popup.Opened += Popup_Opened;
                popup.Closed += Popup_Closed;
            }
            AttachPopupChildHandlers();
            SyncPopupState();
        }

        private void DetachTemplateHandlers()
        {
            if (mainButton is not null)
            {
                mainButton.Click -= MainButton_Click;
            }
            if (expandButton is not null)
            {
                expandButton.Click -= ExpandButton_Click;
            }
            if (popup is not null)
            {
                popup.Opened -= Popup_Opened;
                popup.Closed -= Popup_Closed;
            }
            DetachPopupChildHandlers();
            popup = null;
            mainButton = null;
            expandButton = null;
        }

        private void DetachPopupChildHandlers()
        {
            if (popupChild is UIElement element)
            {
                element.PreviewKeyDown -= popupKeyHandler;
                element.RemoveHandler(ButtonBase.ClickEvent, popupClickHandler);
            }
            popupChild = null;
        }

        private void AttachPopupChildHandlers()
        {
            DetachPopupChildHandlers();
            popupChild = popup?.Child as UIElement;
            if (popupChild is not null)
            {
                popupChild.PreviewKeyDown += popupKeyHandler;
                popupChild.AddHandler(ButtonBase.ClickEvent, popupClickHandler, true);
            }
        }

        private void SyncPopupState()
        {
            if (popup is not null)
            {
                popup.IsOpen = IsExpanded && IsEnabled;
            }
        }

        private static void OnIsExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            VectorExpandableIconTextButton control = (VectorExpandableIconTextButton)d;
            if ((bool)e.NewValue && !control.IsEnabled)
            {
                control.IsExpanded = false;
                return;
            }
            control.SyncPopupState();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Key == Key.Escape && IsExpanded)
            {
                IsExpanded = false;
                e.Handled = true;
            }
        }
        #endregion

        #region Event
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateBorderColorByBackgroundColor();
        }

        private void OnIsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsEnabled && IsExpanded)
            {
                IsExpanded = false;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (IsExpanded)
            {
                IsExpanded = false;
            }
        }

        private void ExpandButton_Click(object sender, RoutedEventArgs e)
        {
            IsExpanded = !IsExpanded;
        }

        private void MainButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsExpanded)
            {
                IsExpanded = false;
            }
        }

        private void Popup_Opened(object sender, EventArgs e)
        {
            AttachPopupChildHandlers();
        }

        private void Popup_Closed(object sender, EventArgs e)
        {
            DetachPopupChildHandlers();
            if (IsExpanded)
            {
                IsExpanded = false;
            }
        }

        private void PopupChild_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && IsExpanded)
            {
                IsExpanded = false;
                e.Handled = true;
                if (expandButton is not null)
                {
                    expandButton.Focus();
                }
            }
        }

        private void PopupChild_Click(object sender, RoutedEventArgs e)
        {
            if (!CloseOnContentClick)
            {
                return;
            }
            DependencyObject source = e.OriginalSource as DependencyObject;
            while (source is not null && !ReferenceEquals(source, popupChild))
            {
                if (source is ButtonBase)
                {
                    IsExpanded = false;
                    return;
                }
                source = VisualTreeHelper.GetParent(source) ?? LogicalTreeHelper.GetParent(source);
            }
        }
        #endregion
    }
}
