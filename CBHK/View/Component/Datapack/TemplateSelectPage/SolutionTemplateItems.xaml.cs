using CBHK.Model.Datapack;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.View.Component.Datapack.TemplateSelectPage
{
    /// <summary>
    /// SolutionTemplateItems.xaml 的交互逻辑
    /// </summary>
    public partial class SolutionTemplateItems : UserControl, INotifyPropertyChanged
    {
        private bool isExpanded;
        private ImageSource iconImageSource;

        public event PropertyChangedEventHandler PropertyChanged;

        public DatapackTemplateDescriptor Descriptor { get; set; }
        public bool IsRemote { get; set; }
        public string SolutionName { get; set; } = "";
        public string Description { get; set; } = "";
        public string Developer { get; set; } = "";
        public string Version { get; set; } = "";
        public string SolutionVersion { get; set; } = "";
        public string Category { get; set; } = "";
        public IReadOnlyList<string> Tags { get; set; } = [];

        /// <summary>模板图标；远程模板的图标异步载入后替换默认图标，需要通知界面刷新。</summary>
        public ImageSource IconImageSource
        {
            get => iconImageSource;
            set
            {
                if (ReferenceEquals(iconImageSource, value))
                {
                    return;
                }
                iconImageSource = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconImageSource)));
            }
        }

        /// <summary>单击模板成员后是否展开详细描述。</summary>
        public bool IsExpanded
        {
            get => isExpanded;
            set
            {
                if (isExpanded == value)
                {
                    return;
                }
                isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }

        public string VersionText
        {
            get
            {
                List<string> parts = [];
                if (!string.IsNullOrWhiteSpace(Version))
                {
                    parts.Add("包版本-" + Version);
                }
                if (!string.IsNullOrWhiteSpace(SolutionVersion))
                {
                    parts.Add("方案版本-" + SolutionVersion);
                }
                return string.Join("  ", parts);
            }
        }

        public string PackageVersionText => string.IsNullOrWhiteSpace(Version) ? "" : "包版本-" + Version;
        public string CategoryText
        {
            get
            {
                List<string> categories = [];
                if (Tags != null)
                {
                    foreach (string tag in Tags)
                    {
                        if (string.IsNullOrWhiteSpace(tag))
                        {
                            continue;
                        }
                        string trimmed = tag.Trim();
                        if (!categories.Exists(existing => string.Equals(existing, trimmed, StringComparison.OrdinalIgnoreCase)))
                        {
                            categories.Add(trimmed);
                        }
                    }
                }
                if (categories.Count == 0 && !string.IsNullOrWhiteSpace(Category))
                {
                    categories.Add(Category.Trim());
                }
                return categories.Count == 0 ? "" : "类别：" + string.Join("、", categories);
            }
        }
        public string AuthorText => "作者：" + Developer;

        public SolutionTemplateItems()
        {
            InitializeComponent();
            IconImageSource = new BitmapImage(new Uri("pack://application:,,,/CBHK;component/Resource/Common/Image/Datapack/IconTemplate.png", UriKind.Absolute));
        }

        private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 1)
            {
                IsExpanded = !IsExpanded;
            }
        }
    }
}
