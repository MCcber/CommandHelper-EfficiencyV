using System;
using System.Collections.Generic;
using CBHK.CustomControl.TextElement;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 成书中的一页。Id 是稳定身份，插入/删除页面不会让目录条目指向错误的页。
    /// </summary>
    public class WrittenBookPage
    {
        public Guid Id { get; init; } = Guid.NewGuid();

        public EnabledFlowDocument Document { get; set; }

        /// <summary>预览专用快照（含工程侧 Entry 换行间距，不写回文档与成书 JSON）；为空时预览直接使用 Document。</summary>
        public List<WrittenBookParagraphSnapshot> DisplaySnapshots { get; set; }
        internal WrittenBookDisplayOffsetMap DisplayOffsets { get; set; } = WrittenBookDisplayOffsetMap.Empty;

        public WrittenBookPageKind Kind { get; set; } = WrittenBookPageKind.Body;

        /// <summary>手动目录/目录库插入的静态目录页：可编辑正文页，不参与自动目录刷新。</summary>
        public bool IsManualToc { get; set; }

        /// <summary>目录库插入的静态目录页：普通可编辑正文页，不随自动/手动目录重新生成而删除。</summary>
        public bool IsTocGalleryPage { get; set; }

        public bool IsManagedToc => Kind == WrittenBookPageKind.Toc;
    }
}
