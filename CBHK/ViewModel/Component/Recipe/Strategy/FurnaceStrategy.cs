using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    public sealed class FurnaceStrategy : IRecipeStrategy
    {
        #region Property
        public RecipeType Kind => RecipeType.Furnace;
        public string Uid => "furnace";
        public LocalizedText TitleText { get; } = RecipeStrategyTitle.For(RecipeType.Furnace, "熔炉");
        public string Title => TitleText.Resolve();
        public IReadOnlyList<string> JsonTypes { get; } = ["smelting"];
        #endregion

        public RecipeEditorViewModelBase CreateEditor(IContainerProvider container)
        {
            return (RecipeEditorViewModelBase)container.Resolve(typeof(FurnaceViewModel));
        }
    }
}
