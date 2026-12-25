using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    public sealed class SmokerStrategy : IRecipeStrategy
    {
        #region Property
        public RecipeType Kind => RecipeType.Smoker;
        public string Uid => "smoker";
        public LocalizedText TitleText { get; } = RecipeStrategyTitle.For(RecipeType.Smoker, "烟熏炉");
        public string Title => TitleText.Resolve();
        public IReadOnlyList<string> JsonTypes { get; } = ["smoking", "smoker"];
        #endregion

        public RecipeEditorViewModelBase CreateEditor(IContainerProvider container)
        {
            return (RecipeEditorViewModelBase)container.Resolve(typeof(SmokerViewModel));
        }
    }
}
