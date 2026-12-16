using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CBHK.Domain;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 版本下拉的清单来源。
    /// <para>
    /// 全应用同一份真相：部署目录 <c>Resource\Registries\*.json</c> 的文件名就是版本键，
    /// 进度、维度这些 mcdoc 驱动的页面读的是同一批数据。以前盔甲架页写死七个版本，
    /// 1.20.2 之后和 26.x 全都选不到，字段按旧版本过滤，界面上就是"少字段"。
    /// </para>
    /// <para>
    /// 下拉里新的放前面，所以这里把注册表的升序键倒置；第一项即默认版本。
    /// 注册表一份都没读到时退回 <see cref="Fallback"/>，至少控件不是空的。
    /// </para>
    /// </summary>
    public static class GameVersionList
    {
        /// <summary>注册表缺失时的兜底清单，倒序。至少覆盖命令写出层的四个分档。</summary>
        public static ImmutableArray<string> Fallback { get; } =
        [
            "26.3", "1.21.5", "1.20.5", "1.20.2", "1.13.0", "1.12.0", "1.9.0", "1.8.0",
        ];

        /// <summary>注册表的升序版本键 → 下拉用的倒序清单。空清单给兜底。</summary>
        public static ImmutableArray<string> From(IReadOnlyList<string> ascending)
        {
            return ascending is { Count: > 0 } ? [.. ascending.Reverse()] : Fallback;
        }
    }
}
