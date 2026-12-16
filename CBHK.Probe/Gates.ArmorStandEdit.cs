using System;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CBHK.CustomControl.Input;
using CBHK.Utility.Visual;
using CBHK.Model.Data;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 12：撤销接线。钉住"一次编辑"的四种边界（离散、连续合并、拖拽、批量命令），
        /// 回填范围，以及布尔开关名字表的往返。
        /// 目录见 .scratch/armor-stand-rework/issues/12-undo-wiring.md。
        /// </summary>
        public static int ArmorStandEditGate()
        {
            Checks checks = new();

            long now = 1000;
            ArmorStandEditHistory history = new(new UndoStack<ArmorStandState>(), () => now);
            ArmorStandState start = ArmorStandState.Empty;
            history.Reset(start);

            #region 离散编辑

            checks.That(!history.CanUndo && history.UndoCount == 0, "新历史没有可撤销的");
            checks.That(history.Record(Head(start, 10)), "改一次姿态算一步");
            checks.That(history.UndoCount == 1 && history.CanUndo, "历史加一步", "count=" + history.UndoCount);
            checks.That(!history.Record(Head(start, 10)), "值没变不算一步");
            checks.That(history.UndoCount == 1, "值没变时历史不增长", "count=" + history.UndoCount);

            #endregion

            #region 连续编辑：同键合并

            history.Reset(start);
            checks.That(!history.HasPendingChange && history.UndoCount == 0, "Reset 之后干干净净");

            for (int angle = 1; angle <= 5; angle++)
            {
                now += 100;
                history.Record(Head(start, angle), "HeadX");
            }
            checks.That(history.HasPendingChange, "合并窗口里攒着一步");
            checks.That(history.CanUndo && history.UndoCount == 1, "五次连续改值只算一步", "count=" + history.UndoCount);

            history.Flush();
            checks.That(!history.HasPendingChange && history.UndoCount == 1, "落地之后仍是一步", "count=" + history.UndoCount);
            checks.That(history.Undo() && history.Current.Equals(start), "撤销回到第一次改值之前");

            #endregion

            #region 连续编辑：换键与超窗各起一步

            history.Reset(start);
            now = 5000;
            history.Record(Head(start, 10), "Head");
            history.Record(Body(start, 20), "Body");
            checks.That(history.UndoCount == 2, "换一个部位就另起一步", "count=" + history.UndoCount);

            history.Reset(start);
            now = 10000;
            history.Record(Head(start, 10), "HeadX");
            now += 1000;
            history.Record(Head(start, 20), "HeadX");
            checks.That(history.UndoCount == 2, "隔太久的两次算两步", "count=" + history.UndoCount);

            history.Reset(start);
            now = 20000;
            history.Record(Head(start, 30), "HeadX");
            history.Record(start, "HeadX");
            history.Flush();
            checks.That(!history.CanUndo && history.UndoCount == 0, "拨出去又拨回来不算编辑");

            #endregion

            #region 拖拽

            history.Reset(start);
            history.BeginDrag();
            checks.That(history.IsDragging && !history.CanUndo, "拖拽中不给撤销");

            ArmorStandState last = start;
            for (int angle = 1; angle <= 20; angle++)
            {
                last = Head(start, angle);
                history.Record(last);
            }
            checks.That(history.UndoCount == 0 && history.Current.Equals(last),
                "二十个拖拽中间值都不入栈", "count=" + history.UndoCount);
            checks.That(history.EndDrag(), "抬起时把这一整段合成一步");
            checks.That(history.UndoCount == 1, "一次拖拽只产生一条记录", "count=" + history.UndoCount);
            checks.That(history.Undo() && history.Current.Equals(start), "撤销一步回到按下之前，不是回到中间值");

            history.Reset(start);
            history.BeginDrag();
            checks.That(!history.EndDrag() && history.UndoCount == 0, "拖了但值没变，抬起时什么也不压");

            history.Reset(start);
            history.BeginDrag();
            history.Record(Head(start, 40));
            history.CancelDrag();
            checks.That(history.Current.Equals(start) && history.UndoCount == 0,
                "取消拖拽回到按下那一刻，也不产生历史");

            #endregion

            #region 批量命令

            history.Reset(start);
            using (history.Batch())
            {
                for (int angle = 1; angle <= 18; angle++) history.Record(Head(start, angle), "HeadX");
            }
            checks.That(history.UndoCount == 1, "一条命令里的十八次写入算一步", "count=" + history.UndoCount);

            history.Reset(start);
            using (history.Batch())
            {
                using (history.Batch())
                {
                    history.Record(Head(start, 5));
                }
                history.Record(Head(start, 6));
            }
            checks.That(history.UndoCount == 1, "嵌套批量仍算一步", "count=" + history.UndoCount);

            #endregion

            #region 不合并时确实是十八步

            history.Reset(start);
            now = 30000;
            for (int angle = 1; angle <= 18; angle++)
            {
                now += 1000;
                history.Record(Head(start, angle), "HeadX");
            }
            checks.That(history.UndoCount == 18,
                "不让它合并时就是十八步：上面那条一步不是白给的", "count=" + history.UndoCount);

            #endregion

            #region 撤销与重做不带自己进历史

            history.Reset(start);
            history.Record(Head(start, 10));
            using (history.Restoring())
            {
                history.Record(Head(start, 40));
                history.Record(Body(start, 50));
            }
            checks.That(history.UndoCount == 1, "回填期间的写入不入栈", "count=" + history.UndoCount);
            checks.That(history.Undo() && history.Current.Equals(start), "撤销回到起点");
            checks.That(history.CanRedo && history.UndoCount == 0, "撤销之后重做可用");
            checks.That(history.Redo() && history.Current.Equals(Head(start, 10)), "重做回到被撤掉的那一步");
            checks.That(history.UndoCount == 1, "重做只挪当前值，不新增历史", "count=" + history.UndoCount);

            history.Reset(start);
            history.Record(Head(start, 10), "HeadX");
            checks.That(history.Undo(), "攒在合并窗口里的那一步可以直接撤");
            checks.That(history.Current.Equals(start) && history.UndoCount == 0, "撤掉的就是刚才那次编辑");
            checks.That(history.CanRedo, "撤销之后重做可用");

            #endregion

            #region 覆盖范围：名称与标签不进历史

            ArmorStandState named = start with
            {
                Name = new NameState("A", true),
                Tags = ["alpha"],
            };
            history.Reset(named);

            checks.That(!history.Record(named with { Name = new NameState("B", true) }), "只改名称不算一步");
            checks.That(!history.Record(named with { Tags = ["beta"] }), "只改标签不算一步");

            ArmorStandState posed = Head(named, 12);
            checks.That(history.Record(posed), "改姿态照旧算一步");
            checks.That(history.Current.Name.Equals(named.Name), "入栈时名称钉在基线上");
            checks.That(history.Current.Tags.SequenceEqual(named.Tags), "入栈时标签钉在基线上");
            checks.That(history.Current.Pose.Equals(posed.Pose), "姿态原样进栈");
            checks.That(history.Undo() && history.Current.Equals(named), "撤销只倒姿态，名称与标签不跟着回滚");

            // 装备与纹饰同级：改它们都算一步，快照带着它们，撤销与重做原样放回或拿走。
            ArmorStandState helmeted = named with
            {
                Equipment = EquipmentState.Empty.With(EquipmentSlot.Head, ItemStack.Of("minecraft:iron_helmet")),
            };
            checks.That(history.Record(helmeted), "只改装备也算一步（装备进撤销）");
            checks.That(history.Current.Equipment.Equals(helmeted.Equipment), "快照里带着装备");
            checks.That(history.Undo() && history.Current.Equals(named), "撤销把装备拿走");
            checks.That(history.Redo() && history.Current.Equipment.Equals(helmeted.Equipment), "重做把装备放回来");

            TrimState headTrimState = TrimState.Empty.With(EquipmentSlot.Head, new ArmorTrim("silence", "gold"));
            ArmorStandState trimmed = helmeted with { Trims = headTrimState };
            checks.That(!trimmed.Equals(helmeted), "只改纹饰就不是同一份状态");
            history.Reset(named);
            checks.That(history.Record(trimmed), "加纹饰算一步");
            checks.That(history.Current.Trims.Equals(headTrimState), "快照里带着纹饰");
            checks.That(history.Current.Equipment.Equals(helmeted.Equipment), "装备和纹饰一起进栈");
            checks.That(history.Undo() && history.Current.Equals(named), "撤销回到没有纹饰的状态");
            checks.That(history.Redo() && history.Current.Trims.Equals(headTrimState), "重做把纹饰放回来");
            checks.That(history.Record(trimmed with { Trims = TrimState.Empty }), "去掉纹饰也算一步");
            checks.That(history.Undo() && history.Current.Trims.Equals(headTrimState), "撤销去纹饰把纹饰还回来");

            #endregion

            #region 布尔开关名字表

            ImmutableArray<string> names = EntityFlags.Names;
            checks.That(names.Length == 11, "十一个布尔开关", "count=" + names.Length);
            checks.That(EntityFlags.From(names).Enabled().SequenceEqual(names), "整份名字表点亮后顺序不变");

            foreach (string name in names)
            {
                EntityFlags single = EntityFlags.From(ImmutableArray.Create(name));
                ImmutableArray<string> on = single.Enabled();
                checks.That(on.Length == 1 && on[0] == name && single.IsOn(name), "开关名字往返一致：" + name);
                checks.That(EntityFlags.CanWrite(name), "写出层认得这个开关：" + name);
            }

            checks.That(EntityFlags.None.Enabled().IsEmpty, "一个都没开时清单为空");
            checks.That(!EntityFlags.None.IsOn("FallFlying"), "不认识的开关当没开");
            checks.That(!EntityFlags.CanWrite("FallFlying"), "语料里其它布尔字段不算写出层认得");

            #endregion

            #region 文本风格：GetCurrentItemJson 必须拼出合法 JSON

            const string trickyText = "它说\"你好\"\\";
            TextStyleEditor editor = new() { Version = "1.21.4" };
            ObservableCollection<TextStyleEditorItem> dataList = typeof(TextStyleEditor)
                .GetProperty("DataList", BindingFlags.NonPublic | BindingFlags.Instance)?
                .GetValue(editor) as ObservableCollection<TextStyleEditorItem>;
            checks.That(dataList is not null, "读得到 TextStyleEditor 的样式列表");
            if (dataList is not null)
            {
                TextStyleEditorItem styled = new()
                {
                    InlineList = new ObservableCollection<InlineData>
                    {
                        new()
                        {
                            Text = trickyText,
                            Foreground = new SolidColorBrush(Color.FromRgb(0x11, 0x22, 0x33)),
                            FontWeight = FontWeights.Bold,
                            FontStyle = FontStyles.Italic,
                            TextDecorationCollection = TextDecorations.Underline,
                            IsObfuscated = true,
                        },
                        new() { Text = "第二段" },
                    },
                };
                dataList.Add(styled);
                editor.ItemsSource = dataList;
                editor.SelectedIndex = 0;

                string json = editor.GetCurrentItemJson();
                string failure = null;
                try
                {
                    using JsonDocument document = JsonDocument.Parse("[" + json + "]");
                    JsonElement array = document.RootElement;
                    JsonElement first = array[0];
                    JsonElement second = array[1];
                    if (array.GetArrayLength() != 2
                        || first.GetProperty("text").GetString() != trickyText
                        || first.GetProperty("color").GetString() != "#112233"
                        || !first.GetProperty("bold").GetBoolean()
                        || !first.GetProperty("italic").GetBoolean()
                        || !first.GetProperty("underlined").GetBoolean()
                        || !first.GetProperty("obfuscated").GetBoolean()
                        || second.GetProperty("text").GetString() != "第二段"
                        || second.TryGetProperty("color", out _))
                    {
                        failure = json;
                    }
                }
                catch (Exception ex)
                {
                    failure = ex.GetType().Name + ": " + ex.Message + " | " + json;
                }
                checks.That(failure is null, "文本风格拼出的 JSON 数组合法、转义正确、颜色是 6 位十六进制", failure);
            }

            #endregion

            #region 接线：视图加载时给撤销栈一份基线

            string repositoryRoot = null;
            for (DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            string viewModelPath = repositoryRoot is null ? null
                : System.IO.Path.Combine(repositoryRoot, "CBHK", "ViewModel", "Generator", "ArmorStandViewModel.cs");
            checks.That(viewModelPath is not null && File.Exists(viewModelPath), "找得到 ArmorStandViewModel.cs 源文件", viewModelPath ?? "<未找到仓库根>");
            if (viewModelPath is not null && File.Exists(viewModelPath))
            {
                string source = File.ReadAllText(viewModelPath);
                int loadedStart = source.IndexOf("public async void ArmorStandView_Loaded", StringComparison.Ordinal);
                int loadedEnd = loadedStart < 0 ? -1 : source.IndexOf("public void CustomNameBox_Loaded", loadedStart, StringComparison.Ordinal);
                string loadedBody = loadedStart >= 0 && loadedEnd > loadedStart ? source[loadedStart..loadedEnd] : "";
                checks.That(loadedBody.Contains("editHistory.Reset(BuildState())", StringComparison.Ordinal),
                    "窗口 Loaded 时用当前状态给撤销栈建基线（否则 Current 为空，第一次编辑就空引用）");
            }

            #endregion

            #region 撤销/重做快捷键：文本框优先与 CanExecute 一致（用户口径 B）

            checks.That(TextInputFocus.IsEditing(new TextBox()), "焦点在 TextBox 里时快捷键让给文本框自己的撤销");
            checks.That(TextInputFocus.IsEditing(new RichTextBox()), "焦点在 RichTextBox 里时快捷键让给文本框自己的撤销");
            checks.That(TextInputFocus.IsEditing(new VectorTextBox()), "数字框内部的 VectorTextBox 同样算文本输入");
            checks.That(TextInputFocus.IsEditing(new VectorRichTextBox()), "VectorRichTextBox 同样算文本输入");
            checks.That(!TextInputFocus.IsEditing(new Button()), "焦点在按钮上时不算文本输入，快捷键仍归盔甲架");
            checks.That(!TextInputFocus.IsEditing(null), "没有焦点元素时不算文本输入");

            if (viewModelPath is not null && File.Exists(viewModelPath))
            {
                string source = File.ReadAllText(viewModelPath);
                int undoShorthand = System.Text.RegularExpressions.Regex.Matches(source, "\\[RelayCommand\\(CanExecute = nameof\\(CanUndoEdit\\)\\)\\]").Count;
                int redoShorthand = System.Text.RegularExpressions.Regex.Matches(source, "\\[RelayCommand\\(CanExecute = nameof\\(CanRedoEdit\\)\\)\\]").Count;
                checks.That(undoShorthand == 2 && redoShorthand == 2,
                    "按钮命令与快捷键命令都带 CanExecute（禁用态按快捷键不执行，Ctrl+Y 不会提前关掉 400ms 合并窗口）",
                    "CanUndoEdit×" + undoShorthand + " / CanRedoEdit×" + redoShorthand);

                int undoShortcutStart = source.IndexOf("private void UndoShortcut()", StringComparison.Ordinal);
                int redoShortcutStart = source.IndexOf("private void RedoShortcut()", StringComparison.Ordinal);
                int redoShortcutEnd = redoShortcutStart < 0 ? -1 : source.IndexOf("private void RecordState()", redoShortcutStart, StringComparison.Ordinal);
                string undoShortcutBody = undoShortcutStart >= 0 && redoShortcutStart > undoShortcutStart
                    ? source[undoShortcutStart..redoShortcutStart] : "";
                string redoShortcutBody = redoShortcutStart >= 0 && redoShortcutEnd > redoShortcutStart
                    ? source[redoShortcutStart..redoShortcutEnd] : "";
                checks.That(undoShortcutBody.Contains("TextInputFocus.IsEditingCurrent", StringComparison.Ordinal)
                    && undoShortcutBody.Contains("UndoEdit();", StringComparison.Ordinal)
                    && redoShortcutBody.Contains("TextInputFocus.IsEditingCurrent", StringComparison.Ordinal)
                    && redoShortcutBody.Contains("RedoEdit();", StringComparison.Ordinal),
                    "两条快捷键命令先看焦点：焦点在文本框里就直接返回，不在才转给撤销/重做");

                int editStart = source.IndexOf("private void UndoEdit()", StringComparison.Ordinal);
                int editEnd = editStart < 0 ? -1 : source.IndexOf("private void UndoShortcut()", editStart, StringComparison.Ordinal);
                string editBody = editStart >= 0 && editEnd > editStart ? source[editStart..editEnd] : "";
                checks.That(!editBody.Contains("TextInputFocus", StringComparison.Ordinal),
                    "撤销/重做按钮命令本身不看焦点，点按钮永远有效");

                int refreshStart = source.IndexOf("private void RefreshHistoryState()", StringComparison.Ordinal);
                int refreshEnd = refreshStart < 0 ? -1 : source.IndexOf("private void ApplyHistoryState", refreshStart, StringComparison.Ordinal);
                string refreshBody = refreshStart >= 0 && refreshEnd > refreshStart ? source[refreshStart..refreshEnd] : "";
                checks.That(refreshBody.Contains("UndoEditCommand.NotifyCanExecuteChanged();", StringComparison.Ordinal)
                    && refreshBody.Contains("RedoEditCommand.NotifyCanExecuteChanged();", StringComparison.Ordinal)
                    && refreshBody.Contains("UndoShortcutCommand.NotifyCanExecuteChanged();", StringComparison.Ordinal)
                    && refreshBody.Contains("RedoShortcutCommand.NotifyCanExecuteChanged();", StringComparison.Ordinal),
                    "历史状态一变就通知四条命令重新查询 CanExecute（按钮与快捷键的可用性同源）");
            }

            #endregion

            return checks.Finish("armor-stand-edit");
        }

        private static ArmorStandState Head(ArmorStandState state, double x) => state with
        {
            Pose = state.Pose.With(ArmorStandPart.Head, new EulerAngles(x, 0, 0)),
        };

        private static ArmorStandState Body(ArmorStandState state, double y) => state with
        {
            Pose = state.Pose.With(ArmorStandPart.Body, new EulerAngles(0, y, 0)),
        };
    }
}
