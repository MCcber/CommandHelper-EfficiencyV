using System;
using System.Collections.Generic;
using System.Windows;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 语言切换订阅助手：供拥有视图加载/卸载生命周期的视图模型使用，订阅时把回调切回 UI 线程。
    /// </summary>
    public sealed class LocalizedLanguageSubscription
    {
        private readonly Action handler;
        private ILocalizationLookup lookup;
        private bool subscribed;

        public LocalizedLanguageSubscription(Action handler)
        {
            this.handler = handler ?? throw new ArgumentNullException(nameof(handler));
        }

        public void Subscribe()
        {
            if (subscribed)
            {
                return;
            }
            lookup = LocalizationService.Instance;
            if (lookup is null)
            {
                return;
            }
            lookup.LanguageChanged += HandleLanguageChanged;
            subscribed = true;
        }

        public void Unsubscribe()
        {
            if (!subscribed)
            {
                return;
            }
            if (lookup is not null)
            {
                lookup.LanguageChanged -= HandleLanguageChanged;
            }
            lookup = null;
            subscribed = false;
        }

        private void HandleLanguageChanged()
        {
            DispatchToUi(handler);
        }

        internal static void DispatchToUi(Action action)
        {
            if (action is null)
            {
                return;
            }
            if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(action);
                return;
            }
            action();
        }
    }

    /// <summary>
    /// 弱引用语言切换通知：供没有视图生命周期可退订的视图模型（如按页创建的页面视图模型）注册刷新回调，
    /// 静态事件只弱引用回调委托，回调由视图模型字段强引用，视图模型释放后自动失效。
    /// </summary>
    public static class LocalizationLanguageMonitor
    {
        private static readonly List<WeakReference<Action>> Handlers = [];
        private static readonly object Gate = new();
        private static ILocalizationLookup observedLookup;

        public static void Register(Action handler)
        {
            if (handler is null)
            {
                return;
            }
            lock (Gate)
            {
                EnsureSubscribedLocked();
                Handlers.Add(new WeakReference<Action>(handler));
            }
        }

        private static void EnsureSubscribedLocked()
        {
            ILocalizationLookup current = LocalizationService.Instance;
            if (ReferenceEquals(current, observedLookup))
            {
                return;
            }
            if (observedLookup is not null)
            {
                observedLookup.LanguageChanged -= HandleLanguageChanged;
            }
            observedLookup = current;
            if (observedLookup is not null)
            {
                observedLookup.LanguageChanged += HandleLanguageChanged;
            }
        }

        private static void HandleLanguageChanged()
        {
            List<Action> alive = [];
            lock (Gate)
            {
                EnsureSubscribedLocked();
                for (int index = Handlers.Count - 1; index >= 0; index--)
                {
                    if (Handlers[index].TryGetTarget(out Action handler))
                    {
                        alive.Add(handler);
                    }
                    else
                    {
                        Handlers.RemoveAt(index);
                    }
                }
            }

            LocalizedLanguageSubscription.DispatchToUi(() =>
            {
                foreach (Action handler in alive)
                {
                    try
                    {
                        handler();
                    }
                    catch
                    {
                        // 单个视图刷新失败不影响其它视图模型
                    }
                }
            });
        }
    }
}
