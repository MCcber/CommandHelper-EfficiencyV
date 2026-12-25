using System;
using System.Windows.Markup;
using System.Windows.Media;

namespace CBHK.Utility.Common
{
    public class EnumBindingExtension(Type enumType) : MarkupExtension
    {
        #region Property
        public Brush DisplayPanelBrushKey { get; set; }
        public Brush MemberBrushKey { get; set; }
        #endregion

        #region Method
        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            if (enumType is null || !enumType.IsEnum)
            {
                throw new ArgumentException("Type must be an Enum");
            }

            // 稳定 ItemID = 枚举名；显示文本走 Enum.<类型>.<成员>，并订阅语言变更刷新
            return LocalizedOptionFactory.CreateEnumOptions(enumType);
        }
        #endregion
    }
}