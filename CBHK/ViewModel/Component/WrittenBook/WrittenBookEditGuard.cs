using System;

namespace CBHK.ViewModel.Generator
{
    [Flags]
    internal enum WrittenBookEditChannel
    {
        None = 0,
        Restoring = 1,
        Reflowing = 2,
        OpeningBookSchema = 4,
        AdoptingSource = 8,
        SyncingSource = 16,
        RefreshingToc = 32,
        RefreshingPageEntries = 64,
        SyncingJump = 128
    }

    /// <summary>可嵌套的编辑通道抑制器：同一通道按引用计数生效，Dispose 时精确释放。</summary>
    internal sealed class WrittenBookEditGuard
    {
        private readonly int[] depths = new int[8];
        private WrittenBookEditChannel active;

        public WrittenBookEditChannel Active => active;

        public bool IsActive(WrittenBookEditChannel channel) => (active & channel) != 0 || depths[(int)Math.Log2((int)channel)] > 0;

        public void Acquire(WrittenBookEditChannel channel)
        {
            int index = (int)Math.Log2((int)channel);
            if (depths[index] == 0)
            {
                active |= channel;
            }
            depths[index]++;
        }

        public void Release(WrittenBookEditChannel channel)
        {
            int index = (int)Math.Log2((int)channel);
            if (depths[index] > 0 && --depths[index] == 0)
            {
                active &= ~channel;
            }
        }

        public void Set(WrittenBookEditChannel channel, bool value)
        {
            // 旧属性的 true/false 赋值是幂等的，不能增加或清空外层 Suppress 的深度。
            if (depths[(int)Math.Log2((int)channel)] != 0) return;
            if (value) active |= channel;
            else active &= ~channel;
        }

        public IDisposable Suppress(WrittenBookEditChannel channel)
        {
            bool restore = IsActive(channel);
            Acquire(channel);
            return new Scope(this, channel, restore);
        }

        private sealed class Scope : IDisposable
        {
            private WrittenBookEditGuard guard;
            private WrittenBookEditChannel channel;

            private readonly bool restore;

            public Scope(WrittenBookEditGuard guard, WrittenBookEditChannel channel, bool restore)
            {
                this.restore = restore;
                this.guard = guard;
                this.channel = channel;
            }

            public void Dispose()
            {
                guard?.Release(channel);
                if (restore) guard?.Set(channel, true);
                guard = null;
            }
        }
    }
}
