using CBHK.Utility.Data;

namespace CBHK.Model.Generator.Sign
{
    /// <summary>告示牌输出档案：版本阈值集中在此，页面能力位与命令写出共用同一份判断。</summary>
    public sealed record SignOutputProfile
    {
        public string VersionText { get; init; } = string.Empty;
        public bool Is1130OrLater { get; init; }
        public bool Is117OrLater { get; init; }
        public bool Is120OrLater { get; init; }
        public bool Is1205OrLater { get; init; }

        public static SignOutputProfile ForVersion(string version)
        {
            string target = version ?? string.Empty;
            return new SignOutputProfile
            {
                VersionText = target,
                Is1130OrLater = IsAtLeast(target, "1.13"),
                Is117OrLater = IsAtLeast(target, "1.17"),
                Is120OrLater = IsAtLeast(target, "1.20"),
                Is1205OrLater = IsAtLeast(target, "1.20.5"),
            };
        }

        public static bool IsAtLeast(string target, string minimum)
        {
            return !string.IsNullOrWhiteSpace(target) && !VersionRangeChecker.IsLessThan(target, minimum);
        }
    }
}
