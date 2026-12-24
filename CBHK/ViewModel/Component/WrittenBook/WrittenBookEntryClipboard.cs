using CBHK.Model.Generator.WrittenBook;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Text;
using System.Windows;

namespace CBHK.ViewModel.Generator
{
    /// <summary>专用格式标识剪切的 Entry，普通应用只读取正文或组件 JSON。</summary>
    internal static class WrittenBookEntryClipboard
    {
        private const string Format = "CBHK.WrittenBook.Entry.v1";
        // 缺少过滤文本时省略字段。反序列化显式 null 会产生 JValue，误触发创建过滤镜像。
        private static readonly JsonSerializerSettings Settings = new()
        {
            NullValueHandling = NullValueHandling.Ignore,
            DateParseHandling = DateParseHandling.None
        };

        public static void Write(WrittenBookEntryTransfer entry)
        {
            var data = new DataObject();
            data.SetText(entry.Value.Type == JTokenType.String
                ? entry.Value.Value<string>() : entry.Value.ToString(Formatting.None));
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(entry, Settings));
            using var stream = new MemoryStream(bytes);
            data.SetData(Format, stream, false);
            Clipboard.SetDataObject(data, true);
        }

        public static WrittenBookEntryTransfer Read(out string text)
        {
            IDataObject data = Clipboard.GetDataObject();
            text = data?.GetData(DataFormats.UnicodeText) as string;
            if (data?.GetDataPresent(Format, false) != true) return null;
            if (data.GetData(Format, false) is MemoryStream stream)
            {
                var entry = JsonConvert.DeserializeObject<WrittenBookEntryTransfer>(Encoding.UTF8.GetString(stream.ToArray()), Settings);
                if (entry?.Value != null && entry.Value.Type != JTokenType.Null) return entry;
            }
            throw new InvalidOperationException("剪贴板里的 Entry 数据无效。");
        }
    }
}
