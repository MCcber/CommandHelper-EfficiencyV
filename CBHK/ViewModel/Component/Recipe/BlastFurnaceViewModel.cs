using CBHK.Model.Constant;
using CBHK.Model.Data;
using Prism.Events;

namespace CBHK.ViewModel.Component.Recipe
{
    /// <summary>
    /// 高炉配方：一个材料槽 + 一个结果槽
    /// </summary>
    public class BlastFurnaceViewModel : CookingRecipeViewModelBase
    {
        public BlastFurnaceViewModel(IEventAggregator EventAggregator, RecipeSlotDropService DropStrategies, Resource resource)
            : base(EventAggregator, DropStrategies, resource)
        {
        }

        #region Property
        public override RecipeType Kind => RecipeType.BlastFurnace;

        protected override string JsonType => "minecraft:blasting";

        protected override string SuccessMessage => "高炉配方生成成功！";
        #endregion
    }
}
