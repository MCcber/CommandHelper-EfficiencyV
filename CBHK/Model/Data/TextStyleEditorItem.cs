using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;

namespace CBHK.Model.Data
{
    public class TextStyleEditorItem
    {
        public ObservableCollection<InlineData> InlineList { get; set; }

        private string fullTextCache;
        #region Property
        public string FullTextCache => fullTextCache ??= string.Concat(InlineList.Select(x => x.Text));
        
        public bool IsSelected { get; set; }

        /// <summary>默认成员（预设样板）：用户没改过就不写进名称，免得把默认字样钉进命令。</summary>
        public bool IsDefault { get; set; }
        public Brush MemberBrush { get; set; } = Brushes.White;
        public Brush DisplayPanelBrush { get; set; } = Brushes.Black;
        #endregion
    }
}
