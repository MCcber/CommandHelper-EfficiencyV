using CBHK.Model.Generator.WrittenBook;
using System;
using System.Diagnostics;
using System.Windows;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 右侧预览区里可执行的 ClickEvent：open_url 打开系统浏览器，change_page 跳到指定页，copy_to_clipboard 写入剪贴板。
    /// run_command / suggest_command 等其余动作在预览层不响应，不会进入这里。
    /// </summary>
    public partial class WrittenBookViewModel
    {
        /// <summary>处理预览区点击了可执行片段。</summary>
        public void HandlePreviewClick(WrittenBookPreviewEventInfo info)
        {
            if (info is null || !info.IsActiveClick)
            {
                return;
            }
            FlushPendingSourceEdit();
            switch (info.Action)
            {
                case WrittenBookPreviewEventResolver.OpenUrlAction:
                    OpenPreviewUrl(info.Value);
                    break;
                case WrittenBookPreviewEventResolver.ChangePageAction:
                    NavigateFromPreview(info.Value);
                    break;
                case WrittenBookPreviewEventResolver.CopyToClipboardAction:
                    CopyPreviewText(info.Value);
                    break;
            }
        }

        private void OpenPreviewUrl(string value)
        {
            string target = value ?? string.Empty;
            if (string.IsNullOrWhiteSpace(target))
            {
                Log("未填写链接");
                return;
            }
            // 不校验链接格式：用户写什么就交给系统默认程序打开。
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = target,
                    UseShellExecute = true
                });
                Log("已打开链接：" + target);
            }
            catch (Exception exception)
            {
                Log("打开链接失败：" + exception.Message);
            }
        }

        private void NavigateFromPreview(string value)
        {
            if (!WrittenBookPreviewEventResolver.TryResolvePageIndex(value, WrittenBookPages.Count, out int index))
            {
                Log("页码超出范围：" + value);
                return;
            }
            if (CurrentPageIndex != index)
            {
                ActivatePage(index, false);
            }
        }

        private void CopyPreviewText(string value)
        {
            string text = value ?? string.Empty;
            if (text.Length == 0)
            {
                Log("没有可复制的文本");
                return;
            }
            try
            {
                Clipboard.SetText(text);
                Log("已复制到剪贴板：" + text);
            }
            catch (Exception exception)
            {
                Log("复制失败：" + exception.Message);
            }
        }
    }
}
