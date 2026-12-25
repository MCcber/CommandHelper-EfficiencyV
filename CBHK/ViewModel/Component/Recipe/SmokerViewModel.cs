using CBHK.Model.Constant;
using CBHK.Model.Data;
using Prism.Events;

namespace CBHK.ViewModel.Component.Recipe
{
    /// <summary>
    /// 烟熏炉配方：一个材料槽 + 一个结果槽
    /// </summary>
    public class SmokerViewModel : CookingRecipeViewModelBase
    {
        public SmokerViewModel(IEventAggregator EventAggregator, RecipeSlotDropService DropStrategies, Resource resource)
            : base(EventAggregator, DropStrategies, resource)
        {
        }

        #region Property
        public override RecipeType Kind => RecipeType.Smoker;

        protected override string JsonType => "minecraft:smoking";

        protected override string SuccessMessage => "烟熏炉配方生成成功！";
        #endregion
    }
}
