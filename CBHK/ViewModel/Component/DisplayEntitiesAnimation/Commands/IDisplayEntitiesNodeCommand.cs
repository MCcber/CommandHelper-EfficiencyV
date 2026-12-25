using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Editing;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

/// <summary>节点命令所需的窄交互契约：由适配器接到 IDisplayEntitiesDialogService。</summary>
public interface IDisplayEntitiesNodeCommandDialogs
{
    string Prompt(string title, string message, string initialText, Func<string, string> validate);

    string PickChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, string selectedId);

    IReadOnlyList<string> PickScriptFiles(string title, string initialDirectory);

    void ShowDocumentation(string title, string body);
}

public sealed class DisplayEntitiesNodeCommandDialogs : IDisplayEntitiesNodeCommandDialogs
{
    private readonly IDisplayEntitiesDialogService dialogs;

    public DisplayEntitiesNodeCommandDialogs(IDisplayEntitiesDialogService dialogs)
    {
        this.dialogs = dialogs;
    }

    public string Prompt(string title, string message, string initialText, Func<string, string> validate)
    {
        return dialogs?.Prompt(title, message, initialText, validate);
    }

    public string PickChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, string selectedId)
    {
        return dialogs?.PickSingleChoice(title, message, options, selectedId);
    }

    public IReadOnlyList<string> PickScriptFiles(string title, string initialDirectory)
    {
        return dialogs?.PickScriptFiles(title, initialDirectory);
    }

    public void ShowDocumentation(string title, string body)
    {
        dialogs?.ShowDocumentation(title, body);
    }
}

/// <summary>节点命令结果：区分执行/取消/拒绝，并可选返回需要更新的选择节点。</summary>
public enum DisplayEntitiesNodeCommandOutcome
{
    Executed,
    Cancelled,
    Rejected,
}

public sealed class DisplayEntitiesNodeCommandResult
{
    public DisplayEntitiesNodeCommandOutcome Outcome { get; init; }

    public string Message { get; init; } = string.Empty;

    public bool SelectionChanged { get; init; }

    public DisplayEntitiesAnimationNode SelectedNode { get; init; }

    public bool ContextChanged { get; init; }

    public DisplayEntitiesAnimationNode ContextNode { get; init; }

    public static DisplayEntitiesNodeCommandResult Executed(string message = null)
    {
        return new DisplayEntitiesNodeCommandResult
        {
            Outcome = DisplayEntitiesNodeCommandOutcome.Executed,
            Message = message ?? string.Empty,
        };
    }

    public static DisplayEntitiesNodeCommandResult ExecutedSelecting(DisplayEntitiesAnimationNode node, string message = null)
    {
        return new DisplayEntitiesNodeCommandResult
        {
            Outcome = DisplayEntitiesNodeCommandOutcome.Executed,
            Message = message ?? string.Empty,
            SelectionChanged = true,
            SelectedNode = node,
            ContextChanged = true,
            ContextNode = node,
        };
    }

    public static DisplayEntitiesNodeCommandResult ExecutedWithContext(DisplayEntitiesAnimationNode contextNode, bool changeSelection = false, DisplayEntitiesAnimationNode selectedNode = null, string message = null)
    {
        return new DisplayEntitiesNodeCommandResult
        {
            Outcome = DisplayEntitiesNodeCommandOutcome.Executed,
            Message = message ?? string.Empty,
            SelectionChanged = changeSelection,
            SelectedNode = selectedNode,
            ContextChanged = true,
            ContextNode = contextNode,
        };
    }

    public static DisplayEntitiesNodeCommandResult Cancelled()
    {
        return new DisplayEntitiesNodeCommandResult { Outcome = DisplayEntitiesNodeCommandOutcome.Cancelled };
    }

    public static DisplayEntitiesNodeCommandResult Rejected(string message)
    {
        return new DisplayEntitiesNodeCommandResult
        {
            Outcome = DisplayEntitiesNodeCommandOutcome.Rejected,
            Message = message ?? string.Empty,
        };
    }
}

/// <summary>节点命令的部署上下文：一次执行期间提供当前页签/节点/服务，不暴露编辑器 ViewModel 本身。</summary>
public sealed class DisplayEntitiesNodeCommandContext
{
    public DisplayEntitiesSceneTab Tab { get; init; }

    public DisplayEntitiesSceneSession Session => Tab?.Session;

    public System.Collections.ObjectModel.ObservableCollection<DisplayEntitiesAnimationNode> SceneNodes =>
        Tab?.SceneNodes ?? EmptyNodes;

    private static readonly System.Collections.ObjectModel.ObservableCollection<DisplayEntitiesAnimationNode> EmptyNodes = [];

    public DisplayEntitiesAnimationNode ContextNode { get; init; }

    public DisplayEntitiesAnimationNode SelectedNode { get; init; }

    public DisplayEntitiesAnimationNode TargetNode => ContextNode ?? SelectedNode;

    public bool HasActiveScene => Tab is not null;

    public IDisplayEntitiesNodeClipboard Clipboard { get; init; }

    public IDisplayEntitiesNodeCommandDialogs Dialogs { get; init; }

    public IDisplayEntitiesSceneInstantiationService InstantiationService { get; init; }

    public IDisplayEntitiesSceneTargetHost SceneTarget { get; init; }

    public IDisplayEntitiesFileHost FileHost { get; init; }

    public IDisplayEntitiesSceneTabHost TabHost { get; init; }

    public IDisplayEntitiesSolutionWorkspace SolutionWorkspace { get; init; }

    public IDisplayEntitiesSceneWorkspace SceneWorkspace { get; init; }

    public IDisplayEntitiesStatusReporter Reporter { get; init; }

    public Action StateChanged => () => Tab?.Session?.NotifyEdited();

    public void Report(string message)
    {
        if (!string.IsNullOrEmpty(message))
        {
            Reporter?.Report(message);
        }
    }

    public DisplayEntitiesAnimationNode FindNodeById(string nodeId)
    {
        return DisplayEntitiesNodeStructure.FindNodeById(SceneNodes, nodeId);
    }

    public bool RecordDiscreteEdit(string label, Action mutate)
    {
        if (Tab is null)
        {
            return false;
        }
        Tab.Session.RecordDiscreteEdit(label, mutate);
        return true;
    }
}
