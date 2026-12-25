using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    public sealed class CraftingTableStrategy : IRecipeStrategy
    {
        #region Property
        public RecipeType Kind => RecipeType.CraftingTable;
        public string Uid => "crafting_table";
        public LocalizedText TitleText { get; } = RecipeStrategyTitle.For(RecipeType.CraftingTable, "工作台");
        public string Title => TitleText.Resolve();
        public IReadOnlyList<string> JsonTypes { get; } = ["crafting_shaped", "crafting_shapeless", "crafting_shapeness"];
        #endregion

        public RecipeEditorViewModelBase CreateEditor(IContainerProvider container)
        {
            return (RecipeEditorViewModelBase)container.Resolve(typeof(CraftingTableViewModel));
        }
    }
}
