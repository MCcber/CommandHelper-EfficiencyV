using CBHK.Interface.Component.Recipe;
using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Utility.Data;
using Newtonsoft.Json.Linq;
using Prism.Events;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CBHK.ViewModel.Component.Recipe
{
    /// <summary>
    /// 熔炉/烟熏炉/高炉/篝火共用：一个材料槽 + 一个结果槽
    /// </summary>
    public abstract partial class CookingRecipeViewModelBase : RecipeEditorViewModelBase
    {
        protected CookingRecipeViewModelBase(IEventAggregator eventAggregator, RecipeSlotDropService dropStrategies, Resource resource)
            : base(eventAggregator, dropStrategies, resource)
        {
            MaterialSlot = new RecipeSlotViewModel(this, "material", RecipeSlotRole.Material, "材料");
            Slots.Add(MaterialSlot);
            ResultSlot = new RecipeSlotViewModel(this, "result", RecipeSlotRole.Result, "结果");
        }

        #region Property
        public RecipeSlotViewModel MaterialSlot { get; }

        public override bool SupportsExperience => true;
        public override bool SupportsCookingTime => true;

        /// <summary>
        /// minecraft 配方类型串，如 minecraft:smelting
        /// </summary>
        protected abstract string JsonType { get; }
        #endregion

        public override void LoadExternalData(JObject json)
        {
            if (json.SelectToken("ingredient") is JArray ingredients)
            {
                MultiSelect = true;
                foreach (JToken item in ingredients)
                {
                    AddMaterial(item);
                }
            }
            else if (json.SelectToken("ingredient") is JObject ingredient)
            {
                MultiSelect = false;
                AddMaterial(ingredient);
            }

            if (json.SelectToken("result") is JToken recipeResult)
            {
                ResultSlot.Items.Add(CreateItem(recipeResult.ToString().Replace("minecraft:", "")));
            }

            MaterialSlot.EnsureTagSlots();
            MaterialSlot.Refresh();
            ResultSlot.Refresh();
        }

        public override string BuildResult()
        {
            List<ItemStructure> materials = [.. MaterialSlot.Items];
            List<string> tags = [.. MaterialSlot.Tags];
            StringBuilder result = new("{\r\n  \"type\": \"" + JsonType + "\",");
            string groupData = GroupName.Length > 0 ? "\"group\":\"" + GroupName + "\"," : "";
            StringBuilder keyData = new();
            if (MultiSelect)
            {
                keyData.Append("\"ingredient\":[");
                for (int i = 0; i < materials.Count; i++)
                {
                    string itemID = RecipeSlotViewModel.GetItemId(materials[i]);
                    keyData.Append(Format.Ingredient(itemID, tags.Count > 0 && i < tags.Count ? tags[i] : "") + ",");
                }
                if (keyData.Length > 0 && keyData[keyData.Length - 1] == ',')
                {
                    keyData.Length -= 1;
                }
                keyData.Append("],");
            }
            else
            {
                keyData.Append("\"ingredient\":");
                string itemID = materials.Count > 0 ? RecipeSlotViewModel.GetItemId(materials[0]) : "";
                keyData.Append(Format.Ingredient(itemID, tags.Count > 0 ? tags[0] : "") + ",");
            }
            string resultItemID = ResultSlot.Items.Count > 0 ? RecipeSlotViewModel.GetItemId(ResultSlot.Items[0]) : "";
            string cookingTimeData = ",\"cookingtime\":" + (int)Cookingtime;
            string experienceData = ",\"experience\":" + (int)Experience + "}";
            string resultData = Format.ResultUsesItemStack
                ? "\"result\":" + Format.ResultObject(resultItemID) + "}"
                : "\"result\":\"minecraft:" + resultItemID + "\"";
            result.Append(groupData + keyData + resultData + cookingTimeData + experienceData);
            return result.ToString();
        }

        /// <summary>一条材料入槽，Tag 与物品下标对齐。</summary>
        private void AddMaterial(JToken item)
        {
            if (item.SelectToken("item") is not JToken itemIDObj)
            {
                return;
            }
            MaterialSlot.Items.Add(CreateItem(itemIDObj.ToString().Replace("minecraft:", "")));
            MaterialSlot.EnsureTagSlots();
            if (item.SelectToken("tag") is JToken itemTagObj)
            {
                MaterialSlot.Tags[MaterialSlot.Items.Count - 1] = itemTagObj.ToString();
            }
        }
    }
}
