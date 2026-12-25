using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.FileTree;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        private sealed class ProbeSceneWorkspace : IDisplayEntitiesSceneWorkspace
        {
            public string RootDirectory => System.IO.Path.GetTempPath();
            public DisplayEntitiesSceneKind ReadSceneKind(string filePath) => DisplayEntitiesSceneKind.Block;
            public string CreateSceneFile(string directory, DisplayEntitiesSceneKind kind) => throw new NotSupportedException();
            public string NormalizeSceneFileName(string input) => input;
            public string ValidateFileName(string name) => null;
        }

        private sealed class ProbeHomeSettingsStore : IDisplayEntitiesHomeSettingsStore
        {
            public HashSet<string> Favorites { get; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> SceneFavorites { get; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> LoadFavorites() => new(Favorites, StringComparer.OrdinalIgnoreCase);
            public void SaveFavorites(IEnumerable<string> favorites)
            {
                Favorites.Clear();
                foreach (string item in favorites ?? []) Favorites.Add(item);
            }
            public HashSet<string> LoadSceneFavorites() => new(SceneFavorites, StringComparer.OrdinalIgnoreCase);
            public void SaveSceneFavorites(IEnumerable<string> favorites)
            {
                SceneFavorites.Clear();
                foreach (string item in favorites ?? []) SceneFavorites.Add(item);
            }
        }

        private sealed class ProbeIconProvider : IDisplayEntitiesIconProvider
        {
            public Geometry Resolve(string resourceKey) => null;
        }

        public static int DisplayEditorView()
        {
            Checks checks = new();
            try
            {
                Application app = WindowPerf.EnsureApplication();
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/CBHK;component/ControlDictionary/ChineseLocalizationResource.xaml", UriKind.Absolute),
                });
                new CBHK.Utility.Common.LocalizationService();
                CBHK.ViewModel.Component.DisplayEntitiesAnimation.DisplayEntitiesAnimationEditorViewModel viewModel = new(
                    null,
                    new DisplayEntitiesSceneWorkspace(),
                    null,
                    new ProbeIconProvider(),
                    null,
                    new ProbeHomeSettingsStore(),
                    new CBHK.Model.Constant.Resource());
                CBHK.View.Component.DisplayEntitiesAnimation.DisplayEntitiesAnimationEditorView view = new() { DataContext = viewModel };
                Window window = new()
                {
                    Content = view,
                    Width = 1400,
                    Height = 900,
                    Left = -4000,
                    Top = -4000,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                };
                window.Show();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                checks.That(view.IsLoaded, "展示实体编辑页 XAML 可加载", "");
                checks.That(view.FindName("SceneTree") is CBHK.CustomControl.Container.DisplayEntityTreeView
                    && view.FindName("FileTree") is CBHK.CustomControl.Container.DisplayEntityTreeView,
                    "场景树与文件树控件存在", "");
                checks.That(view.FindName("DisplayPreviewViewport") is CBHK.CustomControl.ThreeD.DisplayEntitiesPreviewViewport,
                    "真实预览视口控件存在", "");
                checks.That(view.FindResource("SceneTreeContextMenu") is CBHK.CustomControl.Container.VectorContextMenu
                    && view.FindResource("ScenePanelContextMenu") is CBHK.CustomControl.Container.VectorContextMenu
                    && view.FindResource("FileTreeContextMenu") is CBHK.CustomControl.Container.VectorContextMenu
                    && view.FindResource("FileTreeEmptyContextMenu") is CBHK.CustomControl.Container.VectorContextMenu,
                    "场景与文件系统上下文菜单资源可解析", "");
                CBHK.CustomControl.Container.VectorContextMenu fileMenu =
                    view.FindResource("FileTreeContextMenu") as CBHK.CustomControl.Container.VectorContextMenu;
                DisplayEntitiesFileNode probeMenuNode = new("probe.mcscene", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "probe.mcscene"),
                    false, DisplayEntitiesSceneKind.Block, new ProbeIconProvider(), DisplayEntitiesFileKind.Scene);
                IReadOnlyList<DisplayEntitiesFileMenuItem> builtEntries = viewModel.Files.BuildNodeContextMenu(probeMenuNode);
                CBHK.View.Component.DisplayEntitiesAnimation.Behaviors.DisplayEntitiesFileMenuPresenter.Populate(fileMenu, builtEntries, key => view.FindResource(key));
                checks.That(fileMenu is not null && fileMenu.Items.Count == builtEntries.Count
                    && fileMenu.Items.OfType<CBHK.CustomControl.Container.VectorTextMenuItem>().Any(item => item.Icon is not null),
                    "文件菜单 Presenter 渲染 VectorTextMenuItem 与图标",
                    $"entries={builtEntries.Count} items={fileMenu?.Items.Count}");
                List<CBHK.CustomControl.VectorButton.VectorToggleImageButton> toggles = [];
                CollectVisualChildren(view, toggles);
                checks.That(toggles.Count == 7 && toggles.All(button => Math.Abs(button.Width - 28) < 0.01 && Math.Abs(button.Height - 28) < 0.01),
                    "视口工具栏为 7 个 28 DIP 横向 Toggle 图标按钮",
                    $"count={toggles.Count}");
                Point[] togglePoints = toggles.Select(button => button.TransformToAncestor(view).Transform(new Point(0, 0))).ToArray();
                bool sameRow = togglePoints.Length > 1 && togglePoints.All(point => Math.Abs(point.Y - togglePoints[0].Y) <= 1.5);
                bool increasingX = togglePoints.Length > 1 && togglePoints.Zip(togglePoints.Skip(1), (left, right) => right.X > left.X).All(value => value);
                checks.That(togglePoints.Length == 7 && sameRow && increasingX
                    && togglePoints[0].X >= 0 && togglePoints[0].X < 500 && togglePoints[0].Y >= 0 && togglePoints[0].Y < 260,
                    "视口工具栏横向排列在视口顶部左侧",
                    togglePoints.Length > 0 ? $"first={togglePoints[0].X:F0},{togglePoints[0].Y:F0} last={togglePoints[^1].X:F0},{togglePoints[^1].Y:F0}" : "无按钮");
                string chineseTip = toggles.FirstOrDefault()?.ToolTip as string;
                checks.That(!string.IsNullOrWhiteSpace(chineseTip) && chineseTip.Contains("选择", StringComparison.Ordinal),
                    "视口按钮 ToolTip 中文资源已解析", chineseTip ?? "<null>");
                CBHK.Utility.Common.LocalizationService.Instance.ApplyLanguage("en-US");
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                string englishTip = toggles.FirstOrDefault()?.ToolTip as string;
                checks.That(!string.IsNullOrWhiteSpace(englishTip) && !string.Equals(chineseTip, englishTip, StringComparison.Ordinal),
                    "切换语言后视口按钮 ToolTip 刷新", englishTip ?? "<null>");
                window.Close();
            }
            catch (Exception ex)
            {
                checks.That(false, "展示实体编辑页视图加载", ex.GetType().Name + ": " + ex.Message);
            }
            return checks.Finish("--case display-editor-view");
        }

        private static void CollectVisualChildren<T>(DependencyObject root, List<T> result) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int index = 0; index < count; index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, index);
                if (child is T match)
                {
                    result.Add(match);
                }
                CollectVisualChildren(child, result);
            }
        }

        public static int DisplayFileTree()
        {
            Checks checks = new();
            string directory = CreateTempProbeDirectory("display-file-tree");
            try
            {
                string solutionPath = System.IO.Path.Combine(directory, "solution.mcsln");
                string scenePath = System.IO.Path.Combine(directory, "blocks.mcscene");
                File.WriteAllText(scenePath, @"{ ""type"": ""block_display"", ""nodes"": [] }");
                Directory.CreateDirectory(System.IO.Path.Combine(directory, "folder"));
                DisplayEntitiesSolution solution = new()
                {
                    FilePath = solutionPath,
                    Name = "solution",
                };
                solution.Scenes.Add("blocks.mcscene");

                Type treeType = typeof(DisplayEntitiesFileTree);
                ConstructorInfo constructor = treeType.GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    [typeof(IDisplayEntitiesSceneWorkspace), typeof(IDisplayEntitiesIconProvider), typeof(Action<string>)],
                    null);
                checks.That(constructor is not null, "找到文件树内部构造入口", "");
                if (constructor is null)
                {
                    return checks.Finish("--case display-file-tree");
                }
                DisplayEntitiesFileTree tree = (DisplayEntitiesFileTree)constructor.Invoke(
                    [new ProbeSceneWorkspace(), new ProbeIconProvider(), (Action<string>)(_ => { })]);
                MethodInfo refresh = treeType.GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
                checks.That(refresh is not null, "找到文件树 Refresh 入口", "");
                refresh?.Invoke(tree, [solution]);

                checks.That(tree.FileNodes.Count == 1 && tree.FileNodes[0].Name == "root" && tree.FileNodes[0].IsRoot
                    && tree.FileNodes[0].IsDirectory && tree.FileNodes[0].IsExpanded,
                    "文件系统顶层为固定 root 根目录", $"count={tree.FileNodes.Count} name={tree.FileNodes.FirstOrDefault()?.Name}");
                DisplayEntitiesFileNode root = tree.FileNodes.FirstOrDefault(node => node.IsRoot);
                checks.That(root is not null && root.FullPath == directory && root.Children.Any(child => child.IsDirectory && child.Name == "folder"),
                    "root 下显示实际文件夹（含空文件夹）",
                    string.Join(",", root?.Children.Select(child => child.Name) ?? []));
                checks.That(root is not null && root.Children.Any(child => !child.IsDirectory && child.Name == "blocks.mcscene"),
                    "root 下显示方案引用的场景文件", "");

                tree.ContextFileNode = root;
                checks.That(!tree.CanDeleteContextNode && !tree.CanRenameContextNode, "root 根目录不允许删除或重命名", "");
                DisplayEntitiesFileNode folder = root?.Children.FirstOrDefault(child => child.IsDirectory && child.Name == "folder");
                tree.ContextFileNode = folder;
                checks.That(folder is not null && tree.CanDeleteContextNode && tree.CanRenameContextNode,
                    "普通文件夹可删除可重命名", "");

                DisplayEntitiesSceneWorkspace workspace = new();
                string namingDirectory = System.IO.Path.Combine(directory, "naming");
                Directory.CreateDirectory(namingDirectory);
                string firstName = workspace.CreateSceneFile(namingDirectory, DisplayEntitiesSceneKind.Block);
                string secondName = workspace.CreateSceneFile(namingDirectory, DisplayEntitiesSceneKind.Item);
                string thirdName = workspace.CreateSceneFile(namingDirectory, DisplayEntitiesSceneKind.Text);
                checks.That(System.IO.Path.GetFileName(firstName) == "name.mcscene"
                    && System.IO.Path.GetFileName(secondName) == "name 2.mcscene"
                    && System.IO.Path.GetFileName(thirdName) == "name 3.mcscene",
                    "右击新建场景默认命名 name.mcscene 并统一 .mcscene 后缀、重名递增",
                    $"{System.IO.Path.GetFileName(firstName)}, {System.IO.Path.GetFileName(secondName)}, {System.IO.Path.GetFileName(thirdName)}");
                checks.That(workspace.NormalizeSceneFileName("custom") == "custom.mcscene"
                    && workspace.NormalizeSceneFileName("custom.mcscene") == "custom.mcscene",
                    "场景名称规范化统一补齐 .mcscene 后缀", "");

                // 默认空解决方案只有 root；可识别脚本/资源/文本文件纳入文件树，临时文件与 mcsln 被过滤
                string emptyDir = System.IO.Path.Combine(directory, "empty-solution");
                Directory.CreateDirectory(emptyDir);
                File.WriteAllText(System.IO.Path.Combine(emptyDir, "solution.mcsln"), @"{ ""name"": ""Empty"", ""scenes"": [] }");
                DisplayEntitiesSolution emptySolution = new()
                {
                    FilePath = System.IO.Path.Combine(emptyDir, "solution.mcsln"),
                    Name = "Empty",
                };
                refresh?.Invoke(tree, [emptySolution]);
                checks.That(tree.FileNodes.Count == 1 && tree.FileNodes[0].IsRoot && tree.FileNodes[0].Children.Count == 0,
                    "空解决方案默认只显示 root 且无其余内容",
                    $"children={tree.FileNodes.FirstOrDefault()?.Children.Count}");

                string filesDir = System.IO.Path.Combine(directory, "file-kinds");
                Directory.CreateDirectory(filesDir);
                string scene2 = System.IO.Path.Combine(filesDir, "main.mcscene");
                File.WriteAllText(scene2, @"{ ""type"": ""block_display"", ""nodes"": [] }");
                File.WriteAllText(System.IO.Path.Combine(filesDir, "logic.mcfunction"), "");
                File.WriteAllText(System.IO.Path.Combine(filesDir, "data.json"), "{}");
                File.WriteAllText(System.IO.Path.Combine(filesDir, "image.png"), "");
                File.WriteAllText(System.IO.Path.Combine(filesDir, "notes.txt"), "");
                File.WriteAllText(System.IO.Path.Combine(filesDir, ".cbhk-delete-x"), "tmp");
                DisplayEntitiesSolution filesSolution = new()
                {
                    FilePath = System.IO.Path.Combine(filesDir, "solution.mcsln"),
                    Name = "Files",
                    MainScene = "main.mcscene",
                };
                filesSolution.Scenes.Add("main.mcscene");
                ProbeHomeSettingsStore store = new();
                store.SceneFavorites.Add(scene2);
                MethodInfo attach = treeType.GetMethod("AttachSettingsStore", BindingFlags.Instance | BindingFlags.NonPublic);
                attach?.Invoke(tree, [store]);
                refresh?.Invoke(tree, [filesSolution]);
                DisplayEntitiesFileNode filesRoot = tree.FileNodes.FirstOrDefault();
                List<string> visibleNames = filesRoot?.Children.Select(child => child.Name).ToList() ?? [];
                checks.That(filesRoot is not null
                    && visibleNames.Contains("main.mcscene") && visibleNames.Contains("logic.mcfunction")
                    && visibleNames.Contains("data.json") && visibleNames.Contains("image.png")
                    && visibleNames.Contains("notes.txt")
                    && !visibleNames.Contains("solution.mcsln") && !visibleNames.Contains(".cbhk-delete-x"),
                    "文件树识别脚本/资源/文本文件并过滤 mcsln 与临时文件",
                    string.Join(",", visibleNames));
                DisplayEntitiesFileNode sceneNode = filesRoot?.Children.FirstOrDefault(child => child.Name == "main.mcscene");
                checks.That(sceneNode is not null && sceneNode.FileKind == DisplayEntitiesFileKind.Scene
                    && sceneNode.IsFavorite && sceneNode.IsMainScene,
                    "文件节点标记场景种类、收藏与主场景",
                    $"kind={sceneNode?.FileKind} fav={sceneNode?.IsFavorite} main={sceneNode?.IsMainScene}");
                checks.That(filesRoot?.Children.FirstOrDefault(child => child.Name == "logic.mcfunction")?.FileKind == DisplayEntitiesFileKind.Script
                    && filesRoot?.Children.FirstOrDefault(child => child.Name == "data.json")?.FileKind == DisplayEntitiesFileKind.ResourceJson
                    && filesRoot?.Children.FirstOrDefault(child => child.Name == "image.png")?.FileKind == DisplayEntitiesFileKind.ResourceImage
                    && filesRoot?.Children.FirstOrDefault(child => child.Name == "notes.txt")?.FileKind == DisplayEntitiesFileKind.Text,
                    "脚本/资源/文本文件种类判定", "");

                // 搜索过滤、排序与选中历史往返
                tree.SearchText = "logic";
                List<string> filteredNames = tree.FileNodes.FirstOrDefault()?.Children.Select(child => child.Name).ToList() ?? [];
                checks.That(filteredNames.Count == 1 && filteredNames[0] == "logic.mcfunction",
                    "文件树搜索按名称过滤并保留 root", string.Join(",", filteredNames));
                tree.SearchText = string.Empty;
                tree.Sort = DisplayEntitiesFileSort.NameDescending;
                List<string> sortedNames = tree.FileNodes.FirstOrDefault()?.Children.Where(child => !child.IsDirectory).Select(child => child.Name).ToList() ?? [];
                checks.That(sortedNames.Count >= 2 && string.Equals(sortedNames[0], "notes.txt", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(sortedNames[^1], "data.json", StringComparison.OrdinalIgnoreCase),
                    "文件树按名称降序排序", string.Join(",", sortedNames));
                tree.Sort = DisplayEntitiesFileSort.NameAscending;
                DisplayEntitiesFileNode firstNode = tree.FileNodes.FirstOrDefault()?.Children.FirstOrDefault(child => child.Name == "data.json");
                DisplayEntitiesFileNode secondNode = tree.FileNodes.FirstOrDefault()?.Children.FirstOrDefault(child => child.Name == "notes.txt");
                MethodInfo selectNode = treeType.GetMethod("SelectFileNode", BindingFlags.Instance | BindingFlags.NonPublic);
                ICommand goBack = tree.GoBackCommand;
                ICommand goForward = tree.GoForwardCommand;
                selectNode?.Invoke(tree, [firstNode, true]);
                selectNode?.Invoke(tree, [secondNode, true]);
                checks.That(tree.SelectedFileNode == secondNode && tree.CanGoBack && !tree.CanGoForward,
                    "逻辑选中节点记录历史", $"selected={tree.SelectedFileNode?.Name} back={tree.CanGoBack} forward={tree.CanGoForward}");
                if (goBack.CanExecute(null))
                {
                    goBack.Execute(null);
                }
                bool backed = tree.SelectedFileNode == firstNode && tree.CanGoForward;
                if (goForward.CanExecute(null))
                {
                    goForward.Execute(null);
                }
                checks.That(backed && tree.SelectedFileNode == secondNode,
                    "后退/前进在选中节点间往返",
                    $"afterBack={backed} current={tree.SelectedFileNode?.Name}");

                // SelectionHistory 独立对象
                DisplayEntitiesSelectionHistory selectionHistory = new(3);
                selectionHistory.Push("a");
                bool duplicatePush = selectionHistory.Push("a");
                selectionHistory.Push("b");
                bool backWorked = selectionHistory.TryBack(out string backPath) && backPath == "a";
                bool forwardAvailable = selectionHistory.CanGoForward;
                selectionHistory.Push("c");
                bool forwardCleared = !selectionHistory.CanGoForward;
                selectionHistory.Push("d");
                selectionHistory.Push("e");
                checks.That(!duplicatePush && backWorked && forwardAvailable && forwardCleared
                    && selectionHistory.Count == 3,
                    "SelectionHistory 去重、回退与截断前进分支",
                    $"dup={duplicatePush} back={backWorked} fwd={forwardAvailable}/{forwardCleared} count={selectionHistory.Count}");

                // 文件种类处理器、能力与动态菜单构建
                DisplayEntitiesFileKindRegistry registry = new();
                ProbeIconProvider probeIcons = new();
                DisplayEntitiesFileNode rootFolderNode = new("root", directory, true, DisplayEntitiesSceneKind.Unknown, probeIcons, DisplayEntitiesFileKind.Folder) { IsRoot = true };
                DisplayEntitiesFileNode sceneProbeNode = new("main.mcscene", scene2, false, DisplayEntitiesSceneKind.Block, probeIcons, DisplayEntitiesFileKind.Scene);
                DisplayEntitiesFileNode scriptProbeNode = new("logic.mcfunction", System.IO.Path.Combine(directory, "logic.mcfunction"), false, DisplayEntitiesSceneKind.Unknown, probeIcons, DisplayEntitiesFileKind.Script);
                DisplayEntitiesFileKindHandler folderHandler = registry.ForNode(rootFolderNode);
                DisplayEntitiesFileKindHandler sceneHandler = registry.ForNode(sceneProbeNode);
                DisplayEntitiesFileKindHandler scriptHandler = registry.ForNode(scriptProbeNode);
                checks.That(folderHandler.IsFolder && sceneHandler.IsScene && !scriptHandler.IsScene && !scriptHandler.IsFolder
                    && registry.GetIconResourceKey(DisplayEntitiesFileKind.Script) == DisplayEntitiesTypeTable.ScriptIconKey,
                    "FileKindRegistry 按种类解析处理器与图标",
                    $"{folderHandler.GetType().Name},{sceneHandler.GetType().Name},{scriptHandler.GetType().Name}");
                checks.That(registry.ForNode(rootFolderNode).GetCapabilities(rootFolderNode, true).CanRename == false
                    && registry.ForNode(rootFolderNode).GetCapabilities(rootFolderNode, true).CanDelete == false
                    && sceneHandler.GetCapabilities(sceneProbeNode, true).CanOpenScene
                    && sceneHandler.GetCapabilities(sceneProbeNode, true).CanFavorite
                    && scriptHandler.GetCapabilities(scriptProbeNode, true).CanOpenExternal,
                    "处理器能力描述替代菜单显隐标志", "");
                DisplayEntitiesFileContextMenuBuilder menuBuilder = new();
                DisplayEntitiesFileMenuCommands menuCommands = new();
                IReadOnlyList<DisplayEntitiesFileMenuItem> sceneMenuEntries = menuBuilder.BuildForNode(sceneProbeNode, sceneHandler, menuCommands, true);
                IReadOnlyList<DisplayEntitiesFileMenuItem> folderMenuEntries = menuBuilder.BuildForNode(rootFolderNode, folderHandler, menuCommands, true);
                IReadOnlyList<DisplayEntitiesFileMenuItem> scriptMenuEntries = menuBuilder.BuildForNode(scriptProbeNode, scriptHandler, menuCommands, true);
                checks.That(sceneMenuEntries.Any(entry => entry.Header.Contains("打开场景", StringComparison.Ordinal))
                    && sceneMenuEntries.Any(entry => entry.Children.Count > 0)
                    && folderMenuEntries.Any(entry => entry.Header.Contains("新建", StringComparison.Ordinal))
                    && !scriptMenuEntries.Any(entry => entry.Header.Contains("打开场景", StringComparison.Ordinal))
                    && scriptMenuEntries.Any(entry => entry.Header.Contains("在外部程序中打开", StringComparison.Ordinal)),
                    "文件右键菜单 Builder 按处理器能力生成场景/文件夹/普通文件菜单",
                    $"scene={sceneMenuEntries.Count} folder={folderMenuEntries.Count} script={scriptMenuEntries.Count}");

                // 节点命令独立类 + Dispatcher + 事务提交/撤销
                string commandDirectory = System.IO.Path.Combine(directory, "commands");
                Directory.CreateDirectory(commandDirectory);
                string commandScenePath = System.IO.Path.Combine(commandDirectory, "cmd.mcscene");
                File.WriteAllText(commandScenePath, @"{ ""type"": ""block_display"", ""nodes"": [] }");
                DisplayEntitiesSceneDocument commandDocument = DisplayEntitiesSceneDocument.Load(commandScenePath);
                DisplayEntitiesSceneTab commandTab = new(commandScenePath, "cmd", null, DisplayEntitiesSceneKind.Block, commandDocument, _ => { });
                DisplayEntitiesNodeClipboard nodeClipboard = new();
                DisplayEntitiesSceneInstantiationService instantiation = new();
                DisplayEntitiesNodeCommandDispatcher dispatcher = new();
                DisplayEntitiesNodeCommandContext MakeCommandContext(DisplayEntitiesAnimationNode contextNode = null, DisplayEntitiesAnimationNode selectedNode = null)
                {
                    return new DisplayEntitiesNodeCommandContext
                    {
                        Tab = commandTab,
                        ContextNode = contextNode,
                        SelectedNode = selectedNode,
                        Clipboard = nodeClipboard,
                        InstantiationService = instantiation,
                    };
                }
                DisplayEntitiesNodeCommandResult addResult = dispatcher.Execute(DisplayEntitiesNodeCommandIds.AddChildNode, MakeCommandContext());
                DisplayEntitiesAnimationNode firstCommandNode = commandTab.SceneNodes.FirstOrDefault();
                checks.That(addResult.Outcome == DisplayEntitiesNodeCommandOutcome.Executed
                    && firstCommandNode is not null && commandTab.SceneNodes.Count == 1 && commandTab.Session.CanUndo,
                    "AddChildNodeCommand 独立命令一步撤销", $"outcome={addResult.Outcome} count={commandTab.SceneNodes.Count}");
                if (firstCommandNode is not null)
                {
                    dispatcher.Execute(DisplayEntitiesNodeCommandIds.CopyNode, MakeCommandContext(firstCommandNode, firstCommandNode));
                    checks.That(nodeClipboard.CanPaste, "CopyNodeCommand 写入节点剪贴板", "");
                    dispatcher.Execute(DisplayEntitiesNodeCommandIds.PasteNode, MakeCommandContext(null, firstCommandNode));
                    dispatcher.Execute(DisplayEntitiesNodeCommandIds.DuplicateNode, MakeCommandContext(firstCommandNode, firstCommandNode));
                    checks.That(firstCommandNode.Children.Count == 1 && commandTab.SceneNodes.Count == 2,
                        "PasteNodeCommand/DuplicateNodeCommand 生成新节点树",
                        $"children={firstCommandNode.Children.Count} roots={commandTab.SceneNodes.Count}");
                    commandTab.Session.Undo();
                    commandTab.Session.Undo();
                    commandTab.Session.Undo();
                    checks.That(commandTab.SceneNodes.Count == 0,
                        "命令事务撤销回到初始空场景", $"roots={commandTab.SceneNodes.Count}");
                }

                // 实例化 Plan 与防环
                string instantiationDirectory = System.IO.Path.Combine(directory, "instantiation");
                Directory.CreateDirectory(instantiationDirectory);
                string baseScenePath = System.IO.Path.Combine(instantiationDirectory, "base.mcscene");
                string childScenePath = System.IO.Path.Combine(instantiationDirectory, "child.mcscene");
                File.WriteAllText(baseScenePath, @"{ ""type"": ""block_display"", ""nodes"": [ { ""kind"": ""Marker"", ""name"": ""M"" } ] }");
                File.WriteAllText(childScenePath, @"{ ""type"": ""block_display"", ""parent_scene"": ""base.mcscene"", ""nodes"": [] }");
                DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan> instantiationPlan =
                    instantiation.CreateInstantiationPlan(baseScenePath, childScenePath, instantiationDirectory);
                DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan> cyclePlan =
                    instantiation.CreateInstantiationPlan(childScenePath, baseScenePath, instantiationDirectory);
                checks.That(instantiationPlan.Success && instantiationPlan.Value.Snapshots.Count == 1
                    && instantiationPlan.Value.DependencyRelative == "base.mcscene"
                    && !cyclePlan.Success && cyclePlan.Error.Contains("环", StringComparison.Ordinal),
                    "InstantiationService 生成实例化 Plan 并拒绝引用环",
                    $"plan={instantiationPlan.Success} cycle={cyclePlan.Success} error={cyclePlan.Error}");

                // 文件变更服务：重命名/复制/删除最小脚本文件
                string mutationDirectory = System.IO.Path.Combine(directory, "mutation");
                Directory.CreateDirectory(mutationDirectory);
                string mutationSolutionPath = System.IO.Path.Combine(mutationDirectory, "sol.mcsln");
                File.WriteAllText(mutationSolutionPath, @"{ ""name"": ""Mut"", ""scenes"": [] }");
                DisplayEntitiesSolutionWorkspace mutationWorkspace = new(new ProbeSceneWorkspace());
                DisplayEntitiesSolution mutationSolution = mutationWorkspace.LoadSolution(mutationSolutionPath);
                DisplayEntitiesFileSystemMutationService mutationService = new(registry);
                DisplayEntitiesFileOperationContext mutationContext = new()
                {
                    ActiveSolution = mutationSolution,
                    SolutionWorkspace = mutationWorkspace,
                    Repository = new DisplayEntitiesSceneDocumentRepository(),
                    Metadata = new DisplayEntitiesSceneMetadataService(),
                    SettingsStore = new ProbeHomeSettingsStore(),
                };
                string oldScriptPath = System.IO.Path.Combine(mutationDirectory, "old.mcfunction");
                File.WriteAllText(oldScriptPath, "");
                DisplayEntitiesFileNode oldScriptNode = new("old.mcfunction", oldScriptPath, false, DisplayEntitiesSceneKind.Unknown, probeIcons, DisplayEntitiesFileKind.Script);
                DisplayEntitiesServiceResult<string> renameResult = mutationService.Rename(mutationContext, oldScriptNode, "renamed");
                string renamedPath = System.IO.Path.Combine(mutationDirectory, "renamed.mcfunction");
                DisplayEntitiesFileNode renamedNode = new("renamed.mcfunction", renamedPath, false, DisplayEntitiesSceneKind.Unknown, probeIcons, DisplayEntitiesFileKind.Script);
                string copiedPath = System.IO.Path.Combine(mutationDirectory, "copied.mcfunction");
                DisplayEntitiesServiceResult<string> copyResult = File.Exists(renamedPath)
                    ? mutationService.CopyTo(mutationContext, renamedNode, copiedPath)
                    : DisplayEntitiesServiceResult<string>.Fail("missing renamed");
                DisplayEntitiesFileNode copiedNode = new("copied.mcfunction", copiedPath, false, DisplayEntitiesSceneKind.Unknown, probeIcons, DisplayEntitiesFileKind.Script);
                bool copiedExistedBeforeDelete = File.Exists(copiedPath);
                DisplayEntitiesServiceResult<string> deleteResult = copiedExistedBeforeDelete
                    ? mutationService.Delete(mutationContext, copiedNode)
                    : DisplayEntitiesServiceResult<string>.Fail("missing copied");
                checks.That(renameResult.Success && File.Exists(renamedPath) && !File.Exists(oldScriptPath)
                    && copyResult.Success && copiedExistedBeforeDelete
                    && deleteResult.Success && !File.Exists(copiedPath),
                    "FileSystemMutationService 重命名/复制/删除脚本文件",
                    $"rename={renameResult.Success} copy={copyResult.Success}/{copiedExistedBeforeDelete} delete={deleteResult.Success}/{!File.Exists(copiedPath)}");
            }
            finally
            {
                TryDeleteProbeDirectory(directory);
            }
            return checks.Finish("--case display-file-tree");
        }
    }
}
