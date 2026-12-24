using System.Windows;
using System.Windows.Controls;

namespace CBHK.CustomControl.VectorButton
{
    public class VectorFlatTextButton : BaseVectorFlatButton
    {
        #region Field
        #endregion

        #region Property
        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register("Text", typeof(string), typeof(VectorFlatTextButton), new PropertyMetadata(default(string)));

        public TextDecorationCollection TextDecorations
        {
            get { return (TextDecorationCollection)GetValue(TextDecorationsProperty); }
            set { SetValue(TextDecorationsProperty, value); }
        }

        public static readonly DependencyProperty TextDecorationsProperty =
            DependencyProperty.Register(nameof(TextDecorations), typeof(TextDecorationCollection), typeof(VectorFlatTextButton), new PropertyMetadata(default(TextDecorationCollection)));

        public TextAlignment TextAlignment
        {
            get { return (TextAlignment)GetValue(TextAlignmentProperty); }
            set { SetValue(TextAlignmentProperty, value); }
        }

        public static readonly DependencyProperty TextAlignmentProperty =
            DependencyProperty.Register(nameof(TextAlignment), typeof(TextAlignment), typeof(VectorFlatTextButton), new PropertyMetadata(TextAlignment.Center));
        #endregion

        #region Method
        public VectorFlatTextButton()
        {
            ClickMode = ClickMode.Press;
        }
        #endregion

        #region Event
        #endregion
    }
}
