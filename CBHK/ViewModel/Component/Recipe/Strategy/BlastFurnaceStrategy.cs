using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    public sealed class BlastFurnaceStrategy : IRecipeStrategy
    {
        #region Property
        public RecipeType Kind => RecipeType.BlastFurnace;
        public string Uid => "blast_furnace";
        public LocalizedText TitleText { get; } = RecipeStrategyTitle.For(RecipeType.BlastFurnace, "高炉");
        public string Title => TitleText.Resolve();
        public IReadOnlyList<string> JsonTypes { get; } = ["blasting"];
        #endregion

        public RecipeEditorViewModelBase CreateEditor(IContainerProvider container)
        {
            return (RecipeEditorViewModelBase)container.Resolve(typeof(BlastFurnaceViewModel));
        }
    }
}
