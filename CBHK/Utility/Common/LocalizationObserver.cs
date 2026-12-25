using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 语言变更观察者：把 <see cref="LocalizationService.LanguageChanged"/> 转成弱引用回调。
    /// 界面对象往往在 <see cref="LocalizationService.Instance"/> 创建之前就构造完成（例如主窗体先于设置页），
    /// 因此这里允许延迟挂接：服务就绪后首次挂接会立即补发一次刷新，确保初始语言也能落到文本上。
    /// 订阅者必须持有 Subscribe 返回的 IDisposable（它同时保住回调委托），否则回调会被回收。
    /// </summary>
    public static class LocalizationObserver
    {
        #region Field
        private static readonly object SyncRoot = new();
        private static readonly List<WeakReference<LocalizationSubscription>> Listeners = [];
        private static LocalizationService attachedService;
        private static DispatcherTimer attachTimer;
        private static int attachAttempts;
        private const int MaxAttachAttempts = 50;
        #endregion

        #region Method
        public static IDisposable Subscribe(Action onLanguageChanged)
        {
            if (onLanguageChanged is null)
            {
                throw new ArgumentNullException(nameof(onLanguageChanged));
            }

            LocalizationSubscription subscription = new(onLanguageChanged);
            lock (SyncRoot)
            {
                PruneListeners();
                Listeners.Add(new WeakReference<LocalizationSubscription>(subscription));
            }
            EnsureAttached();
            return subscription;
        }

        /// <summary>确保已订阅当前 LocalizationService；服务尚未创建时排入 UI 队列重试。</summary>
        public static void EnsureAttached()
        {
            LocalizationService service = LocalizationService.Instance;
            bool newlyAttached = false;
            lock (SyncRoot)
            {
                if (service is null)
                {
                    ScheduleAttach();
                    return;
                }

                if (!ReferenceEquals(attachedService, service))
                {
                    if (attachedService is not null)
                    {
                        attachedService.LanguageChanged -= OnLanguageChanged;
                    }
                    attachedService = service;
                    service.LanguageChanged += OnLanguageChanged;
                    newlyAttached = true;
                    DispatcherTimer timer = attachTimer;
                    attachTimer = null;
                    if (timer is not null)
                    {
                        if (timer.Dispatcher is null || timer.Dispatcher.CheckAccess())
                        {
                            timer.Stop();
                        }
                        else
                        {
                            timer.Dispatcher.BeginInvoke(new Action(timer.Stop));
                        }
                    }
                    attachAttempts = 0;
                }
            }

            if (newlyAttached)
            {
                NotifyAll();
            }
        }

        internal static void Remove(LocalizationSubscription subscription)
        {
            lock (SyncRoot)
            {
                for (int i = Listeners.Count - 1; i >= 0; i--)
                {
                    if (Listeners[i].TryGetTarget(out LocalizationSubscription existing)
                        && ReferenceEquals(existing, subscription))
                    {
                        Listeners.RemoveAt(i);
                    }
                    else if (!Listeners[i].TryGetTarget(out _))
                    {
                        Listeners.RemoveAt(i);
                    }
                }
            }
        }

        private static void OnLanguageChanged() => NotifyAll();

        private static void NotifyAll()
        {
            List<LocalizationSubscription> snapshot = [];
            lock (SyncRoot)
            {
                PruneListeners();
                foreach (WeakReference<LocalizationSubscription> reference in Listeners)
                {
                    if (reference.TryGetTarget(out LocalizationSubscription subscription))
                    {
                        snapshot.Add(subscription);
                    }
                }
            }

            if (snapshot.Count == 0)
            {
                return;
            }

            void InvokeAll()
            {
                foreach (LocalizationSubscription subscription in snapshot)
                {
                    subscription.Invoke();
                }
            }

            Dispatcher dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(InvokeAll));
            }
            else
            {
                InvokeAll();
            }
        }

        private static void PruneListeners()
        {
            for (int i = Listeners.Count - 1; i >= 0; i--)
            {
                if (!Listeners[i].TryGetTarget(out _))
                {
                    Listeners.RemoveAt(i);
                }
            }
        }

        private static void ScheduleAttach()
        {
            if (attachTimer is not null || attachAttempts >= MaxAttachAttempts)
            {
                return;
            }

            Dispatcher dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null)
            {
                return;
            }

            DispatcherTimer timer = new(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, OnAttachTimerTick, dispatcher);
            attachTimer = timer;
            timer.Start();
        }

        private static void OnAttachTimerTick(object sender, EventArgs e)
        {
            if (LocalizationService.Instance is not null)
            {
                DispatcherTimer timer = attachTimer;
                attachTimer = null;
                timer?.Stop();
                EnsureAttached();
                return;
            }

            attachAttempts++;
            if (attachAttempts >= MaxAttachAttempts)
            {
                attachTimer?.Stop();
                attachTimer = null;
            }
        }
        #endregion
    }

    /// <summary>一次语言刷新订阅，同时负责保住回调委托；调用方需要持有本对象。</summary>
    public sealed class LocalizationSubscription : IDisposable
    {
        #region Field
        private Action callback;
        #endregion

        #region Method
        internal LocalizationSubscription(Action callback)
        {
            this.callback = callback;
        }

        internal void Invoke()
        {
            Action current = Volatile.Read(ref callback);
            if (current is null)
            {
                return;
            }

            try
            {
                current();
            }
            catch (Exception error)
            {
                Debug.WriteLine("Localization refresh failed: " + error);
            }
        }

        public void Dispose()
        {
            Action current = Interlocked.Exchange(ref callback, null);
            if (current is not null)
            {
                LocalizationObserver.Remove(this);
            }
        }
        #endregion
    }
}
