using CBHK.Model.Generator.FireworkRokect;
using CBHK.ViewModel.Component.FireworkRocket;
using CBHK.ViewModel.Component.FireworkRocket.Event;
using Prism.Events;
using Prism.Ioc;
using System;

namespace CBHK.View.Component.FireworkRocket
{
    /// <summary>
    /// 预览窗口的组装点：订阅分页发来的预览请求，负责开窗、挂数据上下文和关窗后清理
    /// </summary>
    public sealed class FireworkPreviewPresenter
    {
        private readonly IContainerProvider container;

        /// <summary>
        /// 同一时刻只保留一个预览窗口
        /// </summary>
        private PreviewExplosionView previewView;

        public FireworkPreviewPresenter(IContainerProvider container, IEventAggregator eventAggregator)
        {
            this.container = container;
            //请求从 UI 线程发出，回调也回 UI 线程，窗口才能在这里创建
            eventAggregator.GetEvent<FireworkPreviewRequestedEvent>()
                .Subscribe(ShowPreview, ThreadOption.UIThread, false);
        }

        private void ShowPreview(FireworkExplosionDataContext context)
        {
            if (previewView is { IsVisible: true })
            {
                previewView.Activate();
                return;
            }

            //预览数据要点击时才存在，容器建不出带参的视图模型，这里按运行时参数解析
            PreviewExplosionViewModel viewModel = container.Resolve<PreviewExplosionViewModel>(
                (typeof(FireworkExplosionDataContext), context));
            previewView = container.Resolve<PreviewExplosionView>();
            previewView.DataContext = viewModel;
            previewView.Closed += PreviewExplosionView_Closed;
            previewView.Show();
        }

        private void PreviewExplosionView_Closed(object sender, EventArgs e)
        {
            if (sender is PreviewExplosionView view)
            {
                view.Closed -= PreviewExplosionView_Closed;
            }

            previewView = null;
        }
    }
}
