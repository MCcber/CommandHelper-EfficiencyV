using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>目录库条目：从正文选区保存的静态目录文本，只保存在工程中。</summary>
    public class WrittenBookTocGalleryEntry
    {
        public Guid Id { get; init; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public List<string> Lines { get; set; } = [];

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
