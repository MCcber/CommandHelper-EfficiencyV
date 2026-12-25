using CBHK.Model.Constant;
using CBHK.Model.Data;
using Prism.Events;

namespace CBHK.ViewModel.Component.Recipe
{
    /// <summary>
    /// 篝火配方：一个材料槽 + 一个结果槽
    /// </summary>
    public class CampfireViewModel : CookingRecipeViewModelBase
    {
        public CampfireViewModel(IEventAggregator EventAggregator, RecipeSlotDropService DropStrategies, Resource resource)
            : base(EventAggregator, DropStrategies, resource)
        {
        }

        #region Property
        public override RecipeType Kind => RecipeType.Campfire;

        protected override string JsonType => "minecraft:campfire_cooking";

        protected override string SuccessMessage => "篝火配方生成成功";
        #endregion
    }
}
