using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    public sealed class CampfireStrategy : IRecipeStrategy
    {
        #region Property
        public RecipeType Kind => RecipeType.Campfire;
        public string Uid => "campfire";
        public LocalizedText TitleText { get; } = RecipeStrategyTitle.For(RecipeType.Campfire, "篝火");
        public string Title => TitleText.Resolve();
        public IReadOnlyList<string> JsonTypes { get; } = ["campfire_cooking"];
        #endregion

        public RecipeEditorViewModelBase CreateEditor(IContainerProvider container)
        {
            return (RecipeEditorViewModelBase)container.Resolve(typeof(CampfireViewModel));
        }
    }
}
