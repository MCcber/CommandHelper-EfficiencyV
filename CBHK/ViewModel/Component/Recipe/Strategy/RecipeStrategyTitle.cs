using CBHK.Model.Data;
using CBHK.Utility.Common;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    /// <summary>配方策略页签标题的稳定本地化键：Data.Recipe.&lt;RecipeType&gt;。</summary>
    public static class RecipeStrategyTitle
    {
        #region Method
        public static LocalizedText For(RecipeType kind, string fallbackText)
        {
            return LocalizedText.From($"Data.Recipe.{kind}", fallbackText);
        }
        #endregion
    }
}
