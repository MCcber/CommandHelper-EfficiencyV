namespace CBHK.Model.Preview
{
    /// <summary>
    /// 预览区那几行提示。三类来源各占一个槽位，互不覆盖：
    /// 场景（缺模型、解析失败、部位绑定攒下的话）、
    /// 目录（盔甲资源包与 attachable 定义读不成的原因）、
    /// 装备（某件盔甲画不出来、缺图集或缺遮罩）。
    /// <para>
    /// 展示时「场景 + 目录」合成第一行，装备单独第二行。分两个槽位不是为了排版：
    /// 目录提示是资源包级的、装备提示是物品级的，两者同时成立时都要看得见——
    /// 挤在一个槽位里，后写的那条就会把先写的顶掉。
    /// </para>
    /// </summary>
    public sealed class PreviewNotes
    {
        #region Field
        /// <summary>同一行里两段话的分隔符。</summary>
        public const string Separator = "；";

        private string scene = "";
        private string catalog = "";
        private string armor = "";
        #endregion

        #region Property
        /// <summary>场景本身的话。</summary>
        public string Scene => scene;

        /// <summary>盔甲资源包与 attachable 目录的话。</summary>
        public string Catalog => catalog;

        /// <summary>装备层的话。</summary>
        public string Armor => armor;

        /// <summary>第一行：场景与目录合成一段，谁先谁后由写入顺序决定，但两段都在。</summary>
        public string ResourceText => Join(scene, catalog);

        /// <summary>第二行：装备自己一段。</summary>
        public string ArmorText => armor;

        public bool HasResourceText => ResourceText.Length > 0;

        public bool HasArmorText => armor.Length > 0;
        #endregion

        #region 方法
        public void SetScene(string value) => scene = Clean(value);

        public void SetCatalog(string value) => catalog = Clean(value);

        public void SetArmor(string value) => armor = Clean(value);

        /// <summary>传 null 当清空：调用方多半是从 <c>out string</c> 里直接转过来的，不该让它先判空。</summary>
        private static string Clean(string value) => value is null ? "" : value.Trim();

        private static string Join(string left, string right)
        {
            if (left.Length == 0)
            {
                return right;
            }
            if (right.Length == 0)
            {
                return left;
            }
            return left + Separator + right;
        }
        #endregion
    }
}