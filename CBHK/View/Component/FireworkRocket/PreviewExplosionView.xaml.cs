using CBHK.CustomControl.Input;
using CBHK.ViewModel.Component.FireworkRocket;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CBHK.View.Component.FireworkRocket
{
    /// <summary>
    /// PreviewExplosionView.xaml 的交互逻辑
    /// </summary>
    public partial class PreviewExplosionView
    {
        #region Field
        /// <summary>
        /// 鼠标按下后移动超过该距离（DIP）才认为用户在拖拽视口，隐藏手掌提示
        /// </summary>
        private const double OrbitHintDragThreshold = 4;
        private Point orbitPointerDownPoint;
        private bool orbitPointerPressed;
        private bool orbitHintsHidden;
        private bool cameraOrbiting;
        private Point cameraOrbitLast;
        #endregion

        public PreviewExplosionView()
        {
            InitializeComponent();
            DataContextChanged += PreviewExplosionView_DataContextChanged;
            Loaded += PreviewExplosionView_Loaded;
            PreviewViewport.SizeChanged += PreviewViewport_SizeChanged;
            PreviewViewport.PreviewMouseDown += PreviewViewport_PreviewMouseDown;
            PreviewViewport.PreviewMouseMove += PreviewViewport_PreviewMouseMove;
            PreviewViewport.PreviewMouseUp += PreviewViewport_PreviewMouseUp;
            PreviewViewport.LostMouseCapture += PreviewViewport_LostMouseCapture;
            PreviewViewport.PreviewMouseLeftButtonDown += PreviewViewport_OrbitButtonDown;
            PreviewViewport.PreviewMouseRightButtonDown += PreviewViewport_OrbitButtonDown;
            PreviewViewport.PreviewMouseMove += PreviewViewport_OrbitMove;
            PreviewViewport.PreviewMouseLeftButtonUp += PreviewViewport_OrbitButtonUp;
            PreviewViewport.PreviewMouseRightButtonUp += PreviewViewport_OrbitButtonUp;
            PreviewViewport.PreviewMouseWheel += PreviewViewport_OrbitWheel;
            TimelineBox.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(TimelineBox_Click));
        }

        #region 方法
        /// <summary>
        /// 视口改用 WPF 原生 Viewport3D（烟花模型是 WPF Media3D 几何与动画），DataContext 就绪后挂上视图模型共享的相机对象。
        /// 相机拖拽/滚轮由这里接管，调用视图模型的 OrbitCamera / ZoomCamera 绕火箭空对象旋转和缩放。
        /// </summary>
        private void PreviewExplosionView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            AttachCamera();
        }

        private void PreviewExplosionView_Loaded(object sender, RoutedEventArgs e)
        {
            AttachCamera();
        }

        private void AttachCamera()
        {
            if (DataContext is PreviewExplosionViewModel viewModel && !ReferenceEquals(PreviewViewport.Camera, viewModel.Camera))
            {
                PreviewViewport.Camera = viewModel.Camera;
            }
        }

        /// <summary>
        /// 视口尺寸变化时只更新粒子像素缩放，不重置用户用 Helix 调整好的相机
        /// </summary>
        private void PreviewViewport_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (DataContext is PreviewExplosionViewModel viewModel)
            {
                viewModel.UpdateViewportSize(e.NewSize.Width, e.NewSize.Height);
            }
        }

        /// <summary>
        /// 记录按下位置，用于区分单击与真正拖拽视口
        /// </summary>
        private void PreviewViewport_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            orbitPointerDownPoint = e.GetPosition(PreviewViewport);
            orbitPointerPressed = true;
        }

        private void PreviewViewport_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!orbitPointerPressed)
            {
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed
                && e.MiddleButton != MouseButtonState.Pressed
                && e.RightButton != MouseButtonState.Pressed)
            {
                orbitPointerPressed = false;
                RestoreOrbitHints();
                return;
            }
            if (orbitHintsHidden)
            {
                return;
            }
            Point current = e.GetPosition(PreviewViewport);
            Vector delta = current - orbitPointerDownPoint;
            if (Math.Abs(delta.X) >= OrbitHintDragThreshold || Math.Abs(delta.Y) >= OrbitHintDragThreshold)
            {
                orbitHintsHidden = true;
                SetOrbitHintsVisible(false);
            }
        }

        private void PreviewViewport_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Released
                && e.MiddleButton == MouseButtonState.Released
                && e.RightButton == MouseButtonState.Released)
            {
                orbitPointerPressed = false;
                RestoreOrbitHints();
            }
        }

        private void PreviewViewport_LostMouseCapture(object sender, MouseEventArgs e)
        {
            orbitPointerPressed = false;
            cameraOrbiting = false;
            RestoreOrbitHints();
        }

        private void PreviewViewport_OrbitButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (DataContext is not PreviewExplosionViewModel)
            {
                return;
            }
            cameraOrbiting = true;
            cameraOrbitLast = e.GetPosition(PreviewViewport);
            PreviewViewport.CaptureMouse();
            e.Handled = true;
        }

        private void PreviewViewport_OrbitMove(object sender, MouseEventArgs e)
        {
            if (!cameraOrbiting || DataContext is not PreviewExplosionViewModel viewModel)
            {
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed && e.RightButton != MouseButtonState.Pressed)
            {
                cameraOrbiting = false;
                return;
            }
            Point current = e.GetPosition(PreviewViewport);
            double dx = current.X - cameraOrbitLast.X;
            double dy = current.Y - cameraOrbitLast.Y;
            cameraOrbitLast = current;
            viewModel.OrbitCamera(dx, dy);
            e.Handled = true;
        }

        private void PreviewViewport_OrbitButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!cameraOrbiting)
            {
                return;
            }
            cameraOrbiting = false;
            if (PreviewViewport.IsMouseCaptured)
            {
                PreviewViewport.ReleaseMouseCapture();
            }
            e.Handled = true;
        }

        private void PreviewViewport_OrbitWheel(object sender, MouseWheelEventArgs e)
        {
            if (DataContext is PreviewExplosionViewModel viewModel)
            {
                viewModel.ZoomCamera(e.Delta / 120.0);
                e.Handled = true;
            }
        }

        private void RestoreOrbitHints()
        {
            if (!orbitHintsHidden)
            {
                return;
            }
            orbitHintsHidden = false;
            SetOrbitHintsVisible(true);
        }

        /// <summary>
        /// 点击播放按钮：从当前时间轴位置继续播放，已到终点则从 0 重新播放
        /// </summary>
        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is PreviewExplosionViewModel viewModel)
            {
                viewModel.Play();
            }
        }

        /// <summary>
        /// 数字框获得焦点即暂停自动播放，避免时间显示在用户输入时被覆盖
        /// </summary>
        private void TimelineBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (DataContext is PreviewExplosionViewModel viewModel)
            {
                viewModel.PausePlayback();
            }
        }

        /// <summary>
        /// 数字框按 Enter 立即提交，不必先移走焦点
        /// </summary>
        private void TimelineBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
            {
                return;
            }
            if (sender is VectorNumbericUpDown numberBox)
            {
                CommitTimelineText(numberBox);
                FindVisualChild<TextBox>(numberBox)?.SelectAll();
            }
            e.Handled = true;
        }

        /// <summary>
        /// 右侧数字框的上下步进按钮修改文本后立即提交到时间轴
        /// </summary>
        private void TimelineBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is VectorNumbericUpDown numberBox)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => CommitTimelineText(numberBox)));
            }
        }

        private void CommitTimelineText(VectorNumbericUpDown numberBox)
        {
            if (DataContext is PreviewExplosionViewModel viewModel)
            {
                viewModel.TimelineText = numberBox.Text;
            }
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match)
                {
                    return match;
                }
                if (FindVisualChild<T>(child) is T nested)
                {
                    return nested;
                }
            }
            return null;
        }

        /// <summary>
        /// 拖动视口时隐藏两侧的手掌提示，结束时恢复
        /// </summary>
        private void SetOrbitHintsVisible(bool visible)
        {
            Visibility visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            LeftOrbitHint.Visibility = visibility;
            RightOrbitHint.Visibility = visibility;
        }
        #endregion
    }
}
