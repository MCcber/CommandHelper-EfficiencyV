using CBHK.Model.Generator.FireworkRokect;
using Prism.Events;

namespace CBHK.ViewModel.Component.FireworkRocket.Event
{
    /// <summary>
    /// 请求预览当前分页的烟花爆炸效果，载荷是这次预览需要的全部数据
    /// </summary>
    public sealed class FireworkPreviewRequestedEvent : PubSubEvent<FireworkExplosionDataContext>
    {
    }
}
