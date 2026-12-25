using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using Prism.Ioc;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.Recipe.Strategy
{
    public sealed class SmithingTableStrategy : IRecipeStrategy
    {
        #region Property
        public RecipeType Kind => RecipeType.SmithingTable;
        public string Uid => "smithing_table";
        public LocalizedText TitleText { get; } = RecipeStrategyTitle.For(RecipeType.SmithingTable, "锻造台");
        public string Title => TitleText.Resolve();
        public IReadOnlyList<string> JsonTypes { get; } = ["smithing_transform", "smithing_trim"];
        #endregion

        public RecipeEditorViewModelBase CreateEditor(IContainerProvider container)
        {
            return (RecipeEditorViewModelBase)container.Resolve(typeof(SmithingTableViewModel));
        }
    }
}
