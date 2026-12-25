using CBHK.Model.Data;

namespace CBHK.Model.Constant
{
    public class Theme
    {
        public const string CommandBlockOrangeTheme = "pack://application:,,,/CBHK;component/ControlDictionary/CommandBlockOrangeTheme.xaml";
        public const string CommandBlockBlueGreenTheme = "pack://application:,,,/CBHK;component/ControlDictionary/CommandBlockBlueGreenTheme.xaml";
        public const string CommandBlockPurpleTheme = "pack://application:,,,/CBHK;component/ControlDictionary/CommandBlockPurpleTheme.xaml";
        public const string CustomTheme = "pack://application:,,,/CBHK;component/ControlDictionary/CustomTheme.xaml";
        public const string CommonForeground = "CommonForeground";
        public const string CommonBackground = "CommonBackground";
        public const string VisualFileName = "pack://application:,,,/CBHK;component/ControlDictionary/Visual.xaml";
        public const string CustomWindowBackgroundBrushKey = "CustomWindowBackgroundBrush";

        public static string GetThemeUri(WindowThemeType themeType)
        {
            return themeType switch
            {
                WindowThemeType.CommandBlockOrange => CommandBlockOrangeTheme,
                WindowThemeType.CommandBlockBlueGreen => CommandBlockBlueGreenTheme,
                WindowThemeType.CommandBlockPurple => CommandBlockPurpleTheme,
                _ => CustomTheme,
            };
        }
    }
}