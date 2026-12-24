using System.Windows;

namespace CBHK.View.Generator
{
    public partial class WrittenBookView
    {
        private bool immersiveWindowActive;
        private WindowStyle savedWindowStyle;
        private ResizeMode savedResizeMode;
        private WindowState savedWindowState;
        private double savedLeft;
        private double savedTop;
        private double savedWidth;
        private double savedHeight;

        private void ApplyImmersiveWindowState(bool enter)
        {
            if (enter == immersiveWindowActive)
            {
                return;
            }
            if (enter)
            {
                savedWindowStyle = WindowStyle;
                savedResizeMode = ResizeMode;
                savedWindowState = WindowState;
                savedLeft = Left;
                savedTop = Top;
                savedWidth = Width;
                savedHeight = Height;
                immersiveWindowActive = true;
                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Maximized;
            }
            else
            {
                immersiveWindowActive = false;
                WindowState = WindowState.Normal;
                WindowStyle = savedWindowStyle;
                ResizeMode = savedResizeMode;
                if (savedWindowState == WindowState.Normal)
                {
                    Left = savedLeft;
                    Top = savedTop;
                    Width = savedWidth;
                    Height = savedHeight;
                }
                else
                {
                    WindowState = savedWindowState;
                }
            }
        }
    }
}
