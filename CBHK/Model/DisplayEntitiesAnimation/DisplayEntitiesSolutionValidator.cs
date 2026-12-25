using CBHK.Utility.Common;
using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>解决方案检查发现的一条场景引用问题。</summary>
public sealed class DisplayEntitiesSceneIssue
{
    public int EntryIndex { get; init; }

    public string RelativePath { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    /// <summary>消息描述（模板键 + 命名参数），保存了校验时的语言无关信息，可按当前语言重新解析。</summary>
    public LocalizedMessage Descriptor { get; init; }

    /// <summary>是否属于缺失或内容无法解析的问题；文件占用、权限等暂时无法读取时为 false，不应从清单移除。</summary>
    public bool CanRemove { get; init; } = true;

    /// <summary>按当前语言解析消息；无描述时返回已解析的 Message。</summary>
    public string ResolveMessage(ILocalizationLookup lookup = null)
    {
        return Descriptor is not null ? Descriptor.Resolve(lookup) : Message;
    }
}

/// <summary>解决方案检查结果：可读取的场景数、节点总数与问题列表。</summary>
public sealed class DisplayEntitiesSolutionValidationReport
{
    public int SceneCount { get; internal set; }

    public int NodeCount { get; internal set; }

    public List<DisplayEntitiesSceneIssue> Issues { get; } = [];

    public bool HasIssues => Issues.Count > 0;
}

/// <summary>解决方案只读检查：逐条校验清单引用的场景是否存在、可读取且场景与节点结构合法；暂时无法读取的场景标记为不可移除。</summary>
public static class DisplayEntitiesSolutionValidator
{
    public static DisplayEntitiesSolutionValidationReport Validate(DisplayEntitiesSolution solution)
    {
        DisplayEntitiesSolutionValidationReport report = new();
        if (solution is null)
        {
            return report;
        }
        for (int index = 0; index < solution.Scenes.Count; index++)
        {
            string relative = solution.Scenes[index] ?? string.Empty;
            string scenePath = solution.ResolveScenePath(relative);
            if (string.IsNullOrEmpty(scenePath))
            {
                report.Issues.Add(CreateIssue(index, relative,
                    LocalizedMessage.Template("Message.DisplayEntities.InvalidPath", "路径无效或为空")));
                continue;
            }
            if (!File.Exists(scenePath))
            {
                report.Issues.Add(CreateIssue(index, relative,
                    LocalizedMessage.Template("Message.DisplayEntities.FileMissing", "文件不存在")));
                continue;
            }
            try
            {
                DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(scenePath);
                int nodeCount = DisplayEntitiesSceneNodeCounter.Count(document.LoadNodes());
                report.SceneCount++;
                report.NodeCount += nodeCount;
            }
            catch (InvalidDataException ex)
            {
                report.Issues.Add(CreateIssue(index, relative, LocalizedMessage.Raw(ex.Message)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                report.Issues.Add(CreateIssue(index, relative,
                    LocalizedMessage.Template("Message.DisplayEntities.UnableToReadScene", "无法读取场景：{error}", ("error", ex.Message)),
                    canRemove: false));
            }
        }
        return report;
    }

    private static DisplayEntitiesSceneIssue CreateIssue(int entryIndex, string relativePath, LocalizedMessage descriptor, bool canRemove = true)
    {
        return new DisplayEntitiesSceneIssue
        {
            EntryIndex = entryIndex,
            RelativePath = relativePath,
            Descriptor = descriptor,
            Message = descriptor is null ? string.Empty : descriptor.Resolve(),
            CanRemove = canRemove
        };
    }
}
