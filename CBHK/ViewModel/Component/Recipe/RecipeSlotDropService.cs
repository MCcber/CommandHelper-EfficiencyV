using CBHK.Interface.Component.Recipe;
using CBHK.Model.Data;

namespace CBHK.ViewModel.Component.Recipe
{
    /// <summary>配方槽位拖放规则：材料槽按多选追加/覆盖并维护 Tag 对齐，结果槽恒覆盖首项。</summary>
    public sealed class RecipeSlotDropService
    {
        public void Apply(RecipeSlotViewModel slot, ItemStructure item)
        {
            if (slot.Role == RecipeSlotRole.Result)
            {
                if (slot.Items.Count == 0)
                {
                    slot.Items.Add(item);
                }
                else
                {
                    slot.Items[0] = item;
                }
                slot.Refresh();
                return;
            }

            if (slot.Owner.MultiSelect || slot.Items.Count == 0)
            {
                slot.Items.Add(item);
            }
            else
            {
                slot.Items[0] = item;
            }
            slot.EnsureTagSlots();
            slot.Refresh();
        }
    }
}
