using CBHK.Model.Data;
using CBHK.Utility.Common;
using CBHK.ViewModel.Component.Recipe;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.Interface.Component.Recipe
{
    /// <summary>
    /// 一种配方的策略：负责种类标识、页签标题、导入识别与编辑器实例的创建
    /// </summary>
    public interface IRecipeStrategy
    {
        #region Property
        RecipeType Kind { get; }

        /// <summary>
        /// 与菜单项 Uid 一致
        /// </summary>
        string Uid { get; }

        /// <summary>
        /// 页签标题的稳定本地化值对象（键 Data.Recipe.&lt;Kind&gt; + 中文兜底）
        /// </summary>
        LocalizedText TitleText { get; }

        /// <summary>
        /// 按当前界面语言解析的页签标题
        /// </summary>
        string Title { get; }

        /// <summary>
        /// 导入时识别的 minecraft 配方类型串
        /// </summary>
        IReadOnlyList<string> JsonTypes { get; }
        #endregion

        RecipeEditorViewModelBase CreateEditor(IContainerProvider container);
    }
}
