using System;
using System.Windows.Media;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>
    /// 悬停卡片贴图解析：show_item 按 id、show_entity 按 type 到 ImageSet（<see cref="McdocItemTextures"/>）找贴图。
    /// 只按文件是否存在决定；ID 无效、缺字段或找不到贴图时返回 null，由卡片留空（不显示占位图）。
    /// 物品只认 &lt;id&gt;.png；实体优先 &lt;id&gt;.png（实体渲染图），没有再退回 &lt;id&gt;_spawn_egg.png。
    /// </summary>
    public static class WrittenBookHoverIconResolver
    {
        public static ImageSource Resolve(WrittenBookHoverCard card)
        {
            if (card is null || card.IconKind == WrittenBookHoverIconKind.None || string.IsNullOrWhiteSpace(card.IconId))
            {
                return null;
            }
            return Resolve(card.IconKind, card.IconId);
        }

        public static ImageSource Resolve(WrittenBookHoverIconKind kind, string id)
        {
            if (kind == WrittenBookHoverIconKind.None || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }
            string normalized = id.Trim();
            if (kind == WrittenBookHoverIconKind.Item)
            {
                return McdocItemTextures.Get(normalized);
            }
            if (kind == WrittenBookHoverIconKind.Entity)
            {
                if (normalized.EndsWith("_spawn_egg", StringComparison.OrdinalIgnoreCase))
                {
                    // "zombie_spawn_egg" 是物品 id，不是实体类型 id：不能把刷怪蛋贴图当成实体贴图显示。
                    return null;
                }
                return McdocItemTextures.Get(normalized) ?? McdocItemTextures.Get(normalized + "_spawn_egg");
            }
            return null;
        }
    }
}
