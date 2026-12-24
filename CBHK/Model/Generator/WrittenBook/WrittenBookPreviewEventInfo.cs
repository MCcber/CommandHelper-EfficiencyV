using System;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>预览区可响应的事件类别。</summary>
    public enum PreviewEventKind
    {
        Click,
        Hover
    }

    /// <summary>右侧预览区中一个可响应事件（点击或悬停）的解析结果。</summary>
    public sealed record WrittenBookPreviewEventInfo(
        PreviewEventKind Kind,
        string Action,
        string ActionLabel,
        string Value,
        bool IsActiveClick);

    /// <summary>悬停卡片左侧可显示的贴图种类（由 show_item / show_entity 决定）。</summary>
    public enum WrittenBookHoverIconKind
    {
        None,
        Item,
        Entity
    }

    /// <summary>预览区悬停卡片的标题、正文，以及左侧贴图的种类与原始 id（找不到贴图时由视图留空）。</summary>
    public sealed record WrittenBookHoverCard(
        string Header,
        string Body,
        WrittenBookHoverIconKind IconKind = WrittenBookHoverIconKind.None,
        string IconId = null);
}
