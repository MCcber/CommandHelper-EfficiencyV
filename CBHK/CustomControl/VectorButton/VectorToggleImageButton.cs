using System.Windows;
using System.Windows.Media;

namespace CBHK.CustomControl.VectorButton
{
    /// <summary>图标型开关按钮：沿用 VectorToggleTextButton 的主题边框、悬停与选中底边标记，仅承载图标。</summary>
    public class VectorToggleImageButton : VectorToggleTextButton
    {
        #region Property
        public ImageSource Image
        {
            get { return (ImageSource)GetValue(ImageProperty); }
            set { SetValue(ImageProperty, value); }
        }

        public static readonly DependencyProperty ImageProperty =
            DependencyProperty.Register(nameof(Image), typeof(ImageSource), typeof(VectorToggleImageButton), new PropertyMetadata(default(ImageSource)));

        public Thickness ImageMargin
        {
            get { return (Thickness)GetValue(ImageMarginProperty); }
            set { SetValue(ImageMarginProperty, value); }
        }

        public static readonly DependencyProperty ImageMarginProperty =
            DependencyProperty.Register(nameof(ImageMargin), typeof(Thickness), typeof(VectorToggleImageButton), new PropertyMetadata(default(Thickness)));
        #endregion

        public VectorToggleImageButton()
        {
            BottomLineVisibility = Visibility.Collapsed;
        }
    }
}
