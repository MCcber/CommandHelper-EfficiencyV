namespace CBHK.Model.Generator.Sign
{
    /// <summary>告示牌命令写出：版本差异只出现在这里。</summary>
    public static class SignCommandWriter
    {
        /// <summary>
        /// 把 NBT 片段包成命令。三条版本线：
        /// - 1.13 以前：give 的 NBT 写在 damage 位后面，物品只能用 standing_sign
        /// - 1.13 ~ 1.20.4：give 走物品 NBT（BlockEntityTag）
        /// - 1.20.5 起：物品 NBT 被组件取代，give 必须写 [block_entity_data=…]（setblock 不受影响）
        /// </summary>
        public static string Build(SignOutputProfile profile, string signId, string data, bool give)
        {
            string payload = data ?? string.Empty;
            if (give)
            {
                if (!profile.Is1130OrLater)
                {
                    // 1.13 以前是 /give <玩家> <物品> [数量] [损伤值] [NBT]：NBT 前必须有空格
                    return "/give @p standing_sign 1 0" + (payload.Length > 0 ? " {BlockEntityTag:" + payload + "}" : "");
                }
                if (profile.Is1205OrLater)
                {
                    return "/give @p " + signId + (payload.Length > 0 ? "[block_entity_data=" + payload + "]" : "") + " 1";
                }
                return "/give @p " + signId + (payload.Length > 0 ? "{BlockEntityTag:" + payload + "}" : "");
            }

            // 放置：方块实体的 NBT 一直是花括号写法，1.20.5 的组件改动不影响它
            if (profile.Is1130OrLater)
            {
                return "/setblock ~ ~1 ~ " + signId + payload;
            }
            return "/setblock ~ ~1 ~ standing_sign" + (payload.Length > 0 ? " " + payload : "");
        }
    }
}
