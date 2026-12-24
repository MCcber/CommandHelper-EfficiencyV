using System;
using System.Globalization;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>整数输入范围：负责钳制初值与校验/规范化用户输入。</summary>
    public readonly record struct WrittenBookNumberRange(int Min, int Max)
    {
        public int Clamp(int value) => Math.Clamp(value, Min, Max);

        public bool TryNormalize(decimal value, out string result)
        {
            if (value < Min || value > Max || value != decimal.Truncate(value))
            {
                result = string.Empty;
                return false;
            }
            result = ((int)value).ToString(CultureInfo.InvariantCulture);
            return true;
        }
    }
}
