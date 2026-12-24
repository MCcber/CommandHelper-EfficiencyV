using Newtonsoft.Json.Linq;
using System;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>页面包装（raw/filtered）的统一解包，键名一律大小写不敏感。</summary>
    internal readonly record struct WrittenBookPageTokenParts(JObject Wrapper, JToken Raw, JToken Filtered)
    {
        public JProperty RawProperty => Wrapper?.Property("raw", StringComparison.OrdinalIgnoreCase);
    }

    internal static class WrittenBookPageTokens
    {
        internal static WrittenBookPageTokenParts Unpack(JToken token)
        {
            if (token is JObject obj)
            {
                JProperty rawProperty = obj.Property("raw", StringComparison.OrdinalIgnoreCase);
                if (rawProperty is not null)
                {
                    return new WrittenBookPageTokenParts(obj, rawProperty.Value,
                        obj.GetValue("filtered", StringComparison.OrdinalIgnoreCase));
                }
            }
            return new WrittenBookPageTokenParts(null, token, null);
        }

        internal static JToken GetRaw(JToken token)
        {
            return Unpack(token).Raw;
        }
    }
}
