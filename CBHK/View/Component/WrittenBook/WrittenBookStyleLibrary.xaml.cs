using System;
using System.Windows.Controls;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>样式库主栏和展开面板共用样式成员与编辑命令。</summary>
    public partial class WrittenBookStyleLibrary : UserControl
    {
        public WrittenBookStyleLibrary()
        {
            InitializeComponent();
        }

        private void ExpandPopup_Closed(object sender, EventArgs e)
        {
            ExpandButton.IsChecked = false;
        }
    }
}
