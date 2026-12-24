using CBHK.View.Component.WrittenBook;
using CBHK.View.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Windows;

namespace CBHK.ViewModel.Generator
{
    /// <summary>功能区视图本地状态：缩放比例与页面视图选中态。</summary>
    public partial class WrittenBookViewModel
    {
        [ObservableProperty]
        private double zoomPercent = 100;

        [ObservableProperty]
        private string selectedViewMode = "页面视图";

        public double ZoomScale => Math.Clamp(ZoomPercent, 50, 200) / 100.0;

        public event Action ZoomFitRequested;

        partial void OnZoomPercentChanged(double value)
        {
            OnPropertyChanged(nameof(ZoomScale));
        }

        partial void OnSelectedViewModeChanged(string value)
        {
            OnViewModePresentationChanged();
        }

        [RelayCommand]
        private void SetZoom100()
        {
            SetZoom(100);
        }

        [RelayCommand]
        private void ShowZoomDialog()
        {
            double? result = dialogService.ShowZoom(ZoomPercent);
            if (result.HasValue)
            {
                SetZoom(result.Value);
            }
        }

        [RelayCommand]
        private void FitPageWidth()
        {
            ZoomFitRequested?.Invoke();
        }

        [RelayCommand]
        private void SetViewMode(string mode)
        {
            if (mode is "页面视图" or "阅读视图" or "Web 版式视图" or "大纲视图" or "草稿视图")
            {
                SelectedViewMode = mode;
                Log("已切换到" + mode);
                return;
            }
            Log("不支持的视图模式：" + (mode ?? string.Empty));
        }

        public void SetZoom(double percent)
        {
            double clamped = Math.Clamp(percent, 50, 200);
            if (Math.Abs(clamped - ZoomPercent) > 0.01)
            {
                ZoomPercent = clamped;
            }
            else
            {
                OnPropertyChanged(nameof(ZoomScale));
            }
            Log("缩放 " + Math.Round(clamped).ToString() + "%");
        }
    }
}
