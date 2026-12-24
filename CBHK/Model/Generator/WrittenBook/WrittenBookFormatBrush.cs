using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    internal sealed class WrittenBookFormatBrush
    {
        private JToken entry;
        public Guid? StyleId { get; private set; }
        public bool HasSample => entry != null;

        public bool Capture(JToken source, Guid? styleId)
        {
            entry = WrittenBookEntryFormatCodec.CaptureEntry(source);
            StyleId = HasSample ? styleId : null;
            return HasSample;
        }

        public string Apply(JObject root, IEnumerable<WrittenBookEntryTarget> targets)
        {
            JObject candidate = (JObject)root.DeepClone();
            foreach (WrittenBookEntryTarget target in targets)
                if (!WrittenBookEntryFormatCodec.TryApply(candidate, target.PageIndex, target.EntryIndex, entry, out string error))
                    return error;
            root.RemoveAll();
            foreach (JProperty property in candidate.Properties().ToList())
                root.Add(property);
            return null;
        }

        public void Clear()
        {
            entry = null;
            StyleId = null;
        }
    }
}
