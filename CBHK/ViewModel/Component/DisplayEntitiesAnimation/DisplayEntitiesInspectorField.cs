using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Globalization;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation
{
    /// <summary>
    /// 检查器里的单个数值字段：滑块绑定限定在滑块区间内的显示值，数字框绑定节点实际值（按精度舍入）。
    /// 滑块因区间强制回写到界限值时会与当前显示值相等而被忽略，因此不会悄悄改写越界节点值。
    /// </summary>
    public sealed class DisplayEntitiesInspectorField : ObservableObject
    {
        private readonly Func<double> read;
        private readonly Action<double> write;
        private readonly Action<string, Action> applyEdit;

        internal DisplayEntitiesInspectorField(string label, double minimum, double maximum, int decimals, bool clampToRange, Func<double> read, Action<double> write, Action<string, Action> applyEdit)
        {
            Label = label;
            Minimum = minimum;
            Maximum = maximum;
            Decimals = decimals;
            ClampToRange = clampToRange;
            this.read = read;
            this.write = write;
            this.applyEdit = applyEdit;
        }

        public string Label { get; }

        public double Minimum { get; }

        public double Maximum { get; }

        public int Decimals { get; }

        public bool ClampToRange { get; }

        /// <summary>滑块双向绑定值：始终落在 [Minimum, Maximum] 内并已按精度舍入。</summary>
        public double SliderValue
        {
            get
            {
                return ClampDisplay(ReadSafe());
            }
            set
            {
                double normalized = Normalize(value);
                if (!IsFinite(normalized))
                {
                    return;
                }
                if (Math.Abs(normalized - ClampDisplay(ReadSafe())) < 1e-9)
                {
                    return;
                }
                ApplyValue(normalized);
            }
        }

        /// <summary>数字框双向绑定文本：解析失败时保留用户输入，有效数值才写回节点。</summary>
        public string NumberText
        {
            get
            {
                return FormatNumber(ReadSafe());
            }
            set
            {
                double parsed;
                if (!TryParse(value, out parsed))
                {
                    return;
                }
                double normalized = Normalize(parsed);
                if (!IsFinite(normalized))
                {
                    Refresh();
                    return;
                }
                double roundedCurrent = RoundOnly(ReadSafe());
                if (Math.Abs(normalized - roundedCurrent) < 1e-9)
                {
                    if (Math.Abs(parsed - normalized) > 1e-9)
                    {
                        Refresh();
                    }
                    return;
                }
                ApplyValue(normalized);
            }
        }

        /// <summary>节点值被其他入口改变（拖拽、撤销重做、切换选中节点）后刷新显示。</summary>
        public void Refresh()
        {
            OnPropertyChanged(nameof(SliderValue));
            OnPropertyChanged(nameof(NumberText));
        }

        private void ApplyValue(double normalized)
        {
            try
            {
                applyEdit("编辑" + Label, delegate { write(normalized); });
            }
            catch (InvalidOperationException)
            {
                // 写回被拒绝（例如零四元数）时保持节点原值，仅刷新显示。
            }
            Refresh();
        }

        private double ReadSafe()
        {
            try
            {
                double value = read();
                return IsFinite(value) ? value : Minimum;
            }
            catch (InvalidOperationException)
            {
                return Minimum;
            }
        }

        private double Normalize(double raw)
        {
            if (!IsFinite(raw))
            {
                return double.NaN;
            }
            double rounded = Math.Round(raw, Decimals, MidpointRounding.AwayFromZero);
            if (ClampToRange)
            {
                rounded = Math.Clamp(rounded, Minimum, Maximum);
            }
            if (Math.Abs(rounded) < 1e-12)
            {
                rounded = 0;
            }
            return rounded;
        }

        private double RoundOnly(double raw)
        {
            if (!IsFinite(raw))
            {
                return Minimum;
            }
            double rounded = Math.Round(raw, Decimals, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) < 1e-12)
            {
                rounded = 0;
            }
            return rounded;
        }

        private double ClampDisplay(double raw)
        {
            double rounded = RoundOnly(raw);
            if (rounded < Minimum)
            {
                return Minimum;
            }
            if (rounded > Maximum)
            {
                return Maximum;
            }
            return rounded;
        }

        private string FormatNumber(double value)
        {
            double rounded = RoundOnly(value);
            if (Decimals <= 0)
            {
                return rounded.ToString("0", CultureInfo.InvariantCulture);
            }
            string format = "0." + new string('#', Decimals);
            return rounded.ToString(format, CultureInfo.InvariantCulture);
        }

        private static bool TryParse(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }
            return IsFinite(value);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
