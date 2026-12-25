using CBHK.Model.Constant;
using CBHK.Model.Data;
using Prism.Events;

namespace CBHK.ViewModel.Component.Recipe
{
    /// <summary>
    /// 熔炉配方：一个材料槽 + 一个结果槽
    /// </summary>
    public class FurnaceViewModel : CookingRecipeViewModelBase
    {
        public FurnaceViewModel(IEventAggregator EventAggregator, RecipeSlotDropService DropStrategies, Resource resource)
            : base(EventAggregator, DropStrategies, resource)
        {
        }

        #region Property
        public override RecipeType Kind => RecipeType.Furnace;

        protected override string JsonType => "minecraft:smelting";

        protected override string SuccessMessage => "熔炉配方生成成功！";
        #endregion
    }
}
