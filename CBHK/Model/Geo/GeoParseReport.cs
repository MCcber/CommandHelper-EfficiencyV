using System.Collections.Immutable;

namespace CBHK.Model.Geo
{
    /// <summary>
    /// 解析报告：文件里声明了、但本程序不消费的东西。
    /// 它存在的前提是解析器不丢字段、也不按版本拒绝文件——否则"模型显示不对"只能靠猜。
    /// </summary>
    public sealed record GeoParseReport(
        ImmutableArray<string> Ignored,
        ImmutableArray<string> Diagnostics)
    {
        public static GeoParseReport Empty { get; } = new(ImmutableArray<string>.Empty, ImmutableArray<string>.Empty);

        public bool IsClean => Ignored.IsDefaultOrEmpty && Diagnostics.IsDefaultOrEmpty;
    }
}
