using System;
using System.Collections.Generic;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>#[since]/#[until] 版本门控的共享规则：since 含下限，until 不含上限；空约束视为不限制。</summary>
    public static class McdocVersionRange
    {
        public static bool Contains(string version, string since, string until)
        {
            return (string.IsNullOrEmpty(since) || McdocAttributeRegistry.CompareVersions(version, since) >= 0)
                && (string.IsNullOrEmpty(until) || McdocAttributeRegistry.CompareVersions(version, until) < 0);
        }

        public static (string Since, string Until) FromAttributes(IEnumerable<McdocAttribute> attributes)
        {
            string since = null;
            string until = null;
            if (attributes is null)
            {
                return (null, null);
            }
            foreach (McdocAttribute attribute in attributes)
            {
                if (attribute is null)
                {
                    continue;
                }
                string bound = attribute.Value?.AsString()?.Trim('"');
                if (string.IsNullOrEmpty(bound))
                {
                    continue;
                }
                if (string.Equals(attribute.Name, "since", StringComparison.Ordinal))
                {
                    since = bound;
                }
                else if (string.Equals(attribute.Name, "until", StringComparison.Ordinal))
                {
                    until = bound;
                }
            }
            return (since, until);
        }
    }
}
