using System;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 纹饰与 <see cref="ItemStack"/> 之间的换算：往物品数据里写一条纹饰、读出来、再抹掉。
    /// <para>
    /// 两种写法共用同一份值形状 <c>{material:"minecraft:x",pattern:"minecraft:y"}</c>，
    /// 差别只在键名：1.20–1.20.4 是 <c>Trim</c> 标签，1.20.5 起是 <c>minecraft:trim</c> 组件。
    /// 写出层负责把整段包进 <c>tag:{}</c> 或 <c>components:{}</c>，所以这里只改文本里的键。
    /// </para>
    /// <para>
    /// 读宽写严。读的时候两套键名都认：版本一切换，物品上留的还是上一版写法的键，读不出来纹饰
    /// 会从界面上凭空消失，而数据还在物品里、被原样写进命令。写的时候只留当前版本认的那一套，
    /// 由 <see cref="Apply"/> 在写出前收紧（先抹掉两套键名再写当前的一套）——收拾发生在写出那一步，
    /// 换版本那条路上不碰物品数据。
    /// </summary>
    public static class ArmorTrimCodec
    {
        #region Field
        private const string TagKey = "Trim";
        private const string ComponentKey = "minecraft:trim";
        #endregion

        #region 方法
        /// <summary>写法的键名；<see cref="TrimSyntax.None"/> 没有键名。</summary>
        public static string KeyOf(TrimSyntax syntax)
        {
            return syntax switch
            {
                TrimSyntax.Tag => TagKey,
                TrimSyntax.Component => ComponentKey,
                _ => null,
            };
        }

        /// <summary>另一套写法的键名。读宽要用它：版本换了，物品上留的是上一版写法的键。</summary>
        private static string OtherKeyOf(TrimSyntax syntax)
        {
            return syntax switch
            {
                TrimSyntax.Tag => ComponentKey,
                TrimSyntax.Component => TagKey,
                _ => null,
            };
        }

        /// <summary>把纹饰写进物品，返回一件新物品（原物品不变）。</summary>
        public static ItemStack Apply(ItemStack item, ArmorTrim trim, TrimSyntax syntax)
        {
            string key = KeyOf(syntax);
            if (item is null || key is null || trim is null || !trim.IsComplete)
            {
                return item;
            }

            // 写严：先抹掉两套键名再写当前这一套。切过版本的物品上可能留着另一套，
            // 不清掉就会一边显示这一份、一边把旧的那份也写出去。
            return item with { Components = SnbtEditor.Set(StripAll(item.Components), key, ValueOf(trim)) };
        }

        /// <summary>抹掉纹饰：两套键名都抹。没有纹饰时原样返回。</summary>
        public static ItemStack Remove(ItemStack item)
        {
            if (item is null)
            {
                return item;
            }

            return item with { Components = StripAll(item.Components) };
        }

        /// <summary>
        /// 读出物品上的纹饰。两套键名都认（读宽），但读不全就返回 false。
        /// <see cref="TrimSyntax.None"/> 一个都不认：那个版本表达不了纹饰。
        /// </summary>
        public static bool TryGet(ItemStack item, TrimSyntax syntax, out ArmorTrim trim)
        {
            trim = null;
            string key = KeyOf(syntax);
            if (item is null || key is null || !item.HasComponents)
            {
                return false;
            }

            if (!TryGetByKey(item, key, out trim) && !TryGetByKey(item, OtherKeyOf(syntax), out trim))
            {
                return false;
            }
            return trim.IsComplete;
        }

        /// <summary>
        /// 读出物品上任何一版写法的纹饰：<c>Trim</c> 标签与 <c>minecraft:trim</c> 组件都认，不分版本。
        /// 物品生成器交出来的装备可能自带纹饰文本，放进槽位时靠这一条把它收进 <see cref="TrimState"/>，
        /// 随后物品上的纹饰文本就抹掉——纹饰只留状态这一份真相。读不全返回 false。
        /// </summary>
        public static bool TryGetAny(ItemStack item, out ArmorTrim trim)
        {
            trim = null;
            if (item is null || !item.HasComponents)
            {
                return false;
            }

            if (!TryGetByKey(item, TagKey, out trim) && !TryGetByKey(item, ComponentKey, out trim))
            {
                return false;
            }
            return trim.IsComplete;
        }

        /// <summary>两套键名一起抹；结果为空时 <see cref="SnbtEditor"/> 会还回空串。</summary>
        private static string StripAll(string components)
        {
            return SnbtEditor.Remove(SnbtEditor.Remove(components, TagKey), ComponentKey);
        }

        private static string ValueOf(ArmorTrim trim)
        {
            return "{material:\"" + MinecraftId.WithNamespace(trim.Material)
                + "\",pattern:\"" + MinecraftId.WithNamespace(trim.Pattern) + "\"}";
        }

        private static bool TryGetByKey(ItemStack item, string key, out ArmorTrim trim)
        {
            trim = null;
            if (string.IsNullOrEmpty(key) || !item.HasComponents)
            {
                return false;
            }
            if (!SnbtEditor.TryGet(item.Components, key, out string valueText))
            {
                return false;
            }
            if (!SnbtEditor.TryGet(valueText, "pattern", out string pattern))
            {
                return false;
            }
            if (!SnbtEditor.TryGet(valueText, "material", out string material))
            {
                return false;
            }

            trim = new ArmorTrim(MinecraftId.StripNamespace(SnbtEditor.Unquote(pattern)),
                MinecraftId.StripNamespace(SnbtEditor.Unquote(material)));
            return trim.IsComplete;
        }
        #endregion
    }
}
