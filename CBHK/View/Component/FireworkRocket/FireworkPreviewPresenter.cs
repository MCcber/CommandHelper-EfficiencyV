using CBHK.Model.Generator.FireworkRokect;
using CBHK.ViewModel.Component.FireworkRocket;
using CBHK.ViewModel.Component.FireworkRocket.Event;
using Prism.Events;
using Prism.Ioc;
using System;
using System.Windows;

namespace CBHK.View.Component.FireworkRocket
{
    /// <summary>
    /// 预览窗口的组装点：订阅分页发来的预览请求，负责开窗、挂数据上下文和关窗后清理
    /// </summary>
    public sealed class FireworkPreviewPresenter
    {
        #region Field
        private readonly IContainerProvider container;

        /// <summary>
        /// 同一时刻只保留一个预览窗口
        /// </summary>
        private PreviewExplosionView previewView;
        #endregion

        public FireworkPreviewPresenter(IContainerProvider container, IEventAggregator eventAggregator)
        {
            this.container = container;
            //请求从 UI 线程发出，回调也回 UI 线程，窗口才能在这里创建
            eventAggregator.GetEvent<FireworkPreviewRequestedEvent>()
                .Subscribe(ShowPreview, ThreadOption.UIThread, false);
        }

        #region 方法
        private void ShowPreview(FireworkExplosionDataContext context)
        {
            if (previewView is { IsVisible: true })
            {
                //再次点击预览时关掉旧窗口重建，新的形状、颜色和时长才会生效
                previewView.Close();
            }

            try
            {
                //预览数据要点击时才存在，容器建不出带参的视图模型，这里按运行时参数解析
                PreviewExplosionViewModel viewModel = container.Resolve<PreviewExplosionViewModel>(
                    (typeof(FireworkExplosionDataContext), context));
                previewView = container.Resolve<PreviewExplosionView>();
                previewView.DataContext = viewModel;
                previewView.Closed += PreviewExplosionView_Closed;
                previewView.Show();
                //窗口显示后启动上升与爆炸动画
                viewModel.StartPreview();
            }
            catch (Exception ex)
            {
                previewView = null;
                MessageBox.Show("无法打开烟花预览：" + ex.Message, "烟花预览",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PreviewExplosionView_Closed(object sender, EventArgs e)
        {
            if (sender is PreviewExplosionView view)
            {
                view.Closed -= PreviewExplosionView_Closed;
                if (view.DataContext is PreviewExplosionViewModel viewModel)
                {
                    viewModel.StopPreview();
                }
            }

            if (ReferenceEquals(previewView, sender))
            {
                previewView = null;
            }
        }
        #endregion
    }
}
