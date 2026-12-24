using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CBHK.View.Generator
{
    public partial class WrittenBookView
    {
        private bool toolTipScanPending;
        private int toolTipVisualCount = -1;
        private void InitializeToolTipDelays()
        {
            Loaded += WrittenBookView_ToolTipHookLoaded;
            RibbonTabControl.SelectionChanged += RibbonTabControl_ToolTipHookSelectionChanged;
            LayoutUpdated += WrittenBookView_ToolTipLayoutUpdated;
        }

        private void WrittenBookView_ToolTipHookLoaded(object sender, RoutedEventArgs e)
        {
            ScheduleToolTipDelayScan();
        }

        private void RibbonTabControl_ToolTipHookSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ScheduleToolTipDelayScan();
        }

        private void WrittenBookView_ToolTipLayoutUpdated(object sender, EventArgs e)
        {
            if (toolTipScanPending || CountVisualTree(this) != toolTipVisualCount)
            {
                ScanToolTipDelays();
            }
        }

        private void ScheduleToolTipDelayScan()
        {
            toolTipScanPending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (toolTipScanPending || CountVisualTree(this) != toolTipVisualCount)
                {
                    ScanToolTipDelays();
                }
            }));
        }

        private void ScanToolTipDelays()
        {
            toolTipScanPending = false;
            toolTipVisualCount = CountVisualTree(this);
            ApplyZeroToolTipDelaysToTree(this);
        }

        private static int CountVisualTree(DependencyObject root) => CBHK.Utility.VisualTreeSearch.CountVisuals(root);

        private static void ApplyZeroToolTipDelays(FrameworkElement element)
        {
            ToolTipService.SetInitialShowDelay(element, 0);
            ToolTipService.SetBetweenShowDelay(element, 0);
        }

        private static void ApplyZeroToolTipDelaysToTree(DependencyObject root)
        {
            foreach (DependencyObject node in CBHK.Utility.VisualTreeSearch.Descendants(root))
            {
                if (node is FrameworkElement element)
                {
                    ApplyZeroToolTipDelays(element);
                }
            }
        }
    }
}
