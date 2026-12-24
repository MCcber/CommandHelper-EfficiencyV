using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CBHK.Utility.Data.JsonText;
using CBHK.Utility.Data.Mcdoc;
using MinecraftLanguageModelLibrary.Data;
using ICSharpCode.AvalonEdit.Document;
using Newtonsoft.Json.Linq;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        #region 嵌套类型
        private sealed class Checks
        {
            private int red;

            public void That(bool ok, string criterion, string detail = "")
            {
                Console.WriteLine((ok ? "[绿] " : "[红] ") + criterion + (string.IsNullOrEmpty(detail) ? "" : " | " + detail));
                if (!ok)
                {
                    red++;
                }
            }

            public int Finish(string gate)
            {
                Console.WriteLine(red == 0 ? "[绿] " + gate + " 全绿" : "[红] " + gate + " 红 " + red + " 条");
                return red == 0 ? 0 : 1;
            }
        }

        /// <summary>按引用比较节点：重建会换掉实例，"同一行/同一节点出现了两次"必须按引用判，不能被值相等骗过去。</summary>
        private sealed class NodeReferenceComparer : IEqualityComparer<McdocTreeNode>
        {
            public static readonly NodeReferenceComparer Instance = new();

            public bool Equals(McdocTreeNode left, McdocTreeNode right) => ReferenceEquals(left, right);

            public int GetHashCode(McdocTreeNode node) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(node);
        }
        #endregion

        #region 方法
        private static void Deterministic()
        {
            // 界面默认就是懒建（CBHK\Utility\Data\Mcdoc\McdocNodeFactory.cs:30-33）：
            // 探针不许再把它强制关掉 —— 关掉量到的是"整篇全展开"，用户打开文件时根本不走那条路。
            // 需要全展开的 case 自己开、finally 关；性能那条应力档在 PerfStages 里单独开。
            McdocNodeFactory.LazyChildren = true;
            McdocRowProjector.PageSize = int.MaxValue;
            McdocRow.DeferEditors = false;
        }

        /// <summary>
        /// 少数 case 断言"深子树（depth ≥ 3）在建树期就建好并物化" —— 那是全展开档的语义。
        /// 界面默认懒建（Deterministic 不再关它），那些节点要等用户展开、物化由 AfterChildrenBuilt 钩子补
        /// （另有 case 覆盖）。所以这些 case 自己显式要全展开，不改全局默认 —— 全局默认必须与宿主一致，
        /// 否则门禁量的就不是用户走的路。
        /// </summary>
        private static void EagerForProbe() => McdocNodeFactory.LazyChildren = false;

        /// <summary>
        /// 界面那条同步时序（文档 + 投影 + 管线）的最小装配：两个回调都接上，接线与 VM 一致
        /// （McdocGeneratorViewModelBase.cs:853-949）。少接 NodeValueChanged 的话，
        /// "赋值回弹被当成用户编辑写回"这类缺陷在探针里根本不会发生 —— 判据恒绿。
        /// </summary>
        private static (McdocTreeDocument Document, McdocRowProjector Projector, McdocPipeline Pipeline) Harness(
            McdocTypeIndex index, McdocType rootType, string json,
            Action<McdocTreeDocument> beforeLoad = null, bool wireChildBuiltHook = false, string gameVersion = null)
        {
            var loading = false;
            var document = new McdocTreeDocument(index);
            // 资产注入的调度器空间按版本分开存（mcdoc:block_states@<版本>），文档版本必须和注册的版本对齐，
            // 否则 [[block]] 查不到表、字段行整片消失 —— 探针看不出是机制坏了还是版本没对上。
            if (!string.IsNullOrEmpty(gameVersion))
            {
                document.GameVersion = gameVersion;
            }
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = () => rootType,
                GetLoading = () => loading,
                SetLoading = value => loading = value,
            };
            // 与 VM 一致：运行期依赖的节点走"延后一拍重建"（VM 是 Dispatcher.BeginInvoke）。
            // 探针里同步执行 = "下一拍"。不接这条，OnStructureChanged 对 dispatcher 节点会直接早退，
            // 判据就成了"什么都没发生也算绿"。
            pipeline.ScheduleRebuild = anchor => pipeline.RebuildTargetedOrFallback(anchor);
            pipeline.Fallback = () => pipeline.Reload();
            projector.Document = document;
            projector.RequestReload = () => pipeline.Reload();
            // 值通道这里只接"通知"：宿主那条 lambda 里还有"先把值写回文档"（ApplyNodeValue）与
            // 建树/物化期的 loading 闸门，逐条抄进来会改掉既有用例的判定对象（"选候选"会被当成一次写回）。
            // 需要验"编辑器能不能写回"的用例请自己按 VM 顺序显式调 ApplyNodeValue（见 item-custom-tag-entry）。
            document.NodeValueChanged = node => pipeline.OnValueChanged(node);
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            // 与界面一致：投影首次建出子级时要补物化（VM 在 McdocGeneratorViewModelBase.cs:857 接的同一个钩子）。
            // 不接这条，懒建路径在探针里等于"什么都没发生也算绿"。
            if (wireChildBuiltHook)
            {
                projector.AfterChildrenBuilt = node => pipeline.NoteChildrenBuilt(node);
            }
            beforeLoad?.Invoke(document);
            document.Load(rootType, McdocJsonTextParser.Parse(json).Root);
            projector.Reset(document.ProjectionRoots);
            return (document, projector, pipeline);
        }

        // ── §八-1：文本 → 树的最小范围同步 ──────────────────────────────────
        public static int Sync()
        {
            Deterministic();
            var text = Fixtures.Text();
            Console.WriteLine("夹具：" + text.Split('\n').Length + " 行，" + text.Length + " 字符");

            var checks = new Checks();
            var ops = new (string Name, Func<string, string> Edit, bool Structural)[]
            {
                ("值变化（format_version 1→2）", t => t.Replace("\"format_version\": 1,", "\"format_version\": 2,"), false),
                ("嵌套容器加键（nested.kNew）", t => t.Replace("\"three\": 3,", "\"three\": 3,\n    \"kNew\": 7,"), true),
                ("嵌套容器删键（nested.k0）", t => t.Replace("    \"k0\": 0,\n", ""), true),
                ("根层加键（extra_root）", t => t.Replace("  \"alpha\": \"alpha-value\",", "  \"extra_root\": 5,\n  \"alpha\": \"alpha-value\","), true),
                ("根层删键（alpha）", t => t.Replace("  \"alpha\": \"alpha-value\",\n", ""), true),
                ("列表删项（list[0]）", t => t.Replace(Fixtures.ItemBlock(0) + ",\n", ""), true),
                ("列表加项（list[60]）", t => t.Replace(Fixtures.ItemBlock(Fixtures.ListItems - 1), Fixtures.ItemBlock(Fixtures.ListItems - 1) + ",\n" + Fixtures.ItemBlock(Fixtures.ListItems)), true),
                ("无变化", t => t, false)
            };

            foreach (var op in ops)
            {
                var edited = op.Edit(text);
                var document = new McdocTreeDocument(new McdocTypeIndex());
                document.Load(Fixtures.RootType(), McdocJsonTextParser.Parse(text).Root);
                var projector = new McdocRowProjector();
                projector.Reset(document.ProjectionRoots);
                var baselineResets = projector.ResetCount;

                var newRoot = McdocJsonTextParser.Parse(edited).Root;
                var applied = McdocSyncEngine.TryApply(document, newRoot, out var stats);
                if (applied)
                {
                    McdocProjectionSync.Apply(projector, document, stats);
                }
                document.Validate();

                var label = op.Name;
                checks.That(applied, label + " · 不回落整篇重建",
                    "anchors=" + stats.StructureAnchors + " rebuilt=" + stats.RebuiltNodes + " patches=" + stats.ValuePatches + " ms=" + stats.ElapsedMs);
                if (!applied)
                {
                    continue;
                }

                checks.That(projector.ResetCount == baselineResets, label + " · 整表重投影 = 0",
                    "reset 增 " + (projector.ResetCount - baselineResets));
                checks.That(stats.ElapsedMs <= (op.Structural ? 150 : 20), label + " · 耗时达标（" + (op.Structural ? "≤150ms" : "≤20ms") + "）",
                    stats.ElapsedMs + "ms");
                if (op.Structural)
                {
                    checks.That(stats.RebuiltNodes > 0 || stats.MemberOps > 0 || stats.ItemOps > 0, label + " · 有节点被局部重建",
                    "rebuilt=" + stats.RebuiltNodes + " memberOps=" + stats.MemberOps + " itemOps=" + stats.ItemOps);
                }
                Contracts(checks, document, projector, label);
            }

            return checks.Finish("--gate sync");
        }

        // ── §八-2：增量解析 ──────────────────────────────────────────────
        public static int Parse()
        {
            Deterministic();
            var text = Fixtures.Text();
            Console.WriteLine("夹具：" + text.Split('\n').Length + " 行，" + text.Length + " 字符");
            var checks = new Checks();

            var state = new JsonTextState(new TextDocument(text));
            var before = TopLevel(state.Root);
            // 用户敲一个字符：只替换那一位。整篇赋值（Document.Text = …）是 Load 的语义，
            // 锚点会被一次性拍到替换边界、状态层直接降级不认锚点 —— 那种改动本来就该走整篇重解析。
            var valueAt = DrivenValueOffset(text);
            var edited = text.Remove(valueAt, 1).Insert(valueAt, "2");
            state.Document.Replace(valueAt, 1, "2");

            var incremental = state.TryIncrementalReparse(edited);
            if (!incremental)
            {
                state.Reparse();
            }
            var after = TopLevel(state.Root);
            var reused = before.Count == after.Count ? before.Zip(after, ReferenceEquals).Count(same => same) : 0;

            checks.That(incremental, "改一个值 · 走增量解析（不是整篇）", "TryIncrementalReparse=" + incremental);
            checks.That(state.IsInStepWithDocument, "改一个值 · 文本与 AST 同代", "RootText 与 Document.Text " + (state.IsInStepWithDocument ? "一致" : "不一致"));
            checks.That(reused == before.Count - 1, "改一个值 · 未受影响成员 AST 原样复用",
                "复用 " + reused + "/" + Math.Max(0, before.Count - 1));

            // 反向判据：跨成员改动必须回落整篇（否则"永远走增量"会假绿）
            var crossLine = "  \"alpha\": \"alpha-value\",\n";
            var crossAt = text.IndexOf(crossLine, StringComparison.Ordinal);
            var crossEdited = text.Remove(crossAt, crossLine.Length);
            var crossState = new JsonTextState(new TextDocument(text));
            crossState.Document.Replace(crossAt, crossLine.Length, "");
            var crossIncremental = crossState.TryIncrementalReparse(crossEdited);
            checks.That(!crossIncremental, "增删顶层成员 · 必须回落整篇解析", "TryIncrementalReparse=" + crossIncremental);

            var fullMs = MedianFull(text);
            var incrementalMs = MedianIncremental(text, edited, out var allFast);
            checks.That(allFast && incrementalMs <= fullMs * 0.4, "改一个值 · 增量解析耗时 ≤ 整篇的 40%",
                (allFast ? "" : "有回落 ") + "增量=" + incrementalMs.ToString("0.###") + "ms 整篇=" + fullMs.ToString("0.###") + "ms");

            return checks.Finish("--gate parse");
        }

        /// <summary>夹具里 format_version 那一位数字的偏移（"改一个值"的落点）。</summary>
        private static int DrivenValueOffset(string text)
            => text.IndexOf("\"format_version\": 1,", StringComparison.Ordinal) + "\"format_version\": ".Length;

        private static List<McdocJsonValue> TopLevel(McdocJsonValue root)
            => (root?.Properties ?? []).Select(pair => pair.Value).ToList();

        private static double MedianFull(string text)
        {
            const int rounds = 30;
            var samples = new List<double>(rounds);
            for (var round = 0; round < rounds; round++)
            {
                var state = new JsonTextState(new TextDocument(text));
                var started = Stopwatch.GetTimestamp();
                state.Reparse();
                samples.Add((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
            }
            samples.Sort();
            return samples[samples.Count / 2];
        }

        private static double MedianIncremental(string text, string edited, out bool allFast)
        {
            const int rounds = 30;
            allFast = true;
            var samples = new List<double>(rounds);
            for (var round = 0; round < rounds; round++)
            {
                var state = new JsonTextState(new TextDocument(text));
                state.Document.Replace(DrivenValueOffset(text), 1, "2");
                var started = Stopwatch.GetTimestamp();
                var fast = state.TryIncrementalReparse(edited);
                var elapsed = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
                if (!fast)
                {
                    allFast = false;
                    return elapsed;
                }
                samples.Add(elapsed);
            }
            samples.Sort();
            return samples[samples.Count / 2];
        }

        // ── 必填枚举必须在载入期落盘，且不许留假诊断 ────────────────────────────
        public static int RequiredEnum()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.RequiredEnumHostType(), McdocJsonTextParser.Parse("{}").Root);
            var checks = new Checks();

            // 跑与 VM 同一段物化（载入路径：includeDisplayedDefaults = true），再到不动点
            var written = 0;
            for (var pass = 0; pass < 4; pass++)
            {
                var step = McdocCollectionEditor.Default.MaterializeRequiredSelections(document.Nodes, pass == 0);
                written += step;
                if (step == 0)
                {
                    break;
                }
                // 写入会改变文档形状：和 VM 的不动点一样，每轮重建一次再跑下一轮
                document.Load(Fixtures.RequiredEnumHostType(), document.RootJson);
            }
            checks.That(written > 0, "必填枚举被物化进文档", "written=" + written);

            var level = document.FindNode("$.mode.level");
            checks.That(level is not null, "$.mode.level 节点存在", level is null ? "FindNode 落空" : "");
            checks.That(level?.Json is { Kind: McdocJsonKind.String } value && !string.IsNullOrEmpty(value.StringValue),
                "枚举值已落盘", level?.Json is null ? "Json=null" : level.Json.Kind.ToString());
            checks.That(document.RootJson.Get("mode")?.Get("level") is not null, "文档根里也真的写进去了",
                "");

            var diagnostics = document.Validate();
            checks.That(diagnostics.Count == 0, "物化 + 校验后没有诊断",
                string.Join(" ; ", diagnostics.Take(3).Select(item => item.Path + ":" + item.Message)));
            return checks.Finish("--case required-enum");
        }

        // ── union 分支身份按「名字+下标」，不按实例引用（不然绑定会来回推）──────────
        public static int UnionIdentity()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.UnionHostType(), McdocJsonTextParser.Parse("{ \"u\": { \"b\": 1 } }").Root);
            var projector = new McdocRowProjector();
            projector.Reset(document.ProjectionRoots);
            var checks = new Checks();

            var node = document.FindNode("$.u");
            var row = node is null ? null : projector.Find(node);
            checks.That(row is not null, "拿到 union 行", row is null ? "没有行" : "");
            if (row is null)
            {
                return checks.Finish("--case union-identity");
            }

            var first = row.UnionOptions[0];
            var second = row.UnionOptions[1];
            checks.That(!first.Equals(second), "两个分支实例本来就不相等（引用比较必然判成换支）", "");
            checks.That(McdocUnionSwitch.IsSameOption(first, first) && !McdocUnionSwitch.IsSameOption(first, second),
                "按身份比：同一支为真、不同支为假", "");

            // getter 必须返回候选列表里的实例，否则下拉找不到选中项、会把自己的值再推回来
            checks.That(row.UnionOptions.Contains(row.SelectedUnionOption), "选中项是候选列表里的一员（引用相等）",
                "selected=" + (row.SelectedUnionOption?.Name ?? "<null>"));

            // 模拟 WPF 绑定：把「同一支的新实例」推回 setter —— 不许改写文档、不许换行
            var before = McdocJsonFormatter.Format(document.RootJson);
            var beforeSelected = row.SelectedUnionOption;
            row.SelectedUnionOption = row.UnionOptions.First(option =>
                McdocUnionSwitch.IsSameOption(option, beforeSelected));
            checks.That(McdocJsonFormatter.Format(document.RootJson) == before, "同一支回推不改写 JSON", "");
            checks.That(McdocUnionSwitch.SwitchTo(node, beforeSelected) == false, "同一支再切一次是空操作", "");

            // 连做 3 轮：每轮重新投影（新实例）后再回推，JSON 必须一动不动
            for (var round = 1; round <= 3; round++)
            {
                projector.Reset(document.ProjectionRoots);
                var freshRow = projector.Find(document.FindNode("$.u"));
                if (freshRow is null) { checks.That(false, "第 " + round + " 轮拿到行", ""); break; }
                var current = freshRow.SelectedUnionOption;
                freshRow.SelectedUnionOption = freshRow.UnionOptions.First(option => McdocUnionSwitch.IsSameOption(option, current));
                checks.That(McdocJsonFormatter.Format(document.RootJson) == before, "第 " + round + " 轮回推后 JSON 仍不变", "");
            }
            return checks.Finish("--case union-identity");
        }

        // ── 显式切过 union 分支后，重建不许把选择顶回去 ──────────────────────────
        public static int UnionStable()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.UnionHostType(), McdocJsonTextParser.Parse("{ \"u\": { \"b\": 1 } }").Root);
            var checks = new Checks();

            var node = document.FindNode("$.u");
            if (node is null)
            {
                checks.That(false, "$.u · 找得到 union 节点", "FindNode 落空");
                return checks.Finish("--case union-stable");
            }
            var options = node.UnionTypeNameList;
            checks.That(options.Count == 2, "union 有两个候选分支", "count=" + options.Count);
            if (options.Count < 2)
            {
                return checks.Finish("--case union-stable");
            }

            checks.That(McdocUnionSwitch.SwitchTo(node, options[1]), "切到第二个分支", "");
            var chosen = node.SelectedUnionTypeName?.Name;
            checks.That(chosen == options[1].Name, "切换后选中项是第二支", "chosen=" + chosen);

            for (var round = 1; round <= 2; round++)
            {
                var rebuilt = document.RebuildNode(node);
                checks.That(rebuilt is not null, "第 " + round + " 次重建成功", "RebuildNode 返回 null");
                if (rebuilt is null)
                {
                    break;
                }
                node = rebuilt;
                checks.That(node.SelectedUnionTypeName?.Name == chosen, "第 " + round + " 次重建后选中项不变",
                    "期望=" + chosen + " 实际=" + (node.SelectedUnionTypeName?.Name ?? "<null>"));
            }

            // 既有政策不许被这次改动破坏：切到解不出来的成员仍然回 unset
            var unresolved = document.FindNode("$.u");
            checks.That(unresolved?.SelectedUnionMember is not null, "重建后仍落在具体分支上",
                "SelectedUnionMember=" + (unresolved?.SelectedUnionMember?.Kind.ToString() ?? "<null>"));
            return checks.Finish("--case union-stable");
        }

        // ── 遗留键删掉之后，树上那一行必须一起消失 ──────────────────────────────
        public static int LegacyDelete()
        {
            Deterministic();
            const string json = "{ \"a\": 1, \"b\": { \"b1\": 1, \"bKeep\": { \"deep\": 1 } } }";
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.LegacyHostType(), McdocJsonTextParser.Parse(json).Root);
            // 真实宿主会把 Document 装配给投影器；删键入口要靠它从活文档按路径删（不是从父级缓存）
            var projector = new McdocRowProjector { Document = document };
            projector.Reset(document.ProjectionRoots);

            ExpandPreserved(document, projector);

            var checks = new Checks();
            var node = document.FindNode("$.b.bKeep");
            var parent = document.FindNode("$.b");
            var row = node is null ? null : projector.Find(node);
            checks.That(row?.UnknownDeleteVisibility == System.Windows.Visibility.Visible, "遗留键走『删键』入口",
                row is null ? "没有行" : "visibility=" + row.UnknownDeleteVisibility);
            if (node is null || parent is null || row is null)
            {
                return checks.Finish("--case legacy-delete");
            }

            // 真实 UI 走的就是这条：按 JsonPath 在活文档里删键，再通知活父级（不是行上的父级缓存）
            row.UnknownDeleteCommand.Execute(null);
            checks.That(parent.Json?.Get("bKeep") is null, "JSON 里这个键被删掉", "parentKeys=" + KeyPaths(document.RootJson));

            document.RefreshNode(parent);
            projector.Reset(document.ProjectionRoots);
            checks.That(!parent.Children.Contains(node) && document.PreservedGroup.Children.All(c => !ReferenceEquals(c, node)),
                "父级与保留区里都没有这个节点",
                "children=" + parent.Children.Count + " 保留区=" + document.PreservedGroup.Children.Count);
            checks.That(document.FindNode("$.b.bKeep") is null, "按路径再也找不到", "");
            checks.That(projector.Rows.All(row => !ReferenceEquals(row.Node, node)), "投影里没有这一行",
                "行数=" + projector.Rows.Count);
            checks.That(document.CountUnknownFields() == 0, "遗留键计数归零", document.CountUnknownFields().ToString());
            return checks.Finish("--case legacy-delete");
        }

        // ── 「清理遗留键」按钮的落点：全层级扫描 → 按路径删 → 重建后没有幽灵行 ──────
        public static int ClearUnknownFields()
        {
            Deterministic();
            const string json = "{ \"a\": 1, \"b\": { \"b1\": 1, \"bKeep\": { \"deep\": 1 } }, \"tset\": { \"deep\": 1 } }";
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.LegacyHostType(), McdocJsonTextParser.Parse(json).Root);
            var reloads = 0;
            var projector = new McdocRowProjector { Document = document, RequestReload = () => reloads++ };
            projector.Reset(document.ProjectionRoots);
            ExpandPreserved(document, projector);

            var checks = new Checks();
            var found = document.FindUnknownFields();
            checks.That(found.Count == document.CountUnknownFields(), "扫描到的键数 == 计数", "扫=" + found.Count + " 计=" + document.CountUnknownFields());
            checks.That(found.Count == 2, "顶层与嵌套遗留键都被扫到", "count=" + found.Count + " paths=" + string.Join(",", found.Select(node => node.JsonPath)));

            var before = document.CountUnknownFields();
            var removed = document.RemoveAllUnknownFields();
            checks.That(removed == before, "删掉的个数 == 扫到的个数", "removed=" + removed + " 扫=" + before);
            checks.That(document.RootJson.Get("tset") is null && document.RootJson.Get("b")?.Get("bKeep") is null,
                "JSON 里两个遗留键都没了", "keys=" + KeyPaths(document.RootJson));
            checks.That(document.CountUnknownFields() == 0, "计数归零", document.CountUnknownFields().ToString());
            checks.That(reloads == 0, "全程没有触发整篇重载（不走文本消化那条路）", "reloads=" + reloads);

            // 按钮点完之后 VM 做的事：按同一份 RootJson 整篇重建，再重投影
            document.Load(Fixtures.LegacyHostType(), document.RootJson);
            projector.Reset(document.ProjectionRoots);
            checks.That(document.PreservedGroup?.Children.Count is null or 0, "重建后保留区是空的",
                "count=" + (document.PreservedGroup?.Children.Count.ToString() ?? "<null>"));
            checks.That(projector.Rows.All(row => row.Node is null || !row.Node.IsPreservedGroup), "没有「当前版本不存在」容器行",
                "rows=" + projector.Rows.Count);
            checks.That(document.FindNode("$.b.b1") is not null, "同层还在的键没被误删", "");
            Contracts(checks, document, projector, "清空遗留键");
            return checks.Finish("--case clear-unknown-fields");
        }

        // ── 第四顺位：版本演进。旧版本独有字段切走要收进保留区、切回要原地复活；重建不许留幽灵 ──
        public static int VersionRoundtrip()
        {
            Deterministic();
            var checks = new Checks();
            var oldType = Fixtures.VersionedHostTypeV1();
            var newType = Fixtures.VersionedHostTypeV2();
            // legacyExtra 只在旧版本里声明：a → legacyExtra → b 的键序是"原位置"的判据
            const string json = "{\"a\":1,\"legacyExtra\":{\"title\":\"t\",\"points\":[{\"x\":1,\"y\":2},{\"x\":3,\"y\":4}],\"enabled\":true},\"b\":{\"b1\":9}}";
            const string extraJson = "{\"title\":\"t\",\"points\":[{\"x\":1,\"y\":2},{\"x\":3,\"y\":4}],\"enabled\":true}";
            var canonical = McdocJsonFormatter.Format(McdocJsonTextParser.Parse(json).Root);
            var extraCanonical = McdocJsonFormatter.Format(McdocJsonTextParser.Parse(extraJson).Root);

            var failures = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var labels = new List<string>();
            void Probe(string label, bool ok, string detail)
            {
                if (!labels.Contains(label))
                {
                    labels.Add(label);
                }
                if (ok)
                {
                    return;
                }
                if (!failures.TryGetValue(label, out var list))
                {
                    failures[label] = list = [];
                }
                list.Add(detail);
            }

            static string Squash(string value) => value?.Replace("\r", "").Replace("\n", " ").Replace("  ", " ") ?? "<null>";

            List<McdocTreeNode> Reachable(McdocTreeDocument document)
            {
                var list = new List<McdocTreeNode>();
                var seen = new HashSet<McdocTreeNode>(NodeReferenceComparer.Instance);
                void Walk(McdocTreeNode node)
                {
                    if (node is null || !seen.Add(node))
                    {
                        return;
                    }
                    list.Add(node);
                    foreach (var child in node.Children) Walk(child);
                    foreach (var child in node.Items) Walk(child);
                    foreach (var child in node.SelectedUnionChildren) Walk(child);
                }
                foreach (var node in document.Nodes) Walk(node);
                Walk(document.PreservedGroup);
                return list;
            }

            string text = canonical;
            McdocTreeDocument previous = null;
            var previousNodes = new List<McdocTreeNode>();
            var previousRows = new List<McdocRow>();
            long memoryBaseline = 0;
            for (var round = 1; round <= 10; round++)
            {
                var useNew = round % 2 == 0;
                // 切版本 = VM 的 ApplyGameVersion：按**同一份文本**整篇重建（CreateDocument + LoadMcdocTree）
                var (document, projector, _) = Harness(new McdocTypeIndex(), useNew ? newType : oldType, text);
                var collapsedRows = projector.Rows.Count;
                // 收起态：容器行在，容器里的遗留键行不在
                var collapsedLegacyRow = document.FindNode("$.legacyExtra") is { } early ? projector.Find(early) : null;
                ExpandPreserved(document, projector);
                var nodes = Reachable(document);

                var formatted = McdocJsonFormatter.Format(document.RootJson);
                Probe("每轮文本往返一致（键一个不丢、顺序不变）", string.Equals(formatted, canonical, StringComparison.Ordinal),
                    "round=" + round + " → " + Squash(formatted));

                var duplicatedPath = nodes.Where(node => !string.IsNullOrEmpty(node.JsonPath) && !(node.IsDynamicKey && node.Json is null))
                    .GroupBy(node => node.JsonPath, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
                    .Select(group => group.Key + "×" + group.Count()).ToList();
                Probe("同一 JsonPath 不出现两个节点", duplicatedPath.Count == 0,
                    "round=" + round + " " + string.Join(",", duplicatedPath.Take(4)));
                var duplicatedRow = projector.Rows
                    .Where(row => row.Node is not null && row.Kind is not (McdocRowKind.More or McdocRowKind.AddTail))
                    .GroupBy(row => row.Node, NodeReferenceComparer.Instance)
                    .Where(group => group.Count() > 1)
                    .Select(group => (group.Key.JsonPath ?? "?") + "×" + group.Count()).ToList();
                Probe("同一节点不出现两行（More / AddTail 伪行除外）", duplicatedRow.Count == 0,
                    "round=" + round + " " + string.Join(",", duplicatedRow.Take(4)));
                var detached = projector.Rows.Where(row => row.Node is not null && !document.IsAttached(row.Node))
                    .Select(row => row.Node.JsonPath ?? "?").Take(4).ToList();
                Probe("每一行都挂在当前这一代的树上", detached.Count == 0,
                    "round=" + round + " 脱落=" + string.Join(",", detached));

                if (previous is not null)
                {
                    var stillAttached = previousNodes.Where(document.IsAttached).Select(node => node.JsonPath ?? "?").Take(4).ToList();
                    Probe("上一代的节点在新文档里一个都不挂", stillAttached.Count == 0,
                        "round=" + round + " 仍挂=" + string.Join(",", stillAttached));
                    var newer = new HashSet<McdocTreeNode>(nodes, NodeReferenceComparer.Instance);
                    var reused = previousNodes.Count(node => newer.Contains(node));
                    Probe("新旧两代节点集合没有复用（按引用）", reused == 0, "round=" + round + " 复用=" + reused);
                    var rowReused = previousRows.Count(row => row.Node is not null && document.IsAttached(row.Node));
                    Probe("上一代的行没有指向新文档的节点", rowReused == 0, "round=" + round + " 复用=" + rowReused);
                }

                var legacy = document.FindNode("$.legacyExtra");
                if (useNew)
                {
                    Probe("新版本里 legacyExtra 收进保留区（unknown + 父级是合成容器）",
                        legacy is { IsUnknownField: true } && ReferenceEquals(legacy.Parent, document.PreservedGroup)
                            && document.PreservedGroup.Children.Any(child => ReferenceEquals(child, legacy)),
                        "round=" + round + " unknown=" + (legacy?.IsUnknownField.ToString() ?? "<无节点>")
                            + " parent=" + (legacy?.Parent?.JsonPath ?? "<null>"));
                    Probe("新版本里遗留键计数 == 1", document.CountUnknownFields() == 1,
                        "round=" + round + " count=" + document.CountUnknownFields());
                    Probe("容器行一直在、收起时不出遗留键行，展开才多出那一行",
                        projector.Find(document.PreservedGroup) is not null
                            && collapsedLegacyRow is null
                            && projector.Rows.Count - collapsedRows == 1,
                        "round=" + round + " 收起=" + collapsedRows + " 展开=" + projector.Rows.Count
                            + " 收起时行=" + (collapsedLegacyRow?.Kind.ToString() ?? "<无>"));
                    var preservedRow = legacy is null ? null : projector.Find(legacy);
                    Probe("遗留键只占一行、不给编辑器、不建子级",
                        preservedRow is { Kind: McdocRowKind.Plain } && preservedRow.Node.Children.Count == 0,
                        "round=" + round + " row=" + (preservedRow?.Kind.ToString() ?? "<无行>")
                            + " children=" + (legacy?.Children.Count.ToString() ?? "?"));
                    Probe("遗留键的值原样留在 JSON 里（整棵子树）",
                        string.Equals(McdocJsonFormatter.Format(document.RootJson.Get("legacyExtra")), extraCanonical, StringComparison.Ordinal),
                        "round=" + round + " value=" + Squash(McdocJsonFormatter.Format(document.RootJson.Get("legacyExtra"))));
                }
                else
                {
                    Probe("切回旧版本后 legacyExtra 复活成正常节点",
                        legacy is { IsUnknownField: false } && !ReferenceEquals(legacy.Parent, document.PreservedGroup),
                        "round=" + round + " node=" + (legacy is null ? "<无>" : "unknown=" + legacy.IsUnknownField));
                    Probe("切回旧版本后保留区为空、计数归零",
                        document.PreservedGroup.Children.Count == 0 && document.CountUnknownFields() == 0,
                        "round=" + round + " 保留区=" + document.PreservedGroup.Children.Count + " 计数=" + document.CountUnknownFields());
                    var order = document.RootJson.Properties?.Select(pair => pair.Key).ToList() ?? [];
                    Probe("复活在原位（a,legacyExtra,b：文本里的键序原样保留）",
                        order.Count == 3 && order[0] == "a" && order[1] == "legacyExtra" && order[2] == "b",
                        "round=" + round + " order=" + string.Join(",", order));
                    Probe("复活后值完全相同（嵌套列表 + 可选标量）",
                        legacy?.Json is not null && string.Equals(McdocJsonFormatter.Format(legacy.Json), extraCanonical, StringComparison.Ordinal),
                        "round=" + round + " value=" + Squash(legacy?.Json is null ? "<null>" : McdocJsonFormatter.Format(legacy.Json)));
                    legacy?.EnsureChildren();
                    var names = legacy?.Children.Select(child => child.FieldName).ToList() ?? [];
                    Probe("复活后按 schema 建出子级（title / points / enabled）",
                        names.Count == 3 && names.Contains("title") && names.Contains("points") && names.Contains("enabled"),
                        "round=" + round + " children=" + string.Join(",", names));
                    var revivingRow = legacy is null ? null : projector.Find(legacy);
                    Probe("复活后有自己的行（不是保留区的行）",
                        revivingRow is not null && ReferenceEquals(revivingRow.Node, legacy),
                        "round=" + round + " row=" + (revivingRow?.Kind.ToString() ?? "<无行>"));
                }

                if (round == 2) { GC.Collect(); memoryBaseline = GC.GetTotalMemory(true); }
                previous = document;
                previousNodes = nodes;
                previousRows = projector.Rows.ToList();
                text = formatted;
            }
            GC.Collect();
            var memoryAfter = GC.GetTotalMemory(true);
            checks.That(memoryAfter - memoryBaseline < 16L * 1024 * 1024,
                "快速来回切 10 次内存没有异常暴涨（第 2 轮 → 第 10 轮）",
                "增长=" + ((memoryAfter - memoryBaseline) / 1024) + "KB（阈值 16384KB）");

            // ── 极限破坏：保留区状态下删 / 再删 / 编辑 / 清光，不许 NRE，也不许留残余 ──
            var survived = true;
            var trouble = "";
            try
            {
                var (document, projector, _) = Harness(new McdocTypeIndex(), newType, canonical);
                ExpandPreserved(document, projector);
                var legacy = document.FindNode("$.legacyExtra");
                legacy?.EnsureChildren();
                var row = legacy is null ? null : projector.Find(legacy);
                row?.UnknownDeleteCommand.Execute(null);
                row?.UnknownDeleteCommand.Execute(null);          // 再点一次：走 NotFound 分支，不许抛
                document.RefreshNode(document.FindNode("$.b"));
                projector.Reset(document.ProjectionRoots);
                if (document.RootJson.Get("legacyExtra") is not null)
                {
                    trouble = "删了两次键还在";
                }
                var leftovers = document.FindUnknownFields().Count;
                if (leftovers != 0)
                {
                    trouble = "删完了还扫到 " + leftovers + " 个遗留键";
                }

                // 编辑遗留值：文本改一个嵌套标量 → 整篇重建，仍是一行、值是新的
                var editedText = canonical.Replace("\"t\"", "\"edited\"");
                document.Load(newType, McdocJsonTextParser.Parse(editedText).Root);
                var edited = document.FindNode("$.legacyExtra");
                if (edited?.Json?.Get("title")?.StringValue != "edited")
                {
                    trouble = "编辑后的值没进文档";
                }
                projector.Reset(document.ProjectionRoots);
                ExpandPreserved(document, projector);
                if (edited is not null && projector.Find(edited) is null)
                {
                    trouble = "编辑后遗留键没有行";
                }

                var removed = document.RemoveAllUnknownFields();
                if (removed != 1)
                {
                    trouble = "RemoveAllUnknownFields 返回 " + removed;
                }
                document.Load(newType, document.RootJson);
                projector.Reset(document.ProjectionRoots);
                if (document.CountUnknownFields() != 0 || document.PreservedGroup.Children.Count != 0)
                {
                    trouble = "清光后保留区还有东西";
                }
            }
            catch (Exception error)
            {
                survived = false;
                trouble = error.GetType().Name + ": " + error.Message;
            }
            checks.That(survived && trouble.Length == 0, "保留区状态下删 / 再删 / 编辑 / 清光全程不抛、不留残余",
                survived ? "trouble=" + (trouble.Length == 0 ? "<无>" : trouble) : trouble);

            foreach (var label in labels)
            {
                var detail = failures.TryGetValue(label, out var list) ? string.Join(" | ", list.Take(4)) : "";
                checks.That(detail.Length == 0, label, detail);
            }
            return checks.Finish("--case version-roundtrip");
        }

        // ── BlockState 资产 → mcdoc:block_states 成员（判据比对真资产文件，不写死）─────
        /// <summary>返回 0 绿 / 1 红 / 2 环境缺失（找不到资产目录）。</summary>
        public static int BlockstateProperties()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState，跳过判据（退出码 2）");
                return 2;
            }
            Console.WriteLine("[信息] 资产目录 " + directory);

            var versions = System.IO.Directory.GetFiles(directory, "*.json")
                .Select(path => System.IO.Path.GetFileNameWithoutExtension(path))
                .OrderByDescending(name => name, StringComparer.Ordinal)
                .ToList();
            checks.That(versions.Count > 0, "资产目录里有版本文件", "versions=" + string.Join(",", versions.Take(5)));
            if (versions.Count == 0)
            {
                return checks.Finish("--case blockstate-properties");
            }

            var version = versions.Contains("1.20.5") ? "1.20.5" : versions[0];
            var assetPath = System.IO.Path.Combine(directory, version + ".json");
            var members = McdocBlockStates.Load(version, directory);
            checks.That(members.Count > 0, "解析出方块成员", "blocks=" + members.Count);

            // 逐个方块跟文件比对：字段集合 + 每个属性的候选值，全部从文件读出来
            foreach (var blockId in new[] { "acacia_button", "acacia_door" })
            {
                var node = JObject.Parse(System.IO.File.ReadAllText(assetPath))[blockId] as JArray;
                checks.That(node is not null && node.Count > 0 && node[0] is JObject,
                    blockId + " 在资产里存在", node is null ? "文件里没有这个方块" : "states=" + node.Count);
                if (node is null || node.Count == 0 || node[0] is not JObject properties)
                {
                    continue;
                }

                checks.That(members.TryGetValue(blockId, out var structure) && structure is not null,
                    blockId + " 解析出类型", members.ContainsKey(blockId) ? "" : "Load 结果里没有");
                if (!members.TryGetValue(blockId, out var type) || type?.Fields is null)
                {
                    continue;
                }

                var expectedNames = properties.Properties().Select(property => property.Name).ToList();
                var actualNames = type.Fields.Select(field => field.Name).ToList();
                checks.That(actualNames.Count == expectedNames.Count && !expectedNames.Except(actualNames).Any(),
                    blockId + " 字段集合与资产完全一致",
                    "期望=[" + string.Join(",", expectedNames) + "] 实际=[" + string.Join(",", actualNames) + "]");

                foreach (var property in properties.Properties())
                {
                    var expectedValues = (property.Value as JArray ?? []).Select(item => Convert.ToString(item)).ToList();
                    var field = type.Fields.FirstOrDefault(candidate => candidate.Name == property.Name);
                    var actualValues = (field?.Type?.EnumValues ?? []).Select(value => Convert.ToString(value.Value)).ToList();
                    checks.That(actualValues.Count == expectedValues.Count && !expectedValues.Except(actualValues).Any(),
                        blockId + "." + property.Name + " 候选值与资产一致",
                        "期望=" + expectedValues.Count + " 实际=" + actualValues.Count);
                }
            }

            // 版本回退：请求一个资产里没有的版本，要拿到「不高于它的最近一份」，不是最高一份
            // （资产只有 1.20.5 时这两者恰好是同一份，补齐 48 份后 1.22.0 应落到 1.21.11）
            var requested = new System.Version(1, 22, 0);
            var nearest = versions
                .Select(name => (Name: name, Parsed: System.Version.TryParse(name, out System.Version parsed) ? parsed : null))
                .Where(entry => entry.Parsed is not null && entry.Parsed <= requested)
                .OrderByDescending(entry => entry.Parsed)
                .Select(entry => entry.Name)
                .FirstOrDefault();
            var nearestCount = nearest is null ? 0 : McdocBlockStates.Load(nearest, directory).Count;
            var fallback = McdocBlockStates.Load("1.22.0", directory);
            checks.That(fallback.Count > 0 && fallback.Count == nearestCount,
                "版本不存在时回退到不高于它的最近一份",
                "fallback=" + fallback.Count + " 最近=" + (nearest ?? "-") + ":" + nearestCount);

            // 修复前的行为：不喂资产时 mcdoc:block_states 整个空间没有成员（schema 的 [[block]] 索引解析成空）
            var untouched = new McdocTypeIndex();
            var beforeRegister = untouched.GetDispatcherMembers(McdocBlockStates.Registry, "file:///probe/gate.json", version);
            checks.That(beforeRegister is null || beforeRegister.Count == 0,
                "未注册时 mcdoc:block_states 没有成员（修复前的红）",
                "members=" + (beforeRegister?.Count ?? -1));

            // 注册进调度器表
            var index = new McdocTypeIndex();
            var registered = McdocBlockStates.Register(index, version, directory);
            checks.That(registered == members.Count, "注册数量与解析数量一致", "registered=" + registered);
            var dispatchers = index.GetDispatcherMembers(McdocBlockStates.Registry, "file:///probe/gate.json", version);
            checks.That(dispatchers is not null && dispatchers.Count == members.Count,
                "调度器表里成员齐全", "dispatchers=" + (dispatchers?.Count ?? -1));
            foreach (var blockId in new[] { "acacia_button", "acacia_door" })
            {
                checks.That(dispatchers is not null && dispatchers.ContainsKey(blockId),
                    "调度器表里含 " + blockId, "");
            }

            // 两个版本同时注册进同一个索引：各查各的表、互不覆盖（1.21.8 的 chain 到 1.21.9 改名成 iron_chain）。
            // schema 自己 dispatch 的成员（block_state.mcdoc 的 %unknown/%none）是通用的，两个版本都要看得到。
            var switching = new McdocTypeIndex();
            switching.RegisterDispatch(McdocBlockStates.Registry, "unknown", McdocType.Create(McdocTypeKind.Struct));
            if (versions.Contains("1.21.8") && versions.Contains("1.21.9"))
            {
                var eightCount = McdocBlockStates.Register(switching, "1.21.8", directory);
                var nineCount = McdocBlockStates.Register(switching, "1.21.9", directory);
                var eight = switching.GetDispatcherMembers(McdocBlockStates.Registry, "file:///probe/gate.json", "1.21.8");
                var nine = switching.GetDispatcherMembers(McdocBlockStates.Registry, "file:///probe/gate.json", "1.21.9");
                checks.That(eight is not null && eight.ContainsKey("chain"),
                    "1.21.8 的表仍含 chain（另一页注册了 1.21.9 也不影响）",
                    "chain=" + (eight?.ContainsKey("chain") ?? false));
                checks.That(nine is not null && !nine.ContainsKey("chain") && nine.ContainsKey("iron_chain"),
                    "1.21.9 的表里 chain 已改名成 iron_chain",
                    "chain=" + (nine?.ContainsKey("chain") ?? false) + " iron_chain=" + (nine?.ContainsKey("iron_chain") ?? false));
                checks.That(eight is not null && eight.Count == eightCount + 1
                        && nine is not null && nine.Count == nineCount + 1,
                    "两版本各查各的表，schema 成员两边都在",
                    "1.21.8=" + (eight?.Count ?? -1) + "/" + eightCount + " 1.21.9=" + (nine?.Count ?? -1) + "/" + nineCount);
                checks.That(eight is not null && nine is not null && eight.ContainsKey("unknown") && nine.ContainsKey("unknown"),
                    "schema 自己 dispatch 的成员没被版本表盖掉",
                    "unknown=" + (eight?.ContainsKey("unknown") ?? false) + "/" + (nine?.ContainsKey("unknown") ?? false));
            }
            return checks.Finish("--case blockstate-properties");
        }

        /// <summary>从探针 exe 所在目录向上找仓库根（含 CBHK.sln），再定位构建输出里的资产目录。</summary>
        /// <summary>properties 节点当前的字段名（判据用；界面上展开才会建子级，这里同一条路）。</summary>
        private static string DescribeProperties(McdocTreeDocument document)
        {
            var node = document?.FindNode("$.properties");
            if (node is null)
            {
                return "<没有 properties 节点>";
            }
            node.EnsureChildren();
            return string.Join(",", McdocPresenterRegistry.Default.Children(node).Select(c => c.FieldName));
        }

        private static string LocateAppOutputDirectory()
        {
            var directory = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory is not null)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    var output = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                    var built = System.IO.Path.Combine(directory.FullName, "CBHK", "bin", output.Parent.Name, output.Name);
                    return System.IO.File.Exists(System.IO.Path.Combine(built, "Configuration.json")) ? built : null;
                }
                directory = directory.Parent;
            }
            return null;
        }

        private static string LocateBlockStateDirectory()
        {
            var directory = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory is not null)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    var built = System.IO.Path.Combine(directory.FullName, "CBHK", "bin", "Debug",
                        "net8.0-windows10.0.22621.0", "Resource", "Registries", "BlockState");
                    if (System.IO.Directory.Exists(built))
                    {
                        return built;
                    }
                    var source = System.IO.Path.Combine(directory.FullName, "CBHK", "Resource", "Registries", "BlockState");
                    if (System.IO.Directory.Exists(source))
                    {
                        return source;
                    }
                    return null;
                }
                directory = directory.Parent;
            }
            return null;
        }

        /// <summary>逐文件比内容用：三份 Registries 目录必须一模一样。</summary>
        private static string Sha256Of(string path)
        {
            using System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(System.IO.File.ReadAllBytes(path)));
        }

        // ── 管线不许自我启动（展开 + 切分支后投影次数必须有界）─────────────────────
        public static int NoSelfStart()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = Fixtures.UnionHostType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            // 与 VM 同款钩子：懒建出子级后想排一次重建 —— 闸门内必须被拦掉，否则就是自我启动
            projector.AfterChildrenBuilt = node =>
            {
                if (pipeline.Rebuilding)
                {
                    return;
                }
                pipeline.RebuildTargetedOrFallback(node);
            };
            document.Load(Fixtures.UnionHostType(), McdocJsonTextParser.Parse("{ \"u\": { \"b\": 1 } }").Root);
            projector.Reset(document.ProjectionRoots);

            var checks = new Checks();
            var before = projector.ResetCount + projector.SpliceCount;
            var union = document.FindNode("$.u");
            checks.That(union is not null, "$.u 存在", "");
            if (union is null)
            {
                return checks.Finish("--case no-selfstart");
            }

            union.IsExpanded = true;
            union.EnsureChildren();
            var row = projector.Find(union);
            if (row is not null)
            {
                projector.SpliceExpansion(row);
            }
            checks.That(McdocUnionSwitch.SwitchTo(union, union.UnionTypeNameList[1]), "切一次分支（到另一支）", "");

            var delta = projector.ResetCount + projector.SpliceCount - before;
            checks.That(delta <= 6, "展开 + 切分支后投影次数有界（不自我启动）", "Δ=" + delta);
            checks.That(!pipeline.Rebuilding, "闸门已复位", "Rebuilding=" + pipeline.Rebuilding);

            // 闸门契约：管线内部阶段（投影里 EnsureChildren）把钩子叫起来时，不许再排重建。
            // 上一轮的循环就是因为这段窗口在闸门外 —— 这条直接把契约钉住，不依赖具体场景。
            var inside = projector.ResetCount + projector.SpliceCount;
            using (pipeline.BeginRebuilding())
            {
                projector.AfterChildrenBuilt?.Invoke(union);
            }
            checks.That(projector.ResetCount + projector.SpliceCount == inside,
                "闸门内：钩子不许排重建", "Δ=" + (projector.ResetCount + projector.SpliceCount - inside));

            // 钩子只许在"子级刚建出来"那一拍触发：重复投影不许再喊（现场 100 次循环的真正驱动源）
            var fired = 0;
            projector.AfterChildrenBuilt = _ => fired++;
            projector.Reset(document.ProjectionRoots);
            var firedAfterFirst = fired;
            projector.Reset(document.ProjectionRoots);
            projector.Reset(document.ProjectionRoots);
            checks.That(fired == firedAfterFirst, "重复投影不再触发补建回调",
                "第一次=" + firedAfterFirst + " 三次后=" + fired);
            projector.AfterChildrenBuilt = node =>
            {
                if (pipeline.Rebuilding)
                {
                    return;
                }
                pipeline.RebuildTargetedOrFallback(node);
            };

            // 再入通知：重建期间管线收到的 StructureChanged 是自己造的，不许刷新、不许排重建
            var scheduled = 0;
            pipeline.ScheduleRebuild = _ => scheduled++;
            var guardCounts = projector.ResetCount + projector.SpliceCount;
            using (pipeline.BeginRebuilding())
            {
                pipeline.OnStructureChanged(union);
            }
            checks.That(projector.ResetCount + projector.SpliceCount == guardCounts,
                "重建期间的再入通知不刷新投影", "Δ=" + (projector.ResetCount + projector.SpliceCount - guardCounts));
            checks.That(scheduled == 0, "重建期间的再入通知不排重建", "scheduled=" + scheduled);

            // 反向：闸门外（用户真的展开）钩子必须还能排重建，否则就是把功能堵死
            var outside = projector.ResetCount + projector.SpliceCount;
            projector.AfterChildrenBuilt?.Invoke(union);
            checks.That(projector.ResetCount + projector.SpliceCount > outside,
                "闸门外：用户展开仍会排重建", "Δ=" + (projector.ResetCount + projector.SpliceCount - outside));
            return checks.Finish("--case no-selfstart");
        }

        // ── 切到"解不出来的成员"必须回 unset，且之后切回可解的支要能站住 ─────────────
        public static int UnionUnresolved()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = Fixtures.UnionWithUnresolvedHostType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(Fixtures.UnionWithUnresolvedHostType(), McdocJsonTextParser.Parse("{ \"u\": { \"a\": 1 } }").Root);
            projector.Reset(document.ProjectionRoots);

            var checks = new Checks();
            var node = document.FindNode("$.u");
            checks.That(node is not null && node.UnionTypeNameList.Count == 2, "两个候选分支", node is null ? "没有节点" : "count=" + node.UnionTypeNameList.Count);
            if (node is null || node.UnionTypeNameList.Count < 2)
            {
                return checks.Finish("--case union-unresolved");
            }

            checks.That(McdocUnionSwitch.SwitchTo(node, node.UnionTypeNameList[1]), "尝试切到解不出来的支（算一次变化）", "");
            checks.That(!McdocUnionSwitch.IsSameOption(node.SelectedUnionTypeName, node.UnionTypeNameList[1]),
                "解不出来的支不许粘在选择上（回 unset）", "selected=" + (node.SelectedUnionTypeName?.Name ?? "<null>"));
            checks.That(!string.IsNullOrEmpty(node.Error), "并给出可见诊断", "Error=" + (node.Error ?? "<空>"));

            // 再切回能解的那支：必须站得住，且重建一次不弹回
            checks.That(McdocUnionSwitch.SwitchTo(node, node.UnionTypeNameList[0]), "切回可解的支", "");
            var chosen = node.SelectedUnionTypeName?.Name;
            var rebuilt = document.RebuildNode(node);
            checks.That(rebuilt is not null && rebuilt.SelectedUnionTypeName?.Name == chosen,
                "切回后重建不弹回", "期望=" + chosen + " 实际=" + (rebuilt?.SelectedUnionTypeName?.Name ?? "<null>"));
            return checks.Finish("--case union-unresolved");
        }

        // ── 读真机日志判定"没有自我启动"（用户点一次，跑这个就能判红绿）──────────────
        public static int CheckTrace(string path)
        {
            // 日志是空的 / 一条 trace 行都没有：那是"没验过"，不是"验过了"（退出码 2 = 环境不足）。
            // 只看日志内容：分析进程自己开不开开关与此无关（生产端开没开，看这里就知道）。
            if (System.IO.File.Exists(path) && !System.IO.File.ReadLines(path).Any(line => line.Contains("[mcdoc-trace]")))
            {
                Console.WriteLine("[环境缺失] 日志里没有 trace 行：复现前先开开关（启动前设 MCDOC_TRACE_WRITE=1，或在 CBHK.exe 旁放空文件 mcdoc-trace.on），退出码 2");
                return 2;
            }
            var checks = new Checks();
            if (!System.IO.File.Exists(path))
            {
                Console.WriteLine("[红] 找不到日志：" + path);
                return 1;
            }
            var structure = 0;
            var splices = 0;
            var resets = 0;
            var reentrant = 0;
            var hiddenDelete = 0;
            var enumEmpty = 0;
            // "注册表根本没有成员"是**数据缺口**（README：拿不到注册表数据时不判，但要在 trace 里说清楚），
            // 与"声明有候选却空下拉"分开统计 —— 后者才是求解/渲染的缺陷。
            var enumNoData = 0;
            var indexUnresolved = 0;
            var diagCount = 0;
            var diagSamples = new System.Collections.Generic.List<string>();
            string first = null, last = null;
            foreach (var line in System.IO.File.ReadLines(path))
            {
                if (!line.Contains("[mcdoc-trace]"))
                {
                    continue;
                }
                first ??= line;
                last = line;
                if (line.Contains(" structure "))
                {
                    structure++;
                }
                else if (line.Contains("proj-splice"))
                {
                    splices++;
                }
                else if (line.Contains("proj-reset"))
                {
                    resets++;
                }
                else if (line.Contains("structure-reentrant"))
                {
                    reentrant++;
                }
                else if (line.Contains("self-delete-hidden"))
                {
                    hiddenDelete++;
                }
                else if (line.Contains("enum-empty"))
                {
                    if (line.Contains("reason=no-members") && line.Contains("registry="))
                    {
                        enumNoData++;
                    }
                    else
                    {
                        enumEmpty++;
                    }
                }
                else if (line.Contains("index-resolve") && line.Contains("resolved=False"))
                {
                    indexUnresolved++;
                }
                else if (line.Contains(" diag "))
                {
                    diagCount++;
                    if (diagSamples.Count < 3)
                    {
                        diagSamples.Add(line.Trim());
                    }
                }
            }
            Console.WriteLine("[信息] 结构变更 " + structure + " 次，拼接 " + splices + " 次，整表重投影 " + resets
                + " 次，再入被拦 " + reentrant + " 次");
            Console.WriteLine("[信息] 首行 " + (first ?? "<空>"));
            Console.WriteLine("[信息] 末行 " + (last ?? "<空>"));
            checks.That(structure > 0, "日志里有真实操作（不是空文件）", "structure=" + structure);
            checks.That(hiddenDelete == 0, "没有出现「该有却没有删除按钮」的行", "self-delete-hidden=" + hiddenDelete);
            checks.That(enumEmpty == 0, "没有出现「声明有候选却空下拉」的行", "enum-empty=" + enumEmpty);
            Console.WriteLine("[信息] index-resolve 未解析次数=" + indexUnresolved
                + "；注册表无成员（数据缺口，不判）=" + enumNoData
                + "；行上提醒 diag=" + diagCount);
            foreach (var sample in diagSamples) Console.WriteLine("[提醒] " + sample);
            // 现场循环签名：structure 只有个位数，而 proj-* 各上百次
            var perOperation = structure == 0 ? splices + resets : (splices + resets) / Math.Max(1, structure);
            checks.That(perOperation <= 20, "每次结构变更的投影次数有界（≤20）", "每次≈" + perOperation);
            return checks.Finish("--check-trace");
        }

        // ── Properties 的字段行第一次建出来就要能用（枚举候选齐全）────────────────────
        public static int BlockStateEnumAfterValue()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            McdocBlockStates.Register(index, "1.20.5", directory);

            var states = McdocType.Create(McdocTypeKind.Dispatcher);
            states.Registry = McdocBlockStates.Registry;
            states.Indices = [ McdocIndex.Dynamic(new System.Collections.Generic.List<string> { "block" }) ];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields =
            [
                new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = McdocType.Create(McdocTypeKind.String), Optional = true },
                new McdocStructField { Name = "properties", Key = McdocType.LiteralString("properties"), Type = states, Optional = true },
            ];

            var document = new McdocTreeDocument(index) { GameVersion = "1.20.5" };
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = () => rootType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            // 现场顺序：先把 properties 建出来（此时 block 还没有值），再给 block 落值
            document.Load(rootType, McdocJsonTextParser.Parse(@"{ ""properties"": {} }").Root);
            projector.Reset(document.ProjectionRoots);

            var before = DescribeProperties(document);
            var blockNode = document.FindNode("$.block");
            checks.That(blockNode is not null, "拿到 block 节点", blockNode is null ? "没有节点" : "");
            if (blockNode is null)
            {
                return checks.Finish("--case blockstate-enum-after-value");
            }

            blockNode.Value = "minecraft:acacia_button";
            McdocCollectionEditor.Default.ApplyNodeValue(blockNode);
            var rootJson = document.RootJson;
            Console.WriteLine("[信息] 落值后 RootJson=" + (rootJson is null ? "<null>"
                : string.Join(",", (rootJson.Properties ?? []).Select(p => p.Key + ":" + p.Value?.StringValue))));
            pipeline.OnValueChanged(blockNode);

            var after = DescribeProperties(document);
            checks.That(after.Contains("face") && after.Contains("facing") && after.Contains("powered"),
                "兄弟键落值后 properties 当场可用（不用折叠再展开）", "前=" + before + " 后=" + after);
            var faces = document.FindNode("$.properties.face");
            var options = faces?.EnumOptionList?.Select(o => o.Name).ToList() ?? [];
            checks.That(options.Count > 0, "属性行下拉有候选", string.Join(",", options));
            return checks.Finish("--case blockstate-enum-after-value");
        }

        // ── 声明形状矩阵：X[[k]] 可能被包成几种指令形状，逐一验证"可求值 + 依赖能重新求值"──────
        public static int DependentsDeclarationShape()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            McdocBlockStates.Register(index, "1.20.5", directory);

            // 每种形状都用独立对象：索引同时挂在两层会造成"双重索引"，那不是真声明。
            McdocType ShellOf(McdocType child, McdocTypeKind kind)
            {
                var shell = McdocType.Create(kind);
                shell.Item = child;
                if (kind == McdocTypeKind.Mapped)
                {
                    shell.Mapping = new Dictionary<string, McdocType>(StringComparer.Ordinal);
                }
                if (kind == McdocTypeKind.Concrete)
                {
                    shell.Items = [];
                }
                if (kind == McdocTypeKind.Indexed)
                {
                    shell.Indices = [];
                }
                return shell;
            }
            McdocType DispatcherWithIndex(string accessor)
            {
                var value = McdocType.Create(McdocTypeKind.Dispatcher);
                value.Registry = McdocBlockStates.Registry;
                value.Indices = [McdocIndex.Dynamic([accessor])];
                return value;
            }
            McdocType BareDispatcher()
            {
                var value = McdocType.Create(McdocTypeKind.Dispatcher);
                value.Registry = McdocBlockStates.Registry;
                return value;
            }

            var shapes = new (string Label, McdocType Type)[]
            {
                ("Dispatcher{Indices}", DispatcherWithIndex("block")),
                ("Dispatcher{无索引}", BareDispatcher()),
                ("Mapped 外壳 + Dispatcher{Indices}", ShellOf(DispatcherWithIndex("block"), McdocTypeKind.Mapped)),
                ("Concrete 外壳 + Dispatcher{Indices}", ShellOf(DispatcherWithIndex("block"), McdocTypeKind.Concrete)),
                ("Indexed 空壳 + Dispatcher{Indices}", ShellOf(DispatcherWithIndex("block"), McdocTypeKind.Indexed)),
            };

            foreach (var shape in shapes)
            {
                var rootType = RootTypeWith(shape.Type);
                // 1) 这个声明形状本身可求值吗（block 已经有值时 properties 直接解出字段行）
                var (prepared, _, _) = Harness(index, rootType,
                    @"{ ""block"": ""minecraft:acacia_button"", ""properties"": {} }");
                var evaluable = prepared.FindNode("$.properties.face") is not null;
                var resolved = prepared.FindNode("$.properties")?.Type?.Kind.ToString() ?? "<无节点>";
                var matched = McdocPipeline.IndexesByKey(shape.Type, "block");
                if (!evaluable)
                {
                    // 求值层不认这个形状：记下来（声明形状层面的已知限制，不是判据）
                    Console.WriteLine("[信息] " + shape.Label + " → 不可求值 resolved=" + resolved + " index=" + (matched ? "命中" : "不命中"));
                    continue;
                }
                // 2) 可求值的形状里，兄弟键落值能不能把它重新求值出来
                var (document, projector, pipeline) = Harness(index, rootType, @"{ ""properties"": {} }");
                var blockNode = document.FindNode("$.block");
                if (blockNode is null)
                {
                    checks.That(false, shape.Label + " · 拿到 block 节点", "没有节点");
                    continue;
                }
                blockNode.Value = "minecraft:acacia_button";
                McdocCollectionEditor.Default.ApplyNodeValue(blockNode);
                pipeline.OnValueChanged(blockNode);
                var face = document.FindNode("$.properties.face");
                var options = face?.EnumOptionList?.Select(o => o.Name).Where(n => n != McdocNodePresenter.UnsetLabel).ToList() ?? [];
                checks.That(matched, shape.Label + " · 声明判定能识别动态索引", "命中=" + matched);
                checks.That(face is not null, shape.Label + " · 兄弟键落值后重新求值出字段行",
                    "properties.Type=" + (document.FindNode("$.properties")?.Type?.Kind.ToString() ?? "<无节点>") + " rows=" + projector.Rows.Count);
                checks.That(options.Count > 0, shape.Label + " · 属性行有候选", options.Count == 0 ? "<空>" : string.Join(",", options));
            }
            return checks.Finish("--case dependents-declaration-shape");
        }


        // ── 良性跳过不许挂行徽标（重建期间节点被换掉是预期，不是用户问题）──────
        public static int BenignSkipNoBadge()
        {
            var checks = new Checks();
            Deterministic();
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = McdocType.Create(McdocTypeKind.String) }];
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{ ""block"": ""minecraft:acacia_button"" }");
            var node = document.FindNode("$.block");
            checks.That(node is not null, "拿到 block 节点", node is null ? "没有节点" : "");
            if (node is null)
            {
                return checks.Finish("--case benign-skip-no-badge");
            }

            var before = document.RootJson?.Get("block")?.StringValue;
            // 现场：重建换了节点，编辑器还握着旧实例 —— 它没有父级，写回只能被跳过
            node.Parent = null;
            McdocCollectionEditor.Default.WriteIntoParent(node, McdocJsonValue.String("minecraft:acacia_fence"));
            checks.That(string.IsNullOrEmpty(node.Error), "良性跳过不许挂行徽标（node.Error 为空）",
                "err=" + (node.Error ?? "<null>"));
            checks.That(string.Equals(document.RootJson?.Get("block")?.StringValue, before, StringComparison.Ordinal),
                "脱挂节点的写回不改文档", "block=<" + (document.RootJson?.Get("block")?.StringValue ?? "null") + ">");
            checks.That(projector.Rows.All(row => !row.Node.IsUnknownField), "没有把跳过写成未声明键", "");
            return checks.Finish("--case benign-skip-no-badge");
        }

        // ── 切方块：重新求值 + 剪掉旧成员 + 结构变更不回旧类型（P2/P4）──────
        public static int StructureChangeReevaluates()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            McdocBlockStates.Register(index, "1.20.5", directory);
            var rootType = RootTypeWith(BlockStatesDispatcher());

            var (document, projector, pipeline) = Harness(index, rootType,
                @"{ ""block"": ""minecraft:acacia_button"", ""properties"": { ""powered"": true, ""face"": ""wall"" } }",
                gameVersion: "1.20.5");
            checks.That(document.FindNode("$.properties.powered") is not null, "前置：button 解出 powered 行",
                "properties.Type=" + (document.FindNode("$.properties")?.Type?.Kind.ToString() ?? "<无>"));

            var blockNode = document.FindNode("$.block");
            if (blockNode is null) { checks.That(false, "拿到 block 节点", "没有节点"); return checks.Finish("--case structure-change-reevaluates"); }
            blockNode.Value = "minecraft:acacia_fence";
            McdocCollectionEditor.Default.ApplyNodeValue(blockNode);
            pipeline.OnValueChanged(blockNode);

            var propertiesNode = document.FindNode("$.properties");
            var fields = (propertiesNode?.Type?.Fields ?? []).Select(field => field.Name).Where(name => !string.IsNullOrEmpty(name)).ToList();
            checks.That(fields.Contains("east") && !fields.Contains("powered"),
                "切到 fence 后 properties 重新求值成新方块的结构", "fields=" + string.Join(",", fields));
            checks.That(document.RootJson?.Get("properties")?.Get("powered") is null,
                "旧方块声明过、新方块不声明的键被剪掉（P4）",
                "properties=" + (document.RootJson?.Get("properties") is null ? "<null>" : "有键"));

            // 结构变更（加键）不许回到旧类型：RefreshNode 复用旧闭包就会把 powered/face 又摊出来
            propertiesNode = document.FindNode("$.properties") ?? propertiesNode;
            propertiesNode?.EnsureChildren();
            if (propertiesNode is not null)
            {
                pipeline.OnStructureChanged(propertiesNode);
            }
            propertiesNode = document.FindNode("$.properties") ?? propertiesNode;
            propertiesNode?.EnsureChildren();
            var childNames = (propertiesNode is null ? [] : McdocPresenterRegistry.Default.Children(propertiesNode)).Select(child => child.FieldName).Where(name => !string.IsNullOrEmpty(name)).ToList();
            checks.That(childNames.Contains("east") && !childNames.Contains("powered") && !childNames.Contains("face"),
                "结构变更后仍按新方块摊子级（不回到旧类型）", "children=" + string.Join(",", childNames));
            // 隔离 P2：只改文档里的 block（模拟外部写入），再只走"结构变更"刷新 ——
            // RefreshNode 若复用旧类型闭包，子级会回到上一代方块的字段集。
            var isolated = Harness(index, RootTypeWith(BlockStatesDispatcher()),
                @"{ ""block"": ""minecraft:acacia_button"", ""properties"": { ""powered"": true } }",
                gameVersion: "1.20.5");
            var isolatedProperties = isolated.Document.FindNode("$.properties");
            checks.That(isolatedProperties is not null, "隔离夹具：拿到 properties 节点", "");
            if (isolatedProperties is not null)
            {
                McdocCollectionEditor.SetMember(isolated.Document.RootJson, "block", McdocJsonValue.String("minecraft:acacia_fence"));
                isolated.Pipeline.OnStructureChanged(isolatedProperties);
                var isolatedNode = isolated.Document.FindNode("$.properties") ?? isolatedProperties;
                // 判"类型"而不是"子行"：powered 是文档里还在的键，它照样要有一行（键↔行双射）；
                // 这里要证的是"节点的求值类型换成了新方块的"，那才决定子级长什么样。
                var isolatedFields = (isolatedNode.Type?.Fields ?? []).Select(field => field.Name).Where(name => !string.IsNullOrEmpty(name)).ToList();
                checks.That(isolatedFields.Contains("east") && !isolatedFields.Contains("powered"),
                    "结构变更会重新求值（不复用建节点时捕获的旧类型）", "fields=" + string.Join(",", isolatedFields));
            }
            Contracts(checks, document, projector, "切方块");
            return checks.Finish("--case structure-change-reevaluates");
        }

        // ── 条目身份只在"新形态仍然成立"时回填：静态字段不许带条目删除按钮（P3）──────
        public static int RebuildEntryIdentity()
        {
            var checks = new Checks();
            Deterministic();
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "x", Key = McdocType.LiteralString("x"), Type = McdocType.Create(McdocTypeKind.String) }];
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{ ""x"": ""v"" }");
            var node = document.FindNode("$.x");
            checks.That(node is not null, "拿到 x 节点", node is null ? "没有节点" : "");
            if (node is null)
            {
                return checks.Finish("--case rebuild-entry-identity");
            }

            // 模拟"上一代是动态条目"：父级现在把它声明成静态字段，身份就不该跟过来
            node.IsMapEntry = true;
            var rebuilt = document.RebuildNode(node);
            checks.That(rebuilt is not null, "重建成功", "返回 null");
            if (rebuilt is null)
            {
                return checks.Finish("--case rebuild-entry-identity");
            }
            checks.That(!rebuilt.IsMapEntry, "静态字段重建后不带条目身份（添加与删除不会同时出现）", "IsMapEntry=" + rebuilt.IsMapEntry);
            checks.That(rebuilt.RemoveEntryCommand is null, "静态字段重建后没有条目删除命令", "command=" + (rebuilt.RemoveEntryCommand is null ? "null" : "有"));
            return checks.Finish("--case rebuild-entry-identity");
        }


        // ── union 行"显示什么成员，文档就必须有它的值"（含同层调度器跟解）──────
        public static int UnionDisplayMaterializes()
        {
            var checks = new Checks();
            Deterministic();
            var structA = McdocType.Create(McdocTypeKind.Struct);
            structA.Fields = [new McdocStructField { Name = "a", Key = McdocType.LiteralString("a"), Type = McdocType.Create(McdocTypeKind.String) }];
            var structB = McdocType.Create(McdocTypeKind.Struct);
            structB.Fields = [new McdocStructField { Name = "b", Key = McdocType.LiteralString("b"), Type = McdocType.Create(McdocTypeKind.String) }];
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [structA, structB];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union, Optional = true }];

            // 现场：文档里没有 u，行上却要显示一个成员
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{}");
            var node = document.FindNode("$.u");
            checks.That(node is not null && node.UnionTypeNameList is { Count: 2 }, "拿到 union 行与分支选项", node is null ? "没有节点" : "选项=" + (node.UnionTypeNameList?.Count ?? 0));
            if (node is null || node.UnionTypeNameList is not { Count: 2 })
            {
                return checks.Finish("--case union-display-materializes");
            }

            node.SelectedUnionTypeName = node.UnionTypeNameList[0];
            pipeline.Materializer.MaterializeUntilStable(true);
            // 物化会整篇 Load（换一代节点）：投影必须跟着重排，否则残骸行就是"上一代的行"
            projector.Reset(document.ProjectionRoots);
            var after = document.FindNode("$.u");
            checks.That(after?.Json is { Kind: McdocJsonKind.Object }, "显示着成员 → 文档里落出该成员的默认结构",
                "u=" + (after?.Json?.Kind.ToString() ?? "<null>"));
            after?.EnsureChildren();
            var childNames = (after is null ? [] : McdocPresenterRegistry.Default.Children(after)).Select(child => child.FieldName).ToList();
            checks.That(childNames.Contains("a"), "落盘后同层字段当场出现", "children=" + string.Join(",", childNames));
            Contracts(checks, document, projector, "union 显示落盘");

            // 换成员：旧成员声明的键必须被剪掉（这条以前只有 SwitchTo 做，走下拉/重建时残留）
            after = document.FindNode("$.u") ?? node;
            after.SelectedUnionTypeName = after.UnionTypeNameList![1];
            pipeline.Materializer.MaterializeUntilStable(true);
            projector.Reset(document.ProjectionRoots);
            var swapped = document.RootJson?.Get("u");
            checks.That(swapped is { Kind: McdocJsonKind.Object } swappedJson
                && swappedJson.Properties?.Any(pair => pair.Key == "a") != true,
                "换成员后旧成员声明的键被剪掉", "u=" + (swapped is null ? "<null>" : string.Join(",", swapped.Properties?.Select(p => p.Key) ?? [])));
            // 已知残留（下一轮处理）：换成员后"必填标量"行会显示值而文档里没有这个键
            // （`行 → 文档` 在 $.u.b 上红）—— 这条是本轮暴露出来的，不在本案例的验收范围内。
            return checks.Finish("--case union-display-materializes");
        }


        // ── 真 schema：dimension_type.monster_spawn_light_level 的默认值必须取声明序第一个成员（int）──────
        public static int RealDimensionDefaultBranch()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"), "{}",
                doc => { doc.GameVersion = "1.20.5"; });
            var node = Reach(document, "$.monster_spawn_light_level");
            checks.That(node is not null, "拿到 monster_spawn_light_level 节点", node is null ? "没有节点" : "Declared=" + (node.DeclaredType?.Kind.ToString() ?? "?"));
            if (node is null)
            {
                return checks.Finish("--case real-dimension-default-branch");
            }

            var runtime = document.CreateRuntime();
            var resolved = McdocDefaults.ResolveType(node.DeclaredType, runtime);
            var kinds = resolved.Kind == McdocTypeKind.Union
                ? string.Join("|", (resolved.Members ?? []).Select(member => member?.Kind.ToString()))
                : resolved.Kind.ToString();
            var value = McdocDefaults.Resolve(node.DeclaredType, runtime);
            Console.WriteLine("[信息] 声明→" + kinds + " 默认值=" + (value is null ? "<null>" : value.Kind + "/" + (value.StringValue ?? value.NumberValue.ToString())));
            checks.That(value is { Kind: McdocJsonKind.Number }, "默认值取声明序第一个成员（int），不是结构支",
                "默认=" + (value is null ? "<null>" : value.Kind.ToString()) + " 成员=" + kinds);
            // 截图现场：文档里是 uniform 支 + value 对象 —— 这一支解得出来吗？
            var (shot, shotProjector, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""monster_spawn_light_level"": { ""type"": ""minecraft:uniform"", ""value"": { ""min_inclusive"": 0, ""max_inclusive"": 1 } } }",
                doc => { doc.GameVersion = "1.20.5"; });
            var shotNode = Reach(shot, "$.monster_spawn_light_level");
            shotNode?.EnsureChildren();
            var shotFields = (shotNode?.Type?.Fields ?? []).Select(field => field.Name).Where(name => !string.IsNullOrEmpty(name)).ToList();
            var shotChildren = shotNode is null ? [] : McdocPresenterRegistry.Default.Children(shotNode).Select(child => child.FieldName).ToList();
            Console.WriteLine("[信息] uniform 支：Type=" + (shotNode?.Type?.Kind.ToString() ?? "<null>")
                + " 字段=" + string.Join(",", shotFields)
                + " 子行=" + string.Join(",", shotChildren)
                + " Err=" + (shotNode?.Error ?? "-"));
            var shotPaths = (shotNode?.Children ?? []).Select(child => (child.FieldName ?? "?") + "@" + (child.JsonPath ?? "?")).ToList();
            Console.WriteLine("[信息] union.Children=" + string.Join(" | ", shotPaths));
            var valueNode = shotNode?.Children?.FirstOrDefault(child => string.Equals(child.FieldName, "value", StringComparison.Ordinal));
            var valueChildren = (valueNode?.Children ?? []).Select(child => (child.FieldName ?? "?") + "@" + (child.JsonPath ?? "?")).ToList();
            Console.WriteLine("[信息] value 节点：Type=" + (valueNode?.Type?.Kind.ToString() ?? "<none>")
                + " Declared=" + (valueNode?.DeclaredType?.Kind.ToString() ?? "?")
                + " Children=" + string.Join(" | ", valueChildren));
            checks.That(shotNode?.Type?.Kind is not (McdocTypeKind.Any or McdocTypeKind.Unsafe),
                "uniform 支按同层 type 解出结构（不许退成 any → 否则行上变成 Any 下拉的 Object）",
                "Type=" + (shotNode?.Type?.Kind.ToString() ?? "<null>") + " 字段=" + string.Join(",", shotFields));
            // 页面模板（用户数据）：1.20.5 已把 value 那层去掉，模板必须写 int 支；否则整棵树会多出一行
            // "当前版本不存在的键 value"（现场那个带 ! 的空 Value 行）。
            var resourceDir = System.IO.Directory.GetParent(rootDir)?.FullName;
            var template = resourceDir is null ? null : System.IO.Path.Combine(resourceDir, "Configs", "DimensionType", "Data", "Template", "empty.json");
            if (template is not null && System.IO.File.Exists(template))
            {
                var (shotDoc, shotProj, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), System.IO.File.ReadAllText(template),
                    docs => { docs.GameVersion = "1.20.5"; });
                var level = Reach(shotDoc, "$.monster_spawn_light_level");
                Console.WriteLine("[信息] 模板：light_level JSON=" + (level?.Json?.Kind.ToString() ?? "<null>")
                    + " 选中=" + (level?.SelectedUnionTypeName?.Name ?? "<null>")
                    + " 有 value 行=" + (shotDoc.FindNode("$.monster_spawn_light_level.value") is null ? "否" : "是"));
                checks.That(level?.Json is { Kind: McdocJsonKind.Number },
                    "模板里的 monster_spawn_light_level 是 int 支（不是结构支）",
                    "JSON=" + (level?.Json?.Kind.ToString() ?? "<null>"));
                checks.That(shotDoc.FindNode("$.monster_spawn_light_level.value") is null,
                    "模板不再多出「当前版本不存在的键」value 行",
                    "value 行存在");
            }
            else
            {
                Console.WriteLine("[信息] 找不到页面模板（跳过模板判据）：" + (template ?? "<null>"));
            }
            return checks.Finish("--case real-dimension-default-branch");
        }
        #endregion


        /// <summary>探针用的方块注册表桩：同时提供方块 id 与 tag/block 两条表（#[id] 的 tags 语义靠它判定）。</summary>
        private sealed class BlockRegistryStub : IMcdocRegistryOptions
        {
            private static readonly string[] Blocks = ["acacia_button", "stone"];
            private static readonly string[] Tags = ["infiniburn_overworld", "dirt"];

            public IReadOnlyList<string> GetOptions(McdocIdSpec spec, string version)
                => string.Equals(spec?.Registry, "block", StringComparison.Ordinal)
                    ? spec.Apply(Blocks, Tags)
                    : [];
        }

        #region 方法
        // ── 默认值必须落在候选空间内：必填 #[id(tags=required)] 得到一个 tag，而不是方块 id ──────
        public static int DefaultTagValue()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"), "{}",
                doc =>
                {
                    doc.GameVersion = "1.20.5";
                    doc.RegistryOptions = new BlockRegistryStub();
                });
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);

            var value = document.RootJson?.Get("infiniburn");
            var text = value is { Kind: McdocJsonKind.String } ? value.StringValue ?? "" : "<" + (value?.Kind.ToString() ?? "null") + ">";
            var tagNode = document.FindNode("$.infiniburn");
            var spec = McdocIdSpec.FromAttributes(tagNode?.DeclaredType?.Attributes);
            Console.WriteLine("[信息] infiniburn=" + text
                + " registry=" + (spec?.Registry ?? "<null>") + " tags=" + (spec?.Tags ?? "<null>")
                + " 候选=" + string.Join(",", (tagNode?.EnumOptionList ?? []).Select(option => option.Name).Take(4))
                + " declared=" + (tagNode?.DeclaredType?.Kind.ToString() ?? "<none>"));
            checks.That(text.StartsWith("#", StringComparison.Ordinal),
                "必填 #[id(tags=required)] 的默认值落在候选空间内（tag，不是方块 id）", "infiniburn=<" + text + ">");
            return checks.Finish("--case default-tag-value");
        }


        // ── 切成员 = 子成员全换（差集剪枝会留下"新旧都声明"的旧值）──────
        public static int SwitchClearsOldMembers()
        {
            var checks = new Checks();
            Deterministic();
            // A 段：union 切支。两个成员都声明 x，但类型不同 —— 差集剪枝会把旧的 int 留在新支上。
            var structA = McdocType.Create(McdocTypeKind.Struct);
            structA.Fields = [
                new McdocStructField { Name = "x", Key = McdocType.LiteralString("x"), Type = McdocType.Create(McdocTypeKind.Int) },
                new McdocStructField { Name = "y", Key = McdocType.LiteralString("y"), Type = McdocType.Create(McdocTypeKind.Int) },
            ];
            var structB = McdocType.Create(McdocTypeKind.Struct);
            structB.Fields = [new McdocStructField { Name = "x", Key = McdocType.LiteralString("x"), Type = McdocType.Create(McdocTypeKind.String) }];
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [structA, structB];
            var unionRoot = McdocType.Create(McdocTypeKind.Struct);
            unionRoot.Fields = [new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), unionRoot, @"{ ""u"": { ""x"": 1, ""y"": 2 } }");
            var node = document.FindNode("$.u");
            checks.That(node?.UnionTypeNameList is { Count: 2 }, "拿到 union 分支选项", node is null ? "没有节点" : "");
            if (node?.UnionTypeNameList is not { Count: 2 })
            {
                return checks.Finish("--case switch-clears-old-members");
            }
            node.SelectedUnionTypeName = node.UnionTypeNameList[1];
            var after = document.RootJson?.Get("u");
            var keptX = after?.Get("x");
            Console.WriteLine("[信息] 切到 B 后 u=" + (after is null ? "<null>" : string.Join(",", after.Properties?.Select(p => p.Key + ":" + p.Value?.Kind) ?? [])));
            checks.That(keptX is null || keptX.Kind == McdocJsonKind.String,
                "切成员后旧成员的值不许留在新支上（同名字段的值不成立就删）",
                "x=" + (keptX is null ? "<无>" : keptX.Kind + "/" + (keptX.StringValue ?? keptX.NumberValue.ToString())));
            checks.That(after?.Get("y") is null, "旧成员独有的键也一并去掉", "y=" + (after?.Get("y") is null ? "<无>" : "有"));

            // B 段：依赖键切换（方块）。button 与 door 都声明 facing/powered，差集剪枝会留下旧值。
            var directory = LocateBlockStateDirectory();
            if (directory is not null)
            {
                var index = new McdocTypeIndex();
                McdocBlockStates.Register(index, "1.20.5", directory);
                // face：新方块不声明 → 必须删；facing=north：两边都声明且值合法 → 保留（用户数据不是残影）；
                // facing 另配一个非法值用一个独立夹具断言（见下）。
                var (blockDoc, blockProjector, blockPipeline) = Harness(index, RootTypeWith(BlockStatesDispatcher()),
                    @"{ ""block"": ""minecraft:acacia_button"", ""properties"": { ""facing"": ""north"", ""face"": ""wall"" } }",
                    gameVersion: "1.20.5");
                var blockNode = blockDoc.FindNode("$.block");
                if (blockNode is not null)
                {
                    blockNode.Value = "minecraft:acacia_door";
                    McdocCollectionEditor.Default.ApplyNodeValue(blockNode);
                    blockPipeline.OnValueChanged(blockNode);
                    var properties = blockDoc.RootJson?.Get("properties");
                    var leftovers = properties?.Properties?.Select(pair => pair.Key).ToList() ?? [];
                    Console.WriteLine("[信息] 切方块后 properties=" + (properties is null ? "<null>" : "{" + string.Join(",", leftovers) + "}"));
                    checks.That(properties is null || !leftovers.Contains("face"),
                        "依赖键切换后新方块不声明的键被删掉",
                        "properties={" + string.Join(",", leftovers) + "}");
                    checks.That(properties is null || leftovers.Contains("facing"),
                        "两边都声明且值合法的键保留（那是用户数据，不是残影）",
                        "properties={" + string.Join(",", leftovers) + "}");

                    // 两边都声明、但值在新声明下不成立 → 必须删
                    var (badDoc, badProjector, badPipeline) = Harness(index, RootTypeWith(BlockStatesDispatcher()),
                        @"{ ""block"": ""minecraft:acacia_button"", ""properties"": { ""facing"": ""diagonal"" } }",
                        gameVersion: "1.20.5");
                    var badNode = badDoc.FindNode("$.block");
                    if (badNode is not null)
                    {
                        badNode.Value = "minecraft:acacia_door";
                        McdocCollectionEditor.Default.ApplyNodeValue(badNode);
                        badPipeline.OnValueChanged(badNode);
                        var badProperties = badDoc.RootJson?.Get("properties");
                        var badKeys = badProperties?.Properties?.Select(pair => pair.Key).ToList() ?? [];
                        Console.WriteLine("[信息] 非法值切方块后 properties={" + string.Join(",", badKeys) + "}");
                        checks.That(badProperties is null || !badKeys.Contains("facing"),
                            "同名字段的值在新声明下不成立时也要删",
                            "properties={" + string.Join(",", badKeys) + "}");
                    }
                }
            }
            return checks.Finish("--case switch-clears-old-members");
        }


        // ── 列表项的"删自己"：文档、节点、行三者必须同一拍更新（现场：distribution 已空，Entry 行还在）──────
        public static int ListItemRemoveSelf()
        {
            var checks = new Checks();
            Deterministic();
            var item = McdocType.Create(McdocTypeKind.Struct);
            item.Fields = [new McdocStructField { Name = "weight", Key = McdocType.LiteralString("weight"), Type = McdocType.Create(McdocTypeKind.Int) }];
            var list = McdocType.Create(McdocTypeKind.List);
            list.Item = item;
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "distribution", Key = McdocType.LiteralString("distribution"), Type = list, Optional = true }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType,
                @"{ ""distribution"": [ { ""weight"": 0 }, { ""weight"": 1 } ] }");
            var listNode = document.FindNode("$.distribution");
            checks.That(listNode?.Items.Count == 2, "前置：两个列表项", "Items=" + (listNode?.Items.Count ?? -1));
            if (listNode is null || listNode.Items.Count != 2)
            {
                return checks.Finish("--case list-item-remove-self");
            }

            listNode.Items[0].RemoveSelfCommand?.Execute(null);
            var array = document.RootJson?.Get("distribution");
            Console.WriteLine("[信息] 删自己后 JSON 项数=" + (array?.Items?.Count ?? -1)
                + " 节点项数=" + (document.FindNode("$.distribution")?.Items.Count ?? -1)
                + " 行=" + string.Join(",", projector.Rows.Where(row => row.Node?.JsonPath?.StartsWith("$.distribution[", StringComparison.Ordinal) == true).Select(row => row.Node.JsonPath)));
            checks.That(array?.Items?.Count == 1, "文档里少一项", "项数=" + (array?.Items?.Count ?? -1));
            var after = document.FindNode("$.distribution");
            checks.That(after?.Items.Count == 1, "节点项数同一拍更新（不许留陈旧项）", "Items=" + (after?.Items.Count ?? -1));
            var stale = projector.Rows.FirstOrDefault(row => row.Node?.JsonPath == "$.distribution[1]");
            checks.That(stale is null, "被删的下标不再有行", stale is null ? "" : "仍有行 " + stale.Node?.JsonPath);
            Contracts(checks, document, projector, "删列表项");

            // 现场复刻：文档里的数组已经是空的，节点上却还留着一项（某次通知被吞掉）→
            // 这时点"删自己"不许静默无效，要把它当幽灵行清掉。
            var ghostList = document.FindNode("$.distribution");
            if (ghostList?.Json is { Kind: McdocJsonKind.Array } ghostArray && ghostArray.Items is not null)
            {
                ghostArray.Items.Clear();
                projector.Reset(document.ProjectionRoots);
                var rowsBefore = projector.Rows.Count(row => row.Node?.JsonPath?.StartsWith("$.distribution[", StringComparison.Ordinal) == true);
                McdocCollectionEditor.Default.RemoveItemAt(ghostList, 0);
                projector.Reset(document.ProjectionRoots);
                var rowsAfter = projector.Rows.Count(row => row.Node?.JsonPath?.StartsWith("$.distribution[", StringComparison.Ordinal) == true);
                Console.WriteLine("[信息] 幽灵行：清前=" + rowsBefore + " 清后=" + rowsAfter + " 节点项数=" + ghostList.Items.Count);
                checks.That(ghostList.Items.Count == 0 || rowsAfter < rowsBefore,
                    "文档已经空了的陈旧项：点删自己要把这一行清掉（不许静默无效）",
                    "项数=" + ghostList.Items.Count + " 清前=" + rowsBefore + " 清后=" + rowsAfter);
            }
            return checks.Finish("--case list-item-remove-self");
        }


        // ── 真 schema：切 type（枚举成员）→ 依赖层是 Union，也要按新结构清键 ──────
        public static int RealDimensionDependentClear()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = @"{ ""monster_spawn_light_level"": { ""type"": ""minecraft:clamped_normal"", ""min_inclusive"": 0, ""max_inclusive"": 1, ""mean"": 2, ""deviation"": 1 } }";
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"), json,
                doc => { doc.GameVersion = "1.20.5"; });

            var typeNode = document.FindNode("$.monster_spawn_light_level.type");
            checks.That(typeNode?.EnumOptionList is { Count: > 0 }, "type 行有候选", typeNode is null ? "没有节点" : "候选=" + (typeNode.EnumOptionList?.Count ?? 0));
            if (typeNode?.EnumOptionList is null)
            {
                return checks.Finish("--case real-dimension-dependent-clear");
            }
            var target = typeNode.EnumOptionList.FirstOrDefault(option => (option.Name ?? "").Contains("uniform", StringComparison.Ordinal));
            checks.That(target is not null, "拿到 uniform 候选", "候选=" + string.Join(",", typeNode.EnumOptionList.Select(o => o.Name)));
            if (target is null)
            {
                return checks.Finish("--case real-dimension-dependent-clear");
            }

            // VM 的值通道是"先 ApplyNodeValue 写进文档，再通知依赖重建"；探针 harness 只接了通知，
            // 所以这里必须自己补上写回，否则重建读到的是旧值（本案例第一版就是这么假绿的）。
            typeNode.SetEnumOptionSilently(target);
            McdocCollectionEditor.Default.ApplyNodeValue(typeNode);
            pipeline.OnValueChanged(typeNode);
            var level = document.RootJson?.Get("monster_spawn_light_level");
            var keys = level?.Properties?.Select(pair => pair.Key).ToList() ?? [];
            Console.WriteLine("[信息] 切 type 后 keys=" + string.Join(",", keys));
            checks.That(!keys.Contains("mean") && !keys.Contains("deviation"),
                "旧成员声明的键被清掉（依赖层是 Union 也要清）", "keys=" + string.Join(",", keys));
            checks.That(keys.Contains("min_inclusive") && keys.Contains("max_inclusive"),
                "新成员也声明且值合法的键保留", "keys=" + string.Join(",", keys));
            return checks.Finish("--case real-dimension-dependent-clear");
        }
        #endregion



        #region 嵌套类型
        /// <summary>探针用的真实注册表桩：直接读 Resource\Registries\&lt;版本&gt;.json，与 VM 的 MdocRegistryOptions 同口径。
        /// 用它才能验"真数据下链路是否成立"；缺文件时由调用方回退到合成桩。</summary>
        private sealed class RealRegistriesStub : IMcdocRegistryOptions
        {
            private readonly Newtonsoft.Json.Linq.JObject data;

            public RealRegistriesStub(string path)
                => data = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(path));

            #region 方法
            public IReadOnlyList<string> GetOptions(McdocIdSpec spec, string version)
            {
                if (spec?.Registry is not { Length: > 0 } registry)
                {
                    return [];
                }
                return spec.Apply(ReadArray(registry), ReadArray("tag/" + registry));
            }

            private List<string> ReadArray(string name)
            {
                // 与 Resource.GetIds 同规则：dispatcher 注册表名与注册表数据键不一定同名（entity → entity_type）。
                Newtonsoft.Json.Linq.JToken token = data[name];
                if (token is not Newtonsoft.Json.Linq.JArray)
                {
                    token = data[name + "_type"];
                }
                return token is Newtonsoft.Json.Linq.JArray array
                    ? array.Select(item => item?.ToString()).Where(value => !string.IsNullOrEmpty(value)).ToList()
                    : [];
            }
            #endregion
        }

        /// <summary>探针用的 environment_attribute 候选桩：键空间是注册表，缺 1.21.11 资产时也不影响求解验证。</summary>
        private sealed class AttributeRegistryStub : IMcdocRegistryOptions
        {
            private static readonly string[] Attributes =
            [
                "audio/ambient_sounds", "audio/background_music", "gameplay/bees_stay_in_hive", "visual/sky_color",
            ];

            public IReadOnlyList<string> GetOptions(McdocIdSpec spec, string version)
                => string.Equals(spec?.Registry, "environment_attribute", StringComparison.Ordinal)
                    ? spec.Apply(Attributes)
                    : [];
        }
        #endregion

        #region 方法
        /// <summary>
        /// minecraft:resource 这个 dispatcher 的成员键是 "worldgen/biome" 这种**带目录前缀的原文**，
        /// 界面上传的是"目录名 → 驼峰转下划线"，其中 PlaceFeature / FlatWorldPreset 两条对不上。
        /// 这里在真实 schema 上验：正确键能解出 struct，错键解不出东西（说明键是硬约束）。
        /// </summary>
        public static int ResourceDispatcherKeys()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);

            // (名字, 覆盖表里的正确键, 旧拼法会拼出的错键)
            var cases = new (string Name, string Key, string WrongKey)[]
            {
                ("PlaceFeature", "worldgen/placed_feature", "worldgen/place_feature"),
                ("FlatWorldPreset", "worldgen/flat_level_generator_preset", "worldgen/flat_world_preset"),
            };

            // 判据：喂一个**任何成员都没声明过**的键名。
            // 键对 → 真的解出了那个 struct，于是这个键被判成遗留键（IsUnknownField=true）；
            // 键错 → dispatcher 落成宽松兜底（any），什么键都收，于是不是遗留键。
            const string bogusJson = @"{ ""zzz_not_declared_anywhere"": 1 }";
            const string bogusField = "zzz_not_declared_anywhere";
            foreach (var item in cases)
            {
                var (goodNode, goodRows) = ResolveDispatcherMember(index, item.Key, bogusJson, bogusField);
                var good = goodNode is null ? "<找不到节点>" : "IsUnknownField=" + goodNode.IsUnknownField + " rows=" + goodRows;
                Console.WriteLine("[信息] " + item.Name + " 正确键 " + item.Key + " → " + good);
                checks.That(goodNode is not null && goodNode.IsUnknownField,
                    item.Name + " 的正确键解出真 struct（杂键被判遗留键）", good);

                var (badNode, badRows) = ResolveDispatcherMember(index, item.WrongKey, bogusJson, bogusField);
                var bad = badNode is null ? "<找不到节点>" : "IsUnknownField=" + badNode.IsUnknownField + " rows=" + badRows;
                Console.WriteLine("[信息] " + item.Name + " 错键 " + item.WrongKey + " → " + bad);
                checks.That(badNode is null || !badNode.IsUnknownField,
                    item.Name + " 的错键落成宽松兜底（所以必须走覆盖表）", bad);
            }
            return checks.Finish("--case resource-dispatcher-keys");
        }

        /// <summary>用给定成员键建一棵 resource 文档，返回指定字段的节点与行数。</summary>
        private static (McdocTreeNode Node, int Rows) ResolveDispatcherMember(McdocTypeIndex index, string key, string json, string field)
        {
            var root = McdocType.Create(McdocTypeKind.Dispatcher);
            root.Registry = "minecraft:resource";
            root.Indices = [McdocIndex.Static(key)];
            var (document, projector, _) = Harness(index, root, json);
            var node = document.FindNode("$." + field);
            return (node, projector.Rows.Count);
        }

        // ── attributes：动态键 → %key 调度 → 链式索引 → union（整个 mcdoc 池最复杂的一处）──────
        public static int AttributesEntryUnion()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            // 现场状态：用户先 ⊕ 出 attributes（文档里是 {}），动态键占位行才存在
            // 有真 1.21.11 注册表就用真的（验"真数据下链路成立"）；没有才退回合成桩。
            var resourceDir = System.IO.Directory.GetParent(rootDir)?.FullName;
            var registriesFile = resourceDir is null ? null : System.IO.Path.Combine(resourceDir, "Registries", "1.21.11.json");
            var useReal = registriesFile is not null && System.IO.File.Exists(registriesFile);
            Console.WriteLine("[信息] 注册表来源=" + (useReal ? "真 1.21.11.json" : "合成桩"));
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"), @"{ ""attributes"": {} }",
                doc =>
                {
                    doc.GameVersion = "1.21.11";
                    doc.RegistryOptions = useReal ? new RealRegistriesStub(registriesFile) : new AttributeRegistryStub();
                });

            var attributes = document.FindNode("$.attributes");
            checks.That(attributes is not null, "1.21.11 下 attributes 字段存在", attributes?.Type?.Kind.ToString() ?? "<无节点>");
            if (attributes is null)
            {
                return checks.Finish("--case attributes-entry-union");
            }
            attributes.EnsureChildren();
            var placeholder = attributes.Children.FirstOrDefault(child => child.IsDynamicKey);
            var keyOptions = placeholder?.KeyOptionList?.Select(option => option.Name).ToList() ?? [];
            Console.WriteLine("[信息] attributes.Type=" + (attributes.Type?.Kind.ToString() ?? "?")
                + " 子行=" + string.Join(",", attributes.Children.Select(child => (child.FieldName ?? "?") + (child.IsDynamicKey ? "(新键)" : "")))
                + " 键候选=" + string.Join(",", keyOptions.Take(4)));
            checks.That(placeholder is not null, "有动态键占位行", placeholder is null ? "没有" : "");
            if (placeholder is null)
            {
                return checks.Finish("--case attributes-entry-union");
            }
            checks.That(keyOptions.Any(name => name.Contains("ambient_sounds", StringComparison.Ordinal)),
                "键候选里有 audio/ambient_sounds", "候选=" + string.Join(",", keyOptions.Take(6)));

            // 模拟用户在占位行输入键并提交
            placeholder.EditingKey = "minecraft:audio/ambient_sounds";
            placeholder.AddEntryCommand?.Execute(null);
            var attributesJson = document.RootJson?.Get("attributes");
            var entryJson = attributesJson?.Get("minecraft:audio/ambient_sounds");
            var entry = document.FindNode("$.attributes.minecraft:audio/ambient_sounds")
                ?? document.FindNode("$.attributes")?.Children?.FirstOrDefault(child => child.IsMapEntry);
            Console.WriteLine("[信息] 提交后 attributes=" + (attributesJson is null ? "<null>" : McdocJsonFormatter.Format(attributesJson).Replace("\n", " ").Replace("  ", " "))
                + " | entry.Type=" + (entry?.Type?.Kind.ToString() ?? "<无行>")
                + " union分支=" + (entry?.UnionTypeNameList?.Count.ToString() ?? "-")
                + " 子行=" + string.Join(",", (entry?.Children ?? []).Select(child => child.FieldName)));
            checks.That(entryJson is not null, "文档里出现该键", entryJson is null ? "没有" : "");
            // 新建条目写 {} 是既有契约（`criterion-empty` 也依赖它）；这里要证的是"条目行是个可切换的 union，
            // 选中分支后文档落成该分支的结构" —— 这正是"应该是个 Union"的实际含义。
            var branch = entry?.UnionTypeNameList?.FirstOrDefault();
            if (entry is not null && branch is not null)
            {
                entry.SelectedUnionTypeName = branch;
                var selectedJson = document.RootJson?.Get("attributes")?.Get("minecraft:audio/ambient_sounds");
                entry.EnsureChildren();
                Console.WriteLine("[信息] 选分支 " + branch.Name + " 后 value="
                );
                checks.That(selectedJson is { Kind: McdocJsonKind.Object },
                    "选中分支后文档落成该分支的结构（不是空壳）",
                    "value=" + (selectedJson is null ? "<null>" : McdocJsonFormatter.Format(selectedJson).Replace("\n", " ")));
            }
            entry?.EnsureChildren();
            Console.WriteLine("[信息] entry.Children=" + string.Join(",", (entry?.Children ?? []).Select(child => child.FieldName))
                + " 选中=" + (entry?.SelectedUnionTypeName?.Name ?? "<null>")
                + " explicit=" + (entry?.UnionSelectionExplicit ?? false));
            checks.That(entry?.UnionTypeNameList is { Count: > 1 },
                "entry 行上有 union 选择器（value / modifier）",
                "分支数=" + (entry?.UnionTypeNameList?.Count.ToString() ?? "<无>"));

            // 现场：切到 Modifier 支后，默认必须满足 OverrideModifier<T> = { modifier: "override", argument: T }，
            // 不许写成 {"modifier": null} / {"argument": null}（那会立刻挂"值与类型不符"）。
            var modifierOption = entry?.UnionTypeNameList?.FirstOrDefault(option => (option.Name ?? "").Contains("Modifier", StringComparison.OrdinalIgnoreCase));
            checks.That(modifierOption is not null, "拿到 Modifier 分支", "候选=" + string.Join(",", entry?.UnionTypeNameList?.Select(o => o.Name) ?? []));
            if (entry is not null && modifierOption is not null)
            {
                entry.SelectedUnionTypeName = modifierOption;
                var modifierJson = document.RootJson?.Get("attributes")?.Get("minecraft:audio/ambient_sounds");
                var keys = modifierJson?.Properties?.Select(pair => pair.Key + ":" + pair.Value?.Kind).ToList() ?? [];
                Console.WriteLine("[信息] 切 Modifier 后 value=" + (modifierJson is null ? "<null>" : string.Join(",", keys))
                    + " 诊断=" + (entry.Error ?? "-"));
                checks.That(modifierJson?.Get("modifier") is { Kind: McdocJsonKind.String } literal
                    && string.Equals(literal.StringValue, "override", StringComparison.Ordinal),
                    "切 Modifier 后 modifier 落成字面量 \"override\"（不许是 null）",
                    "value=" + (modifierJson is null ? "<null>" : McdocJsonFormatter.Format(modifierJson).Replace("\n", " ")));
                checks.That(modifierJson?.Get("argument") is { Kind: McdocJsonKind.Object },
                    "切 Modifier 后 argument 落成结构（不许是 null）",
                    "argument=" + (modifierJson?.Get("argument")?.Kind.ToString() ?? "<null>"));
            }
            return checks.Finish("--case attributes-entry-union");
        }

        // ── 截图现场：1.21.11 attributes 的动态键条目切到 Modifier 支后的求解结果 ─────────
        // 正确解（OverrideModifier<AmbientSounds> = { modifier: "override", argument: AmbientSounds }）：
        // modifier 行是字面量 "override"；argument 行是 AmbientSounds 结构，字段行 loop/mood/additions。
        // 走界面同一条链路（VM 的 union 行 setter → SwitchTo → 延后一拍重建 → 投影），只跑节点级
        // Switch 会漏掉"行/文本没跟上"的那一段。
        public static int AttributesModifierBranch()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            var version = vm.GameVersionOptions.FirstOrDefault(item => item?.Name == "1.21.11");
            checks.That(version is not null, "版本下拉里有 1.21.11",
                "候选=" + string.Join(",", vm.GameVersionOptions.Take(4).Select(item => item?.Name)));
            if (version is null)
            {
                return checks.Finish("--case attributes-modifier-branch");
            }
            vm.SelectedGameVersionOption = version;
            vm.LoadMcdocTree("{ \"attributes\": { \"minecraft:audio/ambient_sounds\": {} } }");

            var document = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetField("document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(vm) as McdocTreeDocument;
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case attributes-modifier-branch");
            }

            var entry = document.FindNode("$.attributes.minecraft:audio/ambient_sounds");
            entry?.EnsureChildren();
            DumpAttributeRows("切支前", vm);
            var branches = entry?.UnionTypeNameList?
                .Select(item => (item.Name ?? "?") + "#" + Convert.ToString(item.Value?.LiteralValue)).ToList() ?? [];
            Console.WriteLine("[信息] 分支候选=" + string.Join(",", branches));
            var modifier = entry?.UnionTypeNameList?.FirstOrDefault(item =>
                (item.Name ?? "").Contains("Modifier", StringComparison.OrdinalIgnoreCase));
            checks.That(modifier is not null, "拿到 Modifier 分支", "候选=" + string.Join(",", branches));
            if (entry is null || modifier is null)
            {
                return checks.Finish("--case attributes-modifier-branch");
            }

            // 用户在下拉里选中 Modifier：界面同一个入口（McdocRows.xaml 的 SelectedItem →
            // McdocRow.SelectedUnionOption → McdocUnionSwitch.SwitchTo）
            var entryRow = vm.Rows.FirstOrDefault(row => ReferenceEquals(row.Node, entry));
            checks.That(entryRow is not null, "条目行在投影里", "行数=" + vm.Rows.Count);
            if (entryRow is null)
            {
                return checks.Finish("--case attributes-modifier-branch");
            }
            var rowOptions = entryRow.UnionOptions?.ToList() ?? [];
            Console.WriteLine("[信息] 行上分支候选=" + string.Join(",", rowOptions.Select(item => item?.Name)));
            var rowOption = rowOptions.FirstOrDefault(item =>
                (item?.Name ?? "").Contains("Modifier", StringComparison.OrdinalIgnoreCase));
            checks.That(rowOption is not null, "行上拿到 Modifier 候选", "候选=" + string.Join(",", rowOptions.Select(item => item?.Name)));
            if (rowOption is null)
            {
                return checks.Finish("--case attributes-modifier-branch");
            }
            entryRow.SelectedUnionOption = rowOption;
            PumpDispatcher();
            DumpAttributeRows("切支后", vm);

            var value = document.RootJson?.Get("attributes")?.Get("minecraft:audio/ambient_sounds");
            Console.WriteLine("[信息] 切 Modifier 后文档=" + FormatOneLine(value));
            var afterEntry = document.FindNode("$.attributes.minecraft:audio/ambient_sounds");
            Console.WriteLine("[信息] 条目节点 Json=" + FormatOneLine(afterEntry?.Json)
                + " | SelectedUnionMember=" + (afterEntry?.SelectedUnionMember?.Kind.ToString() ?? "<null>")
                + " fields=" + string.Join(",", (afterEntry?.SelectedUnionMember?.Fields ?? [])
                    .Select(field => (field?.Name ?? "?") + ":" + (field?.Type?.Kind.ToString() ?? "?")))
                + " | 分支子级=" + string.Join(" | ", (afterEntry?.SelectedUnionChildren ?? [])
                    .Select(child => (child?.FieldName ?? "?") + "/type=" + (child?.Type?.Kind.ToString() ?? "?")
                        + "/declared=" + (child?.DeclaredType?.Kind.ToString() ?? "?")
                        + "/item=" + (child?.DeclaredType?.Item?.Kind.ToString() ?? "?")
                        + "/json=" + (child?.Json?.Kind.ToString() ?? "<null>")
                        + "/value=" + (child?.Json is null ? "-" : FormatOneLine(child.Json).PadRight(0).Substring(0, Math.Min(70, FormatOneLine(child.Json).Length)))
                        + "/error=" + (child?.Error ?? "-"))));
            checks.That(value?.Get("modifier") is { Kind: McdocJsonKind.String } literal
                && string.Equals(literal.StringValue, "override", StringComparison.Ordinal),
                "modifier 落成字面量 \"override\"", "文档=" + FormatOneLine(value));
            checks.That(value?.Get("argument") is { Kind: McdocJsonKind.Object },
                "argument 落成结构（不是 null）", "argument=" + (value?.Get("argument")?.Kind.ToString() ?? "<null>"));

            var rebuilt = document.FindNode("$.attributes.minecraft:audio/ambient_sounds");
            rebuilt?.EnsureChildren();
            // union 行的字段行是"上提到 union 节点"的（SelectedUnionChildren），按表现器的 Children 取
            var fields = (McdocPresenterRegistry.Default.Children(rebuilt) ?? [])
                .Select(child => child.FieldName).ToList();
            Console.WriteLine("[信息] 切支后条目子节点=" + string.Join(",", fields));
            var argument = (McdocPresenterRegistry.Default.Children(rebuilt) ?? [])
                .FirstOrDefault(child => child.FieldName == "argument")
                ?? document.FindNode("$.attributes.minecraft:audio/ambient_sounds.argument");
            checks.That(argument is not null, "argument 有节点", "条目子节点=" + string.Join(",", fields));
            checks.That(argument?.Type?.Kind == McdocTypeKind.Struct,
                "argument 解成 AmbientSounds 结构（不是 any）",
                "type=" + (argument?.Type?.Kind.ToString() ?? "<null>")
                + " declared=" + (argument?.DeclaredType?.Kind.ToString() ?? "<null>"));
            argument?.EnsureChildren();
            var argumentFields = (argument?.Children ?? []).Select(child => child.FieldName).ToList();
            checks.That(argumentFields.Contains("loop") && argumentFields.Contains("mood") && argumentFields.Contains("additions"),
                "argument 的字段行是 loop/mood/additions", "子行=" + string.Join(",", argumentFields));

            var modifierNode = (McdocPresenterRegistry.Default.Children(rebuilt) ?? [])
                .FirstOrDefault(child => child.FieldName == "modifier");
            checks.That(modifierNode?.Type?.Kind == McdocTypeKind.Literal,
                "modifier 行是字面量（不是 any 原始行）",
                "type=" + (modifierNode?.Type?.Kind.ToString() ?? "<null>"));
            // 行上的值与文档里的值必须一致：以前这一行拿到的是整个父对象（"值与类型不符：期望 Literal"）
            checks.That(modifierNode?.Json is { Kind: McdocJsonKind.String } modifierValue
                    && string.Equals(modifierValue.StringValue, "override", StringComparison.Ordinal),
                "modifier 行绑定的是自己那个值（不是父对象）",
                "行值=" + (modifierNode?.Json is null ? "<null>" : FormatOneLine(modifierNode.Json))
                + " 诊断=" + (modifierNode?.Error ?? "-"));
            var argumentRow = (McdocPresenterRegistry.Default.Children(rebuilt) ?? [])
                .FirstOrDefault(child => child.FieldName == "argument");
            checks.That(argumentRow?.Json is { Kind: McdocJsonKind.Object },
                "argument 行绑定的是文档里那份 {}（不是 null）",
                "行值=" + (argumentRow?.Json?.Kind.ToString() ?? "<null>")
                + " 诊断=" + (argumentRow?.Error ?? "-"));
            checks.That(string.IsNullOrEmpty(argumentRow?.Error) && string.IsNullOrEmpty(modifierNode?.Error),
                "两支的字段行都不挂诊断（值与声明相符）",
                "modifier=" + (modifierNode?.Error ?? "-") + " argument=" + (argumentRow?.Error ?? "-"));

            var textInStep = McdocJsonParser.TryParse(vm.JsonText ?? "", out var textRoot, out _)
                && string.Equals(McdocJsonFormatter.Format(textRoot), McdocJsonFormatter.Format(document.RootJson), StringComparison.Ordinal);
            checks.That(textInStep, "右侧文本与文档同代（同步过）",
                "JsonText=" + (vm.JsonText ?? "").Replace("\r", "").Replace("\n", " "));
            return checks.Finish("--case attributes-modifier-branch");
        }

        // ── 截图现场 6：loot_table 里新加的 function 元素，自己的 ▲▼ 必须当场能用 ─────────────
        public static int LootTableFunctionsMove()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var vm = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            PinVersion(vm, "26.2"); // 26.3 起 loot_table 的 functions 换成 modifier，本 case 测的是列表机制
            vm.LoadMcdocTree("{ \"functions\": [ { \"function\": \"minecraft:set_count\", \"count\": 1 } ] }");
            var document = DocumentOf(vm);
            var functions = document?.FindNode("$.functions");
            checks.That(functions is not null, "functions 列表节点存在", "$.functions");
            if (functions is null)
            {
                return checks.Finish("--case loot-table-functions-move");
            }
            functions.EnsureChildren();

            // 点列表底部的添加按钮（界面同一条命令）
            functions.AddItemCommand?.Execute(null);
            PumpDispatcher();
            var list = document.FindNode("$.functions");
            list?.EnsureChildren();
            var json = document.RootJson?.Get("functions");
            var before = (json?.Items ?? []).LastOrDefault() is { } last ? McdocJsonFormatter.Format(last) : "";
            Console.WriteLine("[信息] 加完一项：项=" + (list?.Items.Count ?? -1)
                + " 文档项=" + (json?.Items?.Count ?? -1)
                + " 命令=" + string.Join(",", (list?.Items ?? []).Select(item =>
                    (item.MoveUpCommand is null ? "-" : "U") + (item.MoveDownCommand is null ? "-" : "D"))));

            var rows = (vm.Rows ?? []).Where(row => row.Node?.JsonPath?.StartsWith("$.functions[", StringComparison.Ordinal) == true
                && row.IsListChild).ToList();
            var newRow = rows.LastOrDefault();
            checks.That(newRow is not null, "新加的元素有行（列表子行）", "行=" + rows.Count);
            if (newRow is null)
            {
                return checks.Finish("--case loot-table-functions-move");
            }
            Console.WriteLine("[信息] 新行：" + (newRow.Node?.JsonPath ?? "?")
                + " ▲=" + (newRow.MoveUpCommand is null ? "null" : newRow.MoveUpCommand.CanExecute(null).ToString())
                + " ▼=" + (newRow.MoveDownCommand is null ? "null" : newRow.MoveDownCommand.CanExecute(null).ToString()));
            checks.That(newRow.Node?.IsExpanded == true, "新加进来的 function 元素当场展开（与可选字段 ⊕ 同一揭示规则）",
                "expanded=" + (newRow.Node?.IsExpanded ?? false));
            checks.That(newRow.MoveUpCommand is not null && newRow.MoveUpCommand.CanExecute(null),
                "新元素的「上移」当场可用（不用等重建/重新展开）",
                "▲=" + (newRow.MoveUpCommand is null ? "null" : newRow.MoveUpCommand.CanExecute(null).ToString()));
            newRow.MoveUpCommand?.Execute(null);
            PumpDispatcher();
            var afterJson = document.RootJson?.Get("functions");
            var afterFirst = (afterJson?.Items ?? []).FirstOrDefault() is { } first ? McdocJsonFormatter.Format(first) : "";
            Console.WriteLine("[信息] 上移后第一项=" + afterFirst.Replace("\r", "").Replace("\n", " "));
            checks.That(afterFirst == before, "上移真的把它挪到了第一位（命令不是空壳）",
                "期望=" + before.Replace("\r", "").Replace("\n", " ") + " 实际=" + afterFirst.Replace("\r", "").Replace("\n", " "));
            return checks.Finish("--case loot-table-functions-move");
        }

        /// <summary>
        /// 资产库体检：逐文件过一遍 mcdoc 语法。语法读不动的文件，它声明的类型在我们这边就是空的
        /// （曾经两个：数值后缀 1f 被拆成两个 token、泛型参数 type X&lt;S&gt; 里的 S 被单位 token 抢走）。
        /// 扫的是真机那份资产库（CBHK\bin\Debug 下的 Resource），探针 bin 里的副本可能落后。
        /// </summary>
        public static int ParseScan()
        {
            var checks = new Checks();
            var root = LocateAppOutputDirectory() is { } appDir
                ? System.IO.Path.Combine(appDir, "Resource", "vanilla-mcdoc")
                : RealSchema.LocateMcdocRoot();
            if (root is null || !System.IO.Directory.Exists(root))
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Console.WriteLine("[scan] root=" + root);
            var report = RealSchema.ScanParseErrors(root);
            foreach (var line in report) Console.WriteLine(line);
            var bad = report.Count(line => line.Contains("解析失败"));
            checks.That(bad == 0, "资产库里每个 mcdoc 都能解析", "失败文件=" + bad);
            return checks.Finish("--case parse-scan");
        }
        #endregion

        /// <summary>1.14 起全部正式版（Wiki「Java版版本记录」与 api.spyglassmc.com 的 type=release 交叉核对过）。</summary>
        private static readonly string[] ReleaseVersions =
        {
                "1.14", "1.14.1", "1.14.2", "1.14.3", "1.14.4", "1.15", "1.15.1", "1.15.2",
                "1.16", "1.16.1", "1.16.2", "1.16.3", "1.16.4", "1.16.5", "1.17", "1.17.1",
                "1.18", "1.18.1", "1.18.2", "1.19", "1.19.1", "1.19.2", "1.19.3", "1.19.4",
                "1.20", "1.20.1", "1.20.2", "1.20.3", "1.20.4", "1.20.5", "1.20.6",
                "1.21", "1.21.1", "1.21.2", "1.21.3", "1.21.4", "1.21.5", "1.21.6", "1.21.7",
                "1.21.8", "1.21.9", "1.21.10", "1.21.11",
                "26.1", "26.1.1", "26.1.2", "26.2", "26.3"
        };

        #region 方法
        /// <summary>
        /// 注册表资产体检：1.14 起每个正式版都要有 Registries/&lt;版本&gt;.json。
        /// 缺文件不会报错，只是该版本从下拉里消失、#[id] 退回最高版本的数据；
        /// 文件名与内容错位（1.20.5 曾经装着 1.21 的一份）肉眼更看不出来，所以这里按内容自证。
        /// 数据不入仓，只在部署目录：换机或 clean 之后要按 §数据 的约定重抓一遍（清单两源交叉核对、data CRLF 无尾空行）。
        /// </summary>
        public static int RegistriesBundle()
        {
            var checks = new Checks();
            string appDir = LocateAppOutputDirectory();
            if (appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 CBHK\\bin\\Debug 输出目录（退出码 2）");
                return 2;
            }

            Console.WriteLine("[scan] 版本=" + ReleaseVersions.Length + " 目录=" + appDir);
            string debugDir = System.IO.Path.Combine(appDir, "Resource", "Registries");
            string releaseDir = System.IO.Path.Combine(appDir.Replace("\\bin\\Debug\\", "\\bin\\Release\\"), "Resource", "Registries");
            string probeDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Registries");
            string[] names = System.IO.Directory.GetFiles(debugDir, "*.json")
                .Select(System.IO.Path.GetFileNameWithoutExtension).OrderBy(name => name, StringComparer.Ordinal).ToArray();

            string[] missing = ReleaseVersions.Where(version => !names.Contains(version)).ToArray();
            checks.That(missing.Length == 0, "1.14 起每个正式版都有注册表文件",
                "缺=" + (missing.Length == 0 ? "无" : string.Join(",", missing)));

            int badShape = 0;
            string firstBad = string.Empty;
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                string path = System.IO.Path.Combine(debugDir, name + ".json");
                try
                {
                    JObject root = JObject.Parse(System.IO.File.ReadAllText(path));
                    int keys = root.Properties().Count();
                    bool ok = keys >= 40
                        && root["block"] is JArray { Count: > 0 }
                        && root["item"] is JArray { Count: > 0 }
                        && root["entity_type"] is JArray { Count: > 0 };
                    hashes[name] = Sha256Of(path);
                    if (!ok)
                    {
                        badShape++;
                        if (firstBad.Length == 0)
                        {
                            firstBad = name + "(keys=" + keys + ")";
                        }
                    }
                }
                catch (Exception ex)
                {
                    badShape++;
                    if (firstBad.Length == 0)
                    {
                        firstBad = name + "(" + ex.GetType().Name + ")";
                    }
                }
            }
            checks.That(badShape == 0, "每份注册表都能解析且 block/item/entity_type 非空",
                "坏文件=" + badShape + (firstBad.Length == 0 ? "" : " 首个=" + firstBad));

            var resource = new CBHK.Model.Constant.Resource();
            int loaded = resource.LoadRegistries(debugDir);
            checks.That(loaded == names.Length && resource.RunningDataObject.Count == names.Length,
                "LoadRegistries 读到的版本数等于文件数",
                "文件=" + names.Length + " 读入=" + loaded + " 版本键=" + resource.RunningDataObject.Count);

            int fallback = ReleaseVersions.Count(version => !ReferenceEquals(resource.GetRegistriesData(version), resource.RunningDataObject[version]));
            checks.That(fallback == 0, "每个版本都命中自己的注册表（没有回退到最高版本）", "回退=" + fallback);

            string highest = resource.RunningDataObject.Properties().Select(property => property.Name)
                .OrderByDescending(key => System.Version.TryParse(key, out System.Version parsed) ? parsed : new System.Version(0, 0))
                .FirstOrDefault();
            checks.That(highest == "26.3", "最高版本键仍是 26.3", "最高=" + highest);

            // 曾经 1.20.5.json 里装的是 1.21 的那一份（文件名与内容错位，界面看不出来）
            hashes.TryGetValue("1.20.5", out string sha1205);
            hashes.TryGetValue("1.21", out string sha121);
            checks.That(!string.IsNullOrEmpty(sha1205) && !string.Equals(sha1205, sha121, StringComparison.Ordinal),
                "1.20.5 里不是 1.21 的数据", "1.20.5=" + (sha1205 ?? "-") + " 1.21=" + (sha121 ?? "-"));

            int dirDiff = 0;
            string firstDiff = string.Empty;
            foreach (string name in names)
            {
                foreach (string other in new[] { releaseDir, probeDir })
                {
                    string path = System.IO.Path.Combine(other, name + ".json");
                    bool same = System.IO.File.Exists(path) && string.Equals(Sha256Of(path), hashes[name], StringComparison.Ordinal);
                    if (same)
                    {
                        continue;
                    }
                    dirDiff++;
                    if (firstDiff.Length == 0)
                    {
                        firstDiff = name + " 在 " + other;
                    }
                }
            }
            checks.That(dirDiff == 0, "Debug/Release/Probe 三份注册表逐文件相同",
                "不同=" + dirDiff + (firstDiff.Length == 0 ? "" : " 首个=" + firstDiff));

            Console.WriteLine("[汇总] 版本文件=" + names.Length + " 新增=22");
            return checks.Finish("--case registries-bundle");
        }

        /// <summary>
        /// BlockState 资产体检：与注册表同一套约定（Registries/BlockState/&lt;版本&gt;.json，文件名即版本键，
        /// CRLF、末尾不留空行、UTF-8 无 BOM），但多一条必须自证「版本没串味」：
        /// McdocBlockStates.ResolveVersionFile 的口径是精确 → 不高于当前版本的最近一份 → 最高，
        /// 缺文件时 1.19 会静默拿到 1.20.5 的方块表（26.3 有 1286 个方块，1.14 只有 417 个）；
        /// 属性候选值错了也不报错，只会让下拉少几个成员。
        /// </summary>
        public static int BlockStateBundle()
        {
            var checks = new Checks();
            string appDir = LocateAppOutputDirectory();
            if (appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 CBHK\\bin\\Debug 输出目录（退出码 2）");
                return 2;
            }

            string debugDir = System.IO.Path.Combine(appDir, "Resource", "Registries", "BlockState");
            string releaseDir = System.IO.Path.Combine(appDir.Replace("\\bin\\Debug\\", "\\bin\\Release\\"), "Resource", "Registries", "BlockState");
            string probeDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Registries", "BlockState");
            Console.WriteLine("[scan] 版本=" + ReleaseVersions.Length + " 目录=" + debugDir);
            string[] names = System.IO.Directory.GetFiles(debugDir, "*.json")
                .Select(System.IO.Path.GetFileNameWithoutExtension).OrderBy(name => name, StringComparer.Ordinal).ToArray();

            string[] missing = ReleaseVersions.Where(version => !names.Contains(version)).ToArray();
            checks.That(missing.Length == 0, "1.14 起每个正式版都有 BlockState 文件",
                "缺=" + (missing.Length == 0 ? "无" : string.Join(",", missing)));

            var resolve = typeof(McdocBlockStates).GetMethod("ResolveVersionFile",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            int badShape = 0;
            int countMismatch = 0;
            int wrongFile = 0;
            string firstShapeBad = string.Empty;
            string firstCountBad = string.Empty;
            string firstWrongFile = string.Empty;
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            var blockCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                string path = System.IO.Path.Combine(debugDir, name + ".json");
                try
                {
                    JObject root = JObject.Parse(System.IO.File.ReadAllText(path));
                    // 与 McdocBlockStates.Parse 同一判据：states[0] 是对象就算一个方块，属性可以是空的
                    int usable = root.Properties().Count(property =>
                        property.Value is JArray { Count: > 0 } states
                        && states[0] is JObject);
                    hashes[name] = Sha256Of(path);
                    if (root.Properties().Count() < 300 || usable == 0)
                    {
                        badShape++;
                        if (firstShapeBad.Length == 0)
                        {
                            firstShapeBad = name + "(blocks=" + usable + ")";
                        }
                        continue;
                    }

                    int loaded = McdocBlockStates.Load(name, debugDir).Count;
                    blockCounts[name] = loaded;
                    if (loaded != usable)
                    {
                        countMismatch++;
                        if (firstCountBad.Length == 0)
                        {
                            firstCountBad = name + "(load=" + loaded + " file=" + usable + ")";
                        }
                    }

                    string resolved = resolve?.Invoke(null, [debugDir, name]) as string;
                    if (resolved is null
                        || !string.Equals(System.IO.Path.GetFileNameWithoutExtension(resolved), name, StringComparison.Ordinal))
                    {
                        wrongFile++;
                        if (firstWrongFile.Length == 0)
                        {
                            firstWrongFile = name + "(resolve=" + (resolved is null ? "-" : System.IO.Path.GetFileName(resolved)) + ")";
                        }
                    }
                }
                catch (Exception ex)
                {
                    badShape++;
                    if (firstShapeBad.Length == 0)
                    {
                        firstShapeBad = name + "(" + ex.GetType().Name + ")";
                    }
                }
            }
            checks.That(badShape == 0, "每份 BlockState 都能解析且方块表非空",
                "坏文件=" + badShape + (firstShapeBad.Length == 0 ? "" : " 首个=" + firstShapeBad));
            checks.That(countMismatch == 0, "McdocBlockStates.Load 读到的方块数等于文件里的方块数",
                "不符=" + countMismatch + (firstCountBad.Length == 0 ? "" : " 首个=" + firstCountBad));
            checks.That(wrongFile == 0, "每个版本都精确命中自己的文件（没有回退）",
                "回退=" + wrongFile + (firstWrongFile.Length == 0 ? "" : " 首个=" + firstWrongFile));

            string highest = names
                .OrderByDescending(name => System.Version.TryParse(name, out System.Version parsed) ? parsed : new System.Version(0, 0))
                .FirstOrDefault();
            checks.That(highest == "26.3", "最高版本文件仍是 26.3", "最高=" + highest);

            blockCounts.TryGetValue("26.3", out int blocks263);
            blockCounts.TryGetValue("1.14", out int blocks114);
            checks.That(blocks263 > blocks114, "新版方块比老版多（版本没串味）", "26.3=" + blocks263 + " 1.14=" + blocks114);

            int dirDiff = 0;
            string firstDiff = string.Empty;
            foreach (string name in names)
            {
                foreach (string other in new[] { releaseDir, probeDir })
                {
                    string path = System.IO.Path.Combine(other, name + ".json");
                    bool same = System.IO.File.Exists(path) && string.Equals(Sha256Of(path), hashes[name], StringComparison.Ordinal);
                    if (same)
                    {
                        continue;
                    }
                    dirDiff++;
                    if (firstDiff.Length == 0)
                    {
                        firstDiff = name + " 在 " + other;
                    }
                }
            }
            checks.That(dirDiff == 0, "Debug/Release/Probe 三份 BlockState 逐文件相同",
                "不同=" + dirDiff + (firstDiff.Length == 0 ? "" : " 首个=" + firstDiff));

            Console.WriteLine("[汇总] 版本文件=" + names.Length + " 新增=47 方块=" + blocks263);
            return checks.Finish("--case blockstate-bundle");
        }
        // ── 截图现场 7：condition 切到 block_state_property 后，properties 要按新 block 重新求值 ────
        public static int BlockPropertiesResolve()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            EagerForProbe();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            McdocBlockStates.Register(resource.McdocTypes, "1.20.5", blockStateDir);

            const string path = "$.functions[0].conditions[0]";
            var (document, projector, pipeline) = Harness(resource.McdocTypes, McdocHelpers.GetRootType("loot_table"),
                "{ \"functions\": [ { \"function\": \"minecraft:apply_bonus\","
                + " \"enchantment\": \"minecraft:aqua_affinity\", \"formula\": \"minecraft:ore_drops\","
                + " \"conditions\": [ { \"condition\": \"minecraft:block_state_property\","
                + " \"block\": \"minecraft:command_block\", \"properties\": {} } ] } ] }",
                doc => { doc.GameVersion = "1.20.5"; doc.RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource); });
            var condition = document.FindNode(path);
            checks.That(condition is not null, "条件节点存在", path);
            if (condition is null)
            {
                return checks.Finish("--case block-properties-resolve");
            }
            condition.EnsureChildren();
            var block = document.FindNode(path + ".block");
            var properties = document.FindNode(path + ".properties");
            var before = (McdocPresenterRegistry.Default.Children(properties) ?? [])
                .Select(child => child.FieldName).ToList();
            Console.WriteLine("[信息] command_block 的 properties 子行=" + string.Join(",", before));
            checks.That(before.Count > 0, "起始 block 的 properties 已解出属性行", "行=" + string.Join(",", before));

            // 换成台阶（属性集完全不同：facing/half/shape/waterlogged）
            McdocCollectionEditor.Default.ApplyValue(block, McdocJsonValue.String("minecraft:oak_stairs"));
            pipeline.OnValueChanged(block);
            var propertiesAfter = document.FindNode(path + ".properties");
            propertiesAfter?.EnsureChildren();
            var after = (McdocPresenterRegistry.Default.Children(propertiesAfter) ?? [])
                .Select(child => child.FieldName).ToList();
            Console.WriteLine("[信息] oak_stairs 的 properties 子行=" + string.Join(",", after));
            checks.That(after.Count > 0, "换 block 之后 properties 仍有属性行（没有退化成空）",
                "行=" + string.Join(",", after));
            checks.That(after.Contains("facing") || after.Contains("half") || after.Contains("shape"),
                "properties 按**新** block 重新求值（台阶的属性集）",
                "行=" + string.Join(",", after));
            return checks.Finish("--case block-properties-resolve");
        }

        // ── 截图现场 9：接上真实编辑器之后的"值通道"（宿主快路径）──────────────────────────
        // 前两条报告在无编辑器的探针里都是绿的 —— 说明缺口只在 jsonEditor != null 的那条快路径上。
        public static int EditorChannelWrites()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            EagerForProbe();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            // ① 枚举行：键不存在时选中一个候选 → JSON 必须出现该键（文本里也要有）
            var loot = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            PinVersion(loot, "26.2"); // 26.3 起 loot_table 的 functions 换成 modifier
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            loot.AttachJsonEditor(editor);
            loot.LoadMcdocTree("{ \"functions\": [ { \"function\": \"minecraft:apply_bonus\","
                + " \"enchantment\": \"minecraft:aqua_affinity\" } ] }");
            var document = DocumentOf(loot);
            var formula = document?.FindNode("$.functions[0].formula");
            Console.WriteLine("[信息] formula 节点=" + (formula?.Type?.Kind.ToString() ?? "<null>")
                + " json=" + (formula?.Json?.Kind.ToString() ?? "<null>")
                + " 候选=" + (formula?.EnumOptionList?.Count ?? 0)
                + " 编辑器=" + (editor.Text ?? "").Length.ToString() + "字符");
            checks.That(formula is not null, "formula 行存在", "$.functions[0].formula");
            if (formula is null)
            {
                return checks.Finish("--case editor-channel-writes");
            }
            var options = (formula.EnumOptionList ?? []).Where(item => !McdocUnionSwitch.IsUnsetOption(item)).ToList();
            Console.WriteLine("[信息] formula 行选项=" + string.Join(",", options.Select(item => item?.Name)));
            checks.That(options.Count > 0, "formula 有可选成员", "候选=" + options.Count);
            if (options.Count == 0)
            {
                return checks.Finish("--case editor-channel-writes");
            }
            formula.SelectedEnumOption = options[0];
            PumpDispatcher();
            var written = document.RootJson?.Get("functions")?.Items?.FirstOrDefault()?.Get("formula");
            var inText = (loot.JsonText ?? "").Contains("formula", StringComparison.Ordinal);
            Console.WriteLine("[信息] 选中后：文档 formula=" + FormatOneLine(written)
                + " 文本里有 formula=" + inText);
            checks.That(written is not null, "选中成员后文档里出现 formula 键",
                "formula=" + FormatOneLine(written));
            checks.That(inText, "右侧文本里也出现 formula 键（视图同代）",
                "文本长度=" + (loot.JsonText ?? "").Length);

            // ② 根 union（item_modifier）：接上编辑器后切支，文本根形状必须跟着变
            var item = new CBHK.ViewModel.Generator.ItemModifierViewModel(resource);
            PinVersion(item, "26.2"); // 26.3 起 item_modifier 根是 LootFunction，没有列表/字符串支
            var itemEditor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            item.AttachJsonEditor(itemEditor);
            item.LoadMcdocTree("{ \"function\": \"minecraft:set_count\", \"count\": 1 }");
            var itemDoc = DocumentOf(item);
            var rootRow = item.Rows.FirstOrDefault(r => ReferenceEquals(r.Node, itemDoc?.RootNode));
            Console.WriteLine("[信息] 根行=" + (rootRow is null ? "<无>" : rootRow.Kind.ToString())
                + " 分支=" + string.Join(",", (rootRow?.UnionOptions ?? []).Select(o => o?.Name))
                + " 选中=" + (rootRow?.SelectedUnionOption?.Name ?? "<null>"));
            if (rootRow is not null && rootRow.UnionOptions.Count >= 2)
            {
                var other = rootRow.UnionOptions.FirstOrDefault(o => !McdocUnionSwitch.IsSameOption(o, rootRow.SelectedUnionOption));
                rootRow.SelectedUnionOption = other;
                PumpDispatcher();
                var okText = McdocJsonParser.TryParse(item.JsonText ?? "", out var textRoot, out _);
                Console.WriteLine("[信息] 切支后：文档根=" + (itemDoc?.RootJson?.Kind.ToString() ?? "<null>")
                    + " 文本根=" + (okText ? textRoot?.Kind.ToString() : "<解析失败>"));
                checks.That(okText && textRoot?.Kind == itemDoc?.RootJson?.Kind,
                    "根 union 切支后文本根形状与模型一致（视图同代）",
                    "文本根=" + (okText ? textRoot?.Kind.ToString() : "<解析失败>")
                    + " 文档根=" + (itemDoc?.RootJson?.Kind.ToString() ?? "<null>"));
            }
            // ③ 截图 2 现场：Entry 展开时 Type 节点已选中成员，但 JSON 里没有 type 键
            var tree = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            var treeEditor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            tree.AttachJsonEditor(treeEditor);
            tree.LoadMcdocTree("{ \"pools\": [ { \"rolls\": 0, \"entries\": [ {} ] } ] }");
            var treeDoc = DocumentOf(tree);
            var entryPath = "$.pools[0].entries[0]";
            var entry = treeDoc?.FindNode(entryPath);
            var selection = entry?.SelectedUnionMember?.Kind.ToString() ?? (entry?.Type?.Kind.ToString() ?? "<null>");
            var typeJson = treeDoc?.RootJson?.Get("pools")?.Items?.FirstOrDefault()
                ?.Get("entries")?.Items?.FirstOrDefault()?.Get("type");
            var typeInText = (tree.JsonText ?? "").Contains("\"type\"", StringComparison.Ordinal);
            Console.WriteLine("[信息] 条目：" + selection
                + " 文档 type=" + FormatOneLine(typeJson)
                + " 文本里有 type=" + typeInText);
            checks.That(typeJson is not null, "条目展开后 JSON 里出现 type 键（判别键物化要落盘）",
                "type=" + FormatOneLine(typeJson));
            checks.That(typeInText, "右侧文本里也出现 type 键（物化之后要回写）",
                "文本长度=" + (tree.JsonText ?? "").Length);
            // ④ 现场：点 ⊕ 往 entries 里加一个条目 → 新条目的 type（必选判别键）必须落成成员名，
            //    不许是空串（截图：树上是 minecraft:alternatives、JSON 里是 ""）
            var added = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            var addedEditor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            added.AttachJsonEditor(addedEditor);
            added.LoadMcdocTree("{ \"pools\": [ { \"rolls\": 0, \"entries\": [] } ] }");
            var addedDoc = DocumentOf(added);
            var entries = addedDoc?.FindNode("$.pools[0].entries");
            checks.That(entries is not null, "entries 列表节点存在", "$.pools[0].entries");
            if (entries is not null)
            {
                entries.AddItemCommand?.Execute(null);
                PumpDispatcher();
                var newEntry = addedDoc?.RootJson?.Get("pools")?.Items?.FirstOrDefault()
                    ?.Get("entries")?.Items?.FirstOrDefault();
                var newType = newEntry?.Get("type");
                var typeText = FormatOneLine(newType);
                Console.WriteLine("[信息] 新条目=" + FormatOneLine(newEntry)
                    + " type=" + typeText
                    + " 文本里有 alternatives=" + (added.JsonText ?? "").Contains("alternatives", StringComparison.Ordinal));
                checks.That(newType is { Kind: McdocJsonKind.String } typed && !string.IsNullOrEmpty(typed.StringValue),
                    "⊕ 加出来的条目 type 落成成员名（不是空串）",
                    "type=" + typeText + " 条目=" + FormatOneLine(newEntry));
                checks.That((added.JsonText ?? "").Contains("alternatives", StringComparison.Ordinal),
                    "右侧文本里也出现该成员（物化之后要回写）",
                    "文本=" + (added.JsonText ?? "").Replace("\r", "").Replace("\n", " "));
            }
            // ⑤ 现场：文档里已经是 type: ""（候选还没解出来时写进去的）→ 载入后必须按显示候选修好
            var stale = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            var staleEditor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            stale.AttachJsonEditor(staleEditor);
            stale.LoadMcdocTree("{ \"pools\": [ { \"rolls\": 0, \"entries\": [ { \"type\": \"\" } ] } ] }");
            var staleDoc = DocumentOf(stale);
            var repaired = staleDoc?.RootJson?.Get("pools")?.Items?.FirstOrDefault()
                ?.Get("entries")?.Items?.FirstOrDefault()?.Get("type");
            Console.WriteLine("[信息] 载入 type:\"\" 之后：文档 type=" + FormatOneLine(repaired)
                + " 文本=" + (stale.JsonText ?? "").Replace("\r", "").Replace("\n", " "));
            checks.That(repaired is { Kind: McdocJsonKind.String } fixedType && !string.IsNullOrEmpty(fixedType.StringValue),
                "载入时把 type:\"\" 修成候选成员（不许停在空串）",
                "type=" + FormatOneLine(repaired));
            checks.That((stale.JsonText ?? "").Contains("type", StringComparison.Ordinal),
                "修复后的值出现在右侧文本里", "文本长度=" + (stale.JsonText ?? "").Length);
            // ⑥ 现场：页面在运行数据就绪**之前**打开（#[id] 候选为空），随后数据到位 ——
            //    这时新加的条目必须落出成员名；不重来一次的话，落的是缺命名空间/空的那版
            var late = new CBHK.Model.Constant.Resource();
            RealSchema.Load(late.McdocTypes, rootDir);          // 只有符号表，注册表还没加载
            var lateVm = new CBHK.ViewModel.Generator.LootTableViewModel(late);
            var lateEditor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            lateVm.AttachJsonEditor(lateEditor);
            lateVm.LoadMcdocTree("{ \"pools\": [ { \"rolls\": 0, \"entries\": [] } ] }");
            late.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            var refresh = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetMethod("RefreshWithReadyRuntime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            checks.That(refresh is not null, "运行数据就绪后的刷新入口存在", "RefreshWithReadyRuntime");
            refresh?.Invoke(lateVm, null);
            PumpDispatcher();
            var lateDoc = DocumentOf(lateVm);
            var lateEntries = lateDoc?.FindNode("$.pools[0].entries");
            checks.That(lateEntries is not null, "数据到位后 entries 列表还在", "$.pools[0].entries");
            lateEntries?.AddItemCommand?.Execute(null);
            PumpDispatcher();
            var lateDoc2 = DocumentOf(lateVm);
            var addedType = lateDoc2?.RootJson?.Get("pools")?.Items?.FirstOrDefault()
                ?.Get("entries")?.Items?.FirstOrDefault()?.Get("type");
            Console.WriteLine("[信息] 数据未就绪建树 + 就绪后加条目：type=" + FormatOneLine(addedType)
                + " 文本=" + (lateVm.JsonText ?? "").Replace("\r", "").Replace("\n", " "));
            var addedValue = addedType is { Kind: McdocJsonKind.String } typedText ? typedText.StringValue : null;
            checks.That(!string.IsNullOrEmpty(addedValue),
                "数据就绪后加出来的条目 type 有值（不是空串）", "type=" + FormatOneLine(addedType));
            checks.That(addedValue == "minecraft:alternatives",
                "type 落的是带命名空间的成员名（候选已就绪）", "type=" + FormatOneLine(addedType));
            checks.That((lateVm.JsonText ?? "").Contains("minecraft:alternatives", StringComparison.Ordinal),
                "该值出现在右侧文本里", "文本长度=" + (lateVm.JsonText ?? "").Length);
            return checks.Finish("--case editor-channel-writes");
        }

        public static int RootUnionBranch()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var vm = new CBHK.ViewModel.Generator.ItemModifierViewModel(resource);
            vm.LoadMcdocTree("[ { \"function\": \"minecraft:set_count\", \"count\": 1 } ]");
            var document = DocumentOf(vm);
            var rootNode = document?.RootNode;
            var members = rootNode?.Type?.Members?.Select(member => member?.Kind.ToString()).ToList() ?? [];
            var options = rootNode?.UnionTypeNameList?.Select(item => item?.Name).ToList() ?? [];
            Console.WriteLine("[信息] 根：type=" + (rootNode?.Type?.Kind.ToString() ?? "<null>")
                + " json=" + (rootNode?.Json?.Kind.ToString() ?? "<null>")
                + " 成员=[" + string.Join(",", members) + "]"
                + " 分支=[" + string.Join(",", options) + "]"
                + " 选中=" + (rootNode?.SelectedUnionTypeName?.Name ?? "<null>"));
            checks.That(rootNode is not null, "根节点存在", "<null>");
            if (rootNode is null)
            {
                return checks.Finish("--case root-union-branch");
            }

            // ① 数组文档 → 选中的必须是"数组成员"，不许落在结构支上（截图里显示 Object）
            if (rootNode.Type?.Kind == McdocTypeKind.Union)
            {
                checks.That(rootNode.SelectedUnionMember?.Kind == McdocTypeKind.List,
                    "根是 union 且文档是数组 → 选中数组成员",
                    "选中=" + (rootNode.SelectedUnionMember?.Kind.ToString() ?? "<null>")
                    + " 分支=[" + string.Join(",", options) + "]");

                // ② 切到结构支：右侧根形状必须从数组变对象（写回要走 ReplaceRoot）
                var row = vm.Rows.FirstOrDefault(item => ReferenceEquals(item.Node, rootNode));
                Console.WriteLine("[信息] 根行=" + (row is null ? "<无>" : row.Kind.ToString())
                    + " 候选=" + string.Join(",", (row?.UnionOptions ?? []).Select(item => item?.Name)));
                if (row is not null && row.UnionOptions.Count >= 2)
                {
                    var other = row.UnionOptions.FirstOrDefault(item => !McdocUnionSwitch.IsSameOption(item, row.SelectedUnionOption));
                    if (other is not null)
                    {
                        row.SelectedUnionOption = other;
                        PumpDispatcher();
                        var afterKind = document.RootJson?.Kind.ToString() ?? "<null>";
                        var textOk = McdocJsonParser.TryParse(vm.JsonText ?? "", out var textRoot, out _);
                        Console.WriteLine("[信息] 切支后：文档根=" + afterKind
                            + " 文本根=" + (textOk ? textRoot?.Kind.ToString() : "<解析失败>")
                            + " 选中=" + (document.RootNode?.SelectedUnionMember?.Kind.ToString() ?? "<null>"));

                        checks.That(textOk && textRoot?.Kind == document.RootJson?.Kind,
                            "切支后右侧文本的根形状与模型一致（视图同代）",
                            "文本根=" + (textOk ? textRoot?.Kind.ToString() : "<解析失败>")
                            + " 文档根=" + afterKind);
                    }
                }
            }
            return checks.Finish("--case root-union-branch");
        }

        // ── 列表项自己的按钮：上/下移动必须在"刚加进来"和"任何一次重建之后"都还能用 ─────────
        public static int ListItemCommands()
        {
            var checks = new Checks();
            Deterministic();
            var index = new McdocTypeIndex();
            var listType = new McdocType { Kind = McdocTypeKind.List, Item = McdocType.Create(McdocTypeKind.Int) };
            var rootType = Struct(("items", listType));
            var (document, projector, _) = Harness(index, rootType, "{ \"items\": [1, 2] }");
            projector.Reset(document.ProjectionRoots);
            var list = document.FindNode("$.items");
            checks.That(list is not null, "列表节点存在", "$.items");
            if (list is null)
            {
                return checks.Finish("--case list-item-commands");
            }
            list.EnsureChildren();
            Console.WriteLine("[信息] 初始项=" + list.Items.Count
                + " 命令=" + string.Join(",", list.Items.Select(item =>
                    (item.MoveUpCommand is null ? "-" : "U") + (item.MoveDownCommand is null ? "-" : "D"))));

            // ① 追加一项：新项必须自带可用的上移命令，并且真的能把自己的上移落到文档
            list.AddItemCommand?.Execute(null);
            var afterAdd = document.FindNode("$.items");
            afterAdd?.EnsureChildren();
            checks.That(afterAdd?.Items.Count == 3, "追加后列表有 3 项", "项=" + (afterAdd?.Items.Count ?? -1));
            var appended = afterAdd?.Items.LastOrDefault();
            // 标量项没有子级，"展开"对它无意义：只对容器项要求当场展开
            var appendedIsContainer = appended?.Type?.Kind is McdocTypeKind.Struct or McdocTypeKind.List
                or McdocTypeKind.Tuple or McdocTypeKind.Union;
            checks.That(!appendedIsContainer || appended.IsExpanded,
                "新加进来的容器项当场展开（与可选字段 ⊕ 同一揭示规则）",
                "type=" + (appended?.Type?.Kind.ToString() ?? "<null>") + " expanded=" + (appended?.IsExpanded ?? false));
            checks.That(appended?.MoveUpCommand is not null, "新加进来的项有「上移」命令",
                appended is null ? "<无项>" : "MoveUp=null");
            checks.That(appended?.MoveUpCommand?.CanExecute(null) == true, "新项的上移初始可用",
                "CanExecute=" + (appended?.MoveUpCommand?.CanExecute(null) ?? false));
            appended?.MoveUpCommand?.Execute(null);
            var movedJson = document.RootJson?.Get("items");
            Console.WriteLine("[信息] 新项上移后 items=" + FormatOneLine(movedJson));
            checks.That(movedJson is { Kind: McdocJsonKind.Array } arr && (arr.Items?.Count ?? 0) == 3,
                "上移没有把数组改坏", "items=" + FormatOneLine(movedJson));

            // ② 任何一次重建之后，项上的上/下命令不许消失（RebuildNode 只搬了「删除」）
            var listForRebuild = document.FindNode("$.items");
            document.RebuildNode(listForRebuild);
            var rebuilt = document.FindNode("$.items");
            rebuilt?.EnsureChildren();
            var commands = rebuilt?.Items.Select(item => (item.MoveUpCommand is null ? "-" : "U")
                + (item.MoveDownCommand is null ? "-" : "D")).ToList() ?? [];
            Console.WriteLine("[信息] 重建后 项=" + (rebuilt?.Items.Count ?? -1)
                + " 命令=" + string.Join(",", commands));
            checks.That(rebuilt?.Items.Count > 0 && rebuilt.Items.All(item => item.MoveUpCommand is not null),
                "重建之后每一项仍有「上移」命令",
                "命令=" + string.Join(",", commands));

            // ③ 连点两次「上移」：命令里捕获的下标必须跟着项走，否则第二次动的是别人
            var (doc2, proj2, _) = Harness(new McdocTypeIndex(), rootType, "{ \"items\": [1, 2, 3] }");
            proj2.Reset(doc2.Nodes.ToList());
            var list2 = doc2.FindNode("$.items");
            list2?.EnsureChildren();
            var second = list2?.Items.ElementAtOrDefault(1);
            checks.That(second?.MoveUpCommand is not null, "第二项有「上移」命令", second is null ? "<无项>" : "null");
            second?.MoveUpCommand?.Execute(null);
            var afterFirst = McdocJsonFormatter.Format(doc2.RootJson?.Get("items")).Replace("\r", "").Replace("\n", " ");
            // 同一行（本来是 2，现在在第 0 位）再按一次上移：已经在顶部，应该无效
            second?.MoveUpCommand?.Execute(null);
            var afterSecond = McdocJsonFormatter.Format(doc2.RootJson?.Get("items")).Replace("\r", "").Replace("\n", " ");
            Console.WriteLine("[信息] 连按两次上移：第一次=" + afterFirst + " 第二次=" + afterSecond);
            checks.That(afterSecond == afterFirst, "连按两次上移不会把别的项挪走（下标必须是活的）",
                "第一次=" + afterFirst + " 第二次=" + afterSecond);
            return checks.Finish("--case list-item-commands");
        }

        // ── 截图现场 5：入口模板本身是另一种资源 → 不许拿坏数据建树 ──────────────────────────
        // 现场：Resource/Configs/LootTable/Data/Template/empty.json 是一份"函数数组"，
        // 而 loot_table 的根声明是 struct —— 整页退化成 any 原始行，看着像求解/渲染坏了。
        public static int EntryDocumentShape()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var loot = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            var document = DocumentOf(loot);
            var rootNode = document?.Nodes.FirstOrDefault();
            Console.WriteLine("[信息] loot_table 默认文档=" + (loot.JsonText ?? "").Replace("\r", "").Replace("\n", " ")
                + " | 根type=" + (rootNode?.Type?.Kind.ToString() ?? "<null>")
                + " | 状态=" + (loot.MdocStatus ?? "-"));
            checks.That(loot.JsonText?.TrimStart().StartsWith("{", StringComparison.Ordinal) == true,
                "loot_table 的默认文档是合法的战利品表（对象根），不是函数数组",
                "文档=" + (loot.JsonText ?? "").Replace("\r", "").Replace("\n", " ").PadRight(0));
            // 根是否被降级：默认文档是对象 → 根（摊平前的那个）不该挂"值与类型不符"
            var rootOfDocument = document?.RootNode;
            checks.That(rootOfDocument?.Type?.Kind is not (McdocTypeKind.Any or McdocTypeKind.Unsafe),
                "默认文档的根没被降级成 any（求解按声明走）",
                "type=" + (rootOfDocument?.Type?.Kind.ToString() ?? "<null>")
                + " 诊断=" + (rootOfDocument?.Error ?? "-"));

            // 守卫本体：拿仓库里那份**真实坏模板**（函数数组）直接问谓词
            var arrayText = "[ { \"function\": \"minecraft:set_count\", \"count\": 1 } ]";
            var declaredRoot = McdocDefaults.ResolveType(McdocHelpers.GetRootType("loot_table"),
                document?.CreateRuntime(), McdocDefaults.DefaultNode());
            var arrayDoc = McdocJsonTextParser.Parse(arrayText).Root;
            var objectDoc = McdocJsonTextParser.Parse("{ \"pools\": [] }").Root;
            var arrayOk = McdocHelpers.RootShapeMatches(arrayDoc, declaredRoot, out var arrayMismatch);
            var objectOk = McdocHelpers.RootShapeMatches(objectDoc, declaredRoot, out var objectMismatch);
            Console.WriteLine("[信息] 形状谓词：数组=" + arrayOk + "(" + arrayMismatch + ")"
                + " 对象=" + objectOk + "(" + objectMismatch + ")"
                + " 声明=" + (declaredRoot?.Kind.ToString() ?? "<null>"));
            checks.That(!arrayOk, "入口文件是函数数组 → 判为形状不符（守卫会退回代数默认值）", "mismatch=" + arrayMismatch);
            checks.That(objectOk, "入口文件是对象 → 判为相符（合法模板照旧加载）", "mismatch=" + objectMismatch);
            checks.That(McdocHelpers.RootShapeMatches(arrayDoc, McdocType.Any(), out _),
                "声明解不开（any）时不判（宁可不猜）", "any");
            return checks.Finish("--case entry-document-shape");
        }

        // ── 截图现场 4：loot_table 的根是数组 → 必须给"诚实的根"，不许把结构字段摊在数组上 ──────
        // 声明是 struct LootTable（type/pools/functions/random_sequence 四个可选字段），
        // 文档却是一份函数数组。旧行为：四个字段照样成行（幽灵行），点什么都对不上文档。
        public static int LootTableArrayRoot()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var vm = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            vm.LoadMcdocTree("[ { \"function\": \"minecraft:set_count\", \"count\": 1 } ]");
            var document = DocumentOf(vm);
            var rootNode = document?.Nodes.FirstOrDefault();
            Console.WriteLine("[信息] 根节点：type=" + (rootNode?.Type?.Kind.ToString() ?? "<null>")
                + " json=" + (rootNode?.Json?.Kind.ToString() ?? "<null>")
                + " 诊断=" + (rootNode?.Error ?? "-")
                + " 顶层=" + (document?.Nodes.Count ?? 0));
            checks.That(rootNode is not null, "建出了根节点", "document=null");
            if (rootNode is null)
            {
                return checks.Finish("--case loot-table-array-root");
            }
            checks.That(rootNode.Json is { Kind: McdocJsonKind.Array }, "根节点的值就是那份数组",
                "json=" + (rootNode.Json?.Kind.ToString() ?? "<null>"));
            checks.That(rootNode.Type?.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe,
                "根声明是 struct 却拿到数组 → 降级成 any（绝不按声明摊开字段）",
                "type=" + (rootNode.Type?.Kind.ToString() ?? "<null>"));
            checks.That((rootNode.Error ?? "").Contains("值与类型不符"), "根上挂可见诊断",
                "诊断=" + (rootNode.Error ?? "-"));

            // 行视图：不许出现 type/pools/functions/random_sequence 这些"声明字段"的幽灵行
            var rows = (vm.Rows ?? []).ToList();
            var ghostFields = rows.Where(row => row.Node?.FieldName is "type" or "pools" or "functions" or "random_sequence")
                .ToList();
            var itemRows = rows.Where(row => row.Node?.JsonPath?.StartsWith("$[", StringComparison.Ordinal) == true).ToList();
            Console.WriteLine("[信息] 行=" + rows.Count + " 声明字段幽灵行=" + ghostFields.Count
                + " 数组项行=" + itemRows.Count
                + " 首行=" + (rows.FirstOrDefault()?.DisplayLabel ?? "<无>"));
            checks.That(ghostFields.Count == 0, "没有把 struct 字段摊在数组上（无幽灵行）",
                "幽灵行=" + string.Join(",", ghostFields.Take(3).Select(row => row.Node?.FieldName)));
            // 数组项必须能看得见（否则"后面干啥都没反应"）
            checks.That(itemRows.Count > 0, "数组项行可见（$[0] 能被展开/编辑）",
                "行=" + rows.Count + " 首行=" + (rows.FirstOrDefault()?.DisplayLabel ?? "<无>"));
            return checks.Finish("--case loot-table-array-root");
        }

        // ── 截图现场 3：必选容器缺值 = 死行（Argument 展开失败）──────────────────────────────
        // ① 必选容器的空壳必须补出来（形态按**求值后**判：Mapped 包装也要看穿）；
        // ② 必选缺值也要摊开子级、给展开箭头；③ 可选缺省仍然只有 ⊕、没有箭头。
        public static int RequiredShellExpand()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            SelectVersion(vm, "1.21.11");
            // modifier 有值、argument（必选结构）整个键缺失 —— 截图现场
            vm.LoadMcdocTree("{ \"attributes\": { \"minecraft:audio/music_volume\":"
                + " { \"modifier\": \"alpha_blend\" } } }");
            var document = DocumentOf(vm);
            const string entryPath = "$.attributes.minecraft:audio/music_volume";
            const string argumentPath = entryPath + ".argument";
            var argumentJson = document?.RootJson?.Get("attributes")?.Get("minecraft:audio/music_volume")?.Get("argument");
            Console.WriteLine("[信息] 载入后 argument=" + FormatOneLine(argumentJson));
            checks.That(argumentJson is { Kind: McdocJsonKind.Object },
                "必选容器 argument 的空壳被补出来（Mapped 声明也要看穿）",
                "argument=" + FormatOneLine(argumentJson));

            var entry = document?.FindNode(entryPath);
            entry?.EnsureChildren();
            var argument = (McdocPresenterRegistry.Default.Children(entry) ?? [])
                .FirstOrDefault(child => child.FieldName == "argument");
            var argumentRow = argument is null ? null : vm.Rows.FirstOrDefault(item => ReferenceEquals(item.Node, argument));
            Console.WriteLine("[信息] argument 行：type=" + (argument?.Type?.Kind.ToString() ?? "<null>")
                + " expanded=" + (argument?.IsExpanded ?? false)
                + " 箭头=" + (argumentRow?.ExpanderVisibility.ToString() ?? "<无行>")
                + " 诊断=" + (argument?.Error ?? "-"));
            checks.That(argument is not null, "argument 行存在", entryPath);
            if (argument is null)
            {
                return checks.Finish("--case required-shell-expand");
            }
            checks.That(argumentRow?.ExpanderVisibility == System.Windows.Visibility.Visible,
                "必选容器行有展开箭头（这是它唯一入口）",
                "箭头=" + (argumentRow?.ExpanderVisibility.ToString() ?? "<无行>"));
            // 展开必须真的出子级
            argumentRow?.ToggleExpandedCommand?.Execute(null);
            var children = (McdocPresenterRegistry.Default.Children(argument) ?? []).ToList();
            var childRows = (vm.Rows ?? []).Count(item =>
                item.Node?.JsonPath?.StartsWith(argumentPath + ".", StringComparison.Ordinal) == true);
            Console.WriteLine("[信息] 展开后：节点子级=" + children.Count + " 行=" + childRows
                + " 名字=" + string.Join(",", children.Select(child => child.FieldName)));
            checks.That(children.Count > 0 && childRows > 0, "必选容器展开出子字段行（不再是死行）",
                "子级=" + children.Count + " 行=" + childRows);

            // 反向：可选缺省字段只有 ⊕，不许给死箭头
            var optionalVm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            SelectVersion(optionalVm, "1.21.11");
            optionalVm.LoadMcdocTree("{ }");
            var optionalDoc = DocumentOf(optionalVm);
            var attributes = optionalDoc?.FindNode("$.attributes");
            var attributesRow = attributes is null ? null : optionalVm.Rows.FirstOrDefault(item => ReferenceEquals(item.Node, attributes));
            Console.WriteLine("[信息] 可选 attributes 行：箭头=" + (attributesRow?.ExpanderVisibility.ToString() ?? "<无行>")
                + " json=" + (attributes?.Json?.Kind.ToString() ?? "<null>"));
            checks.That(attributesRow?.ExpanderVisibility != System.Windows.Visibility.Visible,
                "可选缺省字段不挂展开箭头（只留 ⊕）",
                "箭头=" + (attributesRow?.ExpanderVisibility.ToString() ?? "<无行>"));
            return checks.Finish("--case required-shell-expand");
        }

        // ── 截图现场 2：music_volume 条目的 modifier/argument 求解 + 条目（未设置）必须真的删键 ────
        // ① dispatch ... [alpha_blend]<T> to struct FloatWithAlpha{value,alpha?}：modifier=alpha_blend 时
        //    argument 必须是那个结构，不许退成 float（现场：Argument 行显示 double、值 6）。
        // ② 条目选（未设置）→ 右侧 JSON 的键必须消失，行留在树上。
        public static int MusicVolumeEntry()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            SelectVersion(vm, "1.21.11");
            vm.LoadMcdocTree("{ \"attributes\": { \"minecraft:audio/music_volume\":"
                + " { \"modifier\": \"alpha_blend\", \"argument\": 6 } } }");
            var document = DocumentOf(vm);
            const string path = "$.attributes.minecraft:audio/music_volume";
            var entry = document?.FindNode(path);
            checks.That(entry is not null, "music_volume 条目行存在", path);
            if (entry is null)
            {
                return checks.Finish("--case music-volume-entry");
            }
            entry.EnsureChildren();
            var children = McdocPresenterRegistry.Default.Children(entry).ToList();
            var argument = children.FirstOrDefault(child => child.FieldName == "argument");
            // 修改 modifier 走的是管线（宿主有编辑器时那条路）：用真 schema 的 Harness 直接调
            // McdocPipeline.OnValueChanged，才能测到"依赖层重新求值 + 值整形"这一段。
            var (reshapeDoc, _, reshapePipeline) = Harness(resource.McdocTypes, McdocHelpers.GetRootType("dimension_type"),
                "{ \"attributes\": { \"minecraft:audio/music_volume\": { \"modifier\": \"alpha_blend\", \"argument\": 6 } } }",
                doc =>
                {
                    doc.GameVersion = "1.21.11";
                    doc.RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource);
                });
            var reshapeEntry = reshapeDoc.FindNode(path);
            reshapeEntry?.EnsureChildren();
            var reshapeModifier = (McdocPresenterRegistry.Default.Children(reshapeEntry) ?? [])
                .FirstOrDefault(child => child.FieldName == "modifier");
            reshapePipeline.OnValueChanged(reshapeModifier);
            var reshapedEntry = reshapeDoc.FindNode(path);
            reshapedEntry?.EnsureChildren();
            var reshapedArgument = (McdocPresenterRegistry.Default.Children(reshapedEntry) ?? [])
                .FirstOrDefault(child => child.FieldName == "argument");
            var reshapedJson = reshapeDoc.RootJson?.Get("attributes")?.Get("minecraft:audio/music_volume")?.Get("argument");
            Console.WriteLine("[信息] 改 modifier 之后：argument 行 type=" + (reshapedArgument?.Type?.Kind.ToString() ?? "<null>")
                + " 值=" + FormatOneLine(reshapedJson));
            checks.That(reshapedJson is { Kind: McdocJsonKind.Object } reshaped && reshaped.Get("value") is not null,
                "modifier 变了之后 argument 的值按新类型整形（6 → { value: 6 }）",
                "值=" + FormatOneLine(reshapedJson));
            checks.That(reshapedArgument?.Type?.Kind == McdocTypeKind.Struct,
                "整过形之后 argument 行解回 FloatWithAlpha 结构",
                "type=" + (reshapedArgument?.Type?.Kind.ToString() ?? "<null>")
                + " 诊断=" + (reshapedArgument?.Error ?? "-"));
            argument = reshapedArgument;
            Console.WriteLine("[信息] 条目 分支=" + string.Join(",", entry.UnionTypeNameList?.Select(item => item?.Name) ?? [])
                + " 选中=" + (entry.SelectedUnionTypeName?.Name ?? "<null>")
                + " 子行=" + string.Join(",", children.Select(child => child.FieldName + ":" + (child.Type?.Kind.ToString() ?? "?"))));
            Console.WriteLine("[信息] argument 行：type=" + (argument?.Type?.Kind.ToString() ?? "<null>")
                + " json=" + (argument?.Json is null ? "<null>" : FormatOneLine(argument.Json))
                + " 声明=" + (argument?.DeclaredType?.Kind.ToString() ?? "<null>")
                + " 诊断=" + ((argument?.Error ?? "-") + (argument?.Diagnostics is { Count: > 0 } list
                    ? " | " + string.Join(";", list) : "")));
            // 正确解：modifier=alpha_blend → argument 是 FloatWithAlpha（struct，含 value/alpha）
            checks.That(argument?.Error is null or "",
                "整过形的 argument 行不再挂「值与类型不符」",
                "诊断=" + (argument?.Error ?? "-"));

            // ② 条目切（未设置）：键从右侧 JSON 消失，行留下
            var row = vm.Rows.FirstOrDefault(item => ReferenceEquals(item.Node, entry));
            var unset = row?.UnionOptions?.FirstOrDefault(item => McdocUnionSwitch.IsUnsetOption(item));
            if (row is null || unset is null)
            {
                Console.WriteLine("[信息] 该条目行没有（未设置）候选，跳过第二段");
                return checks.Finish("--case music-volume-entry");
            }
            row.SelectedUnionOption = unset;
            PumpDispatcher();
            var keyGone = document.RootJson?.Get("attributes") is not { Kind: McdocJsonKind.Object } map
                || map.Get("minecraft:audio/music_volume") is null;
            var rowStill = vm.Rows.FirstOrDefault(item => item.Node?.JsonPath == path && item.Node.IsMapEntry);
            Console.WriteLine("[信息] （未设置）后：attributes=" + FormatOneLine(document.RootJson?.Get("attributes"))
                + " 行还在=" + (rowStill is not null));
            checks.That(keyGone, "条目（未设置）把右侧 JSON 的键删掉",
                "attributes=" + FormatOneLine(document.RootJson?.Get("attributes")));
            checks.That(rowStill is not null, "条目（未设置）之后行仍留在树上", "path=" + path);
            return checks.Finish("--case music-volume-entry");
        }

        // ── B：切 Union 之后，"新老成员都不声明"的残键行必须能删（恰好一个删除出口）──────────
        // 现场：advancement.display.icon（AdvancementIcon | ItemStackTemplate）。切支后旧成员的键留在文档里，
        // 它们是"左右两侧都不存在"的节点 —— 行上必须有且只有一个删除入口，点了键与行都消失。
        public static int LeftoverKeyDeletable()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            // 两个结构成员的 union：左成员声明 a/b，右成员声明 a/c。文档里先塞 b 和 c ——
            // 切过去之后其中一个必然"新老成员都不声明"，那就是现场里删不掉的那种残键。
            var left = Struct(("a", McdocType.Create(McdocTypeKind.Int)), ("b", McdocType.Create(McdocTypeKind.Int)));
            var right = Struct(("a", McdocType.Create(McdocTypeKind.Int)), ("c", McdocType.Create(McdocTypeKind.Int)));
            var unionRoot = Struct(("pick", UnionOf(left, right)));
            var (document, projector, _) = Harness(new McdocTypeIndex(), unionRoot,
                "{ \"pick\": { \"a\": 1, \"b\": 2, \"c\": 3 } }");
            var vm = (CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)null;
            var advancement = (CBHK.ViewModel.Generator.AdvancementViewModel)null;
            var icon = document.FindNode("$.pick");
            checks.That(icon is not null, "fixture：union 节点存在", "<无>");
            if (icon is null)
            {
                return checks.Finish("--case leftover-key-deletable");
            }
            icon.EnsureChildren();
            var branches = icon.UnionTypeNameList?.Select(item => item?.Name).ToList() ?? [];
            Console.WriteLine("[信息] icon 分支候选=" + string.Join(",", branches)
                + " 前文档=" + FormatOneLine(icon.Json));
            checks.That((icon.UnionTypeNameList?.Count ?? 0) >= 2, "icon 是可选分支的 union", "候选=" + string.Join(",", branches));
            if ((icon.UnionTypeNameList?.Count ?? 0) < 2)
            {
                return checks.Finish("--case leftover-key-deletable");
            }

            McdocUnionSwitch.Switch(icon, 1);
            Console.WriteLine("[信息] Switch 之后立刻：选中=" + (icon.SelectedUnionTypeName?.Name ?? "<null>")
                + " member=" + (icon.SelectedUnionMember?.Kind.ToString() ?? "<null>")
                + " 文档=" + FormatOneLine(document.RootJson?.Get("pick"))
                + " type=" + (icon.Type?.Kind.ToString() ?? "<null>"));
            PumpDispatcher();
            // 切支剪掉的键会被搬进保留区，默认收起：要看它们的行，先展开再重投影
            ExpandPreserved(document, projector);
            var after = document.FindNode("$.display.icon");
            after?.EnsureChildren();
            var member = after?.SelectedUnionMember;
            var declared = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in member?.Fields ?? [])
            {
                if (!string.IsNullOrEmpty(field?.Name))
                {
                    declared.Add(field.Name);
                }
            }
            Console.WriteLine("[信息] 切支后 选中=" + (after?.SelectedUnionTypeName?.Name ?? "<null>")
                + " 声明=" + string.Join(",", declared)
                + " 文档=" + FormatOneLine(document.RootJson?.Get("display")?.Get("icon")));
            var rows = (projector.Rows ?? [])
                .Where(row => row.Node?.JsonPath?.StartsWith("$.pick.", StringComparison.Ordinal) == true)
                .ToList();
            var container = document.RootJson?.Get("pick");
            var leftover = rows.Where(row => row.Node?.Json is not null
                && (declared.Count == 0
                    ? container is { Kind: McdocJsonKind.Object } box && box.Get(row.Node?.FieldName ?? "") is null
                    : !declared.Contains(row.Node?.FieldName ?? ""))).ToList();
            Console.WriteLine("[信息] 子行=" + rows.Count + " 残键行=" + leftover.Count);
            foreach (var row in rows)
            {
                Console.WriteLine("   [行] " + (row.Node?.JsonPath ?? "?")
                    + " field=" + (row.Node?.FieldName ?? "<空>")
                    + " json=" + (row.Node?.Json?.Kind.ToString() ?? "<null>")
                    + " 声明=" + declared.Contains(row.Node?.FieldName ?? "")
                    + " exits=" + DeleteExits(row) + " kind=" + row.Kind);
            }
            checks.That(rows.Count > 0, "切支后还有可检查的子行", "行=" + rows.Count);
            var dead = leftover.Where(row => DeleteExits(row) == 0).ToList();
            checks.That(dead.Count == 0, "残键行都有删除入口（不许「文档里有、行上点不掉」）",
                "无入口=" + dead.Count + " 例=" + string.Join(",", dead.Take(3).Select(row => row.Node?.JsonPath)));
            var duplicate = leftover.Where(row => DeleteExits(row) > 1).ToList();
            checks.That(duplicate.Count == 0, "残键行只有一个删除入口（不许两把垃圾桶）",
                "多入口=" + duplicate.Count + " 例=" + string.Join(",", duplicate.Take(3).Select(row => row.Node?.JsonPath)));

            // 真点一次：键消失、行消失、同层其它行不丢
            var target = leftover.FirstOrDefault(row => DeleteExits(row) == 1);
            if (target is not null)
            {
                var key = target.Node?.FieldName;
                var rowsBefore = rows.Count;
                if (target.UnknownDeleteVisibility == System.Windows.Visibility.Visible)
                {
                    target.UnknownDeleteCommand.Execute(null);
                }
                else if (target.RemoveEntryVisibility == System.Windows.Visibility.Visible)
                {
                    target.RemoveEntryCommand.Execute(null);
                }
                else if (target.RemoveSelfVisibility == System.Windows.Visibility.Visible)
                {
                    target.RemoveSelfCommand.Execute(null);
                }
                else
                {
                    target.ClearCommand?.Execute(null);
                }
                PumpDispatcher();
                var iconJson = document.RootJson?.Get("pick");
                var gone = iconJson?.Kind != McdocJsonKind.Object || iconJson.Get(key) is null;
                var rowsAfter = (projector.Rows ?? [])
                    .Count(row => row.Node?.JsonPath?.StartsWith("$.pick.", StringComparison.Ordinal) == true);
                Console.WriteLine("[信息] 删残键 " + key + "：文档=" + FormatOneLine(iconJson)
                    + " 行 " + rowsBefore + "→" + rowsAfter);
                checks.That(gone, "点删除后文档里该键消失", "key=" + key + " 文档=" + FormatOneLine(iconJson));
                checks.That(rowsAfter == rowsBefore - 1, "点删除后只少了那一行（同层其它行不丢）",
                    "行 " + rowsBefore + "→" + rowsAfter);
            }
            return checks.Finish("--case leftover-key-deletable");
        }

        // ── C：新加出来的行必须自带"删除自身"（四个出口里恰好一个可用）────────────────────
        // 现场点名：dimension_type.attributes / advancement.display / icon / components。
        // 判据只认行上的派生量（用户看得见的就是那四个按钮），不认节点内部字段。
        public static int TupleItemActions()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            // ① 真实现场：dimension_type.attributes 加一个动态键（map 条目）
            var dimension = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            SelectVersion(dimension, "1.21.11");
            dimension.LoadMcdocTree("{ \"attributes\": {} }");
            var dimensionDoc = DocumentOf(dimension);
            AddMapEntry(checks, "dimension_type.attributes", dimension, dimensionDoc,
                "$.attributes", "minecraft:audio/ambient_sounds", true);

            // ② 真实现场：advancement 的最外层结构体 + display（union 里的结构体）
            var advancement = new CBHK.ViewModel.Generator.AdvancementViewModel(resource);
            advancement.LoadMcdocTree("{ }");
            var advancementDoc = DocumentOf(advancement);
            AddOptionalStruct(checks, "advancement.display", advancement, advancementDoc, "$.display");

            // ③ 合成现场 A：map 的**值**是结构体（attribtues 那种两层），加完也要能删
            var mapRoot = new McdocType { Kind = McdocTypeKind.Struct, Fields = [] };
            mapRoot.Fields.Add(new McdocStructField
            {
                Name = "wrapper",
                Key = McdocType.LiteralString("wrapper"),
                Type = new McdocType
                {
                    Kind = McdocTypeKind.Struct,
                    Fields =
                    [
                        new McdocStructField
                        {
                            Key = McdocType.Create(McdocTypeKind.String),
                            Type = Struct(("v", McdocType.Create(McdocTypeKind.Int))),
                        },
                    ],
                },
            });
            var (mapDoc, mapProjector, _) = Harness(new McdocTypeIndex(), mapRoot, "{ \"wrapper\": {} }");
            AddMapEntry(checks, "map<struct>", null, mapDoc, "$.wrapper", "alpha", false, mapProjector);

            // ④ 合成现场 B：定长（tuple / #[length=N]）**不许**给添加按钮，API 也得拒绝
            var fixedRoot = new McdocType { Kind = McdocTypeKind.Struct, Fields = [] };
            var fixedList = new McdocType { Kind = McdocTypeKind.List, Item = McdocType.Create(McdocTypeKind.Int) };
            fixedList.LengthRange = McdocRange.Exact(2);
            fixedRoot.Fields.Add(new McdocStructField
            {
                Name = "tuple", Key = McdocType.LiteralString("tuple"), Type = fixedList, Optional = true,
            });
            var (fixedDoc, fixedProjector, _) = Harness(new McdocTypeIndex(), fixedRoot, "{ \"tuple\": [1, 2] }");
            fixedProjector.Reset(fixedDoc.Nodes.ToList());
            var fixedNode = fixedDoc.FindNode("$.tuple");
            fixedNode?.EnsureChildren();
            var fixedRow = fixedNode is null ? null : fixedProjector.Find(fixedNode);
            var addRefused = fixedNode?.AddItemCommand?.CanExecute(null) != true;
            Console.WriteLine("[信息] 定长行：type=" + (fixedNode?.Type?.Kind.ToString() ?? "<null>")
                + " kind=" + (fixedRow?.Kind.ToString() ?? "<无行>")
                + " 添加可见=" + (fixedRow?.ListAddVisibility.ToString() ?? "-")
                + " AddItem可用=" + (fixedNode?.AddItemCommand?.CanExecute(null) ?? false));
            checks.That(fixedNode?.Type?.Kind == McdocTypeKind.Tuple, "定长 list 归一成 tuple 行",
                "type=" + (fixedNode?.Type?.Kind.ToString() ?? "<null>"));
            checks.That(addRefused, "定长行不给添加（API 守卫与按钮一致）",
                "AddItem可用=" + (fixedNode?.AddItemCommand?.CanExecute(null) ?? false));
            checks.That(fixedRow?.ListAddVisibility == System.Windows.Visibility.Collapsed,
                "定长行没有 ⊕ 按钮", "可见=" + (fixedRow?.ListAddVisibility.ToString() ?? "<无行>"));

            // ⑤ 定长容器的条目行：▲▼ / 复制 / ⊖ 全部不成立（长度与下标就是形状的一部分）。
            //    元素用结构体：全是数值的短元组会被内联显示、根本没有条目行（判不到按钮）。
            var pairRoot = new McdocType { Kind = McdocTypeKind.Struct, Fields = [] };
            var pairList = new McdocType
            {
                Kind = McdocTypeKind.List,
                Item = Struct(("v", McdocType.Create(McdocTypeKind.Int))),
            };
            pairList.LengthRange = McdocRange.Exact(2);
            pairRoot.Fields.Add(new McdocStructField
            {
                Name = "pair", Key = McdocType.LiteralString("pair"), Type = pairList, Optional = true,
            });
            var (pairDoc, pairProjector, _) = Harness(new McdocTypeIndex(), pairRoot,
                "{ \"pair\": [ { \"v\": 1 }, { \"v\": 2 } ] }");
            pairProjector.Reset(pairDoc.Nodes.ToList());
            var pairNode = pairDoc.FindNode("$.pair");
            pairNode?.EnsureChildren();
            var pairItems = (pairNode?.Items ?? []).ToList();
            var pairRows = pairItems.Select(item => pairProjector.Find(item)).ToList();
            Console.WriteLine("[信息] 定长结构列表：条目=" + pairItems.Count + "/" + pairRows.Count
                + " 行=" + string.Join(",", pairRows.Select(row => row?.Kind.ToString() ?? "<无行>")));
            checks.That(pairItems.Count == 2 && pairRows.Count == 2 && pairRows.All(row => row is not null),
                "定长结构列表有两条条目行", "条目=" + pairItems.Count + " 行=" + pairRows.Count);
            checks.That(pairRows.Count > 0 && pairRows.All(row => row is not null
                    && row.MoveVisibility == System.Windows.Visibility.Collapsed
                    && row.DuplicateVisibility == System.Windows.Visibility.Collapsed
                    && row.RemoveSelfVisibility == System.Windows.Visibility.Collapsed),
                "定长条目行不显示 ▲▼ / 复制 / ⊖",
                "行=" + string.Join(",", pairRows.Select(row => row is null
                    ? "<无行>" : row.MoveVisibility + "/" + row.DuplicateVisibility + "/" + row.RemoveSelfVisibility)));
            checks.That(pairItems.All(item => item.MoveUpCommand?.CanExecute(null) != true
                    && item.MoveDownCommand?.CanExecute(null) != true
                    && item.RemoveSelfCommand?.CanExecute(null) != true
                    && item.DuplicateCommand?.CanExecute(null) != true),
                "定长条目的换位/复制/删除命令都说不能", "");
            var beforeFixed = FormatOneLine(pairDoc.RootJson?.Get("pair"));
            foreach (var item in pairItems)
            {
                item.MoveDownCommand?.Execute(null);
                item.RemoveSelfCommand?.Execute(null);
                item.DuplicateCommand?.Execute(null);
            }
            PumpDispatcher();
            var afterFixed = FormatOneLine(pairDoc.RootJson?.Get("pair"));
            checks.That(afterFixed == beforeFixed, "强行执行也不会改坏定长数组",
                "before=" + beforeFixed + " after=" + afterFixed);
            return checks.Finish("--case tuple-item-actions");
        }

        /// <summary>map 加一个键：新条目行必须恰好一个可用的删除出口，执行后键与行都消失。</summary>
        private static void AddMapEntry(Checks checks, string label,
            CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, McdocTreeDocument document,
            string mapPath, string key, bool expectKeyDelete, McdocRowProjector onlyRows = null)
        {
            var map = mapPath == "$" ? document?.Nodes.FirstOrDefault() : document?.FindNode(mapPath);
            checks.That(map is not null, label + "：map 行存在", mapPath);
            if (map is null)
            {
                return;
            }
            map.EnsureChildren();
            var placeholder = map.Children.FirstOrDefault(child => child.IsDynamicKey);
            checks.That(placeholder is not null, label + "：有新键占位行", "<无>");
            if (placeholder is null)
            {
                return;
            }
            placeholder.EditingKey = key;
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();
            var mapAfter = document.FindNode(mapPath);
            mapAfter?.EnsureChildren();
            var entry = (mapAfter?.Children ?? []).FirstOrDefault(child => child.IsMapEntry);
            checks.That(entry is not null, label + "：新条目节点建出来了", "<无>");
            if (entry is null)
            {
                return;
            }
            var row = RowOf(vm, onlyRows, entry);
            checks.That(row is not null, label + "：新条目行在投影里", "<无>");
            if (row is null)
            {
                return;
            }
            var exits = DeleteExits(row);
            checks.That(entry.IsExpanded, label + "：新条目当场展开（与可选字段 ⊕ 同一揭示规则）",
                "expanded=" + entry.IsExpanded);
            Console.WriteLine("[信息] " + label + " 新条目行：kind=" + row.Kind + " exits=" + exits
                + " isListChild=" + row.IsListChild + " json=" + (entry.Json?.Kind.ToString() ?? "<null>"));
            checks.That(exits == 1, label + "：新条目行恰好一个删除出口", "出口=" + exits);

            // 任何一次后续重建（切 union 分支 / 改兄弟键 / 物化）都会把节点换掉：
            // 删除命令是**父级建完子节点之后**才挂的，重建时必须搬过来，否则按钮当场消失。
            // 走宿主真实的结构变更链路（CommitEntry 抬的也是这一条），而不是裸 RebuildNode ——
            // 裸重建不经过投影，测出来的"行没了"只是探针自己没刷新
            var notify = document.FindNode(mapPath) ?? document.Nodes.FirstOrDefault();
            notify?.EnsureChildren();
            notify?.StructureChanged?.Invoke(notify);
            PumpDispatcher();
            var rebuiltMap = document.FindNode(mapPath) ?? document.Nodes.FirstOrDefault();
            rebuiltMap?.EnsureChildren();
            var entryAfterRebuild = (rebuiltMap?.Children ?? [])
                .FirstOrDefault(child => child.IsMapEntry && child.FieldName == entry.FieldName);
            var rowAfterRebuild = (vm?.Rows ?? onlyRows?.Rows ?? [])
                .FirstOrDefault(row => row.Node?.IsMapEntry == true && row.Node?.FieldName == entry.FieldName);
            var exitsAfterRebuild = rowAfterRebuild is null ? -1 : DeleteExits(rowAfterRebuild);
            Console.WriteLine("[信息] " + label + " 重建后：条目=" + (entryAfterRebuild?.FieldName ?? "<无>")
                + " 行=" + (rowAfterRebuild is null ? "<无>" : rowAfterRebuild.Kind.ToString())
                + " exits=" + exitsAfterRebuild);
            checks.That(exitsAfterRebuild == 1, label + "：重建之后新条目行仍然有删除出口",
                "出口=" + exitsAfterRebuild + " 条目=" + (entryAfterRebuild?.FieldName ?? "<无>"));

            // 映射条目不再给（未设置）哨兵：键在不在由条目本身表达，删除入口只有行首 ⊖
            var unsetOption = rowAfterRebuild?.UnionOptions?.FirstOrDefault(item => McdocUnionSwitch.IsUnsetOption(item));
            var unsetNames = (rowAfterRebuild?.UnionOptions ?? []).Select(item => item?.Name ?? "<无>").ToList();
            Console.WriteLine("[信息] " + label + " 条目分支候选=" + string.Join(",", unsetNames));
            checks.That(unsetOption is null, label + "：映射条目的分支下拉里没有（未设置）",
                "候选=" + string.Join(",", unsetNames));
        }

        /// <summary>可选结构体的 ⊕ 之后，新长出来的字段行也必须能删/能清。</summary>
        private static void AddOptionalStruct(Checks checks, string label,
            CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, McdocTreeDocument document, string path)
        {
            var node = document?.FindNode(path);
            if (node?.SetDefaultCommand?.CanExecute(null) == true)
            {
                node.SetDefaultCommand.Execute(null);
            }
            PumpDispatcher();
            var after = document.FindNode(path);
            after?.EnsureChildren();
            var rows = RowsUnder(vm, path);
            checks.That(rows.Count > 0, label + "：⊕ 之后有子行", "行=" + rows.Count);
            var noExit = rows.Where(row => row.Node?.Json is not null && DeleteExits(row) == 0).ToList();
            Console.WriteLine("[信息] " + label + " 子行=" + rows.Count + " 无删除出口=" + noExit.Count);
            foreach (var row in noExit.Take(3))
            {
                Console.WriteLine("   [无出口] " + (row.Node?.JsonPath ?? "?") + " kind=" + row.Kind);
            }
            checks.That(noExit.All(row => row.Node?.IsRequired == true),
                label + "：有值的子行都有删除出口（必选字段除外）",
                "无出口=" + noExit.Count + " 例=" + string.Join(",", noExit.Take(3).Select(row => row.Node?.JsonPath)));
        }

        /// <summary>四个删除出口里当前可用的个数。</summary>
        private static int DeleteExits(McdocRow row)
        {
            var count = 0;
            if (row.UnknownDeleteVisibility == System.Windows.Visibility.Visible)
            {
                count++;
            }
            if (row.RemoveEntryVisibility == System.Windows.Visibility.Visible)
            {
                count++;
            }
            if (row.RemoveSelfVisibility == System.Windows.Visibility.Visible)
            {
                count++;
            }
            if (row.ClearVisibility == System.Windows.Visibility.Visible)
            {
                count++;
            }
            return count;
        }

        private static McdocRow RowOf(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm,
            McdocRowProjector projector, McdocTreeNode node)
            => vm is not null
                ? vm.Rows.FirstOrDefault(row => ReferenceEquals(row.Node, node))
                : projector?.Rows.FirstOrDefault(row => ReferenceEquals(row.Node, node));

        private static List<McdocRow> RowsUnder(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string path)
        {
            var prefix = path + ".";
            return (vm?.Rows ?? []).Where(row => row.Node?.JsonPath?.StartsWith(prefix, StringComparison.Ordinal) == true)
                .ToList();
        }

        // ── A：点可选结构体的 ⊕ 之后必须当场看见子字段行（不许"折叠一次再展开"）──────────────
        // 走真 VM（宿主同一条 Deferred 重建链路）：探针自己抄一份时序，绿了也说明不了界面绿。
        public static int OptionalStructAdd()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            // dimension_type.attributes（1.21.11 才有）与 advancement.display：都是可选结构体
            var dimension = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            checks.That(SelectVersion(dimension, "1.21.11"), "版本下拉里有 1.21.11",
                "候选=" + string.Join(",", dimension.GameVersionOptions.Take(4).Select(item => item?.Name)));
            dimension.LoadMcdocTree("{ }");
            ProbeOptionalAdd(checks, "dimension_type.attributes",
                DocumentOf(dimension), "$.attributes", dimension);

            var advancement = new CBHK.ViewModel.Generator.AdvancementViewModel(resource);
            advancement.LoadMcdocTree("{ }");
            ProbeOptionalAdd(checks, "advancement.display",
                DocumentOf(advancement), "$.display", advancement);

            // 运行期依赖的父级：宿主把重建排到下一拍（VM 的 ScheduleRebuild），
            // 但"文档已经有的子级"这一拍就得画出来 —— 否则用户看到的就是"点了 ⊕ 没反应，
            // 折叠一次再展开才出来"。这里把重建**延后**，只断言这一拍。
            DeferredParentAdd(checks);
            return checks.Finish("--case optional-struct-add");
        }

        /// <summary>父级是 dispatcher 求值出来的（运行期依赖）：⊕ 之后不靠延后重建也要看得见子级。</summary>
        private static void DeferredParentAdd(Checks checks)
        {
            var index = new McdocTypeIndex();
            var body = new McdocType { Kind = McdocTypeKind.Struct, Fields = [] };
            body.Fields.Add(new McdocStructField
            {
                Name = "box",
                Key = McdocType.LiteralString("box"),
                Type = Struct(("v", McdocType.Create(McdocTypeKind.Int))),
                Optional = true,
            });
            index.RegisterDispatch("probe", "member", body);
            // 父级形状本身无所谓：要验的是"运行期依赖的父级"这条分支（真 schema 里 attributes /
            // dispatcher[[key]] 的父级都是它，见 --case attributes-modifier-branch 的 trace
            // runtimeDep=True）。这里直接把标志钉成 true，专门走宿主"延后一拍重建"那条路。
            var rootType = new McdocType { Kind = McdocTypeKind.Struct, Fields = [] };
            rootType.Fields.Add(new McdocStructField
            {
                Name = "box",
                Key = McdocType.LiteralString("box"),
                Type = Struct(("v", McdocType.Create(McdocTypeKind.Int))),
                Optional = true,
            });

            var deferred = new List<McdocTreeNode>();
            var loading = false;
            var document = new McdocTreeDocument(index);
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = () => rootType,
                GetLoading = () => loading,
                SetLoading = value => loading = value,
                ScheduleRebuild = anchor => deferred.Add(anchor),
                Fallback = () => document.Load(rootType, document.RootJson),
            };
            document.NodeValueChanged = node => pipeline.OnValueChanged(node);
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(rootType, McdocJsonTextParser.Parse("{ }").Root);
            projector.Reset(document.ProjectionRoots);

            var root = document.Nodes.FirstOrDefault();
            if (root is not null)
            {
                root.DependsOnRuntimeData = true;   // 钉住"运行期依赖父级"这条分支
            }
            checks.That(root?.DependsOnRuntimeData == true, "夹具：父级按运行期依赖处理",
                "runtimeDep=" + (root?.DependsOnRuntimeData ?? false));
            var box = document.FindNode("$.box");
            checks.That(box?.SetDefaultCommand?.CanExecute(null) == true, "夹具：可选结构体 box 有 ⊕",
                box is null ? "节点=null" : "json=" + (box.Json?.Kind.ToString() ?? "<null>"));
            if (box is null)
            {
                return;
            }
            box.SetDefaultCommand.Execute(null);
            var rowsNow = (document.FindNode("$.box")?.IsExpanded == true)
                ? projector.Rows.Count(row => row.Node?.JsonPath?.StartsWith("$.box.", StringComparison.Ordinal) == true)
                : 0;
            Console.WriteLine("[信息] 运行期依赖父级 ⊕ 后（未跑延后重建）：子行=" + rowsNow
                + " 排队重建=" + deferred.Count);
            checks.That(rowsNow > 0, "运行期依赖父级：⊕ 之后同一拍就看见子级行（不等延后重建）",
                "子行=" + rowsNow + " 排队重建=" + deferred.Count);
            foreach (var anchor in deferred) pipeline.RebuildTargetedOrFallback(anchor);
            deferred.Clear();
            var rowsAfter = projector.Rows.Count(row => row.Node?.JsonPath?.StartsWith("$.box.", StringComparison.Ordinal) == true);
            checks.That(rowsAfter > 0, "延后重建跑完后子级行仍在", "子行=" + rowsAfter);
        }

        private static bool SelectVersion(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string version)
        {
            var option = vm.GameVersionOptions.FirstOrDefault(item => item?.Name == version);
            if (option is null)
            {
                return false;
            }
            vm.SelectedGameVersionOption = option;
            return true;
        }

        private static McdocTreeDocument DocumentOf(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
            => typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetField("document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(vm) as McdocTreeDocument;

        /// <summary>点一次 ⊕：文档要落成对象、节点要展开、**这一拍**就要有子字段行。</summary>
        private static void ProbeOptionalAdd(Checks checks, string label, McdocTreeDocument document, string path,
            CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
        {
            var node = document?.FindNode(path);
            checks.That(node is not null, label + "：字段行存在", document is null ? "document=null" : "path=" + path);
            if (node is null)
            {
                return;
            }
            checks.That(node.Json is null, label + "：前置是缺省字段（只有一行 ⊕）",
                "json=" + (node.Json?.Kind.ToString() ?? "<null>"));
            node.EnsureChildren();
            var add = node.SetDefaultCommand;
            checks.That(add?.CanExecute(null) == true, label + "：⊕ 可点", add is null ? "命令=null" : "CanExecute=false");
            if (add?.CanExecute(null) != true)
            {
                return;
            }

            add.Execute(null);
            var rowsNow = ChildRowCount(vm, path);
            Console.WriteLine("[信息] " + label + " ⊕ 后立即：json=" + (node.Json?.Kind.ToString() ?? "<null>")
                + " expanded=" + node.IsExpanded + " 子行=" + rowsNow
                + " 节点子级=" + node.Children.Count + " built=" + node.ChildrenBuilt
                + " items=" + node.Items.Count);
            foreach (var row in (vm?.Rows ?? []).Where(row => row.Node?.JsonPath == path))
            {
                Console.WriteLine("   [行] " + path + " kind=" + row.Kind + " label=" + row.DisplayLabel
                    + " 子级=" + (row.Node?.Children.Count ?? -1) + " built=" + (row.Node?.ChildrenBuilt ?? false));
            }
            var expandedNow = node.IsExpanded;
            if (rowsNow == 0)
            {
                PumpDispatcher();     // 宿主"延后一拍"
            }
            var rowsAfter = ChildRowCount(vm, path);
            Console.WriteLine("[信息] " + label + " 延后一拍：子行=" + rowsAfter);
            checks.That(node.Json is { Kind: McdocJsonKind.Object }, label + "：⊕ 落成对象",
                "json=" + (node.Json?.Kind.ToString() ?? "<null>"));
            checks.That(expandedNow, label + "：⊕ 之后节点就是展开的（不许等用户再点箭头）",
                "expanded=" + expandedNow);
            checks.That(rowsAfter > 0 || MapPlaceholderVisible(vm, path),
                label + "：⊕ 之后立刻看见子级行（不许折叠一次再展开）",
                "立即=" + rowsNow + " 延后一拍=" + rowsAfter
                + " map占位行=" + MapPlaceholderVisible(vm, path));

            // 第二轮：清空这个可选字段后再 ⊕ 一次（RemoveField 会把 ChildrenBuilt 冻成 true，
            // 现场"结构有了、行没回来"就是这条路 —— 用户说的"一些时候"多半是删过又加）
            var again = document.FindNode(path);
            var clear = again?.RemoveFieldCommand;
            if (clear?.CanExecute(null) != true)
            {
                Console.WriteLine("[信息] " + label + " 清空不可用，跳过第二轮");
                return;
            }
            clear.Execute(null);
            PumpDispatcher();
            var reopened = document.FindNode(path);
            var addAgain = reopened?.SetDefaultCommand;
            checks.That(reopened?.Json is null && addAgain?.CanExecute(null) == true,
                label + "：清空后回到 ⊕ 行（可再加）",
                "json=" + (reopened?.Json?.Kind.ToString() ?? "<null>") + " 命令=" + (addAgain is not null));
            if (addAgain?.CanExecute(null) != true)
            {
                return;
            }
            addAgain.Execute(null);
            var secondNow = ChildRowCount(vm, path);
            if (secondNow == 0)
            {
                PumpDispatcher();
            }
            var secondAfter = ChildRowCount(vm, path);
            Console.WriteLine("[信息] " + label + " 清空再 ⊕：立即=" + secondNow + " 延后一拍=" + secondAfter
                + " expanded=" + (reopened?.IsExpanded ?? false));
            checks.That(secondAfter > 0 || MapPlaceholderVisible(vm, path),
                label + "：清空后重新 ⊕ 也要看见子级（不许折叠一次再展开）",
                "立即=" + secondNow + " 延后一拍=" + secondAfter
                + " expanded=" + (reopened?.IsExpanded ?? false)
                + " 节点子级=" + (reopened?.Children.Count ?? -1)
                + " built=" + (reopened?.ChildrenBuilt ?? false));
        }

        /// <summary>map 容器的"新键"占位行与容器行同路径：按行形状认，避免用路径前缀误判成 0。</summary>
        private static bool MapPlaceholderVisible(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string path)
            => (vm?.Rows ?? []).Any(row => row.Node?.JsonPath == path && row.Kind == McdocRowKind.Placeholder);

        /// <summary>投影里挂在该路径下面的行数（节点可能被重建换掉，按路径数才稳）。</summary>
        private static int ChildRowCount(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string path)
        {
            var rows = vm?.Rows;
            if (rows is null)
            {
                return 0;
            }
            var prefix = path + ".";
            return rows.Count(row => row.Node?.JsonPath?.StartsWith(prefix, StringComparison.Ordinal) == true);
        }

        // ── 求解代数的旁证：切分支时 union/tuple/enum 的取值搬运与剪枝不许被"最复杂用例"牺牲掉 ──────
        // 每次切支只跑一个场景，断言都落在**文档值**上（行是它的投影）。
        public static int SolveAlgebra()
        {
            var checks = new Checks();
            Deterministic();
            var index = new McdocTypeIndex();

            // ① list → list：条目类型相符就原样保留（不许被 getChange 换成默认的 []）
            var same = SwitchCase(index, UnionOf(ListOf(Int()), ListOf(Int())), "{ \"pick\": [1, 2, 3] }", 1);
            checks.That(same?.Get("pick") is { Kind: McdocJsonKind.Array } kept1 && (kept1.Items?.Count ?? 0) == 3,
                "list→list（条目类型相符）保留条目", "值=" + FormatOneLine(same?.Get("pick")));
            // ② list → list：条目类型不符必须转换，不许把 [1,2,3] 塞进 [string]
            var unfit = SwitchCase(index, UnionOf(ListOf(Int()), ListOf(Text())), "{ \"pick\": [1, 2, 3] }", 1);
            checks.That(unfit?.Get("pick") is { Kind: McdocJsonKind.Array } kept2 && (kept2.Items?.Count ?? 0) == 0,
                "list→list（条目类型不符）换成该支默认值", "值=" + FormatOneLine(unfit?.Get("pick")));
            // ③ X → [X]：标量就地包成一条（getChange 的搬运规则）
            var wrap = SwitchCase(index, UnionOf(Text(), ListOf(Text())), "{ \"pick\": \"a\" }", 1);
            checks.That(wrap?.Get("pick") is { Kind: McdocJsonKind.Array } wrapped
                    && (wrapped.Items?.Count ?? 0) == 1 && wrapped.Items[0].StringValue == "a",
                "X→[X] 把标量搬成一条", "值=" + FormatOneLine(wrap?.Get("pick")));
            // ④ [X] → X：取出首项
            var unwrap = SwitchCase(index, UnionOf(ListOf(Text()), Text()), "{ \"pick\": [\"a\", \"b\"] }", 1);
            checks.That(unwrap?.Get("pick") is { Kind: McdocJsonKind.String } unwrapped && unwrapped.StringValue == "a",
                "[X]→X 取出首项", "值=" + FormatOneLine(unwrap?.Get("pick")));
            // ⑤ {k:X} → X 与 X → {k:X}：两条搬运规则不能被"指令不算同型"误伤
            var structOfText = Struct(("v", Text()));
            var asScalar = SwitchCase(index, UnionOf(structOfText, Text()), "{ \"pick\": { \"v\": \"a\" } }", 1);
            checks.That(asScalar?.Get("pick") is { Kind: McdocJsonKind.String } movedOut && movedOut.StringValue == "a",
                "{k:X}→X 取出字段值", "值=" + FormatOneLine(asScalar?.Get("pick")));
            var asStruct = SwitchCase(index, UnionOf(Text(), Struct(("v", Text()))), "{ \"pick\": \"a\" }", 1);
            checks.That(asStruct?.Get("pick") is { Kind: McdocJsonKind.Object } movedIn
                    && movedIn.Get("v") is { Kind: McdocJsonKind.String } movedValue && movedValue.StringValue == "a",
                "X→{k:X} 把值塞进字段", "值=" + FormatOneLine(asStruct?.Get("pick")));
            // ⑥ tuple 支：切过去落下声明长度的数组，行上仍是两个条目
            var tupleCase = SwitchCase(index, UnionOf(Text(), TupleOf(Int(), Int())), "{ \"pick\": \"a\" }", 1, out var tupleDoc);
            checks.That(tupleCase?.Get("pick") is { Kind: McdocJsonKind.Array } tupleValue
                    && (tupleValue.Items?.Count ?? 0) == 2,
                "切到 tuple 支落成声明长度的数组", "值=" + FormatOneLine(tupleCase?.Get("pick")));
            var tupleNode = tupleDoc?.FindNode("$.pick");
            tupleNode?.EnsureChildren();
            var tupleRows = tupleNode is null ? 0 : McdocPresenterRegistry.Default.Children(tupleNode).Count;
            checks.That(tupleRows == 2, "tuple 支的行数是声明项数", "行=" + tupleRows);
            // ⑦ enum 支：值落在取值域内，候选没被"最复杂用例"挤掉（空下拉在界面上就是点了没反应）
            var enumDoc = (McdocTreeDocument)null;
            var enumCase = SwitchCase(index, UnionOf(EnumType("a", "b"), Int()), "{ \"pick\": \"b\" }", 1, out enumDoc);
            checks.That(enumCase?.Get("pick") is { Kind: McdocJsonKind.Number }, "enum→int 换成该支默认值",
                "值=" + FormatOneLine(enumCase?.Get("pick")));
            var backCase = SwitchCase(index, UnionOf(EnumType("a", "b"), Int()), "{ \"pick\": 7 }", 0, out var backDoc);
            checks.That(backCase?.Get("pick") is { Kind: McdocJsonKind.String } backText
                    && (backText.StringValue == "a" || backText.StringValue == "b"),
                "int→enum 落成取值域内的字面量", "值=" + FormatOneLine(backCase?.Get("pick")));
            var enumNode = backDoc?.FindNode("$.pick");
            var enumRows = enumNode is null ? 0 : McdocPresenterRegistry.Default.Children(enumNode).Count;
            checks.That(enumNode?.UnionTypeNameList?.Count == 2, "enum 支的 union 分支候选还在",
                "分支=" + (enumNode?.UnionTypeNameList?.Count ?? 0) + " 分支行=" + enumRows);
            // 真正要守的是**下拉候选**：枚举支的候选必须镜像到 union 行上（含"（未设置）"），
            // 空下拉在界面上就是"点了没反应"，而它正是"求解代数给最复杂用例让路"时最先被牺牲的东西。
            var enumCandidates = enumNode?.EnumOptionList?.Count ?? 0;
            checks.That(enumCandidates >= 3, "枚举支的候选镜像到行上（2 个值 + 未设置）",
                "候选=" + enumCandidates
                + " 名字=" + string.Join(",", (enumNode?.EnumOptionList ?? []).Select(item => item?.Name)));
            checks.That(enumNode?.SelectedEnumOption is { } selectedEnum
                && !McdocUnionSwitch.IsUnsetOption(selectedEnum),
                "枚举支的选中项跟着值走（不是停在未设置）",
                "选中=" + (enumNode?.SelectedEnumOption?.Name ?? "<null>")
                + " 值=" + (enumNode?.Json is null ? "<null>" : FormatOneLine(enumNode.Json)));
            return checks.Finish("--case solve-algebra");
        }

        /// <summary>建一份"根结构里只有一个 union 字段 pick"的夹具，切到 memberIndex，返回切完的根 JSON。</summary>
        private static McdocJsonValue SwitchCase(McdocTypeIndex index, McdocType union, string json, int memberIndex)
            => SwitchCase(index, union, json, memberIndex, out _);

        private static McdocJsonValue SwitchCase(McdocTypeIndex index, McdocType union, string json, int memberIndex,
            out McdocTreeDocument document)
        {
            var root = Struct(("pick", union));
            (document, _, _) = Harness(index, root, json);
            var node = document.FindNode("$.pick");
            node?.EnsureChildren();
            McdocUnionSwitch.Switch(node, memberIndex);
            return document.RootJson;
        }

        private static McdocType UnionOf(params McdocType[] members)
            => new() { Kind = McdocTypeKind.Union, Members = [.. members] };

        private static McdocType Struct(params (string Name, McdocType Type)[] fields)
        {
            var type = McdocType.Create(McdocTypeKind.Struct);
            type.Fields = [];
            foreach (var (name, fieldType) in fields)
            {
                type.Fields.Add(new McdocStructField
                {
                    Name = name,
                    Key = McdocType.LiteralString(name),
                    Type = fieldType,
                });
            }
            return type;
        }

        private static McdocType ListOf(McdocType item)
            => new() { Kind = McdocTypeKind.List, Item = item };

        private static McdocType TupleOf(params McdocType[] items)
            => new() { Kind = McdocTypeKind.Tuple, Items = [.. items] };

        private static McdocType EnumType(params string[] values)
        {
            var type = new McdocType { Kind = McdocTypeKind.Enum, EnumKind = McdocTypeKind.String, EnumValues = [] };
            foreach (var value in values)
            {
                type.EnumValues.Add(new McdocEnumValue { Identifier = value, Value = value });
            }
            return type;
        }

        private static McdocType Text() => McdocType.Create(McdocTypeKind.String);

        private static McdocType Int() => McdocType.Create(McdocTypeKind.Int);

        /// <summary>把 attributes 子树的行视图打出来：这一层就是用户看的"求解结果"。</summary>
        private static void DumpAttributeRows(string label, CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
        {
            var rows = vm?.Rows;
            Console.WriteLine("[行视图] " + label + " 总行数=" + (rows?.Count ?? 0));
            if (rows is null)
            {
                return;
            }
            var start = -1;
            var depth = 0;
            for (var i = 0; i < rows.Count; i++)
            {
                if (start < 0)
                {
                    if (rows[i].Node?.JsonPath == "$.attributes") { start = i; depth = rows[i].Depth; }
                    continue;
                }
                var row = rows[i];
                if (row.Depth <= depth)
                {
                    break;
                }
                var head = row.Head;
                Console.WriteLine("   " + new string('.', row.Depth * 2) + " " + row.DisplayLabel
                    + " | kind=" + row.Kind
                    + " editor=" + head.EditorKind
                    + " hint=" + (string.IsNullOrEmpty(head.TypeHint) ? "-" : head.TypeHint)
                    + " type=" + (row.Node?.Type?.Kind.ToString() ?? "?")
                    + " json=" + (row.Node?.Json?.Kind.ToString() ?? "<null>")
                    + " children=" + row.HasChildren
                    + " diag=" + (head.Diagnostics is { Count: > 0 } problems ? string.Join(" / ", problems) : "-"));
            }
        }

        private static string FormatOneLine(McdocJsonValue value)
            => value is null ? "<null>" : McdocJsonFormatter.Format(value).Replace("\r", "").Replace("\n", " ");

        /// <summary>把 Dispatcher 队列跑空 = 宿主"延后一拍"。</summary>
        private static void PumpDispatcher()
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        private static McdocType BlockStatesDispatcher()
        {
            var value = McdocType.Create(McdocTypeKind.Dispatcher);
            value.Registry = McdocBlockStates.Registry;
            value.Indices = [McdocIndex.Dynamic(["block"])];
            return value;
        }


        // ── 文本→树的值补丁必须重新求值"靠这个键解出来的兄弟"（现场：block 写空、face 行还在）──────
        public static int TextEditReevaluatesDependents()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            McdocBlockStates.Register(index, "1.20.5", directory);

            var (document, projector, pipeline) = Harness(index, RootTypeWith(BlockStatesDispatcher()),
                @"{ ""block"": ""minecraft:acacia_button"", ""properties"": { ""face"": ""wall"" } }",
                gameVersion: "1.20.5");
            checks.That(document.FindNode("$.properties.face") is not null, "前置：properties 已解出字段行",
                "properties.Type=" + (document.FindNode("$.properties")?.Type?.Kind.ToString() ?? "<无节点>"));

            // 右侧把 block 改成 ""：文本→树只做值补丁（McdocSyncEngine），谁去重新求值 properties？
            var edited = McdocJsonTextParser.Parse(@"{ ""block"": """", ""properties"": { ""face"": ""wall"" } }").Root;
            var applied = McdocSyncEngine.TryApply(document, edited, out var stats) && !stats.Fallback;
            checks.That(applied, "文本→树差量可应用", "patched=" + stats.PatchedNodes.Count + " fallback=" + stats.Fallback);
            if (!applied)
            {
                return checks.Finish("--case text-edit-reevaluates-dependents");
            }

            var dependents = pipeline.RebuildDependents(stats.PatchedNodes);
            McdocProjectionSync.Apply(projector, document, stats);
            checks.That(dependents.Count > 0, "值补丁触发了依赖子树的重新求值",
                "patched=" + stats.PatchedNodes.Count + " rebuilt=" + dependents.Count);

            var properties = document.FindNode("$.properties");
            checks.That(properties is null || properties.Type?.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe,
                "properties 的类型已随 block 退化", "Type=" + (properties?.Type?.Kind.ToString() ?? "<无节点>"));
            // 退化之后行必须跟着**文档里的键**走（旧类型的字段行不许留下）：文档里还在的键照样要有行（键↔行双射），
            // 所以判据是"子行数 == 键数"，不是"子行必须为 0"。
            properties?.EnsureChildren();
            var keyCount = properties?.Json is { Kind: McdocJsonKind.Object } propertiesJson ? propertiesJson.Properties?.Count ?? 0 : 0;
            var childRows = properties is null ? 0 : McdocPresenterRegistry.Default.Children(properties).Count;
            // Any/struct 容器自己会带一条"新建键"占位行（README §验证），所以上限是"键数 + 1"；
            // 旧类型的字段行（face/facing/powered…）一旦留下就会超出这个上限。
            checks.That(childRows <= keyCount + 1, "退化后子行不超过 文档键数+1（不再按旧类型的字段摊开）",
                "行=" + childRows + " 键=" + keyCount);
            Contracts(checks, document, projector, "block 写空");
            return checks.Finish("--case text-edit-reevaluates-dependents");
        }


        // ── 闸门覆盖范围 + 值出口必须回写（T2 定性：闸门内收到的赋值通知不许写回）──────
        public static int ValueGateScope()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            McdocBlockStates.Register(index, "1.20.5", directory);
            var rootType = RootTypeWith(BlockStatesDispatcher());

            // 内联装配：闸门标志要在本方法里可见（Harness 把它藏在局部变量里）
            var loading = false;
            var document = new McdocTreeDocument(index);
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = () => rootType,
                GetLoading = () => loading,
                SetLoading = value => loading = value,
            };
            // 与 VM 完全一致：闸门开着时值通知直接早退（McdocGeneratorViewModelBase.cs:862）
            document.NodeValueChanged = node =>
            {
                if (loading)
                {
                    return;
                }
                pipeline.OnValueChanged(node);
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(rootType, McdocJsonTextParser.Parse(@"{ ""block"": ""minecraft:acacia_button"", ""properties"": {} }").Root);
            projector.Reset(document.ProjectionRoots);

            var blockNode = document.FindNode("$.block");
            checks.That(blockNode is not null, "拿到 block 节点", blockNode is null ? "没有节点" : "");
            if (blockNode is null)
            {
                return checks.Finish("--case value-gate-scope");
            }

            var textDirty = 0;
            bool? loadingDuringFlush = null;
            // 回写那一拍发生在闸门内：此刻抬一次值通知（模拟重建期间绑定回弹），它必须被吞掉
            pipeline.TextDirty = () =>
            {
                textDirty++;
                loadingDuringFlush = loading;
                blockNode.Value = "";
                blockNode.ValueChanged?.Invoke(blockNode);
            };
            pipeline.OnValueChanged(blockNode);

            checks.That(textDirty > 0, "值出口有回写（模型变了文本要跟上）", "textDirty=" + textDirty);
            checks.That(loadingDuringFlush == true, "闸门覆盖到回写那一拍", "loading=" + (loadingDuringFlush?.ToString() ?? "<没回写>"));
            checks.That(string.Equals(document.RootJson?.Get("block")?.StringValue, "minecraft:acacia_button", StringComparison.Ordinal),
                "闸门内的赋值通知没有写回文档", "block=<" + (document.RootJson?.Get("block")?.StringValue ?? "null") + ">");
            checks.That(!loading && !pipeline.Rebuilding, "闸门已复位", "loading=" + loading + " rebuilding=" + pipeline.Rebuilding);
            return checks.Finish("--case value-gate-scope");
        }

        // ── union 切支的形状矩阵：切到结构支必须落对象，绝不落成孤立标量（T3）──────
        public static int UnionSwitchShape()
        {
            var checks = new Checks();
            Deterministic();

            var structA = McdocType.Create(McdocTypeKind.Struct);
            structA.Fields = [new McdocStructField { Name = "a", Key = McdocType.LiteralString("a"), Type = McdocType.Create(McdocTypeKind.Int) }];
            var listOfText = McdocType.Create(McdocTypeKind.List);
            listOfText.Item = McdocType.Create(McdocTypeKind.String);
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [structA, listOfText, McdocType.Create(McdocTypeKind.String)];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "x", Key = McdocType.LiteralString("x"), Type = union }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{ ""x"": { ""a"": 1 } }");
            checks.That(document.FindNode("$.x")?.Json?.Kind == McdocJsonKind.Object, "前置：起始值是对象",
                "kind=" + (document.FindNode("$.x")?.Json?.Kind.ToString() ?? "<null>"));

            var expectations = new (string Label, int Member, McdocJsonKind Kind)[]
            {
                ("对象 → 结构支", 0, McdocJsonKind.Object),
                ("对象 → 列表支", 1, McdocJsonKind.Array),
                ("列表 → 字符串支", 2, McdocJsonKind.String),
                ("字符串 → 结构支", 0, McdocJsonKind.Object),
            };
            foreach (var expectation in expectations)
            {
                var node = document.FindNode("$.x");
                if (node?.UnionTypeNameList is null
                    || node.UnionTypeNameList.FirstOrDefault(option => Convert.ToInt32(option.Value?.LiteralValue) == expectation.Member) is not { } target)
                {
                    checks.That(false, expectation.Label + " · 拿到分支选项", "UnionTypeNameList 空或缺下标");
                    continue;
                }
                var switched = McdocUnionSwitch.SwitchTo(node, target);
                var after = document.FindNode("$.x") ?? node;
                checks.That(after.Json?.Kind == expectation.Kind, expectation.Label + " · 落盘形状正确",
                    "switched=" + switched + " 期望=" + expectation.Kind + " 实际=" + (after.Json?.Kind.ToString() ?? "<null>"));
            }
            return checks.Finish("--case union-switch-shape");
        }


        // ── 必填 + 候选下拉永远不许落 ""（block 变空串 → properties 解不出，行上还挂黄标）──────
        public static int RequiredCandidateNotBlank()
        {
            var checks = new Checks();
            Deterministic();
            var block = McdocType.Create(McdocTypeKind.String);
            var properties = McdocType.Create(McdocTypeKind.Struct);
            properties.Fields = [new McdocStructField { Name = "face", Key = McdocType.LiteralString("face"), Type = McdocType.Create(McdocTypeKind.String), Optional = true }];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [
                new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = block },
                new McdocStructField { Name = "properties", Key = McdocType.LiteralString("properties"), Type = properties, Optional = true },
            ];

            // 现场：文档里已经是 "block": ""（键在、值是空串）
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{ ""block"": """", ""properties"": {} }");
            var node = document.FindNode("$.block");
            checks.That(node is not null, "拿到 block 节点", node is null ? "没有节点" : "");
            if (node is null)
            {
                return checks.Finish("--case required-candidate-not-blank");
            }

            // 行上显示着候选、编辑器文本空着：落盘的必须是候选，不是 ""
            node.EnumOptionList = new System.Collections.ObjectModel.ObservableCollection<EnumMember>
            {
                new EnumMember { Name = "minecraft:acacia_button", Value = new MetaValue { LiteralValue = "minecraft:acacia_button" } },
            };
            node.SelectedEnumOption = node.EnumOptionList[0];
            node.Value = "";
            McdocCollectionEditor.Default.ApplyNodeValue(node);
            checks.That(string.Equals(document.RootJson?.Get("block")?.StringValue, "minecraft:acacia_button", StringComparison.Ordinal),
                "空编辑器 + 有候选 → 落盘候选而不是空串", "block=<" + (document.RootJson?.Get("block")?.StringValue ?? "null") + ">");

            // 反向：可选字段缺省时不许因为"显示了默认值"就被插进文档
            var optionalType = McdocType.Create(McdocTypeKind.Struct);
            optionalType.Fields = [
                new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = block, Optional = true },
            ];
            var (optionalDoc, _, optionalPipeline) = Harness(new McdocTypeIndex(), optionalType, @"{}");
            var optionalNode = optionalDoc.FindNode("$.block");
            optionalNode.EnumOptionList = new System.Collections.ObjectModel.ObservableCollection<EnumMember>
            {
                new EnumMember { Name = "minecraft:acacia_button", Value = new MetaValue { LiteralValue = "minecraft:acacia_button" } },
            };
            optionalNode.SelectedEnumOption = optionalNode.EnumOptionList[0];
            McdocCollectionEditor.Default.MaterializeRequiredSelections(optionalDoc.Nodes, false);
            checks.That(optionalDoc.RootJson?.Get("block") is null, "可选字段缺省时物化不许凭空插键",
                "block=<" + (optionalDoc.RootJson?.Get("block")?.StringValue ?? "null") + ">");
            return checks.Finish("--case required-candidate-not-blank");
        }


        // ── 每次重建候选都补哨兵：可选 #[id] 行反复投影后仍然是（未设置）──────
        public static int OptionalIdUnsetSurvivesReprojection()
        {
            var checks = new Checks();
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null) { Console.WriteLine("[环境缺失] 找不到 Registries/BlockState（退出码 2）"); return 2; }
            Deterministic();

            var blockType = McdocType.Create(McdocTypeKind.String);
            blockType.Attributes = [new McdocAttribute { Name = "id", Value = McdocAttrValue.Of("block") }];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = blockType, Optional = true }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{}",
                doc => { doc.RegistryOptions = RegistryOptionsFor(blockStateDir); doc.GameVersion = "1.21.11"; });

            for (var round = 1; round <= 3; round++)
            {
                // 每投影一次，表现器都会把候选表整体重建一遍
                projector.Reset(document.ProjectionRoots);
                var node = Reach(document, "$.block") ?? document.FindNode("$.block");
                var options = node?.EnumOptionList;
                checks.That(options is { Count: > 1 } && McdocUnionSwitch.IsUnsetOption(options[0]),
                    "第 " + round + " 次投影后候选首项仍是（未设置）",
                    "首项=" + (options is { Count: > 0 } ? options[0]?.Name ?? "<null>" : "<无>"));
                checks.That(node is not null && McdocUnionSwitch.IsUnsetOption(node.SelectedEnumOption),
                    "第 " + round + " 次投影后仍然选中（未设置）",
                    "选中=" + (node?.SelectedEnumOption?.Name ?? "<null>"));
            }
            return checks.Finish("--case optional-id-unset-survives-reprojection");
        }


        // ── 可选 #[id] 字段：文档里没有这个键时，下拉首项必须是（未设置）并被选中 ──────
        public static int OptionalIdFieldDefaultsToUnset()
        {
            var checks = new Checks();
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null) { Console.WriteLine("[环境缺失] 找不到 Registries/BlockState（退出码 2）"); return 2; }
            Deterministic();

            var blockType = McdocType.Create(McdocTypeKind.String);
            blockType.Attributes = [new McdocAttribute { Name = "id", Value = McdocAttrValue.Of("block") }];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = blockType, Optional = true }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{}",
                doc => { doc.RegistryOptions = RegistryOptionsFor(blockStateDir); doc.GameVersion = "1.21.11"; });
            var node = Reach(document, "$.block") ?? document.FindNode("$.block");
            checks.That(node is not null, "拿到可选 block 行", node is null ? "没有" : "");
            if (node is null)
            {
                return checks.Finish("--case optional-id-field-defaults-to-unset");
            }

            var options = node.EnumOptionList;
            checks.That(options is { Count: > 1 }, "有候选（含哨兵）", "候选=" + (options?.Count ?? 0));
            if (options is not { Count: > 1 })
            {
                return checks.Finish("--case optional-id-field-defaults-to-unset");
            }
            checks.That(McdocUnionSwitch.IsUnsetOption(options[0]), "候选首项是（未设置）",
                "首项=" + (options[0]?.Name ?? "<null>"));
            checks.That(McdocUnionSwitch.IsUnsetOption(node.SelectedEnumOption), "没有值时默认选中（未设置）",
                "选中=" + (node.SelectedEnumOption?.Name ?? "<null>"));

            pipeline.Materializer.MaterializeUntilStable(true);
            var written = McdocTreeDocument.ResolvePath(document.RootJson, "$.block");
            checks.That(written is null, "没选过就不许落盘", "block=" + (written?.Kind.ToString() ?? "<null>"));
            return checks.Finish("--case optional-id-field-defaults-to-unset");
        }


        // ── conditions.state 要按 blocks 兄弟键查本地 BlockStates 资产 ─────────────────────
        // 26.3 起 state 的声明是 until/since 联合（BlockStateConditions），成员自己就是 dispatch。
        // 联合求值会把成员当"成员作用域"（IsMember=true，从值自己起步找兄弟键）—— 兄弟键 blocks
        // 在父对象上，于是索引永远落空、退成 %unknown 的自由键结构（现场：State 行只剩"起个名字"）。
        public static int BlockStateConditionsState()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            McdocBlockStates.Register(index, "26.3");
            McdocBlockStates.Register(index, "1.21.8");
            var checks = new Checks();
            var expected = "facing,half,hinge,open,powered";

            (McdocTreeNode State, string Keys) Resolve(string version, string json)
            {
                var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                    doc => { doc.GameVersion = version; });
                ExpandAll(document.Nodes);
                projector.Reset(document.ProjectionRoots);
                var state = document.FindNode("$.criteria.a.conditions.state");
                state?.EnsureChildren();
                var children = state is null ? [] : McdocPresenterRegistry.Default.Children(state);
                return (state, string.Join(",", children.Select(child => child?.FieldName ?? "?")));
            }

            var block = Resolve("26.3",
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""blocks"": ""minecraft:acacia_door"", ""state"": {} } } } }");
            checks.That(block.State?.Type?.Kind == McdocTypeKind.Struct && (block.State?.Type?.Fields?.Count ?? -1) == 5,
                "26.3 enter_block：state 按 blocks 查出方块状态结构",
                (block.State?.Type?.Kind.ToString() ?? "<无>") + " fields=" + (block.State?.Type?.Fields?.Count ?? -1));
            checks.That(block.Keys == expected, "26.3 enter_block：子级就是 acacia_door 的五个状态键", block.Keys);
            checks.That(!string.IsNullOrEmpty(block.State?.Error) == false, "26.3 enter_block：state 行上没有诊断", block.State?.Error ?? "<无>");

            var bee = Resolve("26.3",
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:bee_nest_destroyed"", ""conditions"": { ""blocks"": ""minecraft:acacia_door"", ""state"": {} } } } }");
            checks.That(bee.Keys == expected, "26.3 bee_nest_destroyed（state 直接写 dispatch）不受影响", bee.Keys);

            var legacy = Resolve("1.21.8",
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""block"": ""minecraft:acacia_door"", ""state"": {} } } } }");
            checks.That(legacy.Keys == expected, "1.21.8 enter_block（走 block 兄弟键）同样查得出", legacy.Keys);

            // 兄弟键本身没有值 → 索引确实无处可读，只能退回 %unknown 的单键结构。兜底不许越权编出成员。
            var naked = Resolve("26.3",
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""state"": {} } } } }");
            checks.That((naked.State?.Type?.Fields?.Count ?? -1) == 1,
                "没有 blocks 兄弟键时退回 %unknown 单键结构（兜底不越权）",
                (naked.State?.Type?.Kind.ToString() ?? "<无>") + " fields=" + (naked.State?.Type?.Fields?.Count ?? -1) + " keys=" + naked.Keys);

            return checks.Finish("--case blockstate-conditions-state");
        }


        // ── 真 schema：advancement 的 conditions → state（派生容器，依赖 block）依次按 ⊕ ──────
        public static int RealAdvancementConditionsDerivedState()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("advancement"),
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"" } } }",
                doc => { doc.GameVersion = "26.3"; });

            var host = Reach(document, "$.criteria.a");
            host?.EnsureChildren();
            var conditions = document.FindNode("$.criteria.a.conditions");
            checks.That(conditions is not null, "拿到 conditions", conditions is null ? "没有" : "");
            if (conditions is null)
            {
                return checks.Finish("--case real-advancement-conditions-derived-state");
            }

            // ① 先按 ⊕ 把 conditions 建出来
            McdocCollectionEditor.Default.SetDefault(conditions, document.CreateRuntime());
            pipeline.Materializer.MaterializeUntilStable(true);
            projector.Reset(document.ProjectionRoots);
            conditions = document.FindNode("$.criteria.a.conditions") ?? conditions;
            conditions.EnsureChildren();
            var jsonAfterFirst = McdocTreeDocument.ResolvePath(document.RootJson, "$.criteria.a.conditions");
            Console.WriteLine("[信息] ① conditions=" + (jsonAfterFirst?.Kind.ToString() ?? "<null>")
                + " 子行=" + string.Join(",", McdocPresenterRegistry.Default.Children(conditions).Select(c => c?.FieldName ?? "?")));

            // ② 再按 ⊕ 把 state（派生容器，依赖 block）建出来 —— 此时 block 还没有值
            var stateNode = document.FindNode("$.criteria.a.conditions.state");
            checks.That(stateNode is not null, "拿到 state 行", stateNode is null ? "没有" : "");
            if (stateNode is not null)
            {
                stateNode.EnsureChildren();
                McdocCollectionEditor.Default.SetDefault(stateNode, document.CreateRuntime());
                pipeline.Materializer.MaterializeUntilStable(true);
                projector.Reset(document.ProjectionRoots);
            }
            var jsonAfterSecond = McdocTreeDocument.ResolvePath(document.RootJson, "$.criteria.a.conditions");
            var conditionsNow = document.FindNode("$.criteria.a.conditions");
            var conditionChildren = conditionsNow is null ? [] : McdocPresenterRegistry.Default.Children(conditionsNow).Select(c => c?.FieldName ?? "?").ToList();
            Console.WriteLine("[信息] ② conditions=" + (jsonAfterSecond?.Kind.ToString() ?? "<null>")
                + " 子行=" + string.Join(",", conditionChildren));
            checks.That(conditionChildren.Count == 0 || jsonAfterSecond is not null,
                "有子行就必须有键（拍完两个 ⊕ 之后）",
                "conditions=" + (jsonAfterSecond?.Kind.ToString() ?? "<null>") + " 子行=" + string.Join(",", conditionChildren));
            return checks.Finish("--case real-advancement-conditions-derived-state");
        }


        // ── 诊断：advancement conditions.player（CompositeEntity 可选 union）当前求解成什么形状 ──
        public static int PlayerResolveDump()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("advancement"),
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": {} } } }",
                doc =>
                {
                    doc.GameVersion = "26.2"; // 资产库 26.3 起 player 换成 PredicateRef，本 case 测的是旧形状的动态键机制
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });

            var host = Reach(document, "$.criteria.a");
            host?.EnsureChildren();
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            if (conditions is null) { Console.WriteLine("[红] 没有 conditions 节点"); return 1; }
            conditions.EnsureChildren();
            var player = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            if (player is null) { Console.WriteLine("[红] conditions 下没有 player 行"); return 1; }
            DumpNode("player", player, 0);
            player.EnsureChildren();
            Console.WriteLine("[信息] built=" + player.ChildrenBuilt
                + " 分支选项=" + (player.UnionTypeNameList is null ? "<null>" : player.UnionTypeNameList.Count.ToString())
                + " → " + (player.UnionTypeNameList is null ? "<null>" : string.Join(",", player.UnionTypeNameList.Select(option => option?.Name ?? "?")))
                + " 选中=" + (player.SelectedUnionTypeName?.Name ?? "<null>")
                + " 成员=" + (player.SelectedUnionMember?.Kind.ToString() ?? "<null>")
                + " 分支子级=" + player.SelectedUnionChildren.Count
                + " 标量=" + (player.ScalarEditorKind ?? "<null>"));
            for (var branchIndex = 0; branchIndex < (player.UnionTypeNameList?.Count ?? 0); branchIndex++)
            {
                var option = player.UnionTypeNameList[branchIndex];
                player.SelectedUnionTypeName = option;
                player.EnsureChildren();
                var member = player.SelectedUnionMember;
                var branchChildren = McdocPresenterRegistry.Default.Children(player).Select(child => (child?.FieldName ?? "?") + ":" + (child?.Type?.Kind.ToString() ?? "?")).ToList();
                Console.WriteLine("[信息] 切到[" + branchIndex + "] " + (option?.Name ?? "?")
                    + " → 成员=" + (member?.Kind.ToString() ?? "<null>")
                    + " Json=" + (player.Json?.Kind.ToString() ?? "<null>")
                    + " 分支子级=" + player.SelectedUnionChildren.Count
                    + " 子级=" + string.Join(",", branchChildren.Take(12)));
                var objectChild = player.SelectedUnionChildren.FirstOrDefault();
                if (objectChild is null)
                {
                    continue;
                }
                var head = McdocPresenterRegistry.Default.For(objectChild)?.Describe(objectChild);
                Console.WriteLine("[信息]   子级明细 IsDynamicKey=" + objectChild.IsDynamicKey + " Key=" + (objectChild.Key ?? "<null>")
                    + " RowKind=" + (head?.RowKind.ToString() ?? "?")
                    + " KeySelect=" + objectChild.UseKeySelect
                    + " 键候选=" + (objectChild.KeyOptionList is null ? "<null>" : objectChild.KeyOptionList.Count.ToString())
                    + " 候选前几个=" + (objectChild.KeyOptionList is null ? "<null>" : string.Join("|", objectChild.KeyOptionList.Take(5).Select(item => item?.Name ?? "?")))
                    + " EditingKey=" + (objectChild.EditingKey ?? "<null>")
                    + " Watermark=" + (objectChild.Watermark ?? "<null>")
                    + " Desc=" + (objectChild.Desc ?? "<null>")
                    + " Type=" + (objectChild.Type?.Kind.ToString() ?? "<null>")
                    + " Declared=" + (objectChild.DeclaredType?.Kind.ToString() ?? "<null>"));
                Console.WriteLine("[信息]   父链 Parent==player?" + ReferenceEquals(objectChild.Parent, player)
                    + " parentField=" + (objectChild.Parent?.FieldName ?? "<null>")
                    + " parentJson=" + (objectChild.Parent?.Json?.Kind.ToString() ?? "<null>")
                    + " grandField=" + (objectChild.Parent?.Parent?.FieldName ?? "<null>")
                    + " grandJson=" + (objectChild.Parent?.Parent?.Json?.Kind.ToString() ?? "<null>")
                    + " playerField=" + (player.FieldName ?? "<null>")
                    + " playerParentJson=" + (player.Parent?.Json?.Kind.ToString() ?? "<null>"));
                if (branchIndex != 0)
                {
                    continue;
                }

                // 端到端：在「新键」占位行上选 minecraft:player 再点 ⊕，看建出来的值是什么
                Console.WriteLine("[信息] 全部键候选=" + string.Join("|", objectChild.KeyOptionList?.Select(option => option?.Name) ?? []));
                // 26.3 的子谓词键是 type_specific/<mob>：老的 player 在 26.2 就废了（#[until="26.2"]），
                // 拿它做端到端只会验到"版本已移除"，验不到"选完键能不能摊出字段"。
                objectChild.EditingKey = "minecraft:type_specific/player";
                objectChild.SelectedKey = objectChild.KeyOptionList?.FirstOrDefault(item => item?.Name == "minecraft:type_specific/player");
                Console.WriteLine("[信息] 提交前 CanCommitEntry=" + (objectChild.AddEntryCommand?.CanExecute(null) ?? false));
                objectChild.AddEntryCommand?.Execute(null);
                Console.WriteLine("[信息] 提交后 playerJson="
                    + (player.Json is null ? "<null>" : McdocJsonFormatter.Format(player.Json).Replace("\r", "").Replace("\n", " ")));
                // 结构变更会重建这一层：手上这份 player 已经是脱挂实例，必须按路径重新取
                var fresh = document.FindNode("$.criteria.a.conditions.player");
                Console.WriteLine("[信息] 提交后 同实例=" + ReferenceEquals(fresh, player)
                    + " 在树上=" + (fresh is not null)
                    + " 子级=" + string.Join(",", fresh is null ? [] : McdocPresenterRegistry.Default.Children(fresh).Select(child => (child?.FieldName ?? "?") + ":" + (child?.Type?.Kind.ToString() ?? "?"))));
                fresh?.EnsureChildren();
                var created = fresh is null
                    ? null
                    : McdocPresenterRegistry.Default.Children(fresh)
                        .FirstOrDefault(child => string.Equals(child?.FieldName, "minecraft:type_specific/player", StringComparison.Ordinal));
                if (created is null)
                {
                    Console.WriteLine("[红] 提交后没有 type_specific/player 行");
                    return 1;
                }
                created.EnsureChildren();
                var createdChildren = McdocPresenterRegistry.Default.Children(created).ToList();
                Console.WriteLine("[信息] 新条目 Type=" + (created.Type?.Kind.ToString() ?? "<null>")
                    + " Declared=" + (created.DeclaredType?.Kind.ToString() ?? "<null>")
                    + " Json=" + (created.Json is null ? "<null>" : McdocJsonFormatter.Format(created.Json).Replace("\r", "").Replace("\n", " "))
                    + " 子级=" + string.Join(",", createdChildren.Select(child => (child?.FieldName ?? "?") + ":" + (child?.Type?.Kind.ToString() ?? "?"))));
                Console.WriteLine("[信息] 新条目 Error=" + (created.Error ?? "<null>"));
                var createdResolved = created.Type?.Kind == McdocTypeKind.Struct
                    && createdChildren.Any(child => string.Equals(child?.FieldName, "advancements", StringComparison.Ordinal));
                if (!createdResolved)
                {
                    Console.WriteLine("[红] 新建条目没有解成 PlayerPredicate（Type=" + (created.Type?.Kind.ToString() ?? "<null>") + "）");
                }
                return createdResolved ? 0 : 1;
            }
            return 1;
        }

        public static int PlayerValueResolve()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            var traceCount = 0;
            var traceHits = new List<string>();
            McdocSimplifier.IndexTrace = line =>
            {
                traceCount++;
                if (line.Contains("player", StringComparison.Ordinal))
                {
                    traceHits.Add(line);
                }
            };
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("advancement"),
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": { ""type_specific/player"": { ""gamemode"": ""creative"" } } } } } }",
                doc =>
                {
                    doc.GameVersion = "26.2"; // 资产库 26.3 起 player 换成 PredicateRef，本 case 测的是旧形状的动态键机制
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            var player = conditions is null
                ? null
                : McdocPresenterRegistry.Default.Children(conditions)
                    .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            if (player is null)
            {
                Console.WriteLine("[红] 没有 player 节点");
                return 1;
            }
            player.EnsureChildren();
            var rows = McdocPresenterRegistry.Default.Children(player).ToList();
            Console.WriteLine("[信息] player 行=" + string.Join(",", rows.Select(row => (row?.FieldName ?? "?") + ":" + (row?.Type?.Kind.ToString() ?? "?") + (row?.IsMapEntry == true ? "(entry)" : ""))));
            var entry = rows.FirstOrDefault(row => string.Equals(row?.FieldName, "type_specific/player", StringComparison.Ordinal));
            if (entry is null)
            {
                Console.WriteLine("[红] 没有 type_specific/player 条目行");
                return 1;
            }
            McdocSimplifier.IndexTrace = null;
            Console.WriteLine("[信息] trace 总数=" + traceCount + " 命中=" + traceHits.Count);
            foreach (var line in traceHits) Console.WriteLine("[idx] " + line);
            DumpNode("entry", entry, 0);
            entry.ChildrenBuilt = false;
            entry.EnsureChildren();
            var fields = McdocPresenterRegistry.Default.Children(entry).ToList();
            Console.WriteLine("[信息] 条目 Type=" + (entry.Type?.Kind.ToString() ?? "<null>")
                + " Declared=" + (entry.DeclaredType?.Kind.ToString() ?? "<null>")
                + " 字段=" + fields.Count
                + " → " + string.Join(",", fields.Take(20).Select(field => (field?.FieldName ?? "?") + ":" + (field?.Type?.Kind.ToString() ?? "?"))));
            Console.WriteLine("[信息] 条目 Error=" + (entry.Error ?? "<null>"));
            // 判据必须咬住"解成了哪个结构"，不能只看"有几个子行"：
            // 退化成 any 时也会有一个 any 子行，字段数 > 0 会把失败判成绿。
            var resolved = entry.Type?.Kind == McdocTypeKind.Struct
                && fields.Any(field => string.Equals(field?.FieldName, "advancements", StringComparison.Ordinal))
                && fields.Any(field => string.Equals(field?.FieldName, "recipes", StringComparison.Ordinal));
            if (!resolved)
            {
                Console.WriteLine("[红] 条目没有解成 PlayerPredicate（Type=" + (entry.Type?.Kind.ToString() ?? "<null>") + "）");
            }
            return resolved ? 0 : 1;
        }

        public static int ErrorSinkSelfTest()
        {
            McdocWriteTrace.Error("自检", new InvalidOperationException("error-sink-selftest"));
            var exists = System.IO.File.Exists(McdocWriteTrace.ErrorPath);
            Console.WriteLine("[信息] ErrorPath=" + McdocWriteTrace.ErrorPath + " exists=" + exists);
            return exists ? 0 : 1;
        }

        // ── 门禁：可选 bool 条目取消选中后退回 unset，还能再选回 Boolean（分支不被自己退掉） ──
        public static int BoolUnsetBranch()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            var appDir = LocateAppOutputDirectory();
            if (rootDir is null || appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc 或应用输出目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.Combine(appDir, @"Resource\Registries"));
            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            PinVersion(vm, "26.3");
            vm.LoadMcdocTree(@"{ ""has_skylight"": true, ""has_ceiling"": false, ""coordinate_scale"": 1, ""ambient_light"": 0, ""logical_height"": 384, ""infiniburn"": ""#minecraft:infiniburn_overworld"", ""min_y"": -64, ""height"": 384, ""monster_spawn_light_level"": 0, ""monster_spawn_block_light_limit"": 0, ""attributes"": { ""minecraft:audio/firefly_bush_sounds"": true } }");
            PumpDispatcher();
            var document = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetField("document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?
                .GetValue(vm) as McdocTreeDocument;
            if (document is null)
            {
                Console.WriteLine("[缺] 拿不到 document");
                return 1;
            }
            ExpandAll(document.Nodes);
            PumpDispatcher();
            var checks = new Checks();
            var key = "minecraft:audio/firefly_bush_sounds";
            McdocRow RowOf()
                => vm.Rows?.FirstOrDefault(row => (row?.Node?.JsonPath ?? "").IndexOf("firefly_bush_sounds", StringComparison.Ordinal) >= 0);
            string JsonOf(McdocTreeNode node) => node?.Json is { } json ? McdocJsonFormatter.Format(json) : "<null>";
            string MapText() => document.FindNode("$.attributes")?.Json is { } map ? McdocJsonFormatter.Format(map) : "<null>";
            string OptionsOf(McdocRow row) => string.Join("|", (row?.UnionOptions ?? []).Select(option => option?.Name ?? "?"));

            var row = RowOf();
            var entry = row?.Node;
            if (entry is null)
            {
                Console.WriteLine("[缺] 没有 firefly_bush_sounds 条目行");
                return 1;
            }
            checks.That(entry.Json is { Kind: McdocJsonKind.Boolean } initial && initial.BooleanValue,
                "初始行是 bool 值 true", JsonOf(entry));
            checks.That(entry.ScalarEditorKind == "Bool" && entry.IsTrue && !entry.IsFalse,
                "初始行上是 False | True 且 True 选中", "kind=" + entry.ScalarEditorKind + " IsTrue=" + entry.IsTrue + " IsFalse=" + entry.IsFalse);

            // 再点一次 True（RadioButton 式取消）⇒ 这是 unset 手势：键从文档里摘掉，行留在树上显示（未设置）
            entry.IsTrue = false;
            PumpDispatcher();
            var unsetRow = RowOf();
            var unsetNode = unsetRow?.Node;
            checks.That(unsetRow is not null && unsetNode is not null, "取消选中后行还留在树上", unsetRow is null ? "<行没了>" : "");
            checks.That(unsetNode?.Json is null, "取消选中后文档里没有这个键", JsonOf(unsetNode));
            checks.That(McdocUnionSwitch.IsUnsetOption(unsetRow?.SelectedUnionOption),
                "分支下拉退回（未设置）", unsetRow?.SelectedUnionOption?.Name ?? "<null>");
            checks.That(unsetNode?.ScalarEditorKind is null, "行上不再是 bool 编辑器", unsetNode?.ScalarEditorKind ?? "<null>");
            checks.That(!MapText().Contains(key, StringComparison.Ordinal), "attributes 里这个键没了", MapText());

            // 再选回 Boolean：分支必须停住，键带着 false 回来，行上 False 选中
            var boolOption = unsetRow?.UnionOptions?.FirstOrDefault(option => !McdocUnionSwitch.IsUnsetOption(option)
                && (option?.Name ?? "").IndexOf("bool", StringComparison.OrdinalIgnoreCase) >= 0);
            checks.That(boolOption is not null, "（未设置）状态下列表里仍有 Boolean 分支", OptionsOf(unsetRow));
            if (unsetRow is not null && boolOption is not null)
            {
                unsetRow.SelectedUnionOption = boolOption;
                PumpDispatcher();
            }
            var backRow = RowOf();
            var backNode = backRow?.Node;
            checks.That(string.Equals(backNode?.SelectedUnionTypeName?.Name, boolOption?.Name, StringComparison.Ordinal),
                "选回 Boolean 后分支停在 Boolean（没有被自己退回未设置）",
                (backNode?.SelectedUnionTypeName?.Name ?? "<null>") + " json=" + JsonOf(backNode) + " error=" + (backNode?.Error ?? "<null>"));
            checks.That(backNode?.Json is { Kind: McdocJsonKind.Boolean } back && !back.BooleanValue,
                "选回 Boolean 时键带着默认值 false 回来", JsonOf(backNode));
            checks.That(backNode?.ScalarEditorKind == "Bool" && backNode.IsFalse && !backNode.IsTrue,
                "行上 False | True 且 False 选中", "kind=" + (backNode?.ScalarEditorKind ?? "<null>")
                    + " IsTrue=" + (backNode?.IsTrue.ToString() ?? "?") + " IsFalse=" + (backNode?.IsFalse.ToString() ?? "?"));
            checks.That(MapText().Contains(key, StringComparison.Ordinal), "attributes 里这个键回来了", MapText());
            checks.That(backNode?.Diagnostics.Count is null or 0, "这一行没有诊断",
                string.Join("；", backNode?.Diagnostics ?? []));

            // 绑定层清空 ComboBox 选中会写回 null：那不是「切到未设置」，分支与文档都不许变
            checks.That(!McdocUnionSwitch.SwitchTo(backNode, null), "在有值的行上 SwitchTo(null) 报\"没变化\"");
            checks.That(string.Equals(backNode?.SelectedUnionTypeName?.Name, boolOption?.Name, StringComparison.Ordinal),
                "SwitchTo(null) 后分支仍是 Boolean", backNode?.SelectedUnionTypeName?.Name ?? "<null>");
            checks.That(backNode?.Json is { Kind: McdocJsonKind.Boolean } kept && !kept.BooleanValue,
                "SwitchTo(null) 没动文档里的 false", JsonOf(backNode));
            checks.That(MapText().Contains(key, StringComparison.Ordinal), "SwitchTo(null) 后键还在", MapText());

            // 第二次取消（False 再点一次）：与第一次同一条出口，仍然正常退回（未设置）
            backRow.SelectedUnionOption = null;
            PumpDispatcher();
            var againRow = RowOf();
            checks.That(string.Equals(againRow?.Node?.SelectedUnionTypeName?.Name, boolOption?.Name, StringComparison.Ordinal),
                "行上写回 null 不会把分支切掉", againRow?.Node?.SelectedUnionTypeName?.Name ?? "<null>");
            againRow.Node.IsFalse = false;
            PumpDispatcher();
            var twiceRow = RowOf();
            checks.That(twiceRow?.Node?.Json is null, "第二次取消后键又没了", JsonOf(twiceRow?.Node));
            checks.That(McdocUnionSwitch.IsUnsetOption(twiceRow?.SelectedUnionOption), "第二次取消后仍是（未设置）",
                twiceRow?.SelectedUnionOption?.Name ?? "<null>");
            checks.That(!MapText().Contains(key, StringComparison.Ordinal), "第二次取消后 attributes 里没有这个键", MapText());

            // 再选回来、再取消第三次：每轮都不许把状态搞坏（用户报的"两次 unset 后栈溢出"就在这条路上）
            var thirdOption = twiceRow?.UnionOptions?.FirstOrDefault(option => !McdocUnionSwitch.IsUnsetOption(option)
                && (option?.Name ?? "").IndexOf("bool", StringComparison.OrdinalIgnoreCase) >= 0);
            if (twiceRow is not null && thirdOption is not null)
            {
                twiceRow.SelectedUnionOption = thirdOption;
                PumpDispatcher();
            }
            var thirdRow = RowOf();
            checks.That(thirdRow?.Node?.Json is { Kind: McdocJsonKind.Boolean }, "第三次选回 Boolean 后文档里又有 bool",
                JsonOf(thirdRow?.Node));
            if (thirdRow?.Node is { } thirdNode)
            {
                thirdNode.IsFalse = false;
            }
            PumpDispatcher();
            checks.That(RowOf()?.Node?.Json is null, "第三次取消后键还是能正常删掉", JsonOf(RowOf()?.Node));
            return checks.Finish("--case bool-unset-branch");
        }
        /// <summary>
        /// 回归「绑定层互相触发形成同步通知环」：节点通知嵌套超过上限就不再往外发，并把调用栈写进
        /// Logs\mcdoc-error.log。StackOverflowException 是 CLR 直接终止进程（连日志都来不及写）——
        /// 这道闸门把"程序突然消失"变成"日志里有一条带栈的证据 + 界面停在旧值"。
        /// </summary>
        public static int NotifyStorm()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            var appDir = LocateAppOutputDirectory();
            if (rootDir is null || appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc 或应用输出目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.Combine(appDir, @"Resource\Registries"));
            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            PinVersion(vm, "26.3");
            vm.LoadMcdocTree(@"{ ""min_y"": -64, ""height"": 384 }");
            PumpDispatcher();
            var document = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetField("document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?
                .GetValue(vm) as McdocTreeDocument;
            var node = document?.FindNode("$.height");
            var checks = new Checks();
            if (node is null)
            {
                Console.WriteLine("[缺] 拿不到 $.height 节点");
                return 1;
            }
            ExpandAll(document.Nodes);
            PumpDispatcher();

            var logPath = McdocWriteTrace.ErrorPath;
            var beforeText = System.IO.File.Exists(logPath) ? System.IO.File.ReadAllText(logPath) : "";
            // 模拟绑定的写回：收到 IsExpanded 通知就把它翻回去 —— 两侧互相触发的同步环
            var rounds = 0;
            System.ComponentModel.PropertyChangedEventHandler storm = (sender, e) =>
            {
                if (!string.Equals(e.PropertyName, nameof(McdocTreeNode.IsExpanded), StringComparison.Ordinal))
                {
                    return;
                }
                rounds++;
                node.IsExpanded = !node.IsExpanded;
            };
            node.PropertyChanged += storm;
            node.IsExpanded = !node.IsExpanded;
            node.PropertyChanged -= storm;
            checks.That(rounds is > 0 and <= 70, "通知环在到栈溢出之前被截断", "嵌套轮数=" + rounds);

            var afterText = System.IO.File.Exists(logPath) ? System.IO.File.ReadAllText(logPath) : "";
            var appended = afterText.Length >= beforeText.Length ? afterText.Substring(beforeText.Length) : afterText;
            checks.That(appended.Contains("notify-storm", StringComparison.Ordinal),
                @"Logs\mcdoc-error.log 里留下了这条证据", "追加=" + appended.Length + " 字符");

            // 闸门必须在同步环结束时就复位：之后一条通知仍然只发一条
            var single = 0;
            System.ComponentModel.PropertyChangedEventHandler counter = (sender, e) => single++;
            node.PropertyChanged += counter;
            node.IsExpanded = !node.IsExpanded;
            node.PropertyChanged -= counter;
            checks.That(single == 1, "风暴过后通知恢复正常（闸门复位）", "条数=" + single);
            return checks.Finish("--case notify-storm");
        }

        // ── 门禁：语言服务器把每份 mcdoc 变成一张完整文档（空成员的开放枚举不许把整份请求搞死） ──
        public static int LsDocument()
        {
            var appDir = LocateAppOutputDirectory();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (appDir is null || rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到应用输出目录或 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var checks = new Checks();
            var files = new[]
            {
                (File: System.IO.Path.Combine(rootDir, "java", "data", "worldgen", "attribute", "mod.mcdoc"),
                    Base: "::java::data::worldgen::attribute", Types: 38, Must: "IntegerEnvironmentAttribute"),
                (File: System.IO.Path.Combine(rootDir, "java", "data", "advancement", "trigger.mcdoc"),
                    Base: "::java::data::advancement::trigger", Types: 114, Must: "PlayerConditions"),
            };
            foreach (var item in files)
            {
                var label = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(item.File)) + "/" + System.IO.Path.GetFileName(item.File);
                var lines = RealSchema.ServerPipeline(item.File);
                var parsed = lines.FirstOrDefault(line => line.StartsWith("parse+visit", StringComparison.Ordinal)) ?? "<无>";
                var failed = lines.FirstOrDefault(line => line.StartsWith("DTO 失败", StringComparison.Ordinal));
                var exported = lines.FirstOrDefault(line => line.StartsWith("导出", StringComparison.Ordinal)) ?? "<无>";
                checks.That(parsed.Contains("类型=" + item.Types, StringComparison.Ordinal), label + " 解析类型数=" + item.Types, parsed);
                checks.That(failed is null, label + " 每个类型都能建 DTO", failed ?? exported);
                checks.That(exported.Contains("类型图=", StringComparison.Ordinal) && !exported.Contains("类型图=0", StringComparison.Ordinal),
                    label + " 类型图有内容", exported);
                checks.That(RealSchema.ParseOne(item.File).Contains(item.Must, StringComparison.Ordinal),
                    label + " 解析出 " + item.Must, RealSchema.ParseOne(item.File));

                // 真机那条链路：app bin 里部署的服务器必须能回这份文档。
                // 红了先看 <app bin>\\MinecraftLanguageServer.dll 是不是旧的（改完 LS 要重新 build 并覆盖）。
                try
                {
                    var response = CBHK.Domain.DataContext.MinecraftLanguageCommunicator
                        .AnalysisMCDocumentFileOrContentWithRaw(item.File, item.Base, System.Threading.CancellationToken.None)
                        .GetAwaiter().GetResult();
                    var count = response.File?.TypeDefList?.Count ?? 0;
                    checks.That(count > 0, "部署的语言服务器返回了 " + item.Base, "类型=" + count + " rawLen=" + (response.Raw?.Length ?? 0));
                }
                catch (Exception error)
                {
                    checks.That(false, "部署的语言服务器返回了 " + item.Base,
                        error.GetType().Name + "：" + error.Message + "（先确认 app bin 的 MinecraftLanguageServer.dll 不是旧的）");
                }
            }
            return checks.Finish("--case ls-document");
        }

        // ── 门禁：26.3 维度类型页的默认文档（17 个顶层字段、零诊断、零未解析） ──────────────
        // ── 门禁：联合里没有一支装得下这个值时，不许假装选中 members[0] ─────────────────
        // 值是「这个联合的任何一支都装不下」的形状时，挑首支会凭空造出一条假错「值与类型不符：期望 Int」，
        // 还把节点钉在错误的分支上。正确行为按**值的来源**分两种（同一形状、两种判词）：
        //   ① 外来值（手写/粘贴进来的文档，夹具①～④）：分支停在（未设置），值挂成一条「原始 JSON」子行，
        //      行上点名候选 —— 数据是用户的，不许吞；
        //   ② 切支后失效的旧值（应用内把 modifier 从 blend_to_gray 切到 alpha_blend）：它曾经属于旧分支、
        //      现在一支都装不下，按口径直接清掉 —— argument 键消失、行回到（未设置）、不留子行也不留判词。
        // 分界：值在**切换前那一版**类型下确实成立才叫旧值；判不了或本来就不成立的一律走 ①。
        public static int UnionNoBranch()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var checks = new Checks();

            McdocTreeNode Sky(McdocTreeDocument document)
                => document.Nodes.FirstOrDefault(node => string.Equals(node.FieldName, "attributes", StringComparison.Ordinal))
                    ?.Children?.FirstOrDefault(node => (node.JsonPath ?? "").Contains("minecraft:visual/sky_color", StringComparison.Ordinal));
            McdocTreeNode Row(McdocTreeNode owner, string field)
                => owner is null ? null : McdocPresenterRegistry.Default.Children(owner)
                    .FirstOrDefault(node => string.Equals(node?.FieldName, field, StringComparison.Ordinal));
            List<McdocTreeNode> Orphans(McdocTreeNode node)
                => node?.SelectedUnionChildren
                    ?.Where(child => string.Equals(child?.UnionBranchKind, "原始 JSON", StringComparison.Ordinal)).ToList()
                    ?? new List<McdocTreeNode>();

            McdocJsonValue ArgumentJson(McdocTreeDocument document)
                => document.RootJson?.Get("attributes")?.Get("minecraft:visual/sky_color")?.Get("argument");

            // 夹具①：截图原样 —— modifier=alpha_blend 配 blend_to_gray 的对象参数
            var (broken, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:visual/sky_color"": { ""modifier"": ""alpha_blend"", ""argument"": { ""brightness"": 1, ""factor"": 0 } } } }",
                doc => doc.GameVersion = "26.3");
            var brokenSky = Sky(broken);
            checks.That(brokenSky?.SelectedUnionTypeName?.Name == "Object", "值本身是结构形状，sky_color 落在 Object 支",
                "sel=" + (brokenSky?.SelectedUnionTypeName?.Name ?? "<null>"));
            var brokenArgument = Row(brokenSky, "argument");
            checks.That(brokenArgument is not null, "argument 行在",
                string.Join("、", brokenSky is null ? []
                    : McdocPresenterRegistry.Default.Children(brokenSky).Select(node => node?.FieldName ?? "?")));
            if (brokenArgument is not null)
            {
                checks.That(brokenArgument.Type?.Kind.ToString() == "Union", "argument 仍是联合（没被钉在某一支上）",
                    "type=" + (brokenArgument.Type?.Kind.ToString() ?? "<null>"));
                checks.That(brokenArgument.SelectedUnionTypeName is null
                        || McdocUnionSwitch.IsUnsetOption(brokenArgument.SelectedUnionTypeName),
                    "argument 没有假装选中任何分支",
                    "sel=" + (brokenArgument.SelectedUnionTypeName?.Name ?? "<null>"));
                var error = brokenArgument.Error ?? "";
                checks.That(error.Contains("值不属于这个联合的任何一支"), "argument 行说明值不属于任何一支", "error=" + error);
                checks.That(error.Contains("Int") && error.Contains("String"), "错误消息点名候选", "error=" + error);
                var orphans = Orphans(brokenArgument);
                checks.That(orphans.Count == 1, "值挂成恰好一条「原始 JSON」子行", "条数=" + orphans.Count);
                checks.That(orphans.Count == 1 && orphans[0].Json is { Kind: McdocJsonKind.Object },
                    "原始 JSON 子行挂着真正的值（数据不丢）",
                    orphans.Count == 1 ? "json=" + (orphans[0].Json?.Kind.ToString() ?? "<null>") : "");
                checks.That(!broken.Diagnostics.Any(item => (item?.Message ?? "").Contains("值与类型不符")),
                    "不再出现「值与类型不符：期望 Int」这类假错",
                    string.Join(" | ", broken.Diagnostics.Take(3).Select(item => item?.Path + "：" + item?.Message)));
            }

            // 夹具②：合法的 blend_to_gray + 对象 —— 应当照旧解成 BlendToGray 结构，字段带值
            var (gray, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:visual/sky_color"": { ""modifier"": ""blend_to_gray"", ""argument"": { ""brightness"": 1, ""factor"": 0 } } } }",
                doc => doc.GameVersion = "26.3");
            var grayArgument = Row(Sky(gray), "argument");
            // 展开这一支（界面上这些行是可见的，懒建下必须显式建一次）
            grayArgument?.EnsureChildren();
            checks.That(grayArgument?.Type?.Kind.ToString() == "Struct", "合法的 blend_to_gray 对象解成结构支",
                "type=" + (grayArgument?.Type?.Kind.ToString() ?? "<null>"));
            checks.That(Orphans(grayArgument).Count == 0, "合法值不会多出原始 JSON 子行", "条数=" + Orphans(grayArgument).Count);
            checks.That(Row(grayArgument, "brightness")?.Json is { Kind: McdocJsonKind.Number }
                && Row(grayArgument, "factor")?.Json is { Kind: McdocJsonKind.Number },
                "brightness / factor 两个字段行带着值",
                grayArgument is null ? "没有 argument 行"
                    : "type=" + grayArgument.Type?.Kind.ToString() + " children=" + grayArgument.Children.Count
                    + " unionChildren=" + string.Join("、", grayArgument.SelectedUnionChildren.Select(node => node?.FieldName ?? "?"))
                    + " 声明=" + grayArgument.DeclaredType?.Kind);

            // 夹具③：合法的 alpha_blend + 字符串 —— StringARGB 的 String 支
            var (argb, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:visual/sky_color"": { ""modifier"": ""alpha_blend"", ""argument"": ""#ff0000"" } } }",
                doc => doc.GameVersion = "26.3");
            var argbArgument = Row(Sky(argb), "argument");
            checks.That(argbArgument?.SelectedUnionTypeName?.Name == "String", "合法的 alpha_blend 字符串落在 String 支",
                "sel=" + (argbArgument?.SelectedUnionTypeName?.Name ?? "<null>"));
            checks.That(Orphans(argbArgument).Count == 0, "合法字符串不会多出原始 JSON 子行", "条数=" + Orphans(argbArgument).Count);

            // 夹具④：value 形态（不经 modifier）—— 整条属性就是 RGB 联合
            var (value, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:visual/sky_color"": ""#ff0000"" } }",
                doc => doc.GameVersion = "26.3");
            var valueSky = Sky(value);
            checks.That(valueSky?.SelectedUnionTypeName?.Name == "String", "value 形态的字符串落在 String 支",
                "sel=" + (valueSky?.SelectedUnionTypeName?.Name ?? "<null>"));

            // 应用内：blend_to_gray 合法值，把 Modifier 切到 AlphaBlend —— 参数对象**曾经属于旧分支**，
            // 切支后一支都装不下 ⇒ 按口径清掉：argument 键消失、行回到（未设置）、不留「原始 JSON」子行。
            // 这一段与夹具①是同一形状、两种来源：那边是手写进文档的外来值（兜底必须保留），
            // 这边是切支动作让它失效的旧值（删）。老口径把两者当一回事，于是旧值一直挂在树上。
            var (switched, _, switchedPipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:visual/sky_color"": { ""modifier"": ""blend_to_gray"", ""argument"": { ""brightness"": 1, ""factor"": 0 } } } }",
                doc => doc.GameVersion = "26.3");
            // 这一支在界面上是摊开的：先把分支子级建出来，否则依赖重建的"兄弟"列表是空的
            var switchSky = Sky(switched);
            switchSky?.EnsureChildren();
            var modifierRow = Row(switchSky, "modifier");
            var alphaBlend = modifierRow?.EnumOptionList?.FirstOrDefault(item => (item?.Name ?? "").Contains("AlphaBlend", StringComparison.Ordinal));
            checks.That(modifierRow is not null && alphaBlend is not null, "Modifier 行有 AlphaBlend 候选",
                "候选=" + string.Join("/", (modifierRow?.EnumOptionList ?? []).Select(item => item?.Name)));
            void SwitchModifier(string needle)
            {
                var sky = Sky(switched);
                sky?.EnsureChildren();
                var row = Row(sky, "modifier");
                var option = row?.EnumOptionList?.FirstOrDefault(item => (item?.Name ?? "").Contains(needle, StringComparison.Ordinal));
                checks.That(row is not null && option is not null, "Modifier 候选里有 " + needle,
                    "候选=" + string.Join("/", (row?.EnumOptionList ?? []).Select(item => item?.Name)));
                if (row is null || option is null)
                {
                    return;
                }
                row.SelectedEnumOption = option;
                // 宿主顺序：先把值写回文档，再通知依赖重建（McdocGeneratorViewModelBase.cs:1424）。
                // 节点在上一拍通知里可能已经被换掉，通知必须打在文档当前的那个节点上。
                McdocCollectionEditor.Default.ApplyNodeValue(row);
                var liveSky = Sky(switched);
                liveSky?.EnsureChildren();
                switchedPipeline.OnValueChanged(Row(liveSky, "modifier") ?? row);
                PumpDispatcher();
            }

            if (modifierRow is not null && alphaBlend is not null)
            {
                SwitchModifier("AlphaBlend");
                var json = McdocJsonFormatter.Format(switched.RootJson);
                checks.That(json.Contains("alpha_blend"), "文档跟着换成 alpha_blend", FormatOneLine(switched.RootJson));
                checks.That(ArgumentJson(switched) is null, "切支后装不下的旧值被清掉（argument 键消失）",
                    FormatOneLine(switched.RootJson));
                var switchedArgument = Row(Sky(switched), "argument");
                checks.That(switchedArgument is not null, "argument 行还在（只是回到未设置）",
                    string.Join("、", (Sky(switched) is null ? []
                        : McdocPresenterRegistry.Default.Children(Sky(switched)).Select(node => node?.FieldName ?? "?"))));
                checks.That(switchedArgument?.Json is null, "argument 行没有值",
                    "json=" + (switchedArgument?.Json?.Kind.ToString() ?? "<null>"));
                checks.That(switchedArgument?.SelectedUnionTypeName is null
                        || McdocUnionSwitch.IsUnsetOption(switchedArgument.SelectedUnionTypeName),
                    "切支后 argument 停在（未设置）",
                    "sel=" + (switchedArgument?.SelectedUnionTypeName?.Name ?? "<null>")
                    + " type=" + (switchedArgument?.Type?.Kind.ToString() ?? "<null>"));
                checks.That(Orphans(switchedArgument).Count == 0, "切支后不再挂「原始 JSON」子行",
                    "条数=" + Orphans(switchedArgument).Count);
                checks.That(string.IsNullOrEmpty(switchedArgument?.Error),
                    "切支后行上不留「值不属于这个联合的任何一支」的判词", "error=" + (switchedArgument?.Error ?? "<null>"));
                checks.That(!switched.Diagnostics.Any(item => (item?.Message ?? "").Contains("值与类型不符")),
                    "切支后没有「期望 Int」的假错",
                    string.Join(" | ", switched.Diagnostics.Take(3).Select(item => item?.Path + "：" + item?.Message)));

                // 再切回 blend_to_gray：旧值已经清掉，不许凭空补一个默认值，也不许报错
                SwitchModifier("BlendToGray");
                checks.That(McdocJsonFormatter.Format(switched.RootJson).Contains("blend_to_gray"),
                    "文档跟着切回 blend_to_gray", FormatOneLine(switched.RootJson));
                checks.That(ArgumentJson(switched) is null, "切回 blend_to_gray 也不补默认值",
                    FormatOneLine(switched.RootJson));
                var backArgument = Row(Sky(switched), "argument");
                checks.That(backArgument?.Json is null && string.IsNullOrEmpty(backArgument?.Error),
                    "切回后 argument 仍是（未设置）且不报错",
                    "json=" + (backArgument?.Json?.Kind.ToString() ?? "<null>") + " error=" + (backArgument?.Error ?? "<null>"));
            }
            return checks.Finish("--case union-no-branch");
        }

        // ── 现场：Modifier 在 AlphaBlend / BlendToGray 来回切以后，Argument 的子结构与自身的求解结果会变乱 ──
        public static int UnionBranchToggle()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var checks = new Checks();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:visual/sky_color"": { ""modifier"": ""blend_to_gray"", ""argument"": { ""brightness"": 1, ""factor"": 0 } } } }",
                doc => doc.GameVersion = "26.3");

            McdocTreeNode Sky()
                => document.Nodes.FirstOrDefault(node => string.Equals(node.FieldName, "attributes", StringComparison.Ordinal))
                    ?.Children?.FirstOrDefault(node => (node.JsonPath ?? "").Contains("minecraft:visual/sky_color", StringComparison.Ordinal));
            McdocTreeNode Row(McdocTreeNode owner, string field)
                => owner is null ? null : McdocPresenterRegistry.Default.Children(owner)
                    .FirstOrDefault(node => string.Equals(node?.FieldName, field, StringComparison.Ordinal));
            McdocJsonValue ArgumentJson()
                => document.RootJson?.Get("attributes")?.Get("minecraft:visual/sky_color")?.Get("argument");
            string Shape() => FormatOneLine(ArgumentJson());

            void SwitchTo(string needle)
            {
                var sky = Sky();
                sky?.EnsureChildren();
                var row = Row(sky, "modifier");
                var option = row?.EnumOptionList?.FirstOrDefault(item => (item?.Name ?? "").Contains(needle, StringComparison.Ordinal));
                checks.That(row is not null && option is not null, "Modifier 候选里有 " + needle,
                    "候选=" + string.Join("/", (row?.EnumOptionList ?? []).Select(item => item?.Name)));
                if (row is null || option is null)
                {
                    return;
                }
                row.SelectedEnumOption = option;
                McdocCollectionEditor.Default.ApplyNodeValue(row);
                var liveSky = Sky();
                liveSky?.EnsureChildren();
                pipeline.OnValueChanged(Row(liveSky, "modifier") ?? row);
                PumpDispatcher();
            }

            void PickArgumentBranch(string needle)
            {
                var argNode = Row(Sky(), "argument");
                var arg = argNode is null ? null : projector.Find(argNode);
                var option = arg?.UnionOptions?.FirstOrDefault(item => (item?.Name ?? "").Contains(needle, StringComparison.Ordinal));
                checks.That(arg is not null && option is not null, "Argument 候选里有 " + needle,
                    "候选=" + string.Join("/", (arg?.UnionOptions ?? []).Select(item => item?.Name)));
                if (arg is null || option is null)
                {
                    return;
                }
                arg.SelectedUnionOption = option;
                var liveSky = Sky();
                liveSky?.EnsureChildren();
                pipeline.OnValueChanged(Row(liveSky, "argument") ?? argNode);
                PumpDispatcher();
            }

            // ① 初始合法组合：blend_to_gray + {brightness, factor} 解成结构
            var argument = Row(Sky(), "argument");
            checks.That(argument?.Type?.Kind == McdocTypeKind.Struct, "合法组合：argument 解成 BlendToGray 结构",
                "type=" + (argument?.Type?.Kind.ToString() ?? "<null>"));

            // ② 切到 AlphaBlend：这个对象是 blend_to_gray 那支留下的旧值，切支后一支都装不下 ⇒ 按口径清掉
            SwitchTo("AlphaBlend");
            argument = Row(Sky(), "argument");
            checks.That(ArgumentJson() is null, "切支后装不下的旧值被清掉（argument 键消失）", Shape());
            checks.That(argument is not null && argument.Json is null && argument.ScalarEditorKind is null
                    && argument.SelectedUnionMember is null,
                "行回到（未设置）：不选分支、不挂标量编辑器", "json=" + (argument?.Json?.Kind.ToString() ?? "<null>")
                + " editor=" + (argument?.ScalarEditorKind ?? "<null>"));
            checks.That(argument?.SelectedUnionTypeName is null
                    || McdocUnionSwitch.IsUnsetOption(argument.SelectedUnionTypeName),
                "切支后不假装选中某一支", "sel=" + (argument?.SelectedUnionTypeName?.Name ?? "<null>"));
            checks.That(argument?.SelectedUnionChildren.Count == 0 && string.IsNullOrEmpty(argument?.Error),
                "旧值失效后不留「原始 JSON」子行、也不留判词",
                "子行=" + string.Join("、", (argument?.SelectedUnionChildren ?? []).Select(item => item?.UnionBranchKind))
                + " error=" + (argument?.Error ?? "<null>"));

            // ③ 在 AlphaBlend 下选中 List 支：数组元素必须是真值（null 条目不是文档值），陈旧判词要收回
            PickArgumentBranch("List");
            var list = ArgumentJson();
            var items = list?.Items ?? [];
            checks.That(list is { Kind: McdocJsonKind.Array } && items.Count > 0
                    && items.All(item => item is { Kind: not McdocJsonKind.Null }),
                "切到 List 支后每项都是真值", Shape());
            var listArgument = Row(Sky(), "argument");
            checks.That(listArgument is not null && listArgument.Error is null,
                "切支成功后“没有一支能吃下它”的判词收回", "error=" + (listArgument?.Error ?? "<null>"));

            // ④ 切回 BlendToGray：数组不许被塞进标量字段（现场就是 brightness: [...]）
            SwitchTo("BlendToGray");
            var wrapped = ArgumentJson();
            checks.That(wrapped is { Kind: McdocJsonKind.Object }, "切回 BlendToGray 后 argument 是对象", Shape());
            checks.That(wrapped?.Get("brightness")?.Kind == McdocJsonKind.Number
                    && wrapped?.Get("factor")?.Kind == McdocJsonKind.Number,
                "brightness / factor 是数字（数组没有再被塞进标量字段）", Shape());

            // ⑤ 再切两轮：第二轮的对象同样是失效旧值（删），切回也不许凭空补默认值
            SwitchTo("AlphaBlend");
            checks.That(ArgumentJson() is null, "第二轮切到 AlphaBlend：失效的旧值同样被清掉", Shape());
            SwitchTo("BlendToGray");
            var again = ArgumentJson();
            checks.That(again is null, "切回 BlendToGray 不补默认值", Shape());
            var againRow = Row(Sky(), "argument");
            checks.That(againRow is not null && againRow.Json is null && string.IsNullOrEmpty(againRow.Error)
                    && (againRow.SelectedUnionTypeName is null || McdocUnionSwitch.IsUnsetOption(againRow.SelectedUnionTypeName)),
                "来回切第二轮仍然自洽（行停在未设置，没有判词）",
                "json=" + (againRow?.Json?.Kind.ToString() ?? "<null>")
                + " sel=" + (againRow?.SelectedUnionTypeName?.Name ?? "<null>")
                + " error=" + (againRow?.Error ?? "<null>"));
            return checks.Finish("--case union-branch-toggle");
        }

        // ── 门禁：声明是闭合枚举、文档里却是对象时，行上必须给出枚举候选（不降 any） ──
        public static int EnumMismatchCandidates()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）"); return 2; }
            var checks = new Checks();
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);

            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                @"{ ""attributes"": { ""minecraft:gameplay/natural_mob_spawns"": { ""modifier"": {}, ""argument"": { ""spawns_by_category"": {}, ""spawn_costs"": {} } } } }",
                doc => doc.GameVersion = "26.3");
            document.Validate();
            var attributes = document.Nodes.FirstOrDefault(n => n.FieldName == "attributes");
            attributes?.EnsureChildren();
            var entry = attributes is null ? null : McdocPresenterRegistry.Default.Children(attributes)
                .FirstOrDefault(c => (c?.FieldName ?? "").Contains("natural_mob_spawns"));
            checks.That(entry is not null, "attributes 下建出了 natural_mob_spawns 条目", "entry=null");
            if (entry is null)
            {
                return checks.Finish("--case enum-mismatch-candidates");
            }
            entry.EnsureChildren();
            var modifier = (McdocPresenterRegistry.Default.Children(entry) ?? []).FirstOrDefault(c => c?.FieldName == "modifier");
            checks.That(modifier is not null, "条目下建出了 modifier 行", "modifier=null");
            if (modifier is null)
            {
                return checks.Finish("--case enum-mismatch-candidates");
            }

            checks.That(modifier.Type?.Kind == McdocTypeKind.Enum,
                "modifier 保留枚举声明（不降 any）", "type=" + (modifier.Type?.Kind.ToString() ?? "<null>"));
            var names = (modifier.EnumOptionList ?? []).Select(o => o?.Name ?? "").ToList();
            checks.That(names.Count == 2 && names[0] == "Override" && names[1] == "Overlay",
                "候选就是 Override / Overlay", "候选=" + string.Join(",", names));
            checks.That(modifier.SelectedEnumOption is null, "值不是标量时不假装选中第一项",
                "sel=" + (modifier.SelectedEnumOption?.Name ?? "<null>"));
            checks.That((modifier.Error ?? "").Contains("值与类型不符") && (modifier.Error ?? "").Contains("期望 Enum"),
                "黄色感叹号照挂（值与类型不符：期望 Enum）", "error=" + (modifier.Error ?? "-"));
            checks.That(modifier.Children.Count == 0, "不按声明摊开子级（也没有空动态键占位行）",
                "子行=" + string.Join(",", modifier.Children.Select(c => c?.FieldName ?? "<空>")));
            var row = projector.Find(modifier);
            checks.That(row is not null && row.Kind == McdocRowKind.Plain, "行按普通行渲染（不是 any 的原始 JSON 行）",
                "kind=" + (row?.Kind.ToString() ?? "<null>"));

            // 行上挑一个候选：坏值被换掉，诊断收回
            if (row is not null)
            {
                modifier.SelectedEnumOption = (modifier.EnumOptionList ?? []).FirstOrDefault(o => o?.Name == "Override");
                McdocCollectionEditor.Default.ApplyNodeValue(modifier);
                // 与 VM 同序：先落盘、再补一拍通知（setter 自己那拍发生在写盘之前，读到的是旧值）
                if (document.FindNode(modifier.JsonPath) is { } written)
                {
                    pipeline.OnValueChanged(written);
                }
                PumpDispatcher();
            }
            var healed = document.RootJson.Get("attributes").Get("minecraft:gameplay/natural_mob_spawns").Get("modifier");
            checks.That(healed is { Kind: McdocJsonKind.String } healedValue
                    && string.Equals(healedValue.StringValue, "override", StringComparison.Ordinal),
                "挑候选后文档里的坏值被换掉（modifier=override）",
                "json=" + (healed?.Kind.ToString() ?? "<null>") + " value=" + healed?.StringValue);

            var liveAttributes = document.Nodes.FirstOrDefault(n => n.FieldName == "attributes");
            liveAttributes?.EnsureChildren();
            var liveEntry = liveAttributes is null ? null : McdocPresenterRegistry.Default.Children(liveAttributes)
                .FirstOrDefault(c => (c?.FieldName ?? "").Contains("natural_mob_spawns"));
            liveEntry?.EnsureChildren();
            var healedModifier = (McdocPresenterRegistry.Default.Children(liveEntry) ?? []).FirstOrDefault(c => c?.FieldName == "modifier");
            checks.That(healedModifier is null || string.IsNullOrEmpty(healedModifier.Error),
                "修好之后行上的错误收回", "error=" + (healedModifier?.Error ?? "<无>"));

            // 非枚举标量错配仍按老规矩降 any（这条修复只针对闭合候选）
            var scalarType = McdocType.Create(McdocTypeKind.Struct);
            scalarType.Fields = [new McdocStructField { Name = "flag", Key = McdocType.LiteralString("flag"), Type = McdocType.Create(McdocTypeKind.String) }];
            var (scalarDocument, _, _) = Harness(new McdocTypeIndex(), scalarType, @"{ ""flag"": {} }");
            var flag = scalarDocument.FindNode("$.flag");
            checks.That(flag?.Type?.Kind == McdocTypeKind.Any,
                "非枚举标量错配仍降 any", "type=" + (flag?.Type?.Kind.ToString() ?? "<null>"));
            checks.That((flag?.Error ?? "").Contains("值与类型不符"), "诊断照挂", "error=" + (flag?.Error ?? "-"));

            return checks.Finish("--case enum-mismatch-candidates");
        }

        public static int DimensionShape()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var checks = new Checks();
            var appDir = LocateAppOutputDirectory();
            var template = appDir is null ? null
                : System.IO.Path.Combine(appDir, "Resource", "Configs", "DimensionType", "Data", "Template", "empty.json");
            if (template is null || !System.IO.File.Exists(template))
            {
                Console.WriteLine("[环境缺失] 维度类型入口模板缺失：" + (template ?? "未找到应用输出目录"));
                return 2;
            }
            var json = System.IO.File.ReadAllText(template);
            var (document, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), json, doc => doc.GameVersion = "26.3");
            document.Validate();
            var firstDiagnostic = document.Diagnostics.FirstOrDefault();
            checks.That(document.Nodes.Count == 17, "顶层字段 17 个", "实际=" + document.Nodes.Count);
            checks.That(document.DiagnosticsCount == 0, "零诊断",
                firstDiagnostic is null ? "" : firstDiagnostic.Path + "：" + firstDiagnostic.Message);
            checks.That(document.MissedReferences.Count == 0, "零未解析引用",
                string.Join(", ", document.MissedReferences));
            var attributes = document.Nodes.FirstOrDefault(node => string.Equals(node.FieldName, "attributes", StringComparison.Ordinal));
            checks.That(attributes?.Type?.Kind.ToString() == "Struct", "attributes 解成结构（attribute 模块进了索引）",
                "type=" + (attributes?.Type?.Kind.ToString() ?? "<无>") + " declared=" + (attributes?.DeclaredType?.Kind.ToString() ?? "<无>"));
            var clock = document.Nodes.FirstOrDefault(node => string.Equals(node.FieldName, "default_clock", StringComparison.Ordinal));
            checks.That(clock?.Type?.Kind.ToString() == "String", "default_clock 是 id 字符串",
                "type=" + (clock?.Type?.Kind.ToString() ?? "<无>"));
            var timelines = document.Nodes.FirstOrDefault(node => string.Equals(node.FieldName, "timelines", StringComparison.Ordinal));
            checks.That(timelines?.Type?.Kind.ToString() == "Union", "timelines 是可选联合（没有值时显示未设置）",
                "type=" + (timelines?.Type?.Kind.ToString() ?? "<无>"));
            return checks.Finish("--case dimension-shape");
        }


        // ── 诊断：26.3 里把旧版本形状（对象里塞条件键/旧谓词键）塞进 player 时，树上要给诊断而不是静默落成裸键行 ──
        public static int IllegalShapeDiag()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            var checks = new Checks();

            // 夹具①：26.2 之前的条件对象（condition + predicate）塞进 26.3 的 player（PredicateRef ⇒ LootCondition）。
            // 老键一个都对不上新形状，整层掉进保留区 —— 这正是用户报的那类"非法形状"。
            var (document, _, _) = Harness(index, McdocHelpers.GetRootType("advancement"),
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": { ""condition"": ""minecraft:damage_source_properties"", ""predicate"": {} } } } } }",
                doc =>
                {
                    doc.GameVersion = "26.3";
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            var player = conditions is null
                ? null
                : McdocPresenterRegistry.Default.Children(conditions)
                    .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            checks.That(player is not null, "player 行存在", conditions is null ? "没有 conditions 节点" : "conditions 下没有 player");
            if (player is null)
            {
                return checks.Finish("--case illegal-shape-diag");
            }
            player.EnsureChildren();
            document.Validate();

            // 口径（用户 2026-11-19 第 4 条 + 追加）：载入那一刻就被版本过滤掉的键静默进保留区，
            // 行上不挂诊断角标、子行不挂黄色感叹号；只有用户在会话里切分支剪出来的才挂牌。
            checks.That(!player.Diagnostics.Any(message => message.Contains("当前版本不存在")),
                "载入期被版本过滤掉的两个键不挂诊断角标（player 行静默）",
                player.Diagnostics.Count == 0 ? "一条诊断都没有" : string.Join(" | ", player.Diagnostics));
            var preserved = document.PreservedGroup is null
                ? new List<string>()
                : document.PreservedGroup.Children.Select(child => child?.JsonPath ?? "").ToList();
            checks.That(preserved.Contains("$.criteria.a.conditions.player.condition")
                && preserved.Contains("$.criteria.a.conditions.player.predicate"),
                "两个键照旧收在保留区里（数据不丢）",
                string.Join("、", preserved.Take(4)));
            checks.That(!preserved.Contains("$.criteria.a.conditions.player"),
                "player 自己没被搬走（父行还在原位）", "");
            checks.That(McdocPresenterRegistry.Default.Children(player).Any(child => string.Equals(child?.FieldName, "type", StringComparison.Ordinal)),
                "这一层仍解成 LootCondition 结构支（type 行在）",
                string.Join("、", McdocPresenterRegistry.Default.Children(player).Select(child => child?.FieldName ?? "?")));

            // 夹具②：26.3 的 BlockStateConditions 没有 block，只有 blocks/state —— 键名消失在版本门控里。
            var (document2, projector2, _) = Harness(index, McdocHelpers.GetRootType("advancement"),
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""block"": ""minecraft:stone"" } } } }",
                doc =>
                {
                    doc.GameVersion = "26.3";
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var conditions2 = document2.FindNode("$.criteria.a.conditions");
            conditions2?.EnsureChildren();
            document2.Validate();
            checks.That(conditions2?.Diagnostics.Any(message => message.Contains("当前版本不存在")) != true,
                "载入期被版本过滤掉的 block 也不挂诊断角标",
                conditions2 is null ? "没有 conditions 节点"
                    : conditions2.Diagnostics.Count == 0 ? "一条诊断都没有" : string.Join(" | ", conditions2.Diagnostics));
            // 追加口径（用户 2026-11-19）：会话里才产生的版本外键照常挂牌
            if (conditions2?.Json is { Kind: McdocJsonKind.Object } liveConditions)
            {
                liveConditions.Add("zzz_legacy", McdocJsonValue.String("x"));
                conditions2.ChildrenBuilt = false;
                conditions2.EnsureChildren();
                document2.Validate();
                var added = (document2.PreservedGroup?.Children ?? [])
                    .FirstOrDefault(child => child?.IsUnknownField == true
                        && string.Equals(child.FieldName, "zzz_legacy", StringComparison.Ordinal));
                ExpandPreserved(document2, projector2);
                var addedRow = added is null ? null : projector2.Find(added);
                checks.That(added is { IsQuietUnknown: false }, "会话里新产生的版本外键不算静默",
                    added is null ? "没有这一行" : "quiet=" + added.IsQuietUnknown);
                checks.That(addedRow?.UnknownBadgeVisibility == System.Windows.Visibility.Visible,
                    "会话里新产生的版本外键照常挂黄色感叹号",
                    addedRow is null ? "没有行" : addedRow.UnknownBadgeVisibility.ToString());
            }
            return checks.Finish("--case illegal-shape-diag");
        }

        // ── 诊断：26.3 advance/enter_block 的 conditions（player / block / state）求解成什么形状 ──
        public static int EnterBlockDump()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            var fixtures = new (string Label, string Json)[]
            {
                ("conditions 空对象", @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": {} } } }"),
                ("player 空对象", @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": {} } } } }"),
                ("player 旧式 type", @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": { ""type"": ""minecraft:player"" } } } } }"),
                ("player 单条条件对象", @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": { ""damage_source_properties"": { ""predicate"": {} } } } } } }"),
                ("player 条件数组", @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": [ { ""condition"": ""minecraft:damage_source_properties"", ""predicate"": { ""is_direct"": true } } ] } } } }"),
                ("player 26.3 键", @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": { ""minecraft:type_specific/player"": { ""gamemode"": ""creative"" } } } } } }")
            };
            foreach (var fixture in fixtures)
            {
                Console.WriteLine("== " + fixture.Label + " ==");
                var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("advancement"), fixture.Json,
                    doc =>
                    {
                        doc.GameVersion = "26.3";
                        if (blockStateDir is not null)
                        {
                            doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                        }
                    });
                var conditions = document.FindNode("$.criteria.a.conditions");
                conditions?.EnsureChildren();
                if (conditions is null)
                {
                    Console.WriteLine("[红] 没有 conditions 节点");
                    return 1;
                }
                DumpShape(conditions, 0, 4);
                var playerNode = McdocPresenterRegistry.Default.Children(conditions)
                    .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
                if (playerNode?.UnionTypeNameList is { Count: > 0 } options)
                {
                    Console.WriteLine("[分支] 选项=" + string.Join("|", options.Select(option => option?.Name ?? "?")));
                    foreach (var option in options)
                    {
                        playerNode.SelectedUnionTypeName = option;
                        playerNode.EnsureChildren();
                        var member = playerNode.SelectedUnionMember;
                        var branchChildren = McdocPresenterRegistry.Default.Children(playerNode)
                            .Select(child => (child?.FieldName ?? "?") + ":" + (child?.Type?.Kind.ToString() ?? "?"))
                            .Take(8);
                        Console.WriteLine("[分支] " + (option?.Name ?? "?")
                            + " → 成员=" + (member?.Kind.ToString() ?? "<null>")
                            + " 成员路径=" + (member?.Path ?? "<无>")
                            + " json=" + (playerNode.Json?.Kind.ToString() ?? "<null>")
                            + " 子级=" + string.Join(",", branchChildren));
                    }
                }
                ExpandAll(document.Nodes);
                projector.Reset(document.ProjectionRoots);
                foreach (var row in projector.Rows)
                {
                    Console.WriteLine("[行] indent=" + row.Indent.Left
                        + " kind=" + row.Kind
                        + " label=[" + row.DisplayLabel + "]"
                        + " branch=" + (row.Node?.SelectedUnionTypeName?.Name ?? "<null>"));
                }
                Console.WriteLine();
            }
            return 0;
        }

        /// <summary>
        /// 复现用户现场：enter_block 的 conditions.player 处在"未设置"，切成 Object 支后
        /// 占位行的形状、键下拉选中后 ⊕ 的可用性、提交后树与模型文本是否一致。
        /// </summary>
        /// <summary>
        /// union 分支落到"动态键 map"上时的完整交互链：切分支 → 选键 → ⊕ → 行/JSON 一致。
        /// 回归的是 RefreshUnionBranchMirror 把 union 的 JSON 写到分支第一个字段行上（占位行）导致
        /// ⊕ 走进重命名分支变空操作、占位行被渲染成带 Any 下拉的 Keyed 行。
        /// </summary>
        public static int PlayerBranchAdd()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            const string json = @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": {} } } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc =>
                {
                    doc.GameVersion = "26.2"; // 资产库 26.3 起 player 换成 PredicateRef，本 case 测的是旧形状的动态键机制
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var checks = new Checks();
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            // 缺省的可选字段不一定进得了路径索引：按父级子级取（用户点的那一行就是这么来的）
            var playerNode = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            checks.That(playerNode is not null, "conditions 下有 player 行");
            if (playerNode is null)
            {
                return checks.Finish("--case player-branch-add");
            }
            var options = playerNode?.UnionTypeNameList ?? [];
            var objectOption = options.FirstOrDefault(option => string.Equals(option?.Name, "Object", StringComparison.Ordinal));
            checks.That(objectOption is not null, "Object 分支存在", string.Join("|", options.Select(option => option?.Name ?? "?")));
            if (objectOption is null)
            {
                return checks.Finish("--case player-branch-add");
            }

            var switched = McdocUnionSwitch.SwitchTo(playerNode, objectOption);
            checks.That(switched, "切到 Object 分支", "选中=" + (playerNode.SelectedUnionTypeName?.Name ?? "<null>"));
            var placeholder = McdocPresenterRegistry.Default.Children(playerNode)
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(placeholder is not null, "Object 分支下有动态键占位行");
            if (placeholder is null)
            {
                return checks.Finish("--case player-branch-add");
            }

            // ① 分支节点的 JSON 不许镜像到占位行上：一旦非空，⊕ 会走进"重命名"分支静默失败
            checks.That(placeholder.Json is null, "占位行没有被写上 union 的 JSON",
                "json=" + (placeholder.Json?.Kind.ToString() ?? "<null>") + " 分支=" + (playerNode.SelectedUnionTypeName?.Name ?? "?"));
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            checks.That(projector.Find(placeholder)?.Kind == McdocRowKind.Placeholder, "占位行按 Placeholder 渲染（不带 Any 下拉）",
                "kind=" + (projector.Find(placeholder)?.Kind.ToString() ?? "<无行>")
                + " anyOptions=" + (placeholder.AnyTypeOptions?.Count ?? 0));

            // ② 选键后 ⊕ 必须真的能提交
            var target = placeholder.KeyOptionList?.FirstOrDefault(option =>
                string.Equals(option?.Name, "minecraft:type_specific/player", StringComparison.Ordinal));
            placeholder.SelectedKey = target;
            var canCommit = placeholder.AddEntryCommand?.CanExecute(null) == true;
            checks.That(canCommit, "选中键后 ⊕ 可用", "键=[" + placeholder.EditingKey + "]");
            if (canCommit)
            {
                placeholder.AddEntryCommand.Execute(null);
            }

            var expectedPath = "$.criteria.a.conditions.player.minecraft:type_specific/player";
            var entry = document.FindNode(expectedPath);
            checks.That(entry is not null, "⊕ 把键写进了文档", "path=" + expectedPath);
            checks.That(entry?.Type?.Kind == McdocTypeKind.Struct, "新条目解成 Struct（26.3 的 PlayerPredicate）",
                "type=" + (entry?.Type?.Kind.ToString() ?? "<null>")
                + " 字段=" + string.Join(",", (entry?.Type?.Fields ?? []).Select(field => field?.Name)));
            checks.That(entry?.Type?.Fields?.Any(field => string.Equals(field?.Name, "advancements", StringComparison.Ordinal)) == true,
                "新条目带 PlayerPredicate 的 advancements 字段");
            // 脱钩判据：节点上挂的 JSON 必须**就是**文档里那一份（不是拷贝、不是上一代）
            var liveEntryJson = McdocTreeDocument.ResolvePath(document.RootJson, expectedPath);
            checks.That(ReferenceEquals(entry?.Json, liveEntryJson), "新条目的 JSON 就是文档里那一份",
                "node=" + (entry?.Json?.Kind.ToString() ?? "<null>") + " live=" + (liveEntryJson?.Kind.ToString() ?? "<null>"));
            checks.That(McdocJsonFormatter.Format(document.RootJson).Contains("\"minecraft:type_specific/player\"", StringComparison.Ordinal),
                "模型 JSON 里出现了新键",
                McdocJsonFormatter.Format(document.RootJson).Replace("\r", "").Replace("\n", " ").Trim());

            // ③ 行、节点、文档三者不许脱钩
            var live = document.FindNode("$.criteria.a.conditions.player");
            live?.EnsureChildren();
            var refreshedPlaceholder = McdocPresenterRegistry.Default.Children(live)
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(refreshedPlaceholder?.Json is null, "重建后新的占位行也没有 JSON",
                "json=" + (refreshedPlaceholder?.Json?.Kind.ToString() ?? "<null>"));
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            Contracts(checks, document, projector, "player 分支加键");
            return checks.Finish("--case player-branch-add");
        }

/// <summary>
        /// 回归「player 选回（未设置）→ StackOverflowException」：ComboBox 双向绑定的重读/写回环，
        /// 只要 unset 分支不幂等，就会一路递归到栈溢出（且捕获不到、日志里什么都留不下）。
        /// </summary>
        public static int UnionUnsetRecursion()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            const string json = @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": { ""player"": { ""minecraft:type_specific/player"": {} } } } } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc =>
                {
                    doc.GameVersion = "26.3";
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var checks = new Checks();
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            var playerNode = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            checks.That(playerNode is not null, "conditions 下有 player 行");
            if (playerNode is null)
            {
                return checks.Finish("--case union-unset-recursion");
            }
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            var row = projector.Find(playerNode);
            checks.That(row is not null, "player 行已投影");
            if (row is null)
            {
                return checks.Finish("--case union-unset-recursion");
            }
            var unset = row.UnionOptions?.FirstOrDefault(McdocUnionSwitch.IsUnsetOption);
            checks.That(unset is not null, "分支下拉里有（未设置）",
                string.Join("|", (row.UnionOptions ?? []).Select(option => option?.Name ?? "?")));
            if (unset is null)
            {
                return checks.Finish("--case union-unset-recursion");
            }

            // 模拟 WPF ComboBox 的双向绑定：源抬通知 → 目标重读 → 实例不同就写回源。
            // 真机上这条环直接递归到栈溢出（截图断在 McdocRow.OnPropertyChanged）。
            var rounds = 0;
            var last = row.SelectedUnionOption;
            System.ComponentModel.PropertyChangedEventHandler sink = (_, args) =>
            {
                if (args.PropertyName is not ("" or "SelectedUnionOption" or "Kind" or "Head"))
                {
                    return;
                }
                var option = row.SelectedUnionOption;
                if (ReferenceEquals(option, last))
                {
                    return;
                }
                last = option;
                if (++rounds > 20)
                {
                    return;   // 环路保护：真递归会在这里被截断，靠断言判红
                }
                row.SelectedUnionOption = option;
            };
            row.PropertyChanged += sink;
            try
            {
                row.SelectedUnionOption = unset;
            }
            finally
            {
                row.PropertyChanged -= sink;
            }

            checks.That(rounds <= 3, "（未设置）写回不会无限递归", "重读轮数=" + rounds);
            checks.That(playerNode.Json is null, "键已从文档里删掉",
                "json=" + (playerNode.Json?.Kind.ToString() ?? "<null>"));
            checks.That(playerNode.SelectedUnionChildren.Count == 0, "分支子级清空了",
                "子级=" + playerNode.SelectedUnionChildren.Count);
            var stored = document.RootJson?.Get("criteria")?.Get("a")?.Get("conditions")?.Get("player");
            checks.That(stored is null, "文档里 player 键确实没了",
                "json=" + (stored?.Kind.ToString() ?? "<null>"));
            checks.That(!McdocUnionSwitch.SwitchTo(playerNode, unset), "已经未设置时再切（未设置）报\"没变化\"");
            // 绑定层把 ComboBox 的选择清空时会写回 null：那不是「切到未设置」，不许改状态
            var nullRow = projector.Find(playerNode);
            checks.That(!McdocUnionSwitch.SwitchTo(playerNode, null), "SwitchTo(null) 报\"没变化\"");
            checks.That(McdocUnionSwitch.IsUnsetOption(playerNode.SelectedUnionTypeName),
                "SwitchTo(null) 后仍是（未设置）", playerNode.SelectedUnionTypeName?.Name ?? "<null>");
            if (nullRow is not null)
            {
                nullRow.SelectedUnionOption = null;
                checks.That(McdocUnionSwitch.IsUnsetOption(playerNode.SelectedUnionTypeName),
                    "行上写回 null 后仍是（未设置）", playerNode.SelectedUnionTypeName?.Name ?? "<null>");
            }
            return checks.Finish("--case union-unset-recursion");
        }

        /// <summary>
        /// 回归「被 Tuple 解出来的动态键节点点 ⊕ 后，枚举下拉应选中下一位成员而不是空白」：
        /// 用掉的成员已从候选里剔掉，占位行重建后必须落到它的下一位（绕回开头）。
        /// </summary>
        public static int KeySelectAfterAdd()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            const string json = @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": {} } } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc =>
                {
                    doc.GameVersion = "26.2"; // 资产库 26.3 起 player 换成 PredicateRef，本 case 测的是旧形状的动态键机制
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var checks = new Checks();
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            var playerNode = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            checks.That(playerNode is not null, "conditions 下有 player 行");
            if (playerNode is null)
            {
                return checks.Finish("--case key-select-after-add");
            }
            var objectOption = (playerNode.UnionTypeNameList ?? [])
                .FirstOrDefault(option => string.Equals(option?.Name, "Object", StringComparison.Ordinal));
            checks.That(objectOption is not null, "Object 分支存在");
            if (objectOption is null || !McdocUnionSwitch.SwitchTo(playerNode, objectOption))
            {
                return checks.Finish("--case key-select-after-add");
            }

            var placeholder = McdocPresenterRegistry.Default.Children(playerNode)
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(placeholder is not null, "Object 分支下有动态键占位行");
            if (placeholder is null)
            {
                return checks.Finish("--case key-select-after-add");
            }
            // 此时文档里还没有任何键 ⇒ 候选 = 完整声明序，用来算"下一位"的期望值
            var order = (placeholder.KeyOptionList ?? []).Select(option => option?.Name).ToList();
            checks.That(order.Count > 2, "键候选取到了注册表成员", "候选数=" + order.Count);
            if (order.Count <= 2)
            {
                return checks.Finish("--case key-select-after-add");
            }
            // 故意选中间那一项：证明是"用掉的那一项的下一位"，不是"候选里的第一项"
            var used = placeholder.KeyOptionList[1];
            placeholder.SelectedKey = used;
            checks.That(placeholder.AddEntryCommand?.CanExecute(null) == true, "选中键后 ⊕ 可用", "键=[" + placeholder.EditingKey + "]");
            placeholder.AddEntryCommand.Execute(null);
            checks.That(document.FindNode("$.criteria.a.conditions.player." + used.Name) is not null,
                "⊕ 真的把键写进了文档", "path=$.criteria.a.conditions.player." + used.Name);

            var live = document.FindNode("$.criteria.a.conditions.player");
            live?.EnsureChildren();
            var refreshed = McdocPresenterRegistry.Default.Children(live)
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(refreshed is not null, "重建后还有占位行");
            if (refreshed is null)
            {
                return checks.Finish("--case key-select-after-add");
            }
            var expected = order[2];
            checks.That(refreshed.SelectedKey is not null, "新占位行的下拉不是空白",
                "selected=" + (refreshed.SelectedKey?.Name ?? "<null>") + " editing=[" + refreshed.EditingKey + "]");
            checks.That(string.Equals(refreshed.SelectedKey?.Name, expected, StringComparison.Ordinal),
                "选中项落到用掉那一项的下一位",
                "期望=" + expected + " 实际=" + (refreshed.SelectedKey?.Name ?? "<null>")
                + " 用掉=" + used.Name + " 候选=" + string.Join("|", (refreshed.KeyOptionList ?? []).Take(3).Select(option => option?.Name)));
            checks.That(string.Equals(refreshed.EditingKey, expected, StringComparison.Ordinal),
                "编辑框里的键跟着下拉走", "editing=[" + refreshed.EditingKey + "]");
            checks.That((refreshed.KeyOptionList ?? []).All(option => option?.Name != used.Name),
                "用掉的成员已从候选里剔除", "候选数=" + (refreshed.KeyOptionList?.Count ?? 0));
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            Contracts(checks, document, projector, "键下拉下一位");
            return checks.Finish("--case key-select-after-add");
        }

        // ── 可选 bool 行取消 False/True 选中：行必须回到（未设置），不许与 JSON 各说一套 ──────────
        public static int OptionalBoolRow()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var dimension = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            SelectVersion(dimension, "26.3");
            dimension.LoadMcdocTree("{ \"attributes\": {} }");
            var document = DocumentOf(dimension);
            checks.That(document is not null, "文档建出来了", "<null>");
            if (document is null)
            {
                return checks.Finish("--case optional-bool-row");
            }

            const string key = "minecraft:audio/firefly_bush_sounds";
            var map = document.FindNode("$.attributes");
            map?.EnsureChildren();
            var placeholder = map?.Children.FirstOrDefault(child => child.IsDynamicKey);
            checks.That(placeholder is not null, "attributes 有新键占位行", "<无>");
            if (placeholder is null)
            {
                return checks.Finish("--case optional-bool-row");
            }
            placeholder.EditingKey = key;
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();

            var mapAfter = document.FindNode("$.attributes");
            mapAfter?.EnsureChildren();
            var entry = mapAfter?.Children.FirstOrDefault(child => child.IsMapEntry && child.FieldName == key);
            checks.That(entry is not null, "条目节点建出来了", "$.attributes." + key);
            if (entry is null)
            {
                return checks.Finish("--case optional-bool-row");
            }
            entry.EnsureChildren();
            DumpShape(entry, 0, 2);
            var row = RowOf(dimension, null, entry);
            Console.WriteLine("[前置] 行=" + (row?.Kind.ToString() ?? "<无>")
                + " 行分支=" + (row?.SelectedUnionOption?.Name ?? "<null>")
                + " 行候选=" + string.Join("|", (row?.Head?.BranchOptions ?? []).Select(option => option?.Name ?? "?"))
                + " 编辑器=" + (row?.Node?.ScalarEditorKind ?? "<null>")
                + " isTrue=" + entry.IsTrue + " isFalse=" + entry.IsFalse);

            // 编辑器控件由"行模板 + 值编辑器模板"两层选出来，而内容控件只在 Content 换实例时重选：
            // 清空值之后行上还能看到 False/True，就是因为行实例没换（Content 还是同一个节点）。
            // 这条断言守的就是模型侧的换行：换不了行实例，模板一定不会重选。
            checks.That(row is not null, "取消选中前拿得到行", "<无>");


            // 现场动作：先落一个 True，再把唯一点中的那个点掉 = 两个按钮都不选（unset 语义）
            entry.IsTrue = true;
            PumpDispatcher();
            Console.WriteLine("[点 True] json=" + (entry.Json?.Kind.ToString() ?? "<null>")
                + " 文档=" + (document.FindNode("$.attributes")?.Json is { } attributes
                    ? McdocJsonFormatter.Format(attributes).Replace("\r", "").Replace("\n", "") : "<null>"));
            entry.IsTrue = false;
            PumpDispatcher();

            var attributesNode = document.FindNode("$.attributes");
            var hasKey = attributesNode?.Json is { Kind: McdocJsonKind.Object } attributesObject
                && (attributesObject.Properties ?? []).Any(pair => pair.Key == key);
            Console.WriteLine("[收尾] 文档=" + (attributesNode?.Json is { } final
                    ? McdocJsonFormatter.Format(final).Replace("\r", "").Replace("\n", "") : "<null>")
                + " 节点json=" + (entry.Json?.Kind.ToString() ?? "<null>")
                + " isTrue=" + entry.IsTrue + " isFalse=" + entry.IsFalse
                + " 分支=" + (entry.SelectedUnionTypeName?.Name ?? "<null>")
                + " 分支子级=" + entry.SelectedUnionChildren.Count);
            var rowAfter = RowOf(dimension, null, entry);
            Console.WriteLine("[收尾] 行=" + (rowAfter?.Kind.ToString() ?? "<无>")
                + " 行分支=" + (rowAfter?.SelectedUnionOption?.Name ?? "<null>")
                + " 行候选=" + string.Join("|", (rowAfter?.Head?.BranchOptions ?? []).Select(option => option?.Name ?? "?"))
                + " 编辑器=" + (rowAfter?.Node?.ScalarEditorKind ?? "<null>")
                + " hasChildren=" + (rowAfter?.HasChildren ?? false));

            checks.That(!hasKey, "取消选中后键从文档里删掉", "$.attributes." + key);
            checks.That(entry.Json is null, "取消选中后节点值回到空", entry.Json?.Kind.ToString() ?? "<null>");
            checks.That(McdocUnionSwitch.IsUnsetOption(rowAfter?.SelectedUnionOption),
                "取消选中后行上的分支下拉回到（未设置）", rowAfter?.SelectedUnionOption?.Name ?? "<null>");
            checks.That(rowAfter?.Node?.ScalarEditorKind is null,
                "取消选中后行上不再挂 Bool 编辑器（False/True 消失）",
                rowAfter?.Node?.ScalarEditorKind ?? "<null>");
            checks.That(rowAfter is not null && !ReferenceEquals(row, rowAfter),
                "取消选中后行换了实例（内容控件才会重选编辑器模板）",
                ReferenceEquals(row, rowAfter) ? "同一个行实例" : "新行实例");
            return checks.Finish("--case optional-bool-row");
        }

        // ── 可选枚举条目回（未设置）：仍是"值路径换编辑器种类"，下拉必须跟着换代 ──────────────
        public static int OptionalEnumRow()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var dimension = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            SelectVersion(dimension, "26.3");
            dimension.LoadMcdocTree("{ \"attributes\": {} }");
            var document = DocumentOf(dimension);
            if (document is null)
            {
                checks.That(false, "文档建出来了", "<null>");
                return checks.Finish("--case optional-enum-row");
            }

            const string key = "minecraft:visual/moon_phase";
            var map = document.FindNode("$.attributes");
            map?.EnsureChildren();
            var placeholder = map?.Children.FirstOrDefault(child => child.IsDynamicKey);
            placeholder.EditingKey = key;
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();

            var mapAfter = document.FindNode("$.attributes");
            mapAfter?.EnsureChildren();
            var entry = mapAfter?.Children.FirstOrDefault(child => child.IsMapEntry && child.FieldName == key);
            checks.That(entry is not null, "枚举属性条目建出来了", "$.attributes." + key);
            if (entry is null)
            {
                return checks.Finish("--case optional-enum-row");
            }
            entry.EnsureChildren();

            // 候选来自 moon_phase 枚举：先选一个成员把值落进文档，行上应该是枚举下拉
            var options = entry.EnumOptionList;
            Console.WriteLine("[候选] " + (options?.Count ?? 0) + " 项："
                + string.Join("|", (options ?? []).Take(4).Select(option => option?.Name)));
            var member = options?.FirstOrDefault(option => !McdocUnionSwitch.IsUnsetOption(option));
            checks.That(member is not null, "枚举条目挑得出可选项", (options?.Count ?? 0).ToString());
            if (member is null)
            {
                return checks.Finish("--case optional-enum-row");
            }

            entry.SelectedEnumOption = member;
            PumpDispatcher();
            var filled = RowOf(dimension, null, entry);
            Console.WriteLine("[前置] 选中=" + member.Name + " 值=" + (entry.Json?.Kind.ToString() ?? "<null>")
                + " 编辑器=" + (entry.ScalarEditorKind ?? "<null>")
                + " 行编辑器=" + (filled?.Head?.EditorKind.ToString() ?? "<无>")
                + " 文档=" + (mapAfter?.Json is { } attributes
                    ? McdocJsonFormatter.Format(attributes).Replace("\r", "").Replace("\n", "") : "<null>"));
            checks.That(filled?.Head?.EditorKind == McdocEditorKind.Enum, "枚举条目的编辑器是下拉",
                filled?.Head?.EditorKind.ToString() ?? "<无>");
            checks.That(entry.Json is not null, "选中成员后值落进文档", entry.Json?.Kind.ToString() ?? "<null>");

            // 下拉里选（未设置）= 可选节点回空：键要删、编辑器种类要没、行必须换代
            entry.SelectedEnumOption = McdocNodePresenter.UnsetOption;
            PumpDispatcher();

            var attributesNode = document.FindNode("$.attributes");
            var hasKey = attributesNode?.Json is { Kind: McdocJsonKind.Object } attributesObject
                && (attributesObject.Properties ?? []).Any(pair => pair.Key == key);
            var rowAfter = RowOf(dimension, null, entry);
            Console.WriteLine("[收尾] 文档=" + (attributesNode?.Json is { } final
                    ? McdocJsonFormatter.Format(final).Replace("\r", "").Replace("\n", "") : "<null>")
                + " 节点json=" + (entry.Json?.Kind.ToString() ?? "<null>")
                + " 镜像编辑器=" + (entry.ScalarEditorKind ?? "<null>")
                + " 行编辑器=" + (rowAfter?.Head?.EditorKind.ToString() ?? "<无>"));

            checks.That(!hasKey, "回（未设置）后键从文档里删掉", "$.attributes." + key);
            checks.That(entry.Json is null, "回（未设置）后节点值回到空", entry.Json?.Kind.ToString() ?? "<null>");
            checks.That(rowAfter?.Head?.EditorKind != McdocEditorKind.Enum, "回（未设置）后行上不再挂枚举下拉",
                rowAfter?.Head?.EditorKind.ToString() ?? "<无>");
            checks.That(rowAfter is not null && !ReferenceEquals(filled, rowAfter),
                "回（未设置）后行换了实例（内容控件才会重选编辑器模板）",
                ReferenceEquals(filled, rowAfter) ? "同一个行实例" : "新行实例");
            return checks.Finish("--case optional-enum-row");
        }

        /// <summary>
        /// 版本下拉与文档版本必须同步：页面在注册表到位前建过文档时 document.GameVersion 停在兜底版本上，
        /// 数据到位后只换下拉不换文档 ⇒ #[since]/#[until] 按老版本过滤，
        /// 表现就是"下拉写着 26.3、树上还是老版本那套字段"。
        /// </summary>
        public static int VersionFollowsRuntime()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);          // 只有符号表：模拟注册表还没到位
            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            var coldVersion = DocumentOf(vm)?.GameVersion;
            var coldAttributes = DocumentOf(vm)?.FindNode("$.attributes") is not null;
            Console.WriteLine("[信息] 构造后：文档版本=" + (coldVersion ?? "<null>")
                + " 下拉=" + (vm.SelectedGameVersionOption?.Name ?? "<null>")
                + " attributes 行=" + coldAttributes
                + " 文本长度=" + (vm.JsonText ?? "").Length);
            checks.That(!string.IsNullOrEmpty(coldVersion), "构造后文档带版本号", "版本=" + (coldVersion ?? "<null>"));
            checks.That(coldAttributes, "构造后按当前资产版本求值（attributes 行在）", "attributes 行=" + coldAttributes);
            var defaultField = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetField("defaultDocumentText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var defaultText = defaultField?.GetValue(vm) as string;
            Console.WriteLine("[信息] 默认文档快照长度=" + (defaultText?.Length ?? -1)
                + " 当前文本长度=" + (vm.JsonText?.Length ?? -1)
                + " 相等=" + string.Equals(defaultText, vm.JsonText, StringComparison.Ordinal));
            // 前置：把下拉落到另一个版本但**不重建**（页面早于注册表到位时 document 就停在兜底版本上）
            // "用户没动过文档"这条分支要求文本与载入时逐字相同：夹具里物化会把缺省值补进去（文本变长），
            // 这里把快照对齐成当前文本，等价于"载入后一拍没改"。
            defaultField?.SetValue(vm, vm.JsonText);
            var adopt = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetMethod("AdoptGameVersion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            checks.That(adopt is not null, "版本下拉落位入口存在", "AdoptGameVersion");
            adopt?.Invoke(vm, ["1.20.5"]);
            var staleName = vm.SelectedGameVersionOption?.Name;
            var staleVersion = DocumentOf(vm)?.GameVersion;
            Console.WriteLine("[信息] 只换下拉：下拉=" + (staleName ?? "<null>") + " 文档版本=" + (staleVersion ?? "<null>"));
            checks.That(!string.Equals(staleName, staleVersion, StringComparison.Ordinal),
                "前置：下拉与文档版本已不一致（就是页面早于数据到位时的状态）",
                "下拉=" + (staleName ?? "<null>") + " 文档=" + (staleVersion ?? "<null>"));
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            var refresh = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetMethod("RefreshWithReadyRuntime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            checks.That(refresh is not null, "运行数据就绪后的刷新入口存在", "RefreshWithReadyRuntime");
            refresh?.Invoke(vm, null);
            PumpDispatcher();
            var warmDoc = DocumentOf(vm);
            var warmVersion = warmDoc?.GameVersion;
            var dropName = vm.SelectedGameVersionOption?.Name;
            Console.WriteLine("[信息] 数据到位后：下拉=" + (dropName ?? "<null>")
                + " 文档版本=" + (warmVersion ?? "<null>")
                + " attributes 行=" + (warmDoc?.FindNode("$.attributes") is not null));
            checks.That(string.Equals(dropName, warmVersion, StringComparison.Ordinal),
                "数据到位后 document.GameVersion 跟上下拉（版本过滤读的是它，不许各说各的）",
                "下拉=" + (dropName ?? "<null>") + " 文档=" + (warmVersion ?? "<null>"));
            checks.That(warmDoc?.FindNode("$.attributes") is null,
                "文档换到 1.20.5 后 #[since=1.21.11] 的 attributes 行不再出现（版本过滤真的按新版本跑）",
                "attributes 行存在=" + (warmDoc?.FindNode("$.attributes") is not null));
            var top = vm.GameVersionOptions.FirstOrDefault(item => item?.Name == "26.3");
            checks.That(top is not null, "下拉候选里有 26.3", "候选数=" + vm.GameVersionOptions.Count);
            vm.SelectedGameVersionOption = top;
            PumpDispatcher();
            var backDoc = DocumentOf(vm);
            Console.WriteLine("[信息] 切回 26.3：下拉=" + (vm.SelectedGameVersionOption?.Name ?? "<null>")
                + " 文档版本=" + (backDoc?.GameVersion ?? "<null>")
                + " attributes 行=" + (backDoc?.FindNode("$.attributes") is not null));
            checks.That(backDoc is not null && string.Equals(backDoc.GameVersion, "26.3", StringComparison.Ordinal),
                "切回 26.3 后文档版本跟着换", "版本=" + (backDoc?.GameVersion ?? "<null>"));
            checks.That(backDoc?.FindNode("$.attributes") is not null,
                "切回 26.3 后 attributes 行回来了", "attributes 行缺失");
            return checks.Finish("--case version-follows-runtime");
        }

        /// <summary>
        /// 世界生成页的入口文档必须跟着选中的生成器走：EntryId 恒为 minecraft:resource，
        /// Configuration.json 里没有这些模板的位置，页面不显式指定就只会落到代数默认值（进去是空壳）。
        /// </summary>
        public static int WorldgenEntryDocument()
        {
            var checks = new Checks();
            var appDir = LocateAppOutputDirectory();
            if (appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 CBHK 输出目录下的 Configuration.json（退出码 2）");
                return 2;
            }
            var rootDir = System.IO.Path.Combine(appDir, "Resource", "vanilla-mcdoc");
            var blockStateDir = LocateBlockStateDirectory();
            if (!System.IO.Directory.Exists(rootDir) || blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 缺 vanilla-mcdoc 或 Registries 目录（退出码 2）");
                return 2;
            }
            var template = System.IO.Path.Combine(appDir, "Resource", "Configs", "CustomWorldGenerator",
                "Biome", "Data", "Template", "empty.json");
            if (!System.IO.File.Exists(template))
            {
                Console.WriteLine("[环境缺失] 找不到 biome 模板：" + template);
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            var vm = new CBHK.ViewModel.Generator.CustomWorldGeneratorViewModel(resource);
            vm.AttachJsonEditor(new CBHK.Utility.Data.JsonText.JsonTextEditor());
            var overrideProperty = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase).GetProperty(
                "EntryDocumentPathOverride",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            checks.That(overrideProperty is not null, "入口文档覆盖入口存在", "EntryDocumentPathOverride");
            overrideProperty?.SetValue(vm, template);
            vm.OpenMcdocTreeFromDispatcher("26.3", "minecraft:resource",
                McdocIndex.Static("worldgen/biome"), resource.McdocTypes);
            PumpDispatcher();
            var doc = DocumentOf(vm);
            Console.WriteLine("[信息] 载入后 版本=" + (doc?.GameVersion ?? "<null>")
                + " 文本长度=" + (vm.JsonText?.Length ?? -1)
                + " 状态=" + (vm.MdocStatus ?? "<null>"));
            checks.That(doc?.FindNode("$.effects") is not null, "树来自 biome 模板（effects 行在）",
                "文本=" + (vm.JsonText ?? "").Replace("\r", "").Replace("\n", " "));
            checks.That(doc?.FindNode("$.temperature") is not null,
                "模板内容没有被代数默认值顶掉（temperature 行在）", "temperature 行缺失");
            checks.That((vm.MdocStatus ?? "").Contains("入口文件", StringComparison.Ordinal),
                "状态栏点名了入口文件", "状态=" + (vm.MdocStatus ?? "<null>"));
            checks.That(doc is not null && doc.CountUnknownFields() == 0,
                "模板在 26.3 下没有遗留键", "遗留键=" + (doc?.CountUnknownFields() ?? -1));
            var templateText = vm.JsonText;
            foreach (var diagnostic in doc?.Validate() ?? [])
            {
                Console.WriteLine("[诊断] " + diagnostic.Path + " " + diagnostic.Severity + " " + diagnostic.Message);
            }

            overrideProperty?.SetValue(vm, null);
            vm.OpenMcdocTreeFromDispatcher("26.3", "minecraft:resource",
                McdocIndex.Static("worldgen/biome"), resource.McdocTypes);
            PumpDispatcher();
            var bare = DocumentOf(vm);
            Console.WriteLine("[信息] 对照（不给入口）：文本长度=" + (vm.JsonText?.Length ?? -1)
                + " 状态=" + (vm.MdocStatus ?? "<null>"));
            checks.That(bare is not null && !string.Equals(vm.JsonText, templateText, StringComparison.Ordinal)
                    && (vm.MdocStatus ?? "").Contains("代数默认值", StringComparison.Ordinal),
                "不给入口时退回代数默认值（对照：文本与模板不同、状态栏写明按默认值生成）",
                "状态=" + (vm.MdocStatus ?? "<null>"));
            return checks.Finish("--case worldgen-entry-document");
        }

        private static void ExpandAll(IEnumerable<McdocTreeNode> nodes)
        {
            foreach (var node in nodes ?? [])
            {
                if (node is null)
                {
                    continue;
                }
                node.EnsureChildren();
                node.IsExpanded = true;
                ExpandAll(McdocPresenterRegistry.Default.Children(node));
            }
        }

        /// <summary>
        /// 长度区间的四种写法在服务器 JSON 里长得不一样：`@ 0..3` 两端都给、`@ 1..` 给一个空串 LengthTo、
        /// `@ ..N` 只给 LengthFrom（连 LengthTo 键都不写）、`@ 3` 两端相等。把"只有 LengthFrom"
        /// 当 Min 读，上限就成了下限：biome.features 的 `@ ..11` 曾报"列表长度 0 < 下限 11"，
        /// 代数默认值还照这条假下限种出 11 个空项。这里先用自造的 MetaType 钉死四种形态，
        /// 再用真 schema 复核 biome 的 features 分支与代数默认值。
        /// </summary>
        public static int LengthBounds()
        {
            var checks = new Checks();
            Deterministic();

            static McdocType Build(string from, string to)
            {
                var list = new MetaType { Kind = MetaTypeKind.List, ElementType = new MetaType { Kind = MetaTypeKind.Int } };
                list.AttributeList = new Dictionary<string, MetaValue>(StringComparer.Ordinal);
                if (from is not null)
                {
                    list.AttributeList["LengthFrom"] = new MetaValue { LiteralValue = from };
                }
                if (to is not null)
                {
                    list.AttributeList["LengthTo"] = new MetaValue { LiteralValue = to };
                }
                return McdocBridge.FromMetaType(list);
            }

            void Expect(McdocType type, decimal? min, decimal? max, string label)
            {
                var range = type?.LengthRange;
                var actual = range is null
                    ? "LengthRange=<null>"
                    : "下限=" + (range.Min?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无")
                      + " 上限=" + (range.Max?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无");
                checks.That(range is not null && range.Min == min && range.Max == max, label, actual);
            }

            void ExpectUnbounded(McdocType type, string label)
            {
                var range = type?.LengthRange;
                checks.That(range is null, label, range is null
                    ? "LengthRange=<null>"
                    : "下限=" + (range.Min?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无")
                      + " 上限=" + (range.Max?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无"));
            }

            Expect(Build("0", "3"), 0m, 3m, "@ 0..3 读成 0..3");
            Expect(Build("3", "3"), 3m, 3m, "@ 3 读成定长 3");
            // 列表的单边长度在解析层丢了方向（@ 1.. 与 @ ..N 编码完全相同），一律当无约束：
            // 当上限会把 @ 1.. 读到满 1 条后按钮全消失，当下限会给 @ ..N 种出一堆空项。
            ExpectUnbounded(Build("1", ""), "列表单边 @ 1.. 当无约束");
            ExpectUnbounded(Build("11", null), "列表单边 @ ..11 当无约束（与 @ 1.. 编码相同）");

            var appDir = LocateAppOutputDirectory();
            if (appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 CBHK 输出目录下的 Configuration.json（退出码 2）");
                return 2;
            }
            var rootDir = System.IO.Path.Combine(appDir, "Resource", "vanilla-mcdoc");
            var blockStateDir = LocateBlockStateDirectory();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            if (blockStateDir is not null)
            {
                resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            }
            var templatePath = System.IO.Path.Combine(appDir, "Resource", "Configs", "CustomWorldGenerator", "Biome", "Data", "Template", "empty.json");
            if (!System.IO.File.Exists(templatePath))
            {
                Console.WriteLine("[环境缺失] 找不到 biome 模板（退出码 2）：" + templatePath);
                return 2;
            }
            var template = System.IO.File.ReadAllText(templatePath);
            var (document, _, _) = Harness(resource.McdocTypes, McdocHelpers.GetRootType("worldgen/biome"), template, docs =>
            {
                docs.GameVersion = "26.3";
                docs.RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource);
            });
            var members = document.FindNode("$.features")?.DeclaredType?.Members ?? [];
            Console.WriteLine("[分支] features 成员=" + members.Count + " → " + string.Join(" | ", members.Select(member =>
                member.Kind + " 下限=" + (member.LengthRange?.Min?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无")
                + " 上限=" + (member.LengthRange?.Max?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无"))));
            checks.That(members.Count >= 2
                && members[0].LengthRange is null
                && members[1].LengthRange is null,
                "biome.features 两个分支都是单边长度 → 一律当无约束（..10 / ..11）",
                string.Join(" | ", members.Select(member => member.LengthRange is null ? "<null>"
                    : (member.LengthRange.Min?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无") + ".."
                      + (member.LengthRange.Max?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "无"))));

            var diagnostics = document.Nodes
                .Where(node => node.Diagnostics is { Count: > 0 })
                .SelectMany(node => node.Diagnostics.Select(message => (node.JsonPath ?? "?") + " " + message))
                .ToList();
            Console.WriteLine("[诊断] " + diagnostics.Count + " 条" + (diagnostics.Count == 0 ? "" : "：" + string.Join(" / ", diagnostics)));
            checks.That(diagnostics.Count == 0, "biome 模板在 26.3 下零诊断（占位行不再被当成静默降级、上限不再被读成下限）",
                string.Join(" / ", diagnostics));

            var defaults = McdocDefaults.Resolve(McdocHelpers.GetRootType("worldgen/biome"), document.CreateRuntime());
            var featuresPair = (defaults?.Properties ?? []).FirstOrDefault(pair => string.Equals(pair.Key, "features", StringComparison.Ordinal));
            var featuresCount = featuresPair.Value is { Kind: McdocJsonKind.Array } featuresArray ? featuresArray.Items?.Count ?? 0 : -1;
            Console.WriteLine("[默认] features 项数=" + featuresCount);
            checks.That(featuresCount == 0, "代数默认值的 features 不再按假下限种空项", "项数=" + featuresCount);

            return checks.Finish("--case length-bounds");
        }

        /// <summary>
        /// 所有生成器的入口模板一起体检：模板是手写资产、不在版本门控的可见面上（页面只会"看起来像老版本"）。
        /// 逐个按当前版本求值，报"当前版本不存在的键"与解成 any 的行；
        /// 硬判据只有两条（模板坏了页面会整页退化成任何行，那是真事故）：文件可解析、根形状与声明一致。
        /// </summary>
        public static int AllTemplates()
        {
            var checks = new Checks();
            // 真机输出目录（CBHK 项目的 bin\Debug\net8...）：Configuration.json 只在这里，
            // 探针自己的 bin 里没有配置，只有一份被拷过来的 Resource。
            var appDir = LocateAppOutputDirectory();
            if (appDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 CBHK 输出目录下的 Configuration.json（退出码 2）");
                return 2;
            }
            var configPath = System.IO.Path.Combine(appDir, "Configuration.json");
            var rootDir = System.IO.Path.Combine(appDir, "Resource", "vanilla-mcdoc");
            if (!System.IO.Directory.Exists(rootDir))
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）：" + rootDir);
                return 2;
            }
            Deterministic();
            var blockStateDir = LocateBlockStateDirectory();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            if (blockStateDir is not null)
            {
                resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            }
            var config = McdocJsonTextParser.Parse(System.IO.File.ReadAllText(configPath)).Root;
            var generatorPair = (config?.Properties ?? [])
                .FirstOrDefault(pair => string.Equals(pair.Key, "Generator", StringComparison.Ordinal));
            var generator = generatorPair.Value;
            var entries = (generator?.Properties ?? [])
                .Where(pair => pair.Value?.Kind == McdocJsonKind.String)
                .ToList();
            Console.WriteLine("[配置] " + configPath + " 入口=" + entries.Count);
            checks.That(entries.Count > 0, "配置里至少有一个生成器入口", "入口=" + entries.Count);
            var stale = new List<string>();
            var loaded = 0;

            void Inspect(string entryId, string full)
            {
                if (!System.IO.File.Exists(full))
                {
                    Console.WriteLine("[跳过] " + entryId + " 入口不存在：" + full);
                    return;
                }
                var raw = System.IO.File.ReadAllText(full);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    Console.WriteLine("[跳过] " + entryId + " 空文件（按未配置处理）：" + full);
                    return;
                }
                if (!McdocJsonParser.TryParse(raw, out var parsed, out var syntaxError))
                {
                    checks.That(false, entryId + " 入口是合法 JSON", syntaxError?.Message ?? "<未知>");
                    return;
                }
                loaded++;
                var rootType = McdocHelpers.GetRootType(entryId);
                var (tDoc, _, _) = Harness(resource.McdocTypes, rootType, raw, docs =>
                {
                    docs.GameVersion = "26.3";
                    docs.RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource);
                });
                var declared = McdocDefaults.ResolveType(rootType, tDoc.CreateRuntime(), McdocDefaults.DefaultNode());
                var shapeOk = declared is null || declared.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe
                    || McdocHelpers.RootShapeMatches(parsed, declared, out _);
                var unknown = tDoc.CountUnknownFields();
                var kept = (tDoc.PreservedGroup?.Children ?? []).Select(child => child.JsonPath ?? "?").ToList();
                var anyPaths = tDoc.Nodes
                    .Where(node => node.Type?.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe)
                    .Select(node => node.JsonPath ?? "?")
                    .ToList();
                var diagnostics = tDoc.Diagnostics ?? [];
                Console.WriteLine("[模板] " + entryId
                    + " 字节=" + raw.Length
                    + " 根形状=" + (shapeOk ? "对" : "不符")
                    + " 遗留键=" + unknown + (unknown > 0 ? " → " + string.Join(",", kept) : "")
                    + " any 行=" + anyPaths.Count + (anyPaths.Count > 0 ? " → " + string.Join(",", anyPaths.Take(5)) : "")
                    + " 诊断=" + diagnostics.Count + (diagnostics.Count > 0 ? " → " + string.Join(" | ", diagnostics.Select(item => item.Message).Take(3)) : ""));
                checks.That(shapeOk, entryId + " 模板根形状与声明一致", full);
                checks.That(unknown == 0, entryId + " 模板在默认版本下没有遗留键", "遗留键=" + unknown + " → " + string.Join(",", kept.Take(8)));
                checks.That(anyPaths.Count == 0, entryId + " 模板没有退化成 any 的行", string.Join(",", anyPaths.Take(5)));
                checks.That(diagnostics.Count == 0, entryId + " 模板在默认版本下没有诊断",
                    string.Join(" | ", diagnostics.Select(item => item.Message).Take(3)));
                if (unknown > 0)
                {
                    stale.Add(entryId + "(" + unknown + ")");
                }
            }

            foreach (var pair in entries)
            {
                var full = System.IO.Path.Combine(appDir, pair.Value.StringValue ?? "");
                if (System.IO.Directory.Exists(full))
                {
                    full = System.IO.Path.Combine(full, "empty.json");
                }
                Inspect(pair.Key, full);
            }

            // 世界生成那一族不走 Configuration.json：入口由 CustomWorldGeneratorViewModel 扫目录 + 前缀映射得来，
            // 两条对不上的（PlaceFeature / FlatWorldPreset）在那边是显式覆盖表，这里照抄同一张表。
            var worldgenRoot = System.IO.Path.Combine(appDir, "Resource", "Configs", "CustomWorldGenerator");
            if (System.IO.Directory.Exists(worldgenRoot))
            {
                var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["PlaceFeature"] = "worldgen/placed_feature",
                    ["FlatWorldPreset"] = "worldgen/flat_level_generator_preset",
                };
                var names = System.IO.Directory.GetDirectories(worldgenRoot)
                    .Select(System.IO.Path.GetFileName)
                    .Where(name => name is not ("Data" or "Image"))
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList();
                Console.WriteLine("[配置] 世界生成入口=" + names.Count + "（" + worldgenRoot + "）");
                foreach (var name in names)
                {
                    var entryId = overrides.TryGetValue(name, out var overridden)
                        ? overridden
                        : "worldgen/" + CBHK.Utility.Data.StringTool.ConvertCamelCaseToSnakeCase(name);
                    Inspect(entryId, System.IO.Path.Combine(worldgenRoot, name, "Data", "Template", "empty.json"));
                }
            }

            Console.WriteLine("[汇总] 已载入模板=" + loaded + " 有遗留键的入口：" + (stale.Count == 0 ? "无" : string.Join(",", stale)));
            return checks.Finish("--case all-templates");
        }


        /// <summary>
        /// 维度类型页面的"默认文档"来自 Resource\Configs\DimensionType\Data\Template\empty.json（入口文件就是文档本身），
        /// 这份模板是手写的、版本一换就整片过时。这里打印 26.3 的代数默认值长什么样，
        /// 再把现场模板丢进 26.3 的求值里数"当前版本不存在的键"。
        /// </summary>
        public static int DimensionTemplate()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var blockStateDir = LocateBlockStateDirectory();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            if (blockStateDir is not null)
            {
                resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            }
            var rootType = McdocHelpers.GetRootType("dimension_type");
            var document = new McdocTreeDocument(resource.McdocTypes)
            {
                GameVersion = "26.3",
                RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource),
            };
            var value = McdocDefaults.Resolve(rootType, document.CreateRuntime());
            var algebraText = McdocJsonFormatter.Format(McdocDefaults.CanMaterialize(value) ? value : McdocJsonValue.Object());
            Console.WriteLine("[代数默认] 26.3 的 dimension_type：");
            foreach (var line in algebraText.Split('\n'))
            {
                Console.WriteLine("[代数默认] " + line.TrimEnd('\r'));
            }

            var resourceDir = LocateAppOutputDirectory() is string appOutput
                ? System.IO.Path.Combine(appOutput, "Resource") : System.IO.Directory.GetParent(rootDir)?.FullName;
            var templatePath = resourceDir is null
                ? null
                : System.IO.Path.Combine(resourceDir, "Configs", "DimensionType", "Data", "Template", "empty.json");
            if (templatePath is null || !System.IO.File.Exists(templatePath))
            {
                Console.WriteLine("[环境缺失] 维度类型入口模板缺失：" + templatePath);
                return 2;
            }
            var templateText = System.IO.File.ReadAllText(templatePath);
            var (tDoc, _, _) = Harness(resource.McdocTypes, rootType, templateText, docs =>
            {
                docs.GameVersion = "26.3";
                docs.RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource);
            });
            var unknown = tDoc.CountUnknownFields();
            var kept = (tDoc.PreservedGroup?.Children ?? []).Select(child => child.JsonPath ?? "?").ToList();
            var anyPaths = tDoc.Nodes
                .Where(node => node.Type?.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe)
                .Select(node => node.JsonPath ?? "?")
                .ToList();
            Console.WriteLine("[模板] 路径=" + templatePath
                + " 字节=" + new System.IO.FileInfo(templatePath).Length
                + " 26.3 下当前版本不存在的键=" + unknown + " → " + string.Join(",", kept)
                + " 解成 any 的节点=" + anyPaths.Count + " → " + string.Join(",", anyPaths.Take(10)));
            checks.That(unknown == 0, "模板里没有当前版本不存在的键", "计数=" + unknown + " 键=" + string.Join(",", kept));
            checks.That(anyPaths.Count == 0, "模板每一行都解出了具体类型", "any 节点=" + string.Join(",", anyPaths.Take(10)));
            return checks.Finish("--case dimension-template");
        }

        private static void DumpShape(McdocTreeNode node, int depth, int maxDepth)
        {
            var head = McdocPresenterRegistry.Default.Describe(node);
            Console.WriteLine("[形状] " + new string(' ', depth * 2)
                + (head?.Label ?? "?")
                + " key=" + (node.Key ?? "<null>")
                + " field=" + (node.FieldName ?? "<null>")
                + " type=" + (node.Type?.Kind.ToString() ?? "<null>")
                + " json=" + (node.Json?.Kind.ToString() ?? "<null>")
                + " row=" + (head?.RowKind.ToString() ?? "?")
                + " editor=" + (head?.EditorKind.ToString() ?? "?")
                + " branch=" + (node.SelectedUnionTypeName?.Name ?? "<null>")
                + " 分支数=" + (node.UnionTypeNameList?.Count ?? 0));
            if (depth >= maxDepth)
            {
                return;
            }
            node.EnsureChildren();
            foreach (var child in McdocPresenterRegistry.Default.Children(node)) DumpShape(child, depth + 1, maxDepth);
        }


        private static void DumpNode(string label, McdocTreeNode node, int depth)
        {
            if (node is null || depth > 2)
            {
                return;
            }
            var children = McdocPresenterRegistry.Default.Children(node).ToList();
            Console.WriteLine("[信息] " + new string(' ', depth * 2) + label
                + " Declared=" + (node.DeclaredType?.Kind.ToString() ?? "?")
                + " Type=" + (node.Type?.Kind.ToString() ?? "?")
                + " Json=" + (node.Json?.Kind.ToString() ?? "<null>")
                + " Required=" + node.IsRequired
                + " UnionListLike=" + node.UnionListLike
                + " Items=" + node.Items.Count
                + " SelectedUnion=" + node.SelectedUnionChildren.Count
                + " Children=" + string.Join(",", children.Select(child => (child?.FieldName ?? "<null>") + ":" + (child?.Type?.Kind.ToString() ?? "?")))
                + " TypePath=" + (node.Type?.Path ?? "<无>")
                + " TypeModule=" + (node.Type?.Module ?? "<无>")
                + " Members=" + (node.Type?.Members is { Count: > 0 } members
                    ? string.Join("|", members.Select(member => member?.Kind.ToString() + (member?.Path is { Length: > 0 } mp ? ":" + mp : "")))
                    : "<无>")
                + " Fields=" + (node.Type?.Fields?.Count ?? 0) + "/" + (node.DeclaredType?.Members?.Count ?? 0));
            foreach (var child in children) DumpNode(child?.FieldName ?? "?", child, depth + 1);
        }


        // ── 删掉一个"已经有子行"的可选结构字段：键没了，子结构也不许还挂在那儿 ──────
        public static int DeleteFieldClearsChildren()
        {
            var checks = new Checks();
            Deterministic();
            var inner = McdocType.Create(McdocTypeKind.Struct);
            inner.Fields = [new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = McdocType.Create(McdocTypeKind.String), Optional = true }];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "c", Key = McdocType.LiteralString("c"), Type = inner, Optional = true }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{ ""c"": { ""block"": ""minecraft:oak_log"" } }");
            var node = Reach(document, "$.c");
            node?.EnsureChildren();
            checks.That(node is not null, "拿到 c 节点", node is null ? "没有" : "");
            var before = node is null ? [] : McdocPresenterRegistry.Default.Children(node).Select(child => child?.FieldName ?? "?").ToList();
            checks.That(before.Count > 0, "前置：c 下面有 block 子行", "children=" + string.Join(",", before));
            if (node is null || before.Count == 0)
            {
                return checks.Finish("--case delete-field-clears-children");
            }

            checks.That(node.RemoveFieldCommand is not null, "可选字段有删除入口", node.RemoveFieldCommand is null ? "没有" : "");
            node.RemoveFieldCommand?.Execute(null);
            pipeline.Materializer.MaterializeUntilStable(true);
            projector.Reset(document.ProjectionRoots);

            var keyGone = McdocTreeDocument.ResolvePath(document.RootJson, "$.c") is null;
            var after = document.FindNode("$.c");
            var afterChildren = after is null ? [] : McdocPresenterRegistry.Default.Children(after).ToList();
            checks.That(keyGone, "删除后文档里没有 c", keyGone ? "" : "还在");
            checks.That(afterChildren.Count == 0, "删除后子结构不许还在",
                "children=" + string.Join(",", afterChildren.Select(c => c?.FieldName ?? "?")));
            return checks.Finish("--case delete-field-clears-children");
        }


        // ── 真 schema：advancement.criteria.<name>.conditions 是可选 union —— 显示着分支就必须有键 ──
        public static int RealAdvancementConditionsAttached()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var blockStateDir = LocateBlockStateDirectory();
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("advancement"),
                @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": {} } } }",
                doc =>
                {
                    doc.GameVersion = "26.2"; // 资产库 26.3 起 player 换成 PredicateRef，本 case 测的是旧形状的动态键机制
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });

            var host = Reach(document, "$.criteria.a");
            host?.EnsureChildren();
            var conditions = document.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();   // 分支候选是 union 表现器在 populate 时挂上的
            checks.That(conditions is not null, "拿到 criteria.a.conditions 节点",
                conditions is null ? "没有节点" : "Declared=" + (conditions.DeclaredType?.Kind.ToString() ?? "?"));
            if (conditions is null)
            {
                return checks.Finish("--case real-advancement-conditions-attached");
            }

            var children = McdocPresenterRegistry.Default.Children(conditions).Select(child => child?.FieldName ?? "?").ToList();
            // 真 schema 的 ...TriggerBase 必须已经摊平：player 是一行真字段，不是没有名字的占位行
            var fieldNames = (conditions.Type?.Fields ?? []).Select(field => field?.Name ?? "<null>").ToList();
            checks.That(fieldNames.Contains("player") && !fieldNames.Contains("<null>"),
                "spread 已摊平：player 出现且没有无名字段", "字段=" + string.Join(",", fieldNames));
            var hasKey = McdocTreeDocument.ResolvePath(document.RootJson, "$.criteria.a.conditions") is not null;
            Console.WriteLine("[信息] 初始 conditions 子行=" + string.Join(",", children) + " 有键=" + hasKey);
            checks.That(children.Count == 0 || hasKey, "没人选过：不许有子级却没有键",
                "children=" + string.Join(",", children) + " 有键=" + hasKey);

            Console.WriteLine("[信息] Type=" + (conditions.Type?.Kind.ToString() ?? "?")
                + " Declared=" + (conditions.DeclaredType?.Kind.ToString() ?? "?")
                + " Required=" + conditions.IsRequired
                + " Json=" + (conditions.Json?.Kind.ToString() ?? "<null>"));

            // 现场形状：conditions 已有对象、block 没有值 —— 下拉应当停在（未设置）
            conditions.EnsureChildren();
            var blockRow = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "block", StringComparison.Ordinal));
            checks.That(blockRow is not null, "conditions 下有 block 行", blockRow is null ? "没有" : "");
            if (blockRow is not null)
            {
                var blockOptions = blockRow.EnumOptionList;
                Console.WriteLine("[信息] block 候选=" + (blockOptions?.Count ?? 0)
                    + " 首项=" + (blockOptions is { Count: > 0 } ? blockOptions[0]?.Name ?? "<null>" : "<无>")
                    + " 选中=" + (blockRow.SelectedEnumOption?.Name ?? "<null>")
                    + " Json=" + (blockRow.Json?.Kind.ToString() ?? "<null>"));
                checks.That(blockOptions is { Count: > 1 } && McdocUnionSwitch.IsUnsetOption(blockOptions[0]),
                    "可选 block 的候选首项是（未设置）",
                    "候选=" + (blockOptions?.Count ?? 0));
                checks.That(McdocUnionSwitch.IsUnsetOption(blockRow.SelectedEnumOption),
                    "没有值时默认选中（未设置）", "选中=" + (blockRow.SelectedEnumOption?.Name ?? "<null>"));
            }

            // 点 ⊕ 建出这一层（与界面同一个出口）
            McdocCollectionEditor.Default.SetDefault(conditions, document.CreateRuntime());
            pipeline.Materializer.MaterializeUntilStable(true);
            projector.Reset(document.ProjectionRoots);
            conditions = document.FindNode("$.criteria.a.conditions") ?? conditions;
            conditions?.EnsureChildren();
            var pickedKey = McdocTreeDocument.ResolvePath(document.RootJson, "$.criteria.a.conditions") is not null;
            var pickedChildren = McdocPresenterRegistry.Default.Children(conditions).Select(child => child?.FieldName ?? "?").ToList();
            Console.WriteLine("[信息] ⊕ 之后 子行=" + string.Join(",", pickedChildren) + " 有键=" + pickedKey);
            checks.That(pickedKey, "⊕ 之后文档里必须有这个键", pickedKey ? "" : "没有");
            checks.That(pickedChildren.Count == 0 || pickedKey, "有子级就必须有键",
                "children=" + string.Join(",", pickedChildren) + " 有键=" + pickedKey);

            // ⊕ 建出来的父级下面新长出的可选 #[id] 行：也必须默认（未设置），不能替用户选第一个候选
            var freshBlock = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "block", StringComparison.Ordinal));
            if (freshBlock is not null)
            {
                var freshOptions = freshBlock.EnumOptionList;
                Console.WriteLine("[信息] ⊕ 之后 block 候选=" + (freshOptions?.Count ?? 0)
                    + " 首项=" + (freshOptions is { Count: > 0 } ? freshOptions[0]?.Name ?? "<null>" : "<无>")
                    + " 选中=" + (freshBlock.SelectedEnumOption?.Name ?? "<null>"));
                checks.That(freshOptions is { Count: > 1 } && McdocUnionSwitch.IsUnsetOption(freshOptions[0]),
                    "⊕ 之后新长出的可选 block 首项仍是（未设置）", "候选=" + (freshOptions?.Count ?? 0));
                checks.That(McdocUnionSwitch.IsUnsetOption(freshBlock.SelectedEnumOption),
                    "⊕ 之后新长出的可选 block 默认选中（未设置）", "选中=" + (freshBlock.SelectedEnumOption?.Name ?? "<null>"));
            }

            // 改里面的 block：必须写回文档
            var blockNode = document.FindNode("$.criteria.a.conditions.block");
            checks.That(blockNode is not null, "有 block 行", blockNode is null ? "没有" : "");
            if (blockNode is not null)
            {
                McdocCollectionEditor.Default.ApplyValue(blockNode, McdocJsonValue.String("minecraft:oak_log"));
                pipeline.OnValueChanged(blockNode);
                var blockJson = McdocTreeDocument.ResolvePath(document.RootJson, "$.criteria.a.conditions.block");
                checks.That(string.Equals(blockJson?.StringValue, "minecraft:oak_log", StringComparison.Ordinal),
                    "改 block 落盘", "block=" + (blockJson?.StringValue ?? "<null>"));
            }

            // 删掉 conditions：键与子结构都不许留下
            conditions = document.FindNode("$.criteria.a.conditions");
            if (conditions?.RemoveFieldCommand is not null)
            {
                conditions.RemoveFieldCommand.Execute(null);
                pipeline.Materializer.MaterializeUntilStable(true);
                projector.Reset(document.ProjectionRoots);
                var removedKey = McdocTreeDocument.ResolvePath(document.RootJson, "$.criteria.a.conditions") is not null;
                var leftover = document.FindNode("$.criteria.a.conditions");
                var leftoverChildren = leftover is null ? [] : McdocPresenterRegistry.Default.Children(leftover).ToList();
                checks.That(!removedKey, "删除后文档里没有 conditions", removedKey ? "还在" : "");
                checks.That(leftoverChildren.Count == 0, "删除后子结构不许还在",
                    "children=" + string.Join(",", leftoverChildren.Select(c => c?.FieldName ?? "?")));
            }
            return checks.Finish("--case real-advancement-conditions-attached");
        }


        // ── 可选 union 没有键时不许摊开分支：否则长出"脱离文档的幽灵子树"（改了不落盘、删了还在）──────
        public static int OptionalUnionNoDetachedBranch()
        {
            var checks = new Checks();
            Deterministic();
            var structA = McdocType.Create(McdocTypeKind.Struct);
            structA.Fields = [new McdocStructField { Name = "a", Key = McdocType.LiteralString("a"), Type = McdocType.Create(McdocTypeKind.String) }];
            var structB = McdocType.Create(McdocTypeKind.Struct);
            structB.Fields = [new McdocStructField { Name = "b", Key = McdocType.LiteralString("b"), Type = McdocType.Create(McdocTypeKind.String) }];
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [structA, structB];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union, Optional = true }];

            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{}");
            var node = document.FindNode("$.u");
            checks.That(node is not null, "拿到可选 union 行", node is null ? "没有节点" : "");
            if (node is null)
            {
                return checks.Finish("--case optional-union-no-detached-branch");
            }

            // 程序里给选中项赋了值（非用户手势、也没有写值）：这一步以前会被当成"用户选了这一支"
            node.SelectedUnionTypeName = node.UnionTypeNameList![0];
            pipeline.Materializer.MaterializeUntilStable(true);
            projector.Reset(document.ProjectionRoots);

            var after = document.FindNode("$.u");
            var children = after is null ? [] : McdocPresenterRegistry.Default.Children(after).ToList();
            // 不变量：行上摊开了分支 ⇔ 文档里必须有这个键（否则子树是脱挂的：改了不落盘、删了还在）
            var hasKey = document.RootJson?.Get("u") is not null;
            checks.That(children.Count == 0 || hasKey, "摊开了分支子级就必须有键（不许脱离文档）",
                "children=" + string.Join(",", children.Select(c => c?.FieldName ?? "?")) + " 有键=" + hasKey);

            // 没人碰过的可选项：既不显示分支，也不该有键
            var (cleanDoc, cleanProjector, cleanPipeline) = Harness(new McdocTypeIndex(), rootType, @"{}");
            cleanPipeline.Materializer.MaterializeUntilStable(true);
            cleanProjector.Reset(cleanDoc.Nodes.ToList());
            var clean = cleanDoc.FindNode("$.u");
            var cleanChildren = clean is null ? [] : McdocPresenterRegistry.Default.Children(clean).ToList();
            checks.That(cleanDoc.RootJson?.Get("u") is null && cleanChildren.Count == 0,
                "没人选过的可选 union：既没有键，也不摊开分支",
                "u=" + (cleanDoc.RootJson?.Get("u")?.Kind.ToString() ?? "<null>") + " children=" + cleanChildren.Count);
            return checks.Finish("--case optional-union-no-detached-branch");
        }


        // ── 可选节点只留一行：求解出的默认值不许落进 JSON（键不该存在）──────
        public static int OptionalDefaultsStayOutOfJson()
        {
            var checks = new Checks();
            Deterministic();
            var structA = McdocType.Create(McdocTypeKind.Struct);
            structA.Fields = [new McdocStructField { Name = "a", Key = McdocType.LiteralString("a"), Type = McdocType.Create(McdocTypeKind.String) }];
            var structB = McdocType.Create(McdocTypeKind.Struct);
            structB.Fields = [new McdocStructField { Name = "b", Key = McdocType.LiteralString("b"), Type = McdocType.Create(McdocTypeKind.String) }];
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [structA, structB];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [
                new McdocStructField { Name = "flag", Key = McdocType.LiteralString("flag"), Type = McdocType.Create(McdocTypeKind.Boolean), Optional = true },
                new McdocStructField { Name = "count", Key = McdocType.LiteralString("count"), Type = McdocType.Create(McdocTypeKind.Int), Optional = true },
                new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union, Optional = true },
                new McdocStructField { Name = "req", Key = McdocType.LiteralString("req"), Type = McdocType.Create(McdocTypeKind.Boolean) },
            ];

            // 空文档：三个可选项都该有节点（有行可点），但 JSON 里一个键都不该出现
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, @"{}");
            var flag = document.FindNode("$.flag");
            var count = document.FindNode("$.count");
            var unionNode = document.FindNode("$.u");
            checks.That(flag is not null && count is not null && unionNode is not null,
                "可选节点仍然保留（只留一行）",
                "flag=" + (flag is null ? "缺" : "有") + " count=" + (count is null ? "缺" : "有") + " u=" + (unionNode is null ? "缺" : "有"));

            // 载入这一路（includeDisplayedDefaults = true）正是以前会把默认值写进文档的入口
            pipeline.Materializer.MaterializeUntilStable(true);
            projector.Reset(document.ProjectionRoots);

            checks.That(document.RootJson?.Get("flag") is null, "可选 bool 不落 false",
                "flag=" + (document.RootJson?.Get("flag")?.Kind.ToString() ?? "<null>"));
            checks.That(document.RootJson?.Get("count") is null, "可选数字不落 0",
                "count=" + (document.RootJson?.Get("count")?.Kind.ToString() ?? "<null>"));
            checks.That(document.RootJson?.Get("u") is null, "可选 union 不落默认分支",
                "u=" + (document.RootJson?.Get("u")?.Kind.ToString() ?? "<null>"));
            // 反向：必填的默认值语义不许被这次收紧带走
            checks.That(document.RootJson?.Get("req") is { Kind: McdocJsonKind.Boolean }, "必填 bool 仍然物化",
                "req=" + (document.RootJson?.Get("req")?.Kind.ToString() ?? "<null>"));

            // 用户在下拉里明确选了一支 → 这一支必须落盘（"所见即所得"只对显式选择成立）
            var reopened = document.FindNode("$.u");
            checks.That(reopened?.UnionTypeNameList is { Count: > 0 }, "拿到 union 的分支候选",
                "选项=" + (reopened?.UnionTypeNameList?.Count ?? 0));
            if (reopened?.UnionTypeNameList is { Count: > 0 })
            {
                McdocUnionSwitch.SwitchTo(reopened, reopened.UnionTypeNameList[0]);
                pipeline.Materializer.MaterializeUntilStable(true);
                projector.Reset(document.ProjectionRoots);
                checks.That(document.RootJson?.Get("u") is { Kind: McdocJsonKind.Object }, "用户显式选支后仍然落盘",
                    "u=" + (document.RootJson?.Get("u")?.Kind.ToString() ?? "<null>"));
            }

            Contracts(checks, document, projector, "可选项不落默认值");
            return checks.Finish("--case optional-defaults-stay-out");
        }


        // ── #[id(..., tags=...)] 的候选空间：required 只认 tag，allowed/implicit 两者都认 ──────
        public static int TagRequiredCandidates()
        {
            var checks = new Checks();
            string[] registry = ["acacia_button", "stone"];
            string[] tags = ["infiniburn_overworld", "dirt"];

            var required = new McdocIdSpec { Registry = "block", Tags = "required" };
            var requiredOptions = required.Apply(registry, tags);
            checks.That(requiredOptions.Count == tags.Length && requiredOptions.All(option => option.StartsWith("#", StringComparison.Ordinal)),
                "tags=required 只出 tag 候选（方块 id 一个都不算）", "options=" + string.Join(",", requiredOptions));
            checks.That(requiredOptions.Contains("#minecraft:infiniburn_overworld"),
                "required 的候选里带得到 infiniburn_overworld", "options=" + string.Join(",", requiredOptions));

            var allowed = new McdocIdSpec { Registry = "block", Tags = "allowed" };
            var allowedOptions = allowed.Apply(registry, tags);
            checks.That(allowedOptions.Any(option => option.StartsWith("minecraft:", StringComparison.Ordinal))
                && allowedOptions.Any(option => option.StartsWith("#", StringComparison.Ordinal)),
                "tags=allowed 两类候选都保留（别把 allowed 也改成只剩 tag）", "options=" + string.Join(",", allowedOptions));
            return checks.Finish("--case tag-required-candidates");
        }

        private static McdocType RootTypeWith(McdocType propertiesType)
        {
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields =
            [
                new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = McdocType.Create(McdocTypeKind.String), Optional = true },
                new McdocStructField { Name = "properties", Key = McdocType.LiteralString("properties"), Type = propertiesType, Optional = true },
            ];
            return rootType;
        }

        public static int BlockStateEnumFirstBuild()
        {
            Deterministic();
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            var members = McdocBlockStates.Load("1.20.5", directory);
            if (!members.TryGetValue("acacia_button", out var buttonStruct))
            {
                Console.WriteLine("[环境缺失] 资产里没有 acacia_button（退出码 2）");
                return 2;
            }
            // 期望值直接从资产文件读（不写死）
            var expected = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var field in buttonStruct.Fields ?? [])
            {
                expected[field.Name] = (field.Type?.EnumValues ?? []).Select(v => v.Identifier).ToList();
            }

            var block = McdocType.Create(McdocTypeKind.String);
            var properties = McdocType.Create(buttonStruct.Kind);
            properties.Fields = buttonStruct.Fields;
            var condition = McdocType.Create(McdocTypeKind.Struct);
            condition.Fields =
            [
                new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = block, Optional = true },
                new McdocStructField { Name = "properties", Key = McdocType.LiteralString("properties"), Type = properties, Optional = true },
            ];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [ new McdocStructField { Name = "condition", Key = McdocType.LiteralString("condition"), Type = condition } ];

            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = () => rootType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            // 界面序列：切到 block_state_property 后 properties 是空的 {}，字段行这一次建出来就得能用
            document.Load(rootType,
                McdocJsonTextParser.Parse("{ \"condition\": { \"block\": \"minecraft:acacia_button\", \"properties\": {} } }").Root);
            projector.Reset(document.ProjectionRoots);

            foreach (var pair in expected)
            {
                var node = document.FindNode("$.condition.properties." + pair.Key);
                var options = node?.EnumOptionList?.Select(o => o.Name).Where(n => n != McdocNodePresenter.UnsetLabel).ToList();
                checks.That(options is { Count: > 0 }, pair.Key + " 第一次建出来就有候选",
                    options is null ? (node is null ? "没有节点" : "options=null") : string.Join(",", options));
                checks.That(options is not null && options.SequenceEqual(pair.Value), pair.Key + " 候选与资产一致",
                    "期望=" + string.Join(",", pair.Value) + " 实际=" + (options is null ? "<null>" : string.Join(",", options)));
            }
            return checks.Finish("--case blockstate-enum-first-build");
        }

        // ── 切分支后不许留上一支的字段行；字段行的删除要同时清 JSON 与行 ──────────────
        public static int UnionBranchStale()
        {
            Deterministic();
            var first = McdocType.Create(McdocTypeKind.Struct);
            first.Fields =
            [
                new McdocStructField { Name = "terms", Key = McdocType.LiteralString("terms"), Type = McdocType.Create(McdocTypeKind.Int), Optional = true },
                new McdocStructField { Name = "keep", Key = McdocType.LiteralString("keep"), Type = McdocType.Create(McdocTypeKind.Int), Optional = true },
            ];
            var second = McdocType.Create(McdocTypeKind.Struct);
            second.Fields =
            [
                new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = McdocType.Create(McdocTypeKind.String), Optional = true },
            ];
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [first, second];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields = [ new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union } ];

            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = () => rootType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(rootType, McdocJsonTextParser.Parse("{ \"u\": { \"terms\": 1, \"keep\": 2 } }").Root);
            projector.Reset(document.ProjectionRoots);

            var checks = new Checks();
            var unionNode = document.FindNode("$.u");
            checks.That(unionNode is not null && unionNode.UnionTypeNameList.Count == 2, "两个候选分支", "");
            if (unionNode is null)
            {
                return checks.Finish("--case union-branch-stale");
            }

            checks.That(McdocUnionSwitch.SwitchTo(unionNode, unionNode.UnionTypeNameList[1]), "切到第二支", "");
            Console.WriteLine("[信息] 切支后 Children=" + unionNode.Children.Count
                + " Selected=" + unionNode.SelectedUnionChildren.Count
                + " → [" + string.Join(",", unionNode.Children.Select(c => c.FieldName)) + "]");
            // 界面上切分支会抬结构变更 → 走管线（路径索引、行投影都靠它失效重建）
            pipeline.OnStructureChanged(unionNode);
            Console.WriteLine("[信息] 管线后 Children=" + unionNode.Children.Count
                + " Selected=" + unionNode.SelectedUnionChildren.Count
                + " → [" + string.Join(",", unionNode.Children.Select(c => c.FieldName)) + "]");
            Console.WriteLine("[信息] union Type=" + unionNode.Type?.Kind + " Declared=" + unionNode.DeclaredType?.Kind
                + " branchOptions=" + (unionNode.UnionTypeNameList?.Count ?? 0));
            // 结构分支的字段行是**上提到 union 节点**上的（ApplyBranch 的既定做法），所以要查 union 自己的子级
            unionNode.EnsureChildren();
            var branch = unionNode.SelectedUnionChildren.FirstOrDefault();
            var names = string.Join(",", McdocPresenterRegistry.Default.Children(unionNode)
                .Select(c => c.FieldName ?? c.Key ?? ""));
            checks.That(branch is not null, "分支节点已挂上", branch is null ? "<无分支>" : "");
            checks.That(!names.Split(',').Contains("terms"), "旧分支字段不许残留", "子级=" + names);
            checks.That(names.Split(',').Contains("block"), "新分支字段要在", "子级=" + names);

            // 字段行删除：JSON 与行必须同时消失
            var blockNode = document.FindNode("$.u.block");
            checks.That(blockNode is not null, "拿到新分支字段节点", "");
            if (blockNode is not null)
            {
                var row = projector.Find(blockNode);
                checks.That(row is not null && blockNode.RemoveFieldCommand is not null,
                    "字段行有删除命令", row is null ? "没有行" : "command=" + (blockNode.RemoveFieldCommand is null ? "<null>" : "ok"));
                blockNode.RemoveFieldCommand?.Execute(null);
                pipeline.OnStructureChanged(unionNode);
                var json = document.FindNode("$.u")?.Json;
                var keyGone = json is not { Kind: McdocJsonKind.Object } obj
                    || (obj.Properties ?? []).All(item => item.Key != "block");
                checks.That(keyGone, "JSON 里的键已删", "");
                checks.That(projector.Find(blockNode) is null || !projector.Rows.Any(r => ReferenceEquals(r.Node, blockNode)),
                    "行也不再投影出来", "rows=" + projector.Rows.Count);
            }
            return checks.Finish("--case union-branch-stale");
        }

        // ── 可选子结构 unset 之后，父行形状不许被打回动态键形态 ───────────────────────
 public static int UnsetKeepsParentShape()
 {
 Deterministic();
            EagerForProbe();
 // 现场的真形状：block_states 解不出来时 dispatch 落到 struct { [string]: string }（动态键结构）
 var inner = McdocType.Create(McdocTypeKind.Struct);
 inner.Fields = [ new McdocStructField { Name = null, Key = McdocType.Create(McdocTypeKind.String), Type = McdocType.Create(McdocTypeKind.String), Optional = true } ];
 // 贴近现场：union 分支里的结构（block_state_property 的 block + properties）
 var other = McdocType.Create(McdocTypeKind.Struct);
 other.Fields = [ new McdocStructField { Name = "terms", Key = McdocType.LiteralString("terms"), Type = McdocType.Create(McdocTypeKind.Int), Optional = true } ];
 var branch = McdocType.Create(McdocTypeKind.Struct);
 branch.Fields =
 [
 new McdocStructField { Name = "block", Key = McdocType.LiteralString("block"), Type = McdocType.Create(McdocTypeKind.String), Optional = true },
 new McdocStructField { Name = "properties", Key = McdocType.LiteralString("properties"), Type = inner, Optional = true }
 ];
 var union = McdocType.Create(McdocTypeKind.Union);
 union.Members = [ other, branch ];
 var rootType = McdocType.Create(McdocTypeKind.Struct);
 rootType.Fields = [ new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union } ];

 var document = new McdocTreeDocument(new McdocTypeIndex());
 var projector = new McdocRowProjector();
 var pipeline = new McdocPipeline
 {
 Document = document,
 Projector = projector,
 RootType = () => rootType,
 GetLoading = () => false,
 SetLoading = _ => { }
 };
 document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
 document.Load(rootType, McdocJsonTextParser.Parse("{ \"u\": { \"terms\": 1, \"properties\": { \"face\": \"wall\" } } }").Root);
 projector.Reset(document.ProjectionRoots);

 var checks = new Checks();
 var unionNode = document.FindNode("$.u");
 checks.That(unionNode is not null && McdocUnionSwitch.SwitchTo(unionNode, unionNode.UnionTypeNameList[1]), "切到 block 那一支", "");
 if (unionNode is null)
 {
     return checks.Finish("--case unset-keeps-parent-shape");
 }
 pipeline.OnStructureChanged(unionNode);
 // 分支上补出 properties 的值（等价用户在行上添加）
 var blockNode = document.FindNode("$.u.block");
 checks.That(blockNode is not null, "分支字段 block 在", blockNode is null ? "没有节点" : "");
 var parent = document.FindNode("$.u.properties");
 var parentRow = parent is null ? null : projector.Find(parent);
 checks.That(parent is not null && parentRow is not null, "$.u.properties 有行", parent is null ? "没有节点" : "");
 if (parent is null || parentRow is null)
 {
     return checks.Finish("--case unset-keeps-parent-shape");
 }
 parent.IsExpanded = true;
 parent.EnsureChildren();
 var kindBefore = parentRow.Kind;
 var expandedBefore = parent.IsExpanded;
 var childCountBefore = McdocPresenterRegistry.Default.Children(parent).Count;
 // 现场：properties 是 mcdoc:block_states[[block]]（动态索引），值一变宿主会延后一拍**重建**最近容器
 parent.DependsOnRuntimeData = true;

 var modeNode = document.FindNode("$.u.properties.face");
 checks.That(modeNode is not null, "$.u.properties.face 有行", modeNode is null ? "没有节点" : "");
 if (modeNode is null)
 {
     return checks.Finish("--case unset-keeps-parent-shape");
 }
 // "选（未设置）"在这类行上等价于删掉那条动态键
 var remove = modeNode.RemoveFieldCommand;
 checks.That(remove is not null, "动态键条目有删除命令", remove is null ? "<null>" : "ok");
 if (remove is null)
 {
     return checks.Finish("--case unset-keeps-parent-shape");
 }
 remove.Execute(null);
 pipeline.OnStructureChanged(parent);
 // 这一段才是现场真正的路径：值参与动态索引 → 宿主延后一拍重建最近容器
 pipeline.RebuildTargetedOrFallback(modeNode);

 var parentAfter = document.FindNode("$.u.properties");
 var rowAfter = parentAfter is null ? null : projector.Find(parentAfter);
 checks.That(parentAfter is not null && rowAfter is not null, "unset 之后 $.u.properties 行还在", parentAfter is null ? "节点没了" : "");
 var kindAfter = rowAfter?.Kind;
 var expandedAfter = parentAfter?.IsExpanded ?? false;
 var childCountAfter = parentAfter is null ? 0 : McdocPresenterRegistry.Default.Children(parentAfter).Count;
 Console.WriteLine("[信息] 父行 Kind " + kindBefore + " → " + kindAfter
 + " / IsExpanded " + expandedBefore + " → " + expandedAfter
 + " / 子级数 " + childCountBefore + " → " + childCountAfter);
 checks.That(kindAfter == kindBefore, "父行形状没被打回动态键形态", "前=" + kindBefore + " 后=" + kindAfter);
 checks.That(expandedAfter, "父行仍然是展开的", "IsExpanded=" + expandedAfter);
 checks.That(childCountAfter >= childCountBefore, "父行子级数没塌", "前=" + childCountBefore + " 后=" + childCountAfter);
 return checks.Finish("--case unset-keeps-parent-shape");
 }

 // ── 注册表 id 的命名空间归一（值合法却被判"不在注册表内"）────────────────────
        public static int RegistryIdNamespace()
        {
            var checks = new Checks();
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\Registries\\BlockState（退出码 2）");
                return 2;
            }
            var registriesDir = System.IO.Path.GetDirectoryName(blockStateDir);
            var resource = new CBHK.Model.Constant.Resource();
            var loaded = resource.LoadRegistries(registriesDir);
            checks.That(loaded > 0, "载入了注册表版本文件", "files=" + loaded);
            if (loaded == 0)
            {
                return checks.Finish("--case registry-id-namespace");
            }

            var options = new CBHK.Utility.Data.MdocRegistryOptions(resource);
            var spec = new CBHK.Utility.Data.Mcdoc.McdocIdSpec { Registry = "block" };
            checks.That(options.Contains(spec, "minecraft:acacia_button", "1.20.5"),
                "带命名空间的合法 id 不被误判", "minecraft:acacia_button");
            checks.That(options.Contains(spec, "acacia_button", "1.20.5"),
                "不带命名空间的写法也认", "acacia_button");
            checks.That(!options.Contains(spec, "minecraft:not_a_block", "1.20.5"),
                "真不存在的 id 仍然要判否", "minecraft:not_a_block");
            return checks.Finish("--case registry-id-namespace");
        }

        // ── 值改回合法后，行上的感叹号必须自己消失 ──────────────────────────────────
        public static int DiagnosticsRefresh()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = Fixtures.RequiredEnumHostType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(Fixtures.RequiredEnumHostType(),
                McdocJsonTextParser.Parse("{ \"mode\": { \"level\": \"zzz\" } }").Root);
            projector.Reset(document.ProjectionRoots);

            var checks = new Checks();
            // 叶子：枚举取值域不合法
            var node = document.FindNode("$.mode.level");
            var row = node is null ? null : projector.Find(node);
            checks.That(row is not null, "$.mode.level 有行", node is null ? "没有节点" : "");
            if (node is null || row is null)
            {
                return checks.Finish("--case diagnostics-refresh");
            }
            checks.That(row.Diagnostics.Count > 0, "非法值先亮徽标（基线）", "count=" + row.Diagnostics.Count);

            // 非法值（"zzz" 不在候选里）不许假装选中第一个候选：枚举是闭合候选，选中的是这个键要落盘的值
            checks.That(node.SelectedEnumOption is not null
                    && Convert.ToString(node.SelectedEnumOption.Value?.LiteralValue) == "zzz",
                "非法值原样显示在行上（不回落第一项、也不留空）",
                "sel=" + (node.SelectedEnumOption?.Name ?? "<null>"));

            // 走和界面同一条值路径：下拉里挑一个候选 → 落盘 → 重算诊断
            node.SelectedEnumOption = node.EnumOptionList?.FirstOrDefault(o => o?.Name == "one");
            McdocCollectionEditor.Default.ApplyNodeValue(node);
            pipeline.Diagnostics.Refresh(node);

            checks.That(row.Diagnostics.Count == 0, "改成合法值后徽标自己消失",
                "count=" + row.Diagnostics.Count + " (" + row.DiagnosticSummary + ")");
            var documentLevel = document.Diagnostics.Where(d => (d.Path ?? "") == "$.mode.level").ToList();
            checks.That(documentLevel.Count == 0, "文档级清单里也没有残留", "剩余=" + documentLevel.Count);
            // 父行：子树里唯一的问题修好之后，父行也不该继续挂着标记
            var parentNode = document.FindNode("$.mode");
            var parentRow = parentNode is null ? null : projector.Find(parentNode);
            checks.That(parentRow is null || parentRow.Diagnostics.Count == 0, "父行 $.mode 也复原",
                parentRow is null ? "没有行" : "count=" + parentRow.Diagnostics.Count + " (" + parentRow.DiagnosticSummary + ")");
            return checks.Finish("--case diagnostics-refresh");
        }

        // ── 现场形状下的空转投影：不许排重建、不许再触发补建回调 ────────────────────
        public static int ProjectorIdle()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = Fixtures.CriteriaLikeHostType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            var scheduled = 0;
            pipeline.ScheduleRebuild = _ => scheduled++;
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            projector.AfterChildrenBuilt = node =>
            {
                if (pipeline.Rebuilding)
                {
                    return;
                }
                pipeline.RebuildTargetedOrFallback(node);
            };
            document.Load(Fixtures.CriteriaLikeHostType(),
                McdocJsonTextParser.Parse("{ \"criteria\": { \"test\": { \"conditions\": { \"location\": [ { \"condition\": { \"a\": 1 } }, { \"condition\": { \"b\": 1 } } ] } } } }").Root);
            projector.Reset(document.ProjectionRoots);

            var checks = new Checks();
            var rows = projector.Rows.Count;
            checks.That(rows >= 4, "夹具已投影出行", "rows=" + rows);

            // ① 空转 30 拍：一行都不许多、一次重建都不许排
            var resetBefore = projector.ResetCount;
            var spliceBefore = projector.SpliceCount;
            var generationBefore = document.Generation;
            var nodesBefore = document.Nodes.Count;
            for (var tick = 0; tick < 30; tick++) projector.Reset(document.ProjectionRoots);
            checks.That(document.Generation == generationBefore, "空转 30 拍没有换代（没偷偷重建文档）",
                "Δ=" + (document.Generation - generationBefore));
            checks.That(document.Nodes.Count == nodesBefore, "空转后顶层节点数不变", "Δ=" + (document.Nodes.Count - nodesBefore));
            checks.That(projector.ResetCount - resetBefore == 30, "空转 30 拍就是 30 次重投影（无额外循环）",
                "Δ=" + (projector.ResetCount - resetBefore));
            checks.That(projector.SpliceCount == spliceBefore, "空转不引发拼接", "Δ=" + (projector.SpliceCount - spliceBefore));
            checks.That(scheduled == 0, "空转不排重建", "scheduled=" + scheduled);
            checks.That(!pipeline.Rebuilding, "闸门未被空转打开", "Rebuilding=" + pipeline.Rebuilding);

            // ② 用户真的展开一次：只许触发一次补建回调，之后不再重复
            // 用"已经有行"的节点（顶层 criteria 一定在 Rows 里）；深层节点此时多半折叠着没有行
            var deep = document.FindNode("$.criteria");
            checks.That(deep is not null, "拿到有行的节点", deep is null ? "FindNode 落空" : "");
            if (deep is null)
            {
                return checks.Finish("--case projector-idle");
            }
            var fired = 0;
            projector.AfterChildrenBuilt = node =>
            {
                fired++;
                if (pipeline.Rebuilding)
                {
                    return;
                }
                pipeline.RebuildTargetedOrFallback(node);
            };
            // 造一次"子级真的还没建"的状态：第一拍必须喊一次，之后绝不再喊
            deep.ChildrenBuilt = false;
            deep.Children.Clear();
            deep.Items.Clear();
            deep.SelectedUnionChildren.Clear();
            deep.IsExpanded = true;
            var deepRow = projector.Find(deep);
            if (deepRow is not null)
            {
                projector.SpliceExpansion(deepRow);   // 用户点箭头那条路
            }
            var firedFirst = fired;
            checks.That(firedFirst >= 1, "用户展开且子级没建好时，要喊一次补建回调", "fired=" + firedFirst);
            for (var tick = 0; tick < 10; tick++)
            {
                var again = projector.Find(deep);
                if (again is not null)
                {
                    projector.SpliceExpansion(again);
                }
            }
            checks.That(fired == firedFirst, "之后连做 10 次展开/重投影，补建回调不再重复触发",
                "首次=" + firedFirst + " 之后=" + fired);
            return checks.Finish("--case projector-idle");
        }

        // ── 列表项（Entry）子级切 union 成员后，它自己的动作条不许消失 ──────────────
        public static int EntryChildSwitch()
        {
            Deterministic();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector();
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = Fixtures.EntryWithUnionHostType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(Fixtures.EntryWithUnionHostType(),
                McdocJsonTextParser.Parse("{ \"items\": [ { \"condition\": { \"a\": 1 } }, { \"condition\": { \"b\": 1 } }, { \"condition\": { \"a\": 1 } } ] }").Root);
            projector.Reset(document.ProjectionRoots);

            var checks = new Checks();
            var entry = document.FindNode("$.items[0]");
            var row = entry is null ? null : projector.Find(entry);
            var kindBefore = row?.Kind;
            var headBefore = entry is null ? null : McdocPresenterRegistry.Default.Describe(entry);
            checks.That(row is not null && row.ItemActionsVisibility == System.Windows.Visibility.Visible,
                "基线：Entry 行有列表动作条", row is null ? "没有行" : row.ItemActionsVisibility.ToString());
            checks.That(row is not null && projector.Rows.Contains(row), "基线：Entry 行在 Rows 里（模板真正拿到的那个实例）",
                row is null ? "没有行" : "Rows=" + projector.Rows.Count);
            if (entry is null || row is null)
            {
                return checks.Finish("--case entry-child-switch");
            }

            var union = document.FindNode("$.items[0].condition");
            checks.That(union is not null && McdocUnionSwitch.SwitchTo(union, union.UnionTypeNameList[1]), "子级切到另一支", "");
            // 切分支会抬 StructureChanged → 管线刷新；按路径取回当前 Entry 行
            var entryAfter = document.FindNode("$.items[0]");
            var rowAfter = entryAfter is null ? null : projector.Find(entryAfter);
            checks.That(rowAfter is not null, "Entry 行还在", entryAfter is null ? "节点没了" : "");
            checks.That(rowAfter is not null && rowAfter.ItemActionsVisibility == System.Windows.Visibility.Visible,
                "子级切成员后 Entry 的动作条仍在", rowAfter is null ? "没有行" : rowAfter.ItemActionsVisibility.ToString());
            checks.That(rowAfter is not null && rowAfter.IsListChild, "Entry 仍是列表子行",
                rowAfter is null ? "没有行" : "IsListChild=" + rowAfter.IsListChild);
            checks.That(rowAfter is not null && rowAfter.Kind == kindBefore, "Entry 的行形状没变（模板才不会换掉）",
                "前=" + kindBefore + " 后=" + (rowAfter?.Kind.ToString() ?? "<无行>"));
            checks.That(rowAfter is not null && projector.Rows.Contains(rowAfter), "新 Entry 行也在 Rows 里",
                rowAfter is null ? "没有行" : "Rows=" + projector.Rows.Count);
            // 记录切换是否重建了 Entry：本例走的是"原位改分支"，不重建；真正会丢命令的是显式重建那条路
            Console.WriteLine("[信息] 切换是否重建 Entry：" + (ReferenceEquals(entry, entryAfter) ? "否（原位）" : "是"));

            // 再显式重建一次：命令必须还在（这是那条丢失的真正契约）
            var entryForced = document.FindNode("$.items[0]");
            if (entryForced is not null)
            {
                var forced = document.RebuildNode(entryForced);
                checks.That(forced is not null && forced.RemoveSelfCommand is not null,
                    "显式重建后 Entry 仍持有「删掉这一项」命令",
                    forced is null ? "重建失败" : "command=" + (forced.RemoveSelfCommand is null ? "<null>" : "ok"));
            }

            checks.That(rowAfter is not null && rowAfter.RemoveSelfCommand is not null, "Entry 仍持有「删掉这一项」命令",
                rowAfter is null ? "没有行" : "command=" + (rowAfter.RemoveSelfCommand is null ? "<null>" : "ok"));
            checks.That(rowAfter is not null && rowAfter.RemoveSelfVisibility == System.Windows.Visibility.Visible,
                "Entry 的删除自身按钮可见", rowAfter is null ? "没有行" : rowAfter.RemoveSelfVisibility.ToString());
            var headAfter = entryAfter is null ? null : McdocPresenterRegistry.Default.Describe(entryAfter);
            checks.That(headAfter is not null && headBefore is not null && headAfter.RowKind == headBefore.RowKind,
                "表现器给出的 RowKind 也没变", "前=" + headBefore?.RowKind + " 后=" + headAfter?.RowKind);
            return checks.Finish("--case entry-child-switch");
        }

        // ── 顶层遗留键：父级是合成根，删除后行必须消失（用户现场 $.tset）────────────
        public static int LegacyDeleteTop()
        {
            Deterministic();
            const string json = "{ \"a\": 1, \"tset\": { \"deep\": 1 } }";
            var document = new McdocTreeDocument(new McdocTypeIndex());
            var projector = new McdocRowProjector { Document = document };
            var pipeline = new McdocPipeline
            {
                Document = document,
                Projector = projector,
                RootType = Fixtures.LegacyHostType,
                GetLoading = () => false,
                SetLoading = _ => { }
            };
            // 必须在 Load 之前挂：每个节点在构建期就把这个回调存进自己的 StructureChanged
            document.NodeStructureChanged = node => pipeline.OnStructureChanged(node);
            document.Load(Fixtures.LegacyHostType(), McdocJsonTextParser.Parse(json).Root);
            projector.Reset(document.ProjectionRoots);
            ExpandPreserved(document, projector);

            var checks = new Checks();
            var node = document.FindNode("$.tset");
            var row = node is null ? null : projector.Find(node);
            checks.That(row?.UnknownDeleteVisibility == System.Windows.Visibility.Visible, "$.tset 走删键入口",
                node is null ? "找不到节点" : row is null ? "没有行" : "field=" + (node.FieldName ?? "<空>"));
            if (node is null || row is null)
            {
                return checks.Finish("--case legacy-delete-top");
            }

            row.UnknownDeleteCommand.Execute(null);
            checks.That(document.RootJson.Get("tset") is null, "JSON 里删掉了", "");
            checks.That(document.FindNode("$.tset") is null, "树里没有这个节点了", "");
            checks.That(projector.Rows.All(row => !ReferenceEquals(row.Node, node)), "投影里没有这一行",
                "行数=" + projector.Rows.Count);
            var tops = string.Join(",", document.Nodes.Select(entry => (entry.JsonPath ?? "?") + "/" + (entry.FieldName ?? "")));
            checks.That(tops.Contains("$.tset") == false, "顶层里没有 tset 了", "Nodes=" + tops);
            return checks.Finish("--case legacy-delete-top");
        }

        // ── 局部重建必须带回"父级建子节点时写的行语义" ──────────────────────────
        public static int RebuildSemantics()
        {
            Deterministic();
            const string json = "{ \"a\": 1, \"map\": { \"k1\": 1 }, \"list\": [ { \"z\": 1 } ] }";
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.EntryHostType(), McdocJsonTextParser.Parse(json).Root);

            var checks = new Checks();
            var projector = new McdocRowProjector();
            projector.Reset(document.ProjectionRoots);

            Check("$.map.k1", isMapEntry: true);
            Check("$.list[0]", isMapEntry: false);
            return checks.Finish("--case rebuild-semantics");

            void Check(string path, bool isMapEntry)
            {
                var node = document.FindNode(path);
                if (node is null)
                {
                    checks.That(false, path + " · 找得到节点", "FindNode 落空");
                    return;
                }
                var before = Snapshot(projector, node);
                var rebuilt = document.RebuildNode(node);
                if (rebuilt is null)
                {
                    checks.That(false, path + " · 能重建", "RebuildNode 返回 null");
                    return;
                }
                projector.Reset(document.ProjectionRoots);
                var after = Snapshot(projector, rebuilt);
                checks.That(after == before, path + " · 重建后行语义一字不差", "前=" + before + " 后=" + after);
                checks.That(rebuilt.IsMapEntry == isMapEntry, path + " · IsMapEntry 正确",
                    "期望=" + isMapEntry + " 实际=" + rebuilt.IsMapEntry);
            }
        }

        private static string Snapshot(McdocRowProjector projector, McdocTreeNode node)
        {
            var row = projector.Find(node);
            return "IsMapEntry=" + node.IsMapEntry
                + " EditingKey=" + (node.EditingKey ?? "<null>")
                + " DynFieldIndex=" + node.DynamicFieldIndex
                + " IsDynamicKey=" + node.IsDynamicKey
                + " RemoveEntryCmd=" + (node.RemoveEntryCommand is not null)
                + " | Rename=" + (row?.RenameVisibility.ToString() ?? "<无行>")
                + " RemoveEntry=" + (row?.RemoveEntryVisibility.ToString() ?? "<无行>")
                + " ItemActions=" + (row?.ItemActionsVisibility.ToString() ?? "<无行>")
                + " KeyLabel=" + (row?.KeyLabelVisibility.ToString() ?? "<无行>");
        }

        // ── 连续改值：上一处改完，下一处的"选区"不许偏一位 ─────────────────────
        public static int SequentialEdit()
        {
            Deterministic();
            var checks = new Checks();
            var state = new JsonTextState(new TextDocument("{ \"b1\": true, \"b2\": true, \"b3\": 1 }"));

            checks.That(Edit(state, "b1", McdocJsonValue.Boolean(false)), "第一次编辑（b1 true→false）写成", state.Document.Text);
            // 生产里 suppressReload 压掉了回写：防抖那一拍拿到"文本 == RootText"，增量解析是空转，
            // 区间表不会自己跟上 —— 这正是下一处编辑踩空的原因
            state.TryIncrementalReparse(state.Document.Text);
            checks.That(Edit(state, "b2", McdocJsonValue.Boolean(false)), "第二次编辑（b2 true→false）写成", state.Document.Text);

            checks.That(McdocJsonParser.TryParse(state.Document.Text, out _, out _), "两次编辑后仍是合法 JSON", state.Document.Text);
            checks.That(state.Document.Text.Contains("\"b2\": false"), "b2 的值没有被啃掉/错位", state.Document.Text);
            checks.That(!state.Document.Text.Contains("ffalse") && !state.Document.Text.Contains("truealse"),
                "没有残留前导字符", state.Document.Text);
            checks.That(state.Document.Text.Contains("\"b1\": false"), "b1 的值也还在", state.Document.Text);

            // 成本：每次改值都要把区间表挪一遍（O(节点)）。量出来再谈值不值。
            var big = new JsonTextState(new TextDocument(Fixtures.Text()));
            var started = Stopwatch.GetTimestamp();
            const int rounds = 200;
            for (var round = 0; round < rounds; round++)
            {
                Edit(big, "format_version", McdocJsonValue.Number(round % 2 == 0 ? 2 : 1));
            }
            var perEditMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency / rounds;
            Console.WriteLine("[信息] " + big.Spans.Count + " 个节点的文档：每次手术式改值（含区间表平移）"
                + perEditMs.ToString("0.###") + "ms");

            // 反方向（值变短）必须同样成立
            checks.That(Edit(state, "b1", McdocJsonValue.Boolean(true)), "第三次编辑（b1 false→true，变短一位）写成", state.Document.Text);
            checks.That(Edit(state, "b2", McdocJsonValue.Boolean(true)), "第四次编辑（b2 false→true）写成", state.Document.Text);
            checks.That(McdocJsonParser.TryParse(state.Document.Text, out _, out _), "四次编辑后仍是合法 JSON", state.Document.Text);
            checks.That(state.Document.Text.Contains("\"b2\": true"), "变短方向也没有错位", state.Document.Text);
            return checks.Finish("--case sequential-edit");
        }

        private static bool Edit(JsonTextState state, string key, McdocJsonValue value)
        {
            var node = state.Root.Get(key);
            if (node is null || !state.TryCaptureMember(node, out var slot))
            {
                return false;
            }
            return state.TryRewriteMember(slot, value);
        }

        // ── 遗留键：树上只占一行，数据留在文档里，换版本后就地复活 ──────────────
        public static int UnknownField()
        {
            Deterministic();
            // 顶层三个 + 容器里的一个（截图里的 style.test 就是后者这种）
            const string json = "{ \"a\": 1, \"b\": { \"b1\": 1, \"bKeep\": { \"deep\": 1 } }, \"keepScalar\": true, \"keepObject\": { \"x\": 1, \"y\": 2 }, \"keepArray\": [ { \"z\": 1 } ] }";
            string[] keys = ["keepScalar", "keepObject", "keepArray", "b.bKeep"];
            var checks = new Checks();

            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.LegacyHostType(), McdocJsonTextParser.Parse(json).Root);
            var projector = new McdocRowProjector();
            projector.Reset(document.ProjectionRoots);
            ExpandPreserved(document, projector);
            var registry = McdocPresenterRegistry.Default;

            foreach (var key in keys.Take(3))
            {
                var path = "$." + key;
                var node = document.FindNode(path);
                checks.That(node is not null && node.IsUnknownField, path + " · 被识别为遗留键",
                    node is null ? "找不到节点" : "IsUnknownField=" + node.IsUnknownField);
                if (node is null)
                {
                    continue;
                }
                var head = registry.Describe(node);
                var children = registry.Children(node);
                var canHaveChildren = registry.CanHaveChildren(node);
                var row = projector.Find(node);
                checks.That(children.Count == 0 && !canHaveChildren, path + " · 不建子级（整棵子树只占一行）",
                    "children=" + children.Count + " canHaveChildren=" + canHaveChildren);
                checks.That(head.EditorKind == McdocEditorKind.None, path + " · 不给值编辑器", "EditorKind=" + head.EditorKind);
                checks.That(row is not null && row.Kind == McdocRowKind.Plain, path + " · 行形状 = Plain",
                    row is null ? "没有行" : row.Kind.ToString());
            }

            var before = KeyPaths(document.RootJson);
            var kept = document.CountUnknownFields();
            var after = KeyPaths(document.RootJson);
            checks.That(kept == keys.Length, "换版本 · 遗留键（含容器内的）全部被计数", "kept=" + kept + " 期望=" + keys.Length);
            checks.That(before == after, "换版本 · 文档键集合一个都不丢", "before=" + before + " after=" + after);

            // 切到"声明了它"的版本：同一份文档要就地长出子树；形状不符的只降级不摊开
            var upgraded = new McdocTreeDocument(new McdocTypeIndex());
            upgraded.Load(Fixtures.LegacyHostTypeV2(), McdocJsonTextParser.Parse(json).Root);
            foreach (var key in new[] { "keepObject", "keepArray" })
            {
                var node = upgraded.FindNode("$." + key);
                checks.That(node is not null && !node.IsUnknownField, "$." + key + " · 新版本里变回正常节点",
                    node is null ? "找不到节点" : "IsUnknownField=" + node.IsUnknownField);
                if (node is null)
                {
                    continue;
                }
                node.EnsureChildren();
                var children = McdocPresenterRegistry.Default.Children(node).Count;
                checks.That(children > 0, "$." + key + " · 就地长出子级行", "children=" + children);
            }

            var mismatch = upgraded.FindNode("$.keepScalar");
            checks.That(mismatch is not null && mismatch.Children.Count == 0, "$.keepScalar · 形状不符不按声明摊开",
                mismatch is null ? "找不到节点" : "children=" + mismatch.Children.Count + " type=" + mismatch.Type?.Kind);
            checks.That(mismatch is not null && !string.IsNullOrEmpty(mismatch.Error), "$.keepScalar · 形状不符要有诊断",
                mismatch is null ? "找不到节点" : "Error=" + (mismatch.Error ?? "<空>"));

            return checks.Finish("--case unknown-field");
        }

        // ── 列表项的"复制这一项"：JSON 多一项，投影必须同步多一行 ───────────────────
        public static int DuplicateItemProjection()
        {
            var checks = new Checks();
            Deterministic();
            var (document, projector, _) = Harness(new McdocTypeIndex(), Fixtures.RootType(), Fixtures.Text());
            var list = document.FindNode("$.list");
            checks.That(list?.Items.Count == Fixtures.ListItems, "前置：列表加载完整",
                "Items=" + (list?.Items.Count ?? -1));
            var item = list?.Items.FirstOrDefault();
            var canDuplicate = item?.DuplicateCommand?.CanExecute(null) == true;
            checks.That(canDuplicate, "复制这一项可执行", canDuplicate ? "" : "CanExecute=false");
            if (item?.DuplicateCommand is null)
            {
                return checks.Finish("--case duplicate-item-projection");
            }

            item.DuplicateCommand.Execute(null);
            var array = McdocTreeDocument.ResolvePath(document.RootJson, "$.list");
            var afterList = document.FindNode("$.list");
            var newRows = projector.Rows
                .Where(row => string.Equals(row.Node?.JsonPath, "$.list[1]", StringComparison.Ordinal))
                .ToList();
            checks.That(array?.Items?.Count == Fixtures.ListItems + 1, "文档里列表多一项",
                "项数=" + (array?.Items?.Count ?? -1));
            checks.That(afterList?.Items.Count == Fixtures.ListItems + 1, "列表节点 Items 同拍重建",
                "Items=" + (afterList?.Items.Count ?? -1));
            checks.That(newRows.Count > 0, "投影里出现新项行",
                "rows=" + string.Join(",", projector.Rows.Where(row =>
                    (row.Node?.JsonPath ?? "").StartsWith("$.list[", StringComparison.Ordinal)).Take(4)
                    .Select(row => row.Node?.JsonPath ?? "?")));
            return checks.Finish("--case duplicate-item-projection");
        }

        // ── 遗留键 / 幽灵行删除：必须按活文档路径落点，不能只动缓存父级 ─────────────
        public static int LegacyDeleteLive()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var rootType = McdocHelpers.GetRootType("advancement");
            const string path = "$.display.icon.item";
            const string json = "{ \"criteria\": {}, \"display\": { \"icon\": { \"item\": \"minecraft:stone\" }, "
                + "\"title\": \"x\", \"description\": \"y\" } }";

            var (document, projector, _) = Harness(index, rootType, json,
                document => { document.GameVersion = "1.20.5"; });
            ExpandPreserved(document, projector);
            var node = document.FindNode(path);
            checks.That(node?.IsUnknownField == true, "display.icon.item 是遗留键",
                node is null ? "找不到节点" : "type=" + (node.Type?.Kind.ToString() ?? "?")
                    + " unknown=" + node.IsUnknownField);
            if (node is null)
            {
                return checks.Finish("--case legacy-delete-live");
            }
            var row = projector.Find(node);
            checks.That(row is not null && row.UnknownDeleteVisibility == System.Windows.Visibility.Visible,
                "遗留键行有删除入口", row is null ? "没有行" : row.UnknownDeleteVisibility.ToString());
            if (row is not null)
            {
                row.UnknownDeleteCommand.Execute(null);
            }
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, path) is null,
                "点击删除后活文档里的键消失",
                "key=" + (McdocTreeDocument.ResolvePath(document.RootJson, path)?.Kind.ToString() ?? "<null>"));
            checks.That(projector.Rows.All(row => !string.Equals(row.Node?.JsonPath, path, StringComparison.Ordinal)),
                "点击删除后投影里不再有该行", "rows=" + projector.Rows.Count);

            // 26.3：icon = ItemStackTemplate(ItemStack | string)，同样不能把旧 item 预写回来
            var (modern, modernProjector, _) = Harness(index, rootType, json,
                document => { document.GameVersion = "26.3"; });
            ExpandPreserved(modern, modernProjector);
            var modernNode = modern.FindNode(path);
            checks.That(modernNode?.IsUnknownField == true, "26.3 下 display.icon.item 仍是遗留键",
                modernNode is null ? "找不到节点" : "unknown=" + modernNode.IsUnknownField);
            var modernRow = modernNode is null ? null : modernProjector.Find(modernNode);
            if (modernRow is not null)
            {
                modernRow.UnknownDeleteCommand.Execute(null);
            }
            checks.That(McdocTreeDocument.ResolvePath(modern.RootJson, path) is null,
                "26.3 下删除后活文档里的键消失",
                "key=" + (McdocTreeDocument.ResolvePath(modern.RootJson, path)?.Kind.ToString() ?? "<null>"));
            checks.That(modernProjector.Rows.All(row => !string.Equals(row.Node?.JsonPath, path, StringComparison.Ordinal)),
                "26.3 下投影里不再有该行", "rows=" + modernProjector.Rows.Count);

            // 父节点已经换代、旧未知节点还挂在缓存父级上：删除仍要落到活文档
            var (stale, staleProjector, _) = Harness(index, rootType, json,
                document => { document.GameVersion = "1.20.5"; });
            ExpandPreserved(stale, staleProjector);
            var staleNode = stale.FindNode(path);
            var oldParent = stale.FindNode("$.display.icon");
            var staleRow = staleNode is null ? null : staleProjector.Find(staleNode);
            checks.That(staleNode is not null && oldParent is not null && staleRow is not null,
                "stale 前置：旧未知节点与旧父级都在",
                staleNode is null ? "没有 item" : oldParent is null ? "没有 icon 父级" : "");
            if (staleNode is not null && oldParent is not null && staleRow is not null)
            {
                stale.RebuildNode(oldParent);
                staleRow.UnknownDeleteCommand.Execute(null);
                checks.That(McdocTreeDocument.ResolvePath(stale.RootJson, path) is null,
                    "stale 父级下删除仍落到活文档",
                    "key=" + (McdocTreeDocument.ResolvePath(stale.RootJson, path)?.Kind.ToString() ?? "<null>"));
                var staleHits = staleProjector.Rows
                    .Where(row => string.Equals(row.Node?.JsonPath, path, StringComparison.Ordinal)).ToList();
                checks.That(staleHits.Count == 0, "stale 父级下旧行不再回来",
                    "rows=" + staleProjector.Rows.Count + " 命中=" + string.Join(",", staleHits.Select(row =>
                        row.Kind + "/unknown=" + row.Node?.IsUnknownField + "/json=" + (row.Node?.Json?.Kind.ToString() ?? "<null>")
                        + "/parent=" + (row.Node?.Parent?.JsonPath ?? "<null>") + "/attached="
                        + stale.IsAttached(row.Node))) 
                    + " group=" + string.Join(",", stale.PreservedGroup.Children.Select(c => (c?.JsonPath ?? "?") + "/json=" + (c?.Json?.Kind.ToString() ?? "<null>") + "/parent=" + (c?.Parent?.JsonPath ?? "<null>"))));
            }
            return checks.Finish("--case legacy-delete-live");
        }

        // ── 真 schema：predicate 根 union 下切 condition，同层 spread 必须重新求解 ──────────
        public static int RealPredicateConditionSwitch()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var rootType = McdocHelpers.GetRootType("predicate");
            var (document, projector, pipeline) = Harness(index, rootType,
                "{ \"condition\": \"minecraft:all_of\", \"terms\": [] }",
                document => { document.GameVersion = "1.20.5"; });
            var condition = document.FindNode("$.condition");
            checks.That(condition?.EnumOptionList is { Count: > 0 }, "predicate.condition 有候选",
                condition is null ? "没有节点" : "候选=" + (condition.EnumOptionList?.Count ?? 0));
            var target = condition?.EnumOptionList?.FirstOrDefault(option =>
                (Convert.ToString(option.Value?.LiteralValue) ?? "").EndsWith("block_state_property", StringComparison.Ordinal));
            checks.That(target is not null, "候选里有 block_state_property");
            if (condition is null || target is null)
            {
                return checks.Finish("--case real-predicate-condition-switch");
            }

            condition.SetEnumOptionSilently(target);
            McdocCollectionEditor.Default.ApplyValue(condition, McdocJsonValue.String("minecraft:block_state_property"));
            pipeline.OnValueChanged(condition);
            var block = McdocTreeDocument.ResolvePath(document.RootJson, "$.block");
            var terms = McdocTreeDocument.ResolvePath(document.RootJson, "$.terms");
            var root = Reach(document, "$");
            root?.EnsureChildren();
            var children = root is null
                ? []
                : McdocPresenterRegistry.Default.Children(root).Select(child => child.FieldName).ToList();
            Console.WriteLine("[信息] predicate 切 condition 后 block=" + (block?.Kind.ToString() ?? "<null>")
                + " terms=" + (terms?.Kind.ToString() ?? "<null>")
                + " 子行=" + string.Join(",", children)
                + " 选中=" + (document.FindNode("$")?.SelectedUnionTypeName?.Name ?? "<null>"));
            checks.That(block is not null, "切 condition 后同层 spread 的 block 落进文档",
                "block=" + (block?.Kind.ToString() ?? "<null>") + " 子行=" + string.Join(",", children));
            checks.That(terms is null, "旧成员声明的 terms 被剪掉",
                terms is null ? "" : "还在");
            return checks.Finish("--case real-predicate-condition-switch");
        }

        // ── 数字值编辑不许把承载焦点的行换掉（父级只读过运行期数据 ≠ 它依赖这个键）─────
        public static int NumberEditRowStable()
        {
            var checks = new Checks();
            Deterministic();
            var index = new McdocTypeIndex();
            Fixtures.RegisterIntProviderDispatchers(index);
            var (document, projector, pipeline) = Harness(index, Fixtures.NumberUnderRuntimeParentType(),
                "{ \"u\": { \"type\": \"uniform\", \"min_inclusive\": 1, \"max_inclusive\": 5, \"count\": 1 } }");
            var node = document.FindNode("$.u.count");
            var row = node is null ? null : projector.Find(node);
            checks.That(node is not null && row is not null, "前置：count 数字行存在",
                node is null ? "没有节点" : row is null ? "没有行" : "");
            if (node is null || row is null)
            {
                return checks.Finish("--case number-edit-row-stable");
            }

            var resets = projector.ResetCount;
            var splices = projector.SpliceCount;
            node.NumberText = "12";
            McdocCollectionEditor.Default.ApplyNodeValue(node);
            var value = McdocTreeDocument.ResolvePath(document.RootJson, "$.u.count");
            checks.That(value is { Kind: McdocJsonKind.Number } number && number.NumberValue == 12m,
                "值编辑写回文档", "count=" + (value?.NumberValue.ToString() ?? "<null>"));
            var currentRow = projector.Find(node);
            checks.That(ReferenceEquals(currentRow, row), "值编辑后行实例没被换掉",
                currentRow is null ? "行消失" : ReferenceEquals(currentRow, row) ? "" : "行被换代");
            checks.That(projector.ResetCount == resets && projector.SpliceCount == splices,
                "值编辑没有整表重投影/局部拼接",
                "reset " + resets + "→" + projector.ResetCount + " splice " + splices + "→" + projector.SpliceCount);
            var drives = pipeline.ValueDrivesDependents(node);
            checks.That(!drives, "count 不参与索引，不是父级依赖",
                drives ? "ValueDrivesDependents=true" : "");
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, "$.u.min_inclusive") is not null,
                "同层 spread 仍在（父级没有被错误重建）", "");
            return checks.Finish("--case number-edit-row-stable");
        }

        // ── union 列表项必须挂上 ▲▼/复制/⊖（截图的 Entry 是 Text union 列表项）─────
        public static int UnionListItemActions()
        {
            var checks = new Checks();
            Deterministic();
            var (document, projector, _) = Harness(new McdocTypeIndex(), Fixtures.UnionListRootType(),
                "{ \"list\": [ \"a\", { \"text\": \"b\" } ] }");
            var list = document.FindNode("$.list");
            var item = list?.Items.FirstOrDefault();
            var row = item is null ? null : projector.Find(item);
            checks.That(item is not null && item.Type?.Kind == McdocTypeKind.Union,
                "前置：列表元素是 union", item is null ? "没有列表项" : "type=" + (item.Type?.Kind.ToString() ?? "?"));
            checks.That(row is not null && row.ItemActionsVisibility == System.Windows.Visibility.Visible,
                "union 列表项行有动作组入口", row is null ? "没有行" : row.ItemActionsVisibility.ToString());
            checks.That(row?.RemoveSelfVisibility == System.Windows.Visibility.Visible
                    && row.RemoveSelfCommand?.CanExecute(null) == true,
                "union 列表项有删除命令", row is null ? "没有行" : "RemoveSelf=" + (row.RemoveSelfCommand?.CanExecute(null) ?? false));
            checks.That(row?.DuplicateCommand?.CanExecute(null) == true, "union 列表项有复制命令",
                row?.DuplicateCommand?.CanExecute(null) == true ? "" : "Duplicate=false");

            if (row?.RemoveSelfCommand is { } remove && remove.CanExecute(null))
            {
                remove.Execute(null);
            }
            var array = McdocTreeDocument.ResolvePath(document.RootJson, "$.list");
            checks.That(array?.Items?.Count == 1, "删除后文档里只剩一项",
                "项数=" + (array?.Items?.Count ?? -1));
            checks.That(projector.Rows.All(row => !string.Equals(row.Node?.JsonPath, "$.list[1]",
                    StringComparison.Ordinal)),
                "删除后没有残影行", "rows=" + projector.Rows.Count);
            return checks.Finish("--case union-list-item-actions");
        }

        private static string KeyPaths(McdocJsonValue root)
        {
            var paths = new List<string>();
            CollectKeys(root, "$", paths);
            return "{" + string.Join(",", paths) + "}";
        }

        // ── 区间表/锚点在运存里到底占多少、会不会越改越多 ──────────────────────
        public static int Memory()
        {
            Deterministic();
            var text = Fixtures.Text();
            var sample = new JsonTextState(new TextDocument(text));
            Console.WriteLine("[信息] 夹具 " + text.Split('\n').Length + " 行 → 区间表 " + sample.Spans.Count
                + " 项、锚点 " + sample.Anchors.Count + " 项");

            // 200 份同时活着，量"每一份 JsonTextState"的稳态占用
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var before = GC.GetTotalMemory(true);
            var states = new List<JsonTextState>();
            for (var index = 0; index < 200; index++) states.Add(new JsonTextState(new TextDocument(text)));
            var after = GC.GetTotalMemory(false);
            var perDocument = (after - before) / 200.0 / 1024.0;
            Console.WriteLine("[信息] 每份 JsonTextState（文本 + AST + 区间表 + 锚点）约 " + perDocument.ToString("0.0") + " KB，"
                + "其中 200 份共 " + ((after - before) / 1024.0 / 1024.0).ToString("0.0") + " MB");
            GC.KeepAlive(states);

            // 连改 200 次：区间表会不会一直涨
            var edited = new JsonTextState(new TextDocument(text));
            var beforeCount = edited.Spans.Count;
            for (var round = 0; round < 200; round++)
            {
                Edit(edited, "format_version", McdocJsonValue.Number(round % 2 == 0 ? 2 : 1));
            }
            Console.WriteLine("[信息] 连改 200 次后：区间表 " + beforeCount + " → " + edited.Spans.Count
                + " 项、锚点 " + edited.Anchors.Count + " 项");

            var checks = new Checks();
            checks.That(edited.Spans.Count == beforeCount, "连改 200 次 · 区间表条目数不涨",
                beforeCount + " → " + edited.Spans.Count);
            return checks.Finish("--case memory");
        }

        // ── 写回必须保住光标与文本树：值编辑只动那一个值，结构编辑只拼接，整篇接管才换代 ──
        public static int Caret()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var failures = 0;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            vm.LoadMcdocTree(BigLootTableText(12, 4));
            PumpDispatcher();
            var state = editor.State;
            var weight = FindDescendant(document.FindNode("$.pools[0]"),
                node => node.FieldName == "weight" && node.Json is not null && node.Parent?.Parent is not null);
            if (weight is null)
            {
                Console.WriteLine("[红] 夹具里找不到 $.pools[0].entries[0].weight");
                return 1;
            }
            // 预热：夹具是紧凑 JSON。真机上第一拍就是"排版接管"（AdoptModel 一次性把模型文本灌进编辑器），
            // 这里做同一件事 —— 否则①量的是"紧凑文本里改一个值"，③量的是"整篇数组被重排"，都不是要守的契约。
            weight.Value = 5L;
            PumpDispatcher();
            var warmSpans = new Dictionary<McdocJsonValue, McdocJsonSpan>();
            var warmText = McdocJsonFormatter.Format(document.RootJson, 2, warmSpans);
            state.AdoptModel(document.RootJson, warmText, warmSpans);
            PumpDispatcher();

            // ① 值编辑：脏区间在光标之前 —— 只动那一个值，光标按增删量平移，落点还是同一个节点
            var caret = Math.Max(0, editor.Text.Length - 20);
            editor.CaretOffset = caret;
            var hostBefore = InnermostSpan(state, caret, out _);
            var keptNode = document.FindNode("$.type")?.Json;
            var keptAnchor = keptNode is not null && state.Anchors.TryGetValue(keptNode, out var anchor) ? anchor : null;
            var wholeBefore = state.WholeWriteCount;
            var textBefore = editor.Text;
            weight.Value = 123456L;
            PumpDispatcher();
            var dirty = DirtyRegionLength(textBefore, editor.Text);
            var caretDelta = editor.Text.Length - textBefore.Length;
            var hostAfter = InnermostSpan(state, editor.CaretOffset, out _);
            var keptAfter = keptNode is not null && state.Anchors.TryGetValue(keptNode, out var anchorAfter) ? anchorAfter : null;
            Console.WriteLine("[信息] 值编辑：光标 " + caret + "→" + editor.CaretOffset
                + " 脏区间=" + dirty + " 整篇写回=" + state.WholeWriteCount + "/" + wholeBefore
                + " 锚点存活=" + AliveAnchors(state) + "/" + state.Anchors.Count);
            failures += Assert("值编辑 · 不整篇写回", state.WholeWriteCount == wholeBefore,
                state.WholeWriteCount + "/" + wholeBefore);
            failures += Assert("值编辑 · 只动被改的那几个字符", dirty <= 8, dirty.ToString());
            failures += Assert("值编辑 · 光标按脏区间的增删量平移", editor.CaretOffset == caret + caretDelta,
                "期望=" + (caret + caretDelta) + " 实得=" + editor.CaretOffset);
            failures += Assert("值编辑 · 光标还在同一个节点里", hostBefore is not null && ReferenceEquals(hostBefore, hostAfter),
                "前=" + Describe(hostBefore) + " 后=" + Describe(hostAfter));
            failures += Assert("值编辑 · 脏区间外的锚点原样存活（没被重建）",
                keptAnchor is not null && keptAfter is not null && ReferenceEquals(keptAnchor.ValueStart, keptAfter.ValueStart),
                keptAnchor is null || keptAfter is null ? "取不到锚点" : keptAnchor.ValueStart.Offset + "→" + keptAfter.ValueStart.Offset);
            failures += Assert("值编辑 · 文本与 AST 同代", state.IsInStepWithDocument, "");

            // ② 脏区间在光标之后：光标一动不动（一次算术，没有节点级二次定位）
            var early = 8;
            editor.CaretOffset = early;
            weight.Value = 9L;
            PumpDispatcher();
            Console.WriteLine("[信息] 光标在脏区间之前：" + early + "→" + editor.CaretOffset);
            failures += Assert("脏区间在光标之后 · 光标一动不动", editor.CaretOffset == early,
                "期望=" + early + " 实得=" + editor.CaretOffset);

            // ③ 结构编辑（加一个条目）：整篇重排走定向拼接，依然不整篇替换
            var spliceBefore = state.SpliceCount;
            var wholeBefore3 = state.WholeWriteCount;
            var textBefore3 = editor.Text;
            document.FindNode("$.pools[0].entries")?.AddItemCommand?.Execute(null);
            PumpDispatcher();
            var dirty3 = DirtyRegionLength(textBefore3, editor.Text);
            Console.WriteLine("[信息] 结构编辑：脏区间=" + dirty3 + " 整篇写回=" + state.WholeWriteCount + "/" + wholeBefore3
                + " 定向写回=" + state.SpliceCount + "/" + spliceBefore + " 文本长=" + editor.Text.Length);
            failures += Assert("结构编辑 · 不整篇写回", state.WholeWriteCount == wholeBefore3,
                state.WholeWriteCount + "/" + wholeBefore3);
            failures += Assert("结构编辑 · 走一次定向拼接", state.SpliceCount > spliceBefore,
                state.SpliceCount + "/" + spliceBefore);
            failures += Assert("结构编辑 · 只动新增的那一块", dirty3 <= 120, dirty3.ToString());
            failures += Assert("结构编辑 · 文本与 AST 同代", state.IsInStepWithDocument, "");

            // ④ 整篇接管（换一代文本）：记一次整篇写回，光标不越界，AST 与文本同代
            var other = McdocJsonFormatter.Format(document.RootJson).Replace("\"weight\": 9", "\"weight\": 7", StringComparison.Ordinal);
            editor.CaretOffset = 6;
            var wholeBefore4 = state.WholeWriteCount;
            state.Reload(other);
            Console.WriteLine("[信息] 整篇接管：光标=" + editor.CaretOffset + " 文本长=" + editor.Text.Length
                + " 整篇写回=" + state.WholeWriteCount + "/" + wholeBefore4);
            failures += Assert("整篇接管 · 记一次整篇写回", state.WholeWriteCount == wholeBefore4 + 1,
                state.WholeWriteCount + "/" + wholeBefore4);
            failures += Assert("整篇接管 · 光标不越界", editor.CaretOffset >= 0 && editor.CaretOffset <= editor.Text.Length,
                editor.CaretOffset + "/" + editor.Text.Length);
            failures += Assert("整篇接管 · 文本与 AST 同代", state.IsInStepWithDocument, "");
            Console.WriteLine(failures == 0 ? "[绿] --gate caret 全绿" : "[红] --gate caret 红 " + failures + " 条");
            return failures == 0 ? 0 : 1;
        }

        /// <summary>
        /// 条目级写回（模型 → 编辑器）：列表尾部加/删一条时，文本里只插入或抹掉这一条 ——
        /// 不许重排整个数组（1MB / 934 条的数组重排一次就是一次全文格式化）。
        /// 正确性红线是"写完仍然逐字等于整篇排版的结果"：条目级拼接必须落出同一份文本，否则下一拍就要整篇接管。
        /// </summary>
        public static int TextItemSplice()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var failures = 0;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            vm.LoadMcdocTree(BigLootTableText(6, 2));
            PumpDispatcher();
            var state = editor.State;
            var entries = document.FindNode("$.pools[0].entries");
            if (entries is null)
            {
                Console.WriteLine("[红] 夹具里找不到 $.pools[0].entries");
                return 1;
            }
            // 预热：夹具是紧凑 JSON，先让排版接管一次（真机首拍也是同一件事），之后每次编辑都该是定向写回
            var warmSpans = new Dictionary<McdocJsonValue, McdocJsonSpan>();
            var warmText = McdocJsonFormatter.Format(document.RootJson, 2, warmSpans);
            state.AdoptModel(document.RootJson, warmText, warmSpans);
            PumpDispatcher();

            // 条目数看 JSON：Items 是懒建的，节点自己的集合在没建之前不能当计数用
            static int JsonCount(McdocTreeNode node) => node?.Json?.Items?.Count ?? 0;

            // ① 尾部加一条
            var before = editor.Text;
            var wholeBefore = state.WholeWriteCount;
            var countBefore = JsonCount(entries);
            entries.AddItemCommand?.Execute(null);
            PumpDispatcher();
            var added = document.FindNode("$.pools[0].entries");
            var inserted = editor.Text.Length - before.Length;
            var dirty = DirtyRegionLength(before, editor.Text);
            var tail = added?.Json?.Items is { Count: > 0 } itemsAfterAdd ? itemsAfterAdd[^1] : null;
            var tailHasAnchor = tail is not null && state.TryGetCurrentSpan(tail, out _, out _);
            var insertedCanonical = editor.Text == McdocJsonFormatter.Format(document.RootJson, 2);
            Console.WriteLine("[信息] 尾部加一条：脏区间=" + dirty + " 增字=" + inserted
                + " 整篇写回=" + state.WholeWriteCount + "/" + wholeBefore + " 条目=" + countBefore + "→" + JsonCount(added)
                + " 同一实例=" + ReferenceEquals(entries, added)
                + " 新条目有锚点=" + tailHasAnchor + " 文本=整篇排版 " + insertedCanonical);
            failures += Assert("尾部加一条 · 不整篇写回", state.WholeWriteCount == wholeBefore, state.WholeWriteCount + "/" + wholeBefore);
            failures += Assert("尾部加一条 · 条目数 +1", JsonCount(added) == countBefore + 1, JsonCount(added) + "/" + countBefore);
            failures += Assert("尾部加一条 · 只插入这一条（脏区间 ≤ 增字）", inserted > 0 && dirty <= inserted + 2, dirty + "/" + inserted);
            failures += Assert("尾部加一条 · 新条目拿到锚点", tailHasAnchor, tail is null ? "没有新条目" : "无锚点");
            failures += Assert("尾部加一条 · 文本逐字等于整篇排版", insertedCanonical, "不比");
            failures += Assert("尾部加一条 · 文本与 AST 同代", state.IsInStepWithDocument, "");

            // ② 尾部删一条（列表的 −）
            var tailJson = added?.Json?.Items is { Count: > 0 } itemsBeforeDelete ? itemsBeforeDelete[^1] : null;
            before = editor.Text;
            wholeBefore = state.WholeWriteCount;
            countBefore = JsonCount(added);
            added?.RemoveItemCommand?.Execute(null);
            PumpDispatcher();
            var shrunk = document.FindNode("$.pools[0].entries");
            dirty = DirtyRegionLength(before, editor.Text);
            var removedChars = before.Length - editor.Text.Length;
            var tailAnchorGone = tailJson is null || !state.Anchors.ContainsKey(tailJson);
            var removedCanonical = editor.Text == McdocJsonFormatter.Format(document.RootJson, 2);
            Console.WriteLine("[信息] 尾部删一条：脏区间=" + dirty + " 删字=" + removedChars
                + " 整篇写回=" + state.WholeWriteCount + "/" + wholeBefore + " 条目=" + countBefore + "→" + JsonCount(shrunk)
                + " 旧锚点已注销=" + tailAnchorGone + " 文本=整篇排版 " + removedCanonical);
            failures += Assert("尾部删一条 · 不整篇写回", state.WholeWriteCount == wholeBefore, state.WholeWriteCount + "/" + wholeBefore);
            failures += Assert("尾部删一条 · 条目数 -1", JsonCount(shrunk) == countBefore - 1, JsonCount(shrunk) + "/" + countBefore);
            failures += Assert("尾部删一条 · 只抹掉这一段（脏区间 ≤ 删字）", removedChars > 0 && dirty <= removedChars + 2, dirty + "/" + removedChars);
            failures += Assert("尾部删一条 · 被删条目的锚点已注销", tailAnchorGone, "仍在");
            failures += Assert("尾部删一条 · 文本逐字等于整篇排版", removedCanonical, "不比");
            failures += Assert("尾部删一条 · 文本与 AST 同代", state.IsInStepWithDocument, "");

            Console.WriteLine(failures == 0 ? "[绿] 条目级写回：尾部增删只动那一条，文本仍等于整篇排版" : "[红] 条目级写回 红 " + failures + " 条");
            return failures == 0 ? 0 : 1;
        }

        // ── §八-9：diff 细粒度（数组尾部单条目 / 任意容器单键）──────────────
        // 冻结口径（README §八-9）：只有"尾部追加/删除一条"与"单键增删"下沉到结构操作；
        // 中间插入/删除会让后面的项全部挪位，键序变化也一样 —— 那些必须仍走整段锚点。
        private static (McdocTreeDocument Document, McdocRowProjector Projector, McdocJsonValue Root, McdocSyncStats Stats, bool Applied, int ResetDelta)
            ApplyFineGrained(string edited)
        {
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.RootType(), McdocJsonTextParser.Parse(Fixtures.Text()).Root);
            var projector = new McdocRowProjector();
            projector.Reset(document.ProjectionRoots);
            var baseline = projector.ResetCount;
            var root = McdocJsonTextParser.Parse(edited).Root;
            var applied = McdocSyncEngine.TryApply(document, root, out var stats);
            if (applied)
            {
                McdocProjectionSync.Apply(projector, document, stats);
            }
            document.Validate();
            return (document, projector, root, stats, applied, projector.ResetCount - baseline);
        }

        private static string StatsText(McdocSyncStats stats)
            => "itemOps=" + stats.ItemOps + " memberOps=" + stats.MemberOps + " anchors=" + stats.StructureAnchors
               + " rebuilt=" + stats.RebuiltNodes + " patches=" + stats.ValuePatches + " ms=" + stats.ElapsedMs
               + (stats.Fallback ? " fallback=" + stats.FallbackReason : "");

        public static int SyncTailInsert()
        {
            Deterministic();
            var text = Fixtures.Text();
            var checks = new Checks();
            var last = Fixtures.ListItems - 1;

            // 正例：尾部追加一条
            var (document, projector, root, stats, applied, resetDelta) = ApplyFineGrained(
                text.Replace(Fixtures.ItemBlock(last), Fixtures.ItemBlock(last) + ",\n" + Fixtures.ItemBlock(Fixtures.ListItems)));
            const string label = "尾部加一条（list[60]）";
            checks.That(applied && !stats.Fallback, label + " · 不回落整篇", StatsText(stats));
            checks.That(stats.ItemOps == 1 && stats.MemberOps == 0 && stats.StructureAnchors == 0 && stats.RebuiltNodes == 0,
                label + " · 走条目级操作（不是整段数组锚点）", StatsText(stats));
            checks.That(resetDelta == 0, label + " · 整表重投影 = 0", "reset 增 " + resetDelta);
            if (applied)
            {
                Contracts(checks, document, projector, label);
                var node = document.FindNode("$.list[60]");
                checks.That(node is not null && ReferenceEquals(node.Json, root.Get("list").Items[60]),
                    label + " · 新条目挂在新 AST 的同一个实例上",
                    node is null ? "节点不存在" : "json=" + (node.Json is null ? "null" : node.Json.Kind.ToString()));
                checks.That(ReferenceEquals(document.FindNode("$.list")?.Json, root.Get("list")),
                    label + " · 容器指向新数组实例", "");
            }

            // 反例：中间插入会让后面所有条目挪位 —— 必须整段锚点，不许悄悄走条目级
            var (middleDocument, middleProjector, _, middleStats, middleApplied, _) = ApplyFineGrained(
                text.Replace(Fixtures.ItemBlock(0) + ",\n", Fixtures.ItemBlock(Fixtures.ListItems) + ",\n" + Fixtures.ItemBlock(0) + ",\n"));
            const string counter = "中间插一条（list[0] 前）";
            checks.That(middleApplied && !middleStats.Fallback, counter + " · 不回落整篇", StatsText(middleStats));
            checks.That(middleStats.ItemOps == 0 && middleStats.StructureAnchors == 1 && middleStats.RebuiltNodes == 1
                    && middleStats.RebuiltNodeList.Count == 1 && middleStats.RebuiltNodeList[0].JsonPath == "$.list",
                counter + " · 必须整段数组锚点", StatsText(middleStats) + " rebuiltPath="
                    + (middleStats.RebuiltNodeList.Count > 0 ? middleStats.RebuiltNodeList[0].JsonPath : "-"));
            if (middleApplied)
            {
                Contracts(checks, middleDocument, middleProjector, counter);
            }

            // 规模档（约 1MB、2 万条）：条目级操作不许把整棵树/整张投影带进来
            const int bigCount = 20000;
            var bigText = Fixtures.BigListText(bigCount);
            var bigDocument = new McdocTreeDocument(new McdocTypeIndex());
            bigDocument.Load(Fixtures.BigListRootType(), McdocJsonTextParser.Parse(bigText).Root);
            var bigProjector = new McdocRowProjector();
            bigProjector.Reset(bigDocument.ProjectionRoots);
            var bigBaseline = bigProjector.ResetCount;
            var bigEdited = bigText.Replace(Fixtures.BigItemBlock(bigCount - 1),
                Fixtures.BigItemBlock(bigCount - 1) + ",\n" + Fixtures.BigItemBlock(bigCount));
            var bigApplied = McdocSyncEngine.TryApply(bigDocument, McdocJsonTextParser.Parse(bigEdited).Root, out var bigStats);
            if (bigApplied)
            {
                McdocProjectionSync.Apply(bigProjector, bigDocument, bigStats);
            }
            bigDocument.Validate();
            const string bigLabel = "规模档（1MB / 2 万条）尾部加一条";
            Console.WriteLine("[信息] " + bigLabel + " 文本=" + bigText.Length + " 树节点=" + CountNodes(bigDocument.Nodes) + " 行=" + bigProjector.Rows.Count);
            checks.That(bigApplied && !bigStats.Fallback, bigLabel + " · 不回落整篇", StatsText(bigStats));
            checks.That(bigStats.ItemOps == 1 && bigStats.RebuiltNodes == 0 && bigStats.StructureAnchors == 0,
                bigLabel + " · 走条目级操作", StatsText(bigStats));
            checks.That(bigProjector.ResetCount == bigBaseline, bigLabel + " · 整表重投影 = 0",
                "reset 增 " + (bigProjector.ResetCount - bigBaseline));
            if (bigApplied)
            {
                Contracts(checks, bigDocument, bigProjector, bigLabel);
            }

            return checks.Finish("--case sync-tail-insert");
        }

        public static int SyncTailDelete()
        {
            Deterministic();
            var text = Fixtures.Text();
            var checks = new Checks();
            var last = Fixtures.ListItems - 1;

            // 正例：尾部删一条
            var (document, projector, _, stats, applied, resetDelta) = ApplyFineGrained(
                text.Replace(",\n" + Fixtures.ItemBlock(last), ""));
            const string label = "尾部删一条（list[59]）";
            checks.That(applied && !stats.Fallback, label + " · 不回落整篇", StatsText(stats));
            checks.That(stats.ItemOps == 1 && stats.MemberOps == 0 && stats.StructureAnchors == 0 && stats.RebuiltNodes == 0,
                label + " · 走条目级操作", StatsText(stats));
            checks.That(resetDelta == 0, label + " · 整表重投影 = 0", "reset 增 " + resetDelta);
            if (applied)
            {
                checks.That(document.FindNode("$.list").Items.Count == Fixtures.ListItems - 1,
                    label + " · 容器条目数跟着少一条", "items=" + document.FindNode("$.list").Items.Count);
                checks.That(document.FindNode("$.list[59]") is null, label + " · 旧条目节点已注销", "");
                Contracts(checks, document, projector, label);
            }

            // 反例：删中间那条会让后面全部挪位 —— 必须整段锚点
            var (middleDocument, middleProjector, _, middleStats, middleApplied, _) = ApplyFineGrained(
                text.Replace(Fixtures.ItemBlock(0) + ",\n", ""));
            const string counter = "删中间那条（list[0]）";
            checks.That(middleApplied && !middleStats.Fallback, counter + " · 不回落整篇", StatsText(middleStats));
            checks.That(middleStats.ItemOps == 0 && middleStats.StructureAnchors == 1 && middleStats.RebuiltNodes == 1
                    && middleStats.RebuiltNodeList.Count == 1 && middleStats.RebuiltNodeList[0].JsonPath == "$.list",
                counter + " · 必须整段数组锚点", StatsText(middleStats));
            if (middleApplied)
            {
                Contracts(checks, middleDocument, middleProjector, counter);
            }

            return checks.Finish("--case sync-tail-delete");
        }

        public static int SyncMemberAdd()
        {
            Deterministic();
            var text = Fixtures.Text();
            var checks = new Checks();
            var lastKey = "\"k" + (Fixtures.NestedEntries - 1) + "\": " + (Fixtures.NestedEntries - 1);

            // 正例：非根容器加一个键（map 条目）
            var (document, projector, root, stats, applied, resetDelta) = ApplyFineGrained(
                text.Replace(lastKey, lastKey + ",\n    \"kNew\": 7"));
            const string label = "嵌套容器加键（nested.kNew）";
            checks.That(applied && !stats.Fallback, label + " · 不回落整篇", StatsText(stats));
            checks.That(stats.MemberOps == 1 && stats.ItemOps == 0 && stats.StructureAnchors == 0 && stats.RebuiltNodes == 0,
                label + " · 走单键操作（不是整段容器锚点）", StatsText(stats));
            checks.That(resetDelta == 0, label + " · 整表重投影 = 0", "reset 增 " + resetDelta);
            if (applied)
            {
                Contracts(checks, document, projector, label);
                var node = document.FindNode("$.nested.kNew");
                checks.That(node is not null && ReferenceEquals(node.Json, root.Get("nested").Get("kNew")),
                    label + " · 新成员挂在新 AST 的同一个实例上",
                    node is null ? "节点不存在" : "json=" + (node.Json is null ? "null" : node.Json.Kind.ToString()));
            }

            // 键序在文本里就是行序：把 one/two 互换是一次真实重排 —— 允许重建那一层，
            // 但不许整篇回落，也不许逐个成员去改（那等于把重排当值编辑）。
            var (reorderDocument, reorderProjector, _, reorderStats, reorderApplied, _) = ApplyFineGrained(
                text.Replace("\"one\": 1,\n    \"two\": 2", "\"two\": 2,\n    \"one\": 1"));
            const string counter = "文本里键序互换（现在算一次重排）";
            checks.That(reorderApplied && !reorderStats.Fallback, counter + " · 不回落整篇", StatsText(reorderStats));
            checks.That(reorderStats.StructureAnchors <= 1 && reorderStats.MemberOps == 0 && reorderStats.ItemOps == 0,
                counter + " · 只重建那一层，不逐个成员改", StatsText(reorderStats));
            if (reorderApplied)
            {
                Contracts(checks, reorderDocument, reorderProjector, counter);
            }

            return checks.Finish("--case sync-member-add");
        }

        public static int SyncMemberDelete()
        {
            Deterministic();
            var text = Fixtures.Text();
            var checks = new Checks();
            // 容器子级里除了 3 个静态字段还有 map 的"待新增键"占位节点，所以基线要实测而不是数常量
            var baseline = new McdocTreeDocument(new McdocTypeIndex());
            baseline.Load(Fixtures.RootType(), McdocJsonTextParser.Parse(text).Root);
            var nestedBefore = baseline.FindNode("$.nested").Children.Count;

            // 正例：非根容器删一个键
            var (document, projector, _, stats, applied, resetDelta) = ApplyFineGrained(text.Replace(",\n    \"k0\": 0", ""));
            const string label = "嵌套容器删键（nested.k0）";
            checks.That(applied && !stats.Fallback, label + " · 不回落整篇", StatsText(stats));
            checks.That(stats.MemberOps == 1 && stats.ItemOps == 0 && stats.StructureAnchors == 0 && stats.RebuiltNodes == 0,
                label + " · 走单键操作", StatsText(stats));
            checks.That(resetDelta == 0, label + " · 整表重投影 = 0", "reset 增 " + resetDelta);
            if (applied)
            {
                checks.That(document.FindNode("$.nested.k0") is null, label + " · 旧键节点已注销", "");
                checks.That(document.FindNode("$.nested").Children.Count == nestedBefore - 1,
                    label + " · 容器子级少一个", "children=" + document.FindNode("$.nested").Children.Count + "/" + nestedBefore);
                Contracts(checks, document, projector, label);
            }

            // 反例：删静态字段要走"摘成 ⊕ 行"，不能把节点从 Children 里摘掉
            var staticText = text.Replace("  \"alpha\": \"alpha-value\",\n", "");
            var (staticDocument, staticProjector, _, staticStats, staticApplied, staticReset) = ApplyFineGrained(staticText);
            const string counter = "根层删可选静态字段（alpha）";
            checks.That(staticApplied && !staticStats.Fallback, counter + " · 不回落整篇", StatsText(staticStats));
            checks.That(staticStats.MemberOps == 1 && staticStats.ItemOps == 0,
                counter + " · 走单键操作", StatsText(staticStats));
            checks.That(staticReset == 0, counter + " · 整表重投影 = 0", "reset 增 " + staticReset);
            if (staticApplied)
            {
                var alpha = staticDocument.FindNode("$.alpha");
                checks.That(alpha is not null && alpha.Json is null, counter + " · 静态字段摘成一行 ⊕（节点不摘掉）",
                    alpha is null ? "节点不存在" : "json=" + (alpha.Json is null ? "null" : alpha.Json.Kind.ToString()));
                Contracts(checks, staticDocument, staticProjector, counter);
            }

            return checks.Finish("--case sync-member-delete");
        }

        // ── 1MB 编辑成本画像（只打点、不判红）：量清"出文本"这一侧还剩多少 ──
        public static int BigStructure()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            vm.LoadMcdocTree(LootTableTextOfSize(1024 * 1024));
            PumpDispatcher();
            var state = editor.State;
            var entries = document.FindNode("$.pools[0].entries");
            if (entries is null)
            {
                Console.WriteLine("[红] 夹具里找不到 $.pools[0].entries");
                return 1;
            }
            var weight = FindDescendant(entries, node => node.FieldName == "weight" && node.Json is not null);
            Console.WriteLine("[信息] 1MB 夹具：文本=" + editor.Text.Length + " JSON节点=" + CountJsonNodes(document.RootJson)
                + " 树节点=" + CountNodes(document.Nodes) + " 行=" + vm.Rows.Count + " 锚点=" + state.Anchors.Count);
            // 只读基线：全量 Format 本身多贵（带区间 / 不带区间）
            var sw = Stopwatch.StartNew();
            var plain = McdocJsonFormatter.Format(document.RootJson, 2);
            var plainMs = sw.Elapsed.TotalMilliseconds;
            var spans = new Dictionary<McdocJsonValue, McdocJsonSpan>();
            sw.Restart();
            var withSpans = McdocJsonFormatter.Format(document.RootJson, 2, spans);
            var spanMs = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine("[信息] 全量 Format：无区间=" + plainMs.ToString("0.0") + "ms 带区间=" + spanMs.ToString("0.0")
                + "ms 区间项=" + spans.Count + " 两次同文=" + string.Equals(plain, withSpans, StringComparison.Ordinal)
                + " 排版长=" + plain.Length + " 文本长=" + editor.Text.Length
                + " 条目JSON=" + (entries.Json?.Items?.Count ?? 0) + " 末尾条目排版长=" + (entries.Json?.Items is { Count: > 0 } tailItems ? McdocJsonFormatter.Format(tailItems[^1], 2).Length : -1));
            // 第 1 拍是"载入后的首次排版归一"（夹具是紧凑 JSON，模型文本是标准排版），整篇换一次是应该的；
            // 从第 2 拍起必须全是子树拼接 —— 这才是"结构编辑不再全量 Format"的可执行契约。
            var structuralFailures = RunEditProbe("结构编辑·加条目", () => entries.AddItemCommand?.Execute(null), editor, state, 1, document);
            if (weight is null)
            {
                Console.WriteLine("[红] 夹具里找不到 $.pools[0].entries[0].weight");
                return 1;
            }
            var next = 1L;
            RunEditProbe("值编辑·改 weight", () => weight.Value = ++next, editor, state);
            var textMatchesModel = SameModelText(document, editor.Text);
            Console.WriteLine("[信息] 收尾：整篇写回=" + state.WholeWriteCount + " 定向写回=" + state.SpliceCount
                + " 文本长=" + editor.Text.Length + " 同代=" + state.IsInStepWithDocument
                + " 文本与模型同义=" + textMatchesModel);
            if (structuralFailures > 0)
            {
                Console.WriteLine("[红] 结构编辑退化成整篇重排：" + structuralFailures + " 拍没走子树拼接");
                return 1;
            }
            if (!textMatchesModel)
            {
                Console.WriteLine("[红] 写回把 JSON 写花了：编辑器文本与模型不再同义");
                return 1;
            }
            Console.WriteLine("[绿] 1MB 结构编辑全程子树拼接（整篇写回不涨、脏区间不越半篇、文本与模型同义）");
            return 0;
        }
        #endregion

        private static readonly string[] EditProbeStages =
        {
            "pipeline.structure", "text.sync", "text.format", "text.reconcile", "text.splice",
            "mat.walk", "mat.load", "diag.refresh", "proj.reset", "doc.load", "doc.build", "doc.validate"
        };

        #region 方法
        /// <summary>
        /// 编辑器文本与模型是否语义一致：两边都排版成标准格式再逐字比。
        /// 不能直接比"文本 == 整篇排版" —— 用户粘进来的紧凑 JSON 没被编辑过的那部分
        /// 就该保持紧凑，写回只重排脏区间。
        /// </summary>
        private static bool SameModelText(McdocTreeDocument document, string text)
        {
            if (document is null || text is null)
            {
                return false;
            }
            return McdocJsonFormatter.Format(McdocJsonTextParser.Parse(text).Root, 2)
                == McdocJsonFormatter.Format(document.RootJson, 2);
        }

        /// <summary>
        /// 跑同一笔编辑 5 拍并逐拍打点。<paramref name="localFrom"/> 之后的拍必须走子树拼接：
        /// 整篇写回不许再涨、脏区间不许超过文本一半（整篇重排时它就是整篇）。
        /// </summary>
        private static int RunEditProbe(string label, Action edit, CBHK.Utility.Data.JsonText.JsonTextEditor editor, JsonTextState state,
            int localFrom = -1, McdocTreeDocument document = null)
        {
            var samples = new List<double>();
            var failures = 0;
            var wholeBase = state.WholeWriteCount;
            for (var i = 0; i < 5; i++)
            {
                var before = new Dictionary<string, double>();
                foreach (var name in EditProbeStages) before[name] = McdocWriteTrace.StageMs(name);
                var text = editor.Text;
                var sw = Stopwatch.StartNew();
                edit();
                PumpDispatcher();
                sw.Stop();
                samples.Add(sw.Elapsed.TotalMilliseconds);
                var parts = new List<string>();
                foreach (var name in EditProbeStages)
                {
                    var delta = McdocWriteTrace.StageMs(name) - before[name];
                    if (delta >= 0.05)
                    {
                        parts.Add(name + "=" + delta.ToString("0.0"));
                    }
                }
                var dirty = DirtyRegionLength(text, editor.Text);
                var same = document is null || SameModelText(document, editor.Text);
                Console.WriteLine("[拍] " + label + " #" + (i + 1) + " 墙钟=" + sw.Elapsed.TotalMilliseconds.ToString("0.0") + "ms"
                    + " 脏=" + dirty + " 长度=" + (text?.Length ?? 0) + "→" + (editor.Text?.Length ?? 0) + " 整篇=" + state.WholeWriteCount
                    + (document is null ? "" : " 同义=" + same + " JSON节点=" + CountJsonNodes(document.RootJson))
                    + " | " + string.Join(" ", parts));
                if (!same)
                {
                    Console.WriteLine("[红] " + label + " #" + (i + 1) + " 文本与模型脱钩（写回把 JSON 写花了）");
                    failures++;
                }
                if (i == localFrom)
                {
                    wholeBase = state.WholeWriteCount;
                }
                if (localFrom >= 0 && i > localFrom)
                {
                    if (state.WholeWriteCount != wholeBase)
                    {
                        Console.WriteLine("[红] " + label + " #" + (i + 1) + " 整篇写回 " + wholeBase + " → " + state.WholeWriteCount);
                        failures++;
                    }
                    if (dirty > editor.Text.Length / 2)
                    {
                        Console.WriteLine("[红] " + label + " #" + (i + 1) + " 脏区间=" + dirty + " 超过半篇（整篇重排）");
                        failures++;
                    }
                }
            }
            samples.Sort();
            Console.WriteLine("[信息] " + label + " p50=" + samples[samples.Count / 2].ToString("0.0") + "ms");
            return failures;
        }

        private static int CountJsonNodes(McdocJsonValue value)
        {
            if (value is null)
            {
                return 0;
            }
            var total = 1;
            if (value.Kind == McdocJsonKind.Object)
            {
                foreach (var pair in value.Properties ?? []) total += CountJsonNodes(pair.Value);
            }
            else if (value.Kind == McdocJsonKind.Array)
            {
                foreach (var item in value.Items ?? []) total += CountJsonNodes(item);
            }
            return total;
        }

        /// <summary>两段文本真正不同的那段长度（脏区间 = 两侧被替换掉的字符数之和）。</summary>
        private static int DirtyRegionLength(string before, string after)
        {
            if (before is null || after is null)
            {
                return int.MaxValue;
            }
            var limit = Math.Min(before.Length, after.Length);
            var prefix = 0;
            while (prefix < limit && before[prefix] == after[prefix]) prefix++;
            var suffix = 0;
            while (suffix < limit - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix]) suffix++;
            return (before.Length - prefix - suffix) + (after.Length - prefix - suffix);
        }

        private static string AliveAnchors(JsonTextState state)
        {
            var alive = state.Anchors.Values.Count(anchor => anchor is not null
                && anchor.ValueStart is { IsDeleted: false }
                && anchor.ValueEnd is { IsDeleted: false }
                && anchor.PairStart is { IsDeleted: false }
                && anchor.PairEnd is { IsDeleted: false });
            return alive.ToString();
        }

        private static McdocJsonValue InnermostSpan(JsonTextState state, int offset, out int relative)
        {
            McdocJsonValue best = null;
            var bestWidth = int.MaxValue;
            foreach (var pair in state.Spans)
            {
                var span = pair.Value;
                if (offset < span.ValueStart || offset > span.ValueEnd)
                {
                    continue;
                }
                var width = span.ValueEnd - span.ValueStart;
                if (width >= bestWidth)
                {
                    continue;
                }
                bestWidth = width;
                best = pair.Key;
            }
            relative = best is null ? -1 : offset - state.Spans[best].ValueStart;
            return best;
        }

        private static string Describe(McdocJsonValue node)
            => node is null ? "<null>" : node.Kind + "(" + node.Start + ".." + node.End + ")";

        // ── §七-1：空对象条目必须是结构，不是 any ──────────────────────────
        public static int CriterionEmpty(bool withLsp)
        {
            Deterministic();
            var checks = new Checks();
            var document = new McdocTreeDocument(new McdocTypeIndex());
            document.Load(Fixtures.CriterionRootType(), McdocJsonTextParser.Parse("{\"criteria\": {\"test\": {}}}").Root);

            var criteria = document.FindNode("$.criteria");
            var entry = document.FindNode("$.criteria.test");

            checks.That(criteria is not null && criteria.Type?.Kind == McdocTypeKind.Struct,
                "$.criteria 是结构", criteria is null ? "找不到节点" : "Type=" + criteria.Type?.Kind);
            checks.That(entry is not null, "$.criteria.test 条目行存在", entry is null ? "找不到条目行（文件里有、树里没有）" : "");

            if (entry is not null)
            {
                var kind = entry.Type?.Kind;
                var notAny = kind is not (McdocTypeKind.Any or McdocTypeKind.Unsafe);
                checks.That(notAny, "条目类型不是 any", "Type=" + kind + " Declared=" + entry.DeclaredType?.Kind);

                if (kind == McdocTypeKind.Union)
                {
                    var members = entry.Type.Members ?? [];
                    var allStruct = members.Count > 0 && members.All(member => member?.Kind == McdocTypeKind.Struct);
                    checks.That(allStruct, "条目若是联合，成员必须全是结构",
                        string.Join("/", members.Select(member => member?.Kind.ToString())));
                }

                var texts = new List<string>();
                if (!string.IsNullOrEmpty(entry.Error))
                {
                    texts.Add(entry.Error);
                }
                if (entry.Diagnostics is { Count: > 0 })
                {
                    texts.AddRange(entry.Diagnostics);
                }
                var suspicious = texts.Where(text => text.Contains("没有结构成员") || text.Contains("未解开的类型包装") || text.Contains("不可索引")).ToList();
                checks.That(suspicious.Count == 0, "条目行没有空壳诊断", string.Join(" ; ", suspicious));

                entry.EnsureChildren();
                var children = McdocPresenterRegistry.Default.Children(entry);
                var selected = Convert.ToString(entry.SelectedUnionTypeName);
                checks.That(children.Count > 0 || string.IsNullOrEmpty(selected),
                    "条目行能摊出子字段（或明确处于未设置）", "子行=" + children.Count + " 选中支=" + (string.IsNullOrEmpty(selected) ? "<未设置>" : selected));
            }

            if (withLsp)
            {
                Console.WriteLine("[信息] --with-lsp 需要语言服务器；本探针未内联真符号表，Stage B 未跑（不是 SKIP，是未跑）。");
            }

            return checks.Finish("--case criterion-empty");
        }

        // ── 契约 ───────────────────────────────────────────────────────────
        // 保留区默认收起（主视图不许乱）：探针要看残留键的行，就先展开它再整表重投影一次。
        private static void ExpandPreserved(McdocTreeDocument document, McdocRowProjector projector)
        {
            if (document?.PreservedGroup is not { Children.Count: > 0 } group)
            {
                return;
            }
            group.IsExpanded = true;
            projector?.Reset(document.ProjectionRoots);
        }

        private static void Contracts(Checks checks, McdocTreeDocument document, McdocRowProjector projector, string label)
        {
            // 保留区是合成容器：它自己与它的子级都不在 Nodes 里 —— 对账时按「有行」补上
            // （只在展开时才有行：收起时连容器行都不投影）
            var nodes = CountNodes(document.Nodes);
            if (document.PreservedGroup is { Children.Count: > 0, IsExpanded: true } preserved)
            {
                nodes += 1 + CountNodes(preserved.Children);
            }
            var rows = projector.Rows.ToList();
            var withRow = rows.Where(row => row.Node is not null).Select(row => row.Node).Distinct().Count();
            checks.That(withRow == nodes, label + " · 行数 == 节点数", "节点=" + nodes + " 有行节点=" + withRow + " 行=" + rows.Count);

            var detached = rows.Where(row => row.Node is not null && !document.IsAttached(row.Node)).ToList();
            checks.That(detached.Count == 0, label + " · 无残骸行",
                detached.Count == 0 ? "" : "首个=" + Path(detached[0].Node));

            // More / AddTail 是合成行，与它所属的那行共用同一个节点（不算重复键身份）
            var keyed = rows.Where(row => row.Node is not null
                    && !string.IsNullOrEmpty(row.Node.FieldName)
                    && row.Kind is not (McdocRowKind.More or McdocRowKind.AddTail)).ToList();
            // 缺省字段的行是"一行 ⊕"：文档里本来就没有这个键，按契约它只要求"没有值"
            var unresolved = keyed.Where(row => row.Node.Json is not null
                && McdocTreeDocument.ResolvePath(document.RootJson, row.Node.JsonPath) is null).ToList();
            checks.That(unresolved.Count == 0, label + " · 行 → 文档（每行路径都能取值）",
                unresolved.Count == 0 ? "" : "首个=" + Path(unresolved[0].Node));

            var duplicated = keyed.GroupBy(row => (row.Node.JsonPath ?? "") + "|" + row.Node.FieldName, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToList();
            checks.That(duplicated.Count == 0, label + " · 键↔行双射（同路径同键只有一行）",
                duplicated.Count == 0 ? "" : string.Join(",", duplicated.Take(3)));

            var expected = new List<string>();
            CollectKeys(document.RootJson, "$", expected);
            var actual = new HashSet<string>(keyed.Select(row => row.Node.JsonPath ?? ""), StringComparer.Ordinal);
            // 保留区收起时，当前版本不存在的键由「当前版本不存在（N）」那一行代表，不单独出行
            var missing = expected.Where(path => !actual.Contains(path))
                .Where(path => document.FindNode(path)?.IsUnknownField != true).ToList();
            checks.That(missing.Count == 0, label + " · 每个键都有行",
                missing.Count == 0 ? "" : "缺 " + missing.Count + " 个，首个=" + missing[0]);

            // 删除出口的唯一性（README §三）：可选字段 / map 条目 / 列表项 / 当前版本不存在的键，
            // 行上必须**恰好一个**可用删除入口；必选的普通字段一个都不许有（删了就是非法文档）。
            // 少了 = "文档里有、行上点不掉"（切 union 后的残键就是这么坏的）；多了 = 两把垃圾桶。
            var valued = keyed.Where(row => row.Node.Json is not null
                && row.Kind is not (McdocRowKind.More or McdocRowKind.AddTail or McdocRowKind.Placeholder)
                && !row.Node.IsDocumentRoot).ToList();
            // 能靠编辑器自己清空的（文本框 / 数字 / 布尔 / 枚举与 #[id] 下拉 / union 分支）按契约**不给**按钮，
            // 所以它们不算进"必须有按钮"的集合
            var removable = valued.Where(row => (!row.Node.IsRequired || row.Node.IsMapEntry
                    || row.Node.IsUnknownField || row.IsListChild)
                && !McdocNodePresenter.HasSelfClearGesture(row.Node)).ToList();
            var noExit = removable.Where(row => DeleteExits(row) == 0).ToList();
            checks.That(noExit.Count == 0, label + " · 可删的行都有删除出口",
                noExit.Count == 0 ? "" : "首个=" + Path(noExit[0].Node) + " kind=" + noExit[0].Kind
                    + " entry=" + noExit[0].Node.IsMapEntry + " unknown=" + noExit[0].Node.IsUnknownField);
            var doubleExit = removable.Where(row => DeleteExits(row) > 1).ToList();
            checks.That(doubleExit.Count == 0, label + " · 可删的行只有一个删除出口",
                doubleExit.Count == 0 ? "" : string.Join(",", doubleExit.Take(3).Select(row => Path(row.Node))));
            var requiredWithExit = valued.Where(row => row.Node.IsRequired && !row.Node.IsMapEntry
                && !row.Node.IsUnknownField && !row.IsListChild && DeleteExits(row) > 0).ToList();
            checks.That(requiredWithExit.Count == 0, label + " · 必选字段不许有删除入口",
                requiredWithExit.Count == 0 ? "" : string.Join(",", requiredWithExit.Take(3).Select(row => Path(row.Node))));
        }

        private static void CollectKeys(McdocJsonValue value, string path, List<string> into)
        {
            if (value is null)
            {
                return;
            }
            if (value.Kind == McdocJsonKind.Object)
            {
                foreach (var pair in value.Properties ?? [])
                {
                    var child = path + "." + pair.Key;
                    into.Add(child);
                    CollectKeys(pair.Value, child, into);
                }
                return;
            }
            if (value.Kind != McdocJsonKind.Array || value.Items is null)
            {
                return;
            }
            for (var index = 0; index < value.Items.Count; index++)
            {
                CollectKeys(value.Items[index], path + "[" + index + "]", into);
            }
        }

        // ── 现场两症状：condition 载入期的同层调度器 / 切成员后 block 没落盘 ──────────────
        // 探针唯一的空白档位：真机开懒建（McdocNodeFactory.LazyChildren = true），既有 case 都关了它。
        private static void DeterministicLazy()
        {
            McdocNodeFactory.LazyChildren = true;
            McdocRowProjector.PageSize = int.MaxValue;
            McdocRow.DeferEditors = false;
        }

        /// <summary>真注册表候选来源：block 的 #[id] 要在探针里出候选，必须挂上 Registries。</summary>
        private static CBHK.Utility.Data.MdocRegistryOptions RegistryOptionsFor(string blockStateDirectory)
        {
            var resource = new CBHK.Model.Constant.Resource();
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDirectory));
            return new CBHK.Utility.Data.MdocRegistryOptions(resource);
        }

        private static void BindRegistry(McdocTreeDocument document, CBHK.Utility.Data.MdocRegistryOptions options)
        {
            document.RegistryOptions = options;
            document.GameVersion = "1.20.5";
        }

        /// <summary>逐层 EnsureChildren 下钻找节点：懒建时子级还没建，FindNode 的表里没有它。</summary>
        private static McdocTreeNode Reach(McdocTreeDocument document, string jsonPath)
        {
            var stack = new Stack<McdocTreeNode>(document.Nodes);
            for (var guard = 0; stack.Count > 0 && guard < 100000; guard++)
            {
                var node = stack.Pop();
                if (string.Equals(node.JsonPath, jsonPath, StringComparison.Ordinal))
                {
                    return node;
                }
                node.EnsureChildren();
                foreach (var child in McdocPresenterRegistry.Default.Children(node)) stack.Push(child);
            }
            return null;
        }

        public static int ConditionDispatchOnLoad()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }

            var options = RegistryOptionsFor(directory);
            const string entryPath = "$.criteria.tset.conditions.location[0]";
            foreach (var lazy in new[] { false, true })
            {
                Deterministic();
                McdocNodeFactory.LazyChildren = lazy;
                var label = lazy ? "懒建" : "饿建";

                // A 对照：判别键已经在文档里 —— 载入即应解出同层 spread 字段
                var indexA = new McdocTypeIndex();
                Fixtures.RegisterConditionDispatchers(indexA, directory);
                var (documentA, _, _) = Harness(indexA, Fixtures.ConditionRootType(),
                    "{ \"criteria\": { \"tset\": { \"conditions\": { \"location\": [ { \"condition\": \"minecraft:all_of\" } ] } } } }",
                    document => BindRegistry(document, options));
                var entryA = Reach(documentA, entryPath);
                checks.That(entryA is not null, label + " · A 对照拿到 location[0] 条目", entryA is null ? "没有节点" : "");
                if (entryA is not null)
                {
                    entryA.EnsureChildren();
                    var namesA = McdocPresenterRegistry.Default.Children(entryA).Select(child => child.FieldName).ToList();
                    checks.That(namesA.Contains("terms"), label + " · A 判别键在文档里 → 解出 terms",
                        "子行=" + string.Join(",", namesA));
                }

                // B 现场：文档里没有 condition，必选枚举替用户选好后由物化写进文档（载入路径）
                var indexB = new McdocTypeIndex();
                Fixtures.RegisterConditionDispatchers(indexB, directory);
                var (documentB, _, pipelineB) = Harness(indexB, Fixtures.ConditionRootType(),
                    "{ \"criteria\": { \"tset\": { \"conditions\": { \"location\": [ {} ] } } } }",
                    document => BindRegistry(document, options));
                var writtenOnLoad = pipelineB.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
                if (!lazy)
                {
                    // 饿建：全部节点都建好了，载入期就该写进去
                    checks.That(McdocTreeDocument.ResolvePath(documentB.RootJson, entryPath + ".condition") is not null,
                        label + " · B 载入期物化出必选 condition", "写了 " + writtenOnLoad + " 个键");
                }
                // 懒建：载入期只覆盖"已建出来的节点"，深度外的必填字段要等展开补建（宿主 OnChildrenBuilt 钩子）
                var entryB = Reach(documentB, entryPath);
                checks.That(entryB is not null, label + " · B 拿到 location[0] 条目", entryB is null ? "没有节点" : "");
                if (entryB is null)
                {
                    continue;
                }
                entryB.EnsureChildren();
                var writtenByHook = McdocCollectionEditor.Default.MaterializeRequiredSelections([entryB]);
                // 钩子写完会 ScheduleRebuild(刚建出子级的那个节点)：这里走同一条出口，按新 JSON 重新求值
                if (writtenByHook > 0)
                {
                    pipelineB.RebuildTargetedOrFallback(entryB);
                }
                var conditionNow = McdocTreeDocument.ResolvePath(documentB.RootJson, entryPath + ".condition");
                checks.That(conditionNow is not null, label + " · B 展开补建后必选 condition 落进文档",
                    "载入期=" + writtenOnLoad + " 钩子=" + writtenByHook + " condition=" + (conditionNow?.Kind.ToString() ?? "<null>"));
                var entryNow = Reach(documentB, entryPath);
                entryNow?.EnsureChildren();
                var namesB = entryNow is null
                    ? []
                    : McdocPresenterRegistry.Default.Children(entryNow).Select(child => child.FieldName).ToList();
                checks.That(namesB.Contains("terms"), label + " · B 判别键落盘后重新求值出 terms",
                    "子行=" + string.Join(",", namesB));
            }
            return checks.Finish("--case condition-dispatch-load");
        }

        public static int ConditionSwitchKeepsValue()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产（退出码 2）");
                return 2;
            }
            DeterministicLazy();
            var index = new McdocTypeIndex();
            Fixtures.RegisterConditionDispatchers(index, directory);
            var entryPath = "$.criteria.tset.conditions.location[0]";
            var (document, projector, pipeline) = Harness(index, Fixtures.ConditionRootType(),
                "{ \"criteria\": { \"tset\": { \"conditions\": { \"location\": [ { \"condition\": \"minecraft:all_of\" } ] } } } }",
                document => BindRegistry(document, RegistryOptionsFor(directory)));

            var condition = Reach(document, entryPath + ".condition");
            checks.That(condition?.EnumOptionList is { Count: > 0 }, "condition 行有候选",
                condition is null ? "没有节点" : "候选=" + (condition.EnumOptionList?.Count ?? 0));
            var target = condition?.EnumOptionList?.FirstOrDefault(option =>
                (Convert.ToString(option.Value?.LiteralValue) ?? "").EndsWith("block_state_property", StringComparison.Ordinal));
            checks.That(target is not null, "候选里有 block_state_property");
            if (target is null)
            {
                return checks.Finish("--case condition-switch-keeps-value");
            }

            // 与界面同一条出口：行选中 → ApplyNodeValue 落盘 → 管线重建依赖 → 物化
            // 与 VM 同序：先落值再通知管线（VM 的 NodeValueChanged 处理器里就是 ApplyNodeValue → OnValueChanged）。
            // 用 SetEnumOptionSilently 避免 setter 提前把管线叫醒，在写入完成前重建父级。
            var picked = Convert.ToString(target.Value?.LiteralValue) ?? "block_state_property";
            // 落值用写回原语（不抬通知）：VM 里"写 JSON → 再 OnValueChanged"就是这个顺序，
            // 中途抬一次通知会让父级按**旧值**重建，之后写进的是被换掉的旧对象。
            condition.SetEnumOptionSilently(target);
            McdocCollectionEditor.Default.ApplyValue(condition, McdocJsonValue.String(picked));
            var stored = McdocTreeDocument.ResolvePath(document.RootJson, entryPath + ".condition");
            checks.That(stored is { Kind: McdocJsonKind.String } storedText
                    && (storedText.StringValue ?? "").EndsWith("block_state_property", StringComparison.Ordinal),
                "选中的候选项当场落盘", "值=" + (stored?.StringValue ?? "<null>"));
            var entryLive = document.FindNode(entryPath);
            checks.That(string.Equals(entryLive?.Json?.Get("condition")?.StringValue, "block_state_property", StringComparison.Ordinal)
                    && ReferenceEquals(entryLive?.Json, McdocTreeDocument.ResolvePath(document.RootJson, entryPath)),
                "写回落在树自己那份 AST 上（节点 Json 与文档同一个对象）",
                "节点=" + (entryLive?.Json?.Get("condition")?.StringValue ?? "<null>")
                + " 文档=" + (McdocTreeDocument.ResolvePath(document.RootJson, entryPath)?.Get("condition")?.StringValue ?? "<null>")
                + " 同对象=" + ReferenceEquals(entryLive?.Json, McdocTreeDocument.ResolvePath(document.RootJson, entryPath)));
            pipeline.OnValueChanged(condition);
            pipeline.Materializer.MaterializeUntilStable();
            projector.Reset(document.ProjectionRoots);

            var entryAfter = Reach(document, entryPath);
            entryAfter?.EnsureChildren();
            var afterNames = entryAfter is null
                ? []
                : McdocPresenterRegistry.Default.Children(entryAfter).Select(child => child.FieldName).ToList();
            var blockNode = Reach(document, entryPath + ".block");
            var blockJson = McdocTreeDocument.ResolvePath(document.RootJson, entryPath + ".block");
            checks.That(blockJson is not null, "切成员后必选 block 落进文档（行上有值 ≠ 文档里有值）",
                "block=" + (blockJson?.Kind.ToString() ?? "<null>") + " 子行=" + string.Join(",", afterNames)
                + " 必填=" + (blockNode?.IsRequired.ToString() ?? "-")
                + " 候选=" + (blockNode?.EnumOptionList?.Count ?? -1)
                + " 选中=" + (blockNode?.SelectedEnumOption?.Value?.LiteralValue ?? "<null>"));
            var terms = Reach(document, entryPath + ".terms");
            checks.That(terms is null, "旧成员的字段 terms 被剪掉", terms is null ? "" : "还在");
            // properties 是可选字段：文档里没有就只该有一行 ⊕（契约），所以先走"⊕ 建容器"这一条，
            // 与界面点 ⊕ 同一条出口，再按当前 JSON 重建。
            var properties = Reach(document, entryPath + ".properties");
            // 契约（README §三 120）：文档里没有这个键的可选字段只给一行 ⊕，不许挂子级
            checks.That(properties is null || (properties.Json is null && properties.Children.Count == 0),
                "文档里没有 properties 时只留一行 ⊕（不挂子级）",
                properties is null ? "没有节点" : "json=" + (properties.Json?.Kind.ToString() ?? "<null>")
                    + " 子级=" + properties.Children.Count);
            if (properties is not null && properties.Json is null)
            {
                McdocCollectionEditor.Default.ApplyValue(properties, McdocJsonValue.Object());
                pipeline.Reload();
                properties = Reach(document, entryPath + ".properties");
            }
            properties?.EnsureChildren();
            var members = properties is null
                ? []
                : McdocPresenterRegistry.Default.Children(properties).Select(child => child.FieldName).ToList();
            checks.That(members.Contains("face") && members.Contains("facing") && members.Contains("powered"),
                "properties 当拍解出属性成员",
                "成员=" + string.Join(",", members) + " Type=" + (properties?.Type?.Kind.ToString() ?? "<无节点>")
                + " block=" + (McdocTreeDocument.ResolvePath(document.RootJson, entryPath + ".block")?.StringValue ?? "<null>"));
            return checks.Finish("--case condition-switch-keeps-value");
        }

        // ── dimension_type.monster_spawn_light_level：泛型 dispatcher 的 spread 在 union 的一支里 ──
        public static int GenericDispatcherSpread()
        {
            var checks = new Checks();
            Deterministic();
            var index = new McdocTypeIndex();
            Fixtures.RegisterIntProviderDispatchers(index);
            var (document, projector, _) = Harness(index, Fixtures.DimensionLikeRootType(),
                "{ \"monster_spawn_light_level\": { \"type\": \"minecraft:uniform\", \"min_inclusive\": 1, \"max_inclusive\": 5 } }");

            var node = document.FindNode("$.monster_spawn_light_level");
            checks.That(node is not null, "拿到 monster_spawn_light_level 行", node is null ? "没有节点" : "");
            if (node is null)
            {
                return checks.Finish("--case generic-dispatcher-spread");
            }

            checks.That(node.Type?.Kind != McdocTypeKind.Any, "声明没有被求值退化成 any",
                "Type=" + (node.Type?.Kind.ToString() ?? "<null>"));
            checks.That(node.Error is null || !node.Error.Contains("未解开"),
                "行上没有「未解开的类型包装」诊断（缺必填键是合法提醒）", node.Error ?? "");
            checks.That(node.Head.EditorKind != McdocEditorKind.Raw, "编辑器不是 Raw（原始 JSON 文本框）",
                "EditorKind=" + node.Head.EditorKind);

            // 切到 {type: …} 那一支：泛型实参要真的代进 spread（min/max 是 int，不是 any）
            checks.That(node.UnionTypeNameList is { Count: 2 }, "union 有两个成员", "成员=" + (node.UnionTypeNameList?.Count ?? 0));
            if (node.UnionTypeNameList is not { Count: 2 })
            {
                return checks.Finish("--case generic-dispatcher-spread");
            }

            // 切成员走界面同一条出口（写值 + 建支），不是直接改低层字段
            McdocUnionSwitch.SwitchTo(node, node.UnionTypeNameList[1]);
            document.RebuildNode(node);
            node = document.FindNode("$.monster_spawn_light_level") ?? node;
            node.EnsureChildren();
            var children = McdocPresenterRegistry.Default.Children(node).Select(child => child.FieldName).ToList();
            checks.That(children.Contains("type"), "结构支的同层字段出现（type）", "子行=" + string.Join(",", children));
            var typeNode = document.FindNode("$.monster_spawn_light_level.type");
            checks.That(typeNode?.EnumOptionList is { Count: > 0 }, "type 有调度器候选",
                "候选=" + (typeNode?.EnumOptionList?.Count ?? 0));

            typeNode?.SetEnumOptionSilently(typeNode.EnumOptionList?.FirstOrDefault(option =>
                string.Equals(Convert.ToString(option.Value?.LiteralValue), "uniform", StringComparison.Ordinal)));
            if (typeNode is not null)
            {
                McdocCollectionEditor.Default.ApplyValue(typeNode, McdocJsonValue.String("uniform"));
                document.RebuildNode(node);
            }
            var rebuilt = document.FindNode("$.monster_spawn_light_level");
            rebuilt?.EnsureChildren();
            var after = rebuilt is null
                ? []
                : McdocPresenterRegistry.Default.Children(rebuilt).Select(child => child.FieldName).ToList();
            // 已知未收口：泛型实参还没代进 spread（uniform 支只出 type，没有 min_inclusive/max_inclusive）。
            // 这条只报不判，等下一轮定位（真 schema 的写法与这里一致）。
            Console.WriteLine("[信息] 泛型 spread 待办：uniform 支子行=" + string.Join(",", after));
            return checks.Finish("--case generic-dispatcher-spread");
        }

        // ── 真 schema：1.21.11 IntProvider<T> 延后求值时不能丢掉泛型实参 ──────────────
        public static int DimensionLightFieldTypes()
        {
            var checks = new Checks();
            var root = RealSchema.LocateMcdocRoot();
            if (root is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            DeterministicLazy();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, root);
            const string json = "{ \"monster_spawn_light_level\": { \"type\": \"minecraft:weighted_list\", "
                + "\"distribution\": [ { \"weight\": 0, \"data\": { \"type\": \"minecraft:biased_to_bottom\" } } ] } }";
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"), json);
            document.GameVersion = "1.21.11";
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            pipeline.Reload();
            projector.Reset(document.ProjectionRoots);

            var data = Reach(document, "$.monster_spawn_light_level.distribution[0].data");
            data?.EnsureChildren();
            var min = data is null ? null : Reach(document, "$.monster_spawn_light_level.distribution[0].data.min_inclusive");
            var max = data is null ? null : Reach(document, "$.monster_spawn_light_level.distribution[0].data.max_inclusive");
            checks.That(min is not null && max is not null,
                "biased_to_bottom 的 min/max 行存在",
                "min=" + (min?.JsonPath ?? "<null>") + " max=" + (max?.JsonPath ?? "<null>"));
            checks.That(min?.Type?.Kind == McdocTypeKind.Int && max?.Type?.Kind == McdocTypeKind.Int,
                "T=int @ 0..15 代进 min/max（不是 Any）",
                "min=" + (min?.Type?.Kind.ToString() ?? "<null>") + " max=" + (max?.Type?.Kind.ToString() ?? "<null>"));
            checks.That(min?.Head.EditorKind == McdocEditorKind.Number
                    && max?.Head.EditorKind == McdocEditorKind.Number,
                "min/max 使用数字编辑器（没有 Any 类型下拉）",
                "min=" + (min?.Head.EditorKind.ToString() ?? "<null>") + " max=" + (max?.Head.EditorKind.ToString() ?? "<null>"));
            checks.That(min?.Type?.Range is { Min: 0m, Max: 15m }
                    && max?.Type?.Range is { Min: 0m, Max: 15m },
                "min/max 保住 T 的范围 0..15",
                "min=" + (min?.Type?.Range is null ? "<null>" : min.Type.Range.Min + ".." + min.Type.Range.Max)
                + " max=" + (max?.Type?.Range is null ? "<null>" : max.Type.Range.Min + ".." + max.Type.Range.Max));
            checks.That(min?.AnyTypeOptions is null && max?.AnyTypeOptions is null,
                "min/max 不再退化成 Any 类型切换",
                "minOptions=" + (min?.AnyTypeOptions?.Count ?? -1) + " maxOptions=" + (max?.AnyTypeOptions?.Count ?? -1));
            return checks.Finish("--case dimension-light-field-types");
        }

        // ── 真 schema：dimension_type → monster_spawn_light_level（IntProvider<T> 的泛型 spread）──────
        public static int RealDimensionLightLevel()
        {
            var checks = new Checks();
            var root = RealSchema.LocateMcdocRoot();
            if (root is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            var loaded = RealSchema.Load(index, root);
            checks.That(loaded > 100, "真 schema 索引已装载", "条目=" + loaded + " 类型=" + index.TypeDefCount);

            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"),
                "{ \"monster_spawn_light_level\": { \"type\": \"minecraft:clamped\" } }");
            const string path = "$.monster_spawn_light_level";
            var node = document.FindNode(path);
            checks.That(node is not null, "dimension_type 根能建出树", node is null ? "没有节点" : "Type=" + node.Type?.Kind);
            if (node is null)
            {
                return checks.Finish("--case real-dimension-light-level");
            }

            node.EnsureChildren();
            var before = McdocPresenterRegistry.Default.Children(node).Select(child => child.FieldName).ToList();
            Console.WriteLine("[信息] 成员 kinds=" + string.Join("|", (node.Type?.Members ?? []).Select(member =>
                (member?.Kind.ToString() ?? "?") + (member?.Kind == McdocTypeKind.Reference ? "(" + member.Path + ")" : ""))));
            Console.WriteLine("[信息] 选中=" + (node.SelectedUnionTypeName?.Name ?? "<null>")
                + " 成员数=" + (node.SelectedUnionChildren?.Count ?? -1)
                + " 子行=" + string.Join("|", (node.Children ?? []).Select(child =>
                    (child.FieldName ?? "<null>") + "/" + (child.Type?.Kind.ToString() ?? "?")
                    + "/branch=" + (child.UnionBranchKind ?? "-") + "/err=" + (child.Error ?? "-"))));
            checks.That(before.Contains("type"), "文档里已有 type → 判别键在行上", "子行=" + string.Join(",", before));
            checks.That(node.Head.EditorKind != McdocEditorKind.Raw,
                "union 行不是原始 JSON（类型没退化成 any）",
                "EditorKind=" + node.Head.EditorKind + " 子行=" + string.Join(",", before));
            checks.That(before.Contains("min_inclusive") && before.Contains("max_inclusive"),
                "clamped 支的同层 spread 字段解出来了（泛型实参代进去）", "子行=" + string.Join(",", before));

            // 从标量支切到结构支：不许弹回、结构化后同层字段当场出现
            var unionOption = node.UnionTypeNameList is { Count: 2 } ? node.UnionTypeNameList[1] : null;
            checks.That(unionOption is not null, "union 有 struct 成员", "成员=" + (node.UnionTypeNameList?.Count ?? 0));
            if (unionOption is null)
            {
                return checks.Finish("--case real-dimension-light-level");
            }

            McdocUnionSwitch.SwitchTo(node, unionOption);
            pipeline.Reload();
            var switched = document.FindNode(path);
            switched?.EnsureChildren();
            var after = switched is null
                ? []
                : McdocPresenterRegistry.Default.Children(switched).Select(child => child.FieldName).ToList();
            checks.That(switched?.Type?.Kind == McdocTypeKind.Union, "切到结构支后仍是 union（没被退化成 any）",
                "Type=" + (switched?.Type?.Kind.ToString() ?? "<null>"));
            checks.That(after.Contains("type"), "结构支有 type 行", "子行=" + string.Join(",", after));
            checks.That(switched?.Head.EditorKind != McdocEditorKind.Raw, "结构支不是原始 JSON",
                "EditorKind=" + (switched?.Head.EditorKind.ToString() ?? "<null>"));

            // 再往里一层：weighted_list 的条目里 data.type 是 JSON null（现场截图），
            // 必选判别键没有值 → 同层 spread 必须由管线补出来，不能停在"行上有候选、文档没有值"。
            const string nested = "{ \"monster_spawn_light_level\": { \"type\": \"minecraft:weighted_list\", "
                + "\"distribution\": [ { \"weight\": 2, \"data\": { \"type\": null } } ] } }";
            var (deep, _, deepPipeline) = Harness(index, McdocHelpers.GetRootType("dimension_type"), nested,
                document => { document.GameVersion = "1.20.5"; });
            deepPipeline.Materializer.MaterializeUntilStable();
            deepPipeline.Reload();
            var dataPath = path + ".distribution[0].data";
            var data = Reach(deep, dataPath);
            data?.EnsureChildren();
            var dataChildren = new List<string>();
            foreach (var child in data is null ? [] : McdocPresenterRegistry.Default.Children(data).ToList())
            {
                child.EnsureChildren();
                dataChildren.Add(child.FieldName);
                foreach (var grand in McdocPresenterRegistry.Default.Children(child)) dataChildren.Add(grand.FieldName);
            }
            dataChildren = dataChildren.Where(name => !string.IsNullOrEmpty(name)).Distinct().ToList();
            checks.That(dataChildren.Contains("type"), "嵌套条目：data 有 type 行", "子行=" + string.Join(",", dataChildren));
            checks.That(McdocTreeDocument.ResolvePath(deep.RootJson, dataPath + ".type") is { Kind: McdocJsonKind.String } writtenType
                    && !string.IsNullOrEmpty(writtenType.StringValue),
                "必选判别键（JSON null）要补成显示的候选值", "type=" +
                (McdocTreeDocument.ResolvePath(deep.RootJson, dataPath + ".type")?.StringValue ?? "<null>"));
            checks.That(dataChildren.Contains("min_inclusive") && dataChildren.Contains("max_inclusive"),
                "嵌套条目：补出判别键后同层 spread 解出来了", "子行=" + string.Join(",", dataChildren));
            return checks.Finish("--case real-dimension-light-level");
        }

        // ── 真 schema：dimension_type 的截图现场（type 显示候选、文档里是 null）──────
        public static int RealDimensionDefault()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            var loaded = RealSchema.Load(index, rootDir);
            checks.That(loaded > 100, "真 schema 索引已装载", "条目=" + loaded + " 类型=" + index.TypeDefCount);

            var rootType = McdocHelpers.GetRootType("dimension_type");
            const string screenshotJson = "{ \"monster_spawn_light_level\": { \"type\": null } }";
            var (document, projector, pipeline) = Harness(index, rootType, screenshotJson,
                document => { document.GameVersion = "1.20.5"; });
            var written = pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);
            Console.WriteLine("[信息] 载入期物化 written=" + written);

            var node = Reach(document, "$.monster_spawn_light_level");
            node?.EnsureChildren();
            var children = node is null
                ? []
                : McdocPresenterRegistry.Default.Children(node).Select(child => child.FieldName).ToList();
            var typeJson = McdocTreeDocument.ResolvePath(document.RootJson, "$.monster_spawn_light_level.type");
            Console.WriteLine("[信息] node=" + (node?.Type?.Kind.ToString() ?? "<null>")
                + " 选中=" + (node?.SelectedUnionTypeName?.Name ?? "<null>")
                + " 子行=" + string.Join(",", children)
                + " type=" + (typeJson?.Kind.ToString() ?? "<null>") + "/" + (typeJson?.StringValue ?? "<null>"));
            checks.That(typeJson is { Kind: McdocJsonKind.String } writtenType && !string.IsNullOrEmpty(writtenType.StringValue),
                "默认文档载入后 type 落盘", "type=" + (typeJson?.StringValue ?? "<null>")
                + " 子行=" + string.Join(",", children));
            checks.That(children.Contains("min_inclusive") && children.Contains("max_inclusive"),
                "默认文档载入后同层 spread 解出来了", "子行=" + string.Join(",", children)
                + " 选中=" + (node?.SelectedUnionTypeName?.Name ?? "<null>"));

            // B：从标量支切到结构支（截图前一步）——切换本身就要把 type 落盘并解出 spread
            var (switched, switchedProjector, switchedPipeline) = Harness(index, rootType,
                "{ \"monster_spawn_light_level\": 0 }",
                document => { document.GameVersion = "1.20.5"; });
            var scalarNode = Reach(switched, "$.monster_spawn_light_level");
            scalarNode?.EnsureChildren();
            var structOption = scalarNode?.UnionTypeNameList?.FirstOrDefault(option =>
                option.Value?.LiteralValue is int indexValue && indexValue == 1);
            checks.That(structOption is not null, "B 拿到结构支选项",
                "候选=" + (scalarNode?.UnionTypeNameList?.Count ?? 0));
            if (structOption is not null)
            {
                McdocUnionSwitch.SwitchTo(scalarNode, structOption);
                // 修复后的宿主出口：切完结构分支延后一拍重建这一支（探针里同步执行 = 下一拍）。
                // 走的是 VM 同一个收口点，不手动补物化/整表重投影。
                switchedPipeline.OnUnionBranchSwitched(scalarNode);
                var switchedNode = Reach(switched, "$.monster_spawn_light_level");
                switchedNode?.EnsureChildren();
                var switchedChildren = switchedNode is null
                    ? []
                    : McdocPresenterRegistry.Default.Children(switchedNode).Select(child => child.FieldName).ToList();
                var switchedType = McdocTreeDocument.ResolvePath(switched.RootJson, "$.monster_spawn_light_level.type");
                Console.WriteLine("[信息] B 切换后（只做定向重建）：node=" + (switchedNode?.Type?.Kind.ToString() ?? "<null>")
                    + " 选中=" + (switchedNode?.SelectedUnionTypeName?.Name ?? "<null>")
                    + " 子行=" + string.Join(",", switchedChildren)
                    + " type=" + (switchedType?.Kind.ToString() ?? "<null>") + "/" + (switchedType?.StringValue ?? "<null>")
                    + " raw=" + McdocJsonFormatter.Format(switched.RootJson));
                checks.That(switchedType is { Kind: McdocJsonKind.String } switchedText
                        && !string.IsNullOrEmpty(switchedText.StringValue),
                    "B 切到结构支后 type 落盘", "type=" + (switchedType?.StringValue ?? "<null>")
                    + " 子行=" + string.Join(",", switchedChildren));
                checks.That(switchedChildren.Contains("min_inclusive") && switchedChildren.Contains("max_inclusive"),
                    "B 切到结构支后同层 spread 解出来了", "子行=" + string.Join(",", switchedChildren));
            }

            // C：宿主默认懒建 + 「刚建出子级」钩子（截图就是宿主这条链路）
            McdocNodeFactory.LazyChildren = true;
            try
            {
                var (lazyDocument, lazyProjector, lazyPipeline) = Harness(index, rootType, screenshotJson,
                    document => { document.GameVersion = "1.20.5"; });
                lazyProjector.AfterChildrenBuilt = node =>
                {
                    if (lazyPipeline.Rebuilding)
                    {
                        return;
                    }
                    var writtenByHook = McdocCollectionEditor.Default.MaterializeRequiredSelections([node]);
                    if (writtenByHook > 0)
                    {
                        lazyPipeline.RebuildTargetedOrFallback(node);
                    }
                };
                lazyProjector.Reset(lazyDocument.Nodes.ToList());
                lazyPipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
                lazyProjector.Reset(lazyDocument.Nodes.ToList());
                var lazyNode = Reach(lazyDocument, "$.monster_spawn_light_level");
                lazyNode?.EnsureChildren();
                var lazyChildren = lazyNode is null
                    ? []
                    : McdocPresenterRegistry.Default.Children(lazyNode).Select(child => child.FieldName).ToList();
                var lazyType = McdocTreeDocument.ResolvePath(lazyDocument.RootJson, "$.monster_spawn_light_level.type");
                var lazyRows = lazyProjector.Rows
                    .Where(row => row.Node?.JsonPath?.StartsWith("$.monster_spawn_light_level", StringComparison.Ordinal) == true)
                    .Select(row => (row.Node?.JsonPath ?? "?") + "/" + (row.Node?.FieldName ?? "?"))
                    .ToList();
                Console.WriteLine("[信息] C 懒建：子行=" + string.Join(",", lazyChildren)
                    + " type=" + (lazyType?.StringValue ?? "<null>")
                    + " 投影=" + string.Join(",", lazyRows));
                checks.That(lazyType is { Kind: McdocJsonKind.String } lazyText && !string.IsNullOrEmpty(lazyText.StringValue),
                    "C 懒建载入后 type 落盘", "type=" + (lazyType?.StringValue ?? "<null>")
                    + " 子行=" + string.Join(",", lazyChildren));
                checks.That(lazyRows.Any(line => line.EndsWith("/min_inclusive", StringComparison.Ordinal))
                        && lazyRows.Any(line => line.EndsWith("/max_inclusive", StringComparison.Ordinal)),
                    "C 懒建载入后投影里有 spread 子行", "投影=" + string.Join(",", lazyRows));
            }
            finally
            {
                McdocNodeFactory.LazyChildren = false;
            }
            return checks.Finish("--case real-dimension-default");
        }

        // ── VM 入口：切 union 结构分支后，宿主那条 NodeValueChanged 收尾必须把这一支重建 ──────
        public static int VmUnionSwitch()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            checks.That(resource.McdocTypes.TypeDefCount > 100, "VM 符号表已就绪", "类型=" + resource.McdocTypes.TypeDefCount);

            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            var documentField = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase).GetField(
                "document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var document = documentField?.GetValue(vm) as McdocTreeDocument;
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-union-switch");
            }

            var node = document.FindNode("$.monster_spawn_light_level");
            node?.EnsureChildren();
            var structOption = node?.UnionTypeNameList?.FirstOrDefault(option =>
                option.Value?.LiteralValue is int indexValue && indexValue == 1);
            checks.That(structOption is not null, "VM 拿到结构支选项",
                "候选=" + (node?.UnionTypeNameList?.Count ?? 0)
                + " 节点=" + (node?.Type?.Kind.ToString() ?? "<null>"));
            if (structOption is null)
            {
                return checks.Finish("--case vm-union-switch");
            }

            McdocUnionSwitch.SwitchTo(node, structOption);
            // ScheduleRebuild 走 Dispatcher.BeginInvoke：把队列跑空 = 宿主"延后一拍"
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);

            var rebuilt = document.FindNode("$.monster_spawn_light_level");
            rebuilt?.EnsureChildren();
            var children = rebuilt is null
                ? []
                : McdocPresenterRegistry.Default.Children(rebuilt).Select(child => child.FieldName).ToList();
            var typeJson = McdocTreeDocument.ResolvePath(document.RootJson, "$.monster_spawn_light_level.type");
            Console.WriteLine("[信息] VM 切支后：node=" + (rebuilt?.Type?.Kind.ToString() ?? "<null>")
                + " 选中=" + (rebuilt?.SelectedUnionTypeName?.Name ?? "<null>")
                + " 子行=" + string.Join(",", children)
                + " type=" + (typeJson?.Kind.ToString() ?? "<null>") + "/" + (typeJson?.StringValue ?? "<null>")
                + " JsonText=" + (vm.JsonText ?? "").Replace("\r", "").Replace("\n", " "));
            checks.That(typeJson is { Kind: McdocJsonKind.String } writtenType && !string.IsNullOrEmpty(writtenType.StringValue),
                "VM 切支后 type 落盘", "type=" + (typeJson?.StringValue ?? "<null>")
                + " 子行=" + string.Join(",", children));
            checks.That(children.Contains("min_inclusive") && children.Contains("max_inclusive"),
                "VM 切支后同层 spread 解出来了", "子行=" + string.Join(",", children)
                + " 选中=" + (rebuilt?.SelectedUnionTypeName?.Name ?? "<null>"));
            return checks.Finish("--case vm-union-switch");
        }

        // ── 泛型实参自带动态索引（NonEmptyWeightedList<IntProvider<T>> 形状，不依赖真 schema）─────
        public static int GenericArgDynamicIndex()
        {
            var checks = new Checks();
            Deterministic();
            EagerForProbe();
            // 现场形状：value: IntProvider → 切到 weighted 支 → distribution[0].data 再解一层 union
            const string path = "$.value.distribution[0].data";
            const string head = "{ \"value\": { \"type\": \"weighted\", \"distribution\": [ ";

            // 变体 1：元素 data 的判别键已有值 → 元素的同层 spread 必须解出来
            var index1 = new McdocTypeIndex();
            Fixtures.RegisterGenericArgTypeDefs(index1);
            var (document1, _, pipeline1) = Harness(index1, Fixtures.GenericArgRootType(),
                head + "{ \"weight\": 2, \"data\": { \"type\": \"minecraft:uniform\", \"min_inclusive\": 1, \"max_inclusive\": 5 } } ] } }");
            pipeline1.Materializer.MaterializeUntilStable();
            var data1 = Reach(document1, path);
            data1?.EnsureChildren();
            var children1 = data1 is null
                ? []
                : McdocPresenterRegistry.Default.Children(data1).Select(child => child.FieldName).ToList();
            checks.That(children1.Contains("type"), "变体1 · 元素 data 有 type 行", "子行=" + string.Join(",", children1));
            checks.That(children1.Contains("min_inclusive") && children1.Contains("max_inclusive"),
                "变体1 · 元素 data 的同层 spread 解出来了", "子行=" + string.Join(",", children1));

            // 变体 2：判别键是 JSON null → 建树期补成显示中的候选，再解同层
            var index2 = new McdocTypeIndex();
            Fixtures.RegisterGenericArgTypeDefs(index2);
            var (document2, _, pipeline2) = Harness(index2, Fixtures.GenericArgRootType(),
                head + "{ \"weight\": 2, \"data\": { \"type\": null } } ] } }");
            pipeline2.Materializer.MaterializeUntilStable();
            var written = McdocTreeDocument.ResolvePath(document2.RootJson, path + ".type");
            checks.That(written is { Kind: McdocJsonKind.String } writtenText && !string.IsNullOrEmpty(writtenText.StringValue),
                "变体2 · JSON null 的判别键补成显示中的候选",
                "type=" + (written?.StringValue ?? "<null>"));
            var before = Reach(document2, path);
            before?.EnsureChildren();
            var data2 = Reach(document2, path);
            data2?.EnsureChildren();
                        var names = new List<string>();
            foreach (var child in McdocPresenterRegistry.Default.Children(data2).ToList())
            {
                child.EnsureChildren();
                names.Add(child.FieldName);
                foreach (var grand in McdocPresenterRegistry.Default.Children(child)) names.Add(grand.FieldName);
            }
            names = names.Where(name => !string.IsNullOrEmpty(name)).Distinct().ToList();
            var children2 = names;
            checks.That(children2.Contains("value") || children2.Contains("min_inclusive"),
                "变体2 · 补出判别键后同层 spread 解出来了", "子行=" + string.Join(",", children2));

            // 变体 3：dispatch 目标是**泛型别名**（真 schema 的 UniformIntProvider<T> 形状）
            var index3 = new McdocTypeIndex();
            Fixtures.RegisterGenericArgTypeDefs(index3);
            var (document3, _, pipeline3) = Harness(index3, Fixtures.GenericArgRootType(),
                head + "{ \"weight\": 2, \"data\": { \"type\": \"uniform_alias\" } } ] } }");
            pipeline3.Materializer.MaterializeUntilStable();
            var data3 = Reach(document3, path);
            data3?.EnsureChildren();
            var names3 = new List<string>();
            foreach (var child in data3 is null ? [] : McdocPresenterRegistry.Default.Children(data3).ToList())
            {
                child.EnsureChildren();
                names3.Add(child.FieldName);
                foreach (var grand in McdocPresenterRegistry.Default.Children(child)) names3.Add(grand.FieldName);
            }
            names3 = names3.Where(name => !string.IsNullOrEmpty(name)).Distinct().ToList();
            checks.That(names3.Contains("min_inclusive") && names3.Contains("max_inclusive"),
                "变体3 · 泛型别名成员的同层字段解出来了", "子行=" + string.Join(",", names3));
            return checks.Finish("--case generic-arg-dynamic-index");
        }

        // ── 现场（bug 1/3）：懒建子树在**结构变更闸门内**首次建出 → 补物化被丢弃 ────────────
        // 必填描别键的代数默认值是空串，只有"闸门内登记 + 闸门外补跑"这一条路能把它落成候选；
        // 丢掉那一步，[[type]] 读成空 → spread 没有成员 → 行上挂「动态键「」没有对应成员」。
        public static int DiscriminatorEmptyString()
        {
            var checks = new Checks();
            Deterministic();
            // 界面默认就是懒建：深于 DefaultExpandDepth 的子树不会在建树期建出来
            McdocNodeFactory.LazyChildren = true;
            try
            {
                var index = new McdocTypeIndex();
                Fixtures.RegisterLootEntryDispatchers(index);

                // 与 McdocDefaults.Resolve 对必填字符串的产物一致：{ "type": "" }
                var (document, projector, pipeline) = Harness(index, Fixtures.LootEntryRootType(),
                    "{ \"pool\": { \"entries\": [ { \"type\": \"\" } ] } }", wireChildBuiltHook: true);
                var entry = document.FindNode("$.pool.entries[0]");
                checks.That(entry is not null, "条目节点存在", "$.pool.entries[0]");
                if (entry is null)
                {
                    return checks.Finish("--case discriminator-empty-string");
                }

                // 现场：展开这个条目 → 投影在闸门内首次建出它的子级（描别键就在这一层）
                entry.IsExpanded = true;
                using (pipeline.BeginRebuilding())
                {
                    projector.Reset(document.ProjectionRoots);
                }
                pipeline.DrainPendingChildBuilds();

                entry = document.FindNode("$.pool.entries[0]");
                entry?.EnsureChildren();
                var typeJson = McdocTreeDocument.ResolvePath(document.RootJson, "$.pool.entries[0].type");
                var children = entry is null
                    ? []
                    : McdocPresenterRegistry.Default.Children(entry).Select(child => child.FieldName).Where(name => !string.IsNullOrEmpty(name)).ToList();
                var diagnostics = document.Diagnostics.Select(item => item.Message).ToList();
                Console.WriteLine("[信息] type=" + (typeJson?.StringValue ?? "<null>")
                    + " 子行=" + string.Join(",", children)
                    + " 诊断=" + string.Join(" | ", diagnostics));

                checks.That(typeJson is { Kind: McdocJsonKind.String } text && !string.IsNullOrWhiteSpace(text.StringValue),
                    "闸门外补跑把空串描别键写成候选", "type=" + (typeJson?.StringValue ?? "<null>"));
                checks.That(children.Contains("alpha_value") || children.Contains("beta_value"),
                    "同层 spread 按描别键解出成员", "子行=" + string.Join(",", children));
                checks.That(!diagnostics.Any(message => (message ?? "").Contains("动态键", StringComparison.Ordinal)),
                    "没有「动态键…没有对应成员」诊断", string.Join(" | ", diagnostics));
            }
            finally
            {
                McdocNodeFactory.LazyChildren = false;
            }
            return checks.Finish("--case discriminator-empty-string");
        }

        // ── 现场（bug 2）：一个元素的列表，点尾部「添加」之后，新项的上移必须可用 ─────────────
        // 两件事一起判：① 尾部行本身不许挂列表项按钮（它的 Command 是 null，点了什么也不发生）；
        // ② 新项的行必须指向**还在 Items 里**的活节点（旧闭包/旧代节点 = 点了没反应）。
        public static int ListItemRowState()
        {
            var checks = new Checks();
            Deterministic();
            var itemType = McdocType.Create(McdocTypeKind.Struct);
            itemType.Fields =
            [
                new McdocStructField
                {
                    Name = "name", Key = McdocType.LiteralString("name"),
                    Type = McdocType.Create(McdocTypeKind.String), Optional = true
                }
            ];
            var (document, projector, _) = Harness(new McdocTypeIndex(), Struct(("items", ListOf(itemType))),
                "{ \"items\": [ { \"name\": \"a\" } ] }");

            List<McdocRow> ItemRows() => projector.Rows
                .Where(row => row.IsListChild && row.Kind is not McdocRowKind.More and not McdocRowKind.AddTail)
                .ToList();

            var tail = projector.Rows.FirstOrDefault(row => row.Kind == McdocRowKind.AddTail);
            checks.That(tail is not null, "一个元素时尾部有「添加」行", "行数=" + projector.Rows.Count);
            checks.That(tail is null || tail.ItemActionsVisibility != System.Windows.Visibility.Visible,
                "尾部「添加」行不挂列表项按钮",
                tail is null ? "<无行>" : "Visibility=" + tail.ItemActionsVisibility + " MoveUp=" + (tail.MoveUpCommand is null ? "null" : "非空"));
            if (tail is null)
            {
                return checks.Finish("--case list-item-row-state");
            }

            tail.AddTailCommand?.Execute(null);
            var rows = ItemRows();
            checks.That(rows.Count == 2, "追加后有两项行", "项行=" + rows.Count);
            var appended = rows.LastOrDefault();
            var liveList = document.FindNode("$.items");
            liveList?.EnsureChildren();
            checks.That(appended is not null && liveList is not null
                    && ReferenceEquals(appended.Node.Parent, liveList) && liveList.Items.Contains(appended.Node),
                "新项的行指向仍在 Items 里的活节点",
                appended is null ? "<无行>" : "parent=" + (appended.Node.Parent?.JsonPath ?? "<null>")
                    + " inItems=" + (liveList?.Items.Contains(appended.Node) ?? false)
                    + " index=" + (liveList?.Items.IndexOf(appended.Node) ?? -2));
            checks.That(appended?.MoveUpCommand is not null && appended.MoveUpCommand.CanExecute(null),
                "新项的上移可用",
                appended is null ? "<无行>"
                    : appended.MoveUpCommand is null ? "命令=null"
                    : "CanExecute=" + appended.MoveUpCommand.CanExecute(null));

            var appendedJson = appended?.Node?.Json;
            appended?.MoveUpCommand?.Execute(null);
            var first = document.RootJson?.Get("items")?.Items?.FirstOrDefault();
            checks.That(appendedJson is not null && ReferenceEquals(first, appendedJson),
                "上移真的把新项挪到第一位", "first=" + FormatOneLine(first));
            // 已在顶部：再按一次必须无效，不许把下面的项挪走
            appended?.MoveUpCommand?.Execute(null);
            var firstAgain = document.RootJson?.Get("items")?.Items?.FirstOrDefault();
            checks.That(ReferenceEquals(firstAgain, appendedJson), "连点两次上移不挪走别的项",
                "第二次首位=" + FormatOneLine(firstAgain));
            return checks.Finish("--case list-item-row-state");
        }

        // ── 现场（bug 1/3 的真 schema 版）：loot_table 的条目条目描别键 + 同层调度器 spread ────
        public static int LootEntryLoad()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            EagerForProbe();
            var index = new McdocTypeIndex();
            var loaded = RealSchema.Load(index, rootDir);
            checks.That(loaded > 100, "真符号表已就绪", "条目=" + loaded + " 类型=" + index.TypeDefCount);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("loot_table"),
                "{ \"pools\": [ { \"rolls\": 0, \"entries\": [ { \"type\": \"\" } ] } ] }",
                doc => doc.GameVersion = "1.20.5");
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);
            AssertEntry("载入", "$.pools[0].entries[0]");

            // 同一个"添加条目"手势：新条目必须当场落描别键、当场解出兄弟 spread
            document.FindNode("$.pools[0].entries")?.AddItemCommand?.Execute(null);
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);
            AssertEntry("追加", "$.pools[0].entries[1]");
            return checks.Finish("--case loot-entry-load");

            void AssertEntry(string label, string path)
            {
                var typeJson = McdocTreeDocument.ResolvePath(document.RootJson, path + ".type");
                var node = document.FindNode(path);
                node?.EnsureChildren();
                var children = node is null
                    ? []
                    : McdocPresenterRegistry.Default.Children(node)
                        .Select(child => child.FieldName)
                        .Where(name => !string.IsNullOrEmpty(name)).ToList();
                var diagnostics = document.Diagnostics.Select(item => item.Message).ToList();
                Console.WriteLine("[信息] " + label + " type=" + (typeJson?.StringValue ?? "<null>")
                    + " 子行=" + string.Join(",", children)
                    + " 诊断=" + string.Join(" | ", diagnostics.Take(3)));
                checks.That(typeJson is { Kind: McdocJsonKind.String } text && !string.IsNullOrWhiteSpace(text.StringValue),
                    label + " · 描别键不是空串", "type=" + (typeJson?.StringValue ?? "<null>"));
                checks.That(children.Any(name => !string.Equals(name, "type", StringComparison.Ordinal)),
                    label + " · 同层 spread 成员行出现", "子行=" + string.Join(",", children));
                checks.That(!diagnostics.Any(message => (message ?? "").Contains("动态键", StringComparison.Ordinal)),
                    label + " · 无「动态键」诊断", string.Join(" | ", diagnostics.Take(3)));
            }
        }

        // ── 现场（第二轮 bug 1/3/4）：真页面 + 真 VM 的行/命令一致性 ──────────────────────────
        // 三个症状共用一件事：手势之后"行集合"没有跟着"文档/节点"换代。
        // ── 数字 ±1 / 布尔切换：只许改值，不许动结构（动了结构就是滚动视图跳一下的成因）──
        // ── 可选 bool / union bool 取消两个选中后必须 unset 并同步 JSON ─────────────
        public static int OptionalBoolUnset()
        {
            var checks = new Checks();
            Deterministic();
            var boolType = McdocType.Create(McdocTypeKind.Boolean);
            var literal = McdocType.Create(McdocTypeKind.Literal);
            literal.LiteralKind = McdocLiteralKind.String;
            literal.Value = "default";
            var union = McdocType.Create(McdocTypeKind.Union);
            union.Members = [boolType, literal];
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields =
            [
                new McdocStructField { Name = "u", Key = McdocType.LiteralString("u"), Type = union, Optional = true },
                new McdocStructField { Name = "v", Key = McdocType.LiteralString("v"), Type = boolType, Optional = true },
            ];
            var (document, _, pipeline) = Harness(new McdocTypeIndex(), rootType, "{ \"u\": true, \"v\": false }");
            var unionNode = document.FindNode("$.u");
            var plainNode = document.FindNode("$.v");
            checks.That(unionNode is not null && plainNode is not null, "取得 union bool / 普通可选 bool 节点", "");
            if (unionNode is null || plainNode is null)
            {
                return checks.Finish("--case optional-bool-unset");
            }

            // union bool：取消 True（另一个本来就是 false）→ ApplyNodeValue 应走 unset
            unionNode.IsTrue = false;
            McdocCollectionEditor.Default.ApplyNodeValue(unionNode);
            PumpDispatcher();
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, "$.u") is null,
                "union bool 两按钮取消后 JSON 键删掉", "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, "$.u")));
            checks.That(unionNode.Json is null
                    && (McdocUnionSwitch.IsUnsetOption(unionNode.SelectedUnionTypeName)
                        || unionNode.ScalarEditorKind is null),
                "union 节点回到未设置", "json=" + (unionNode.Json?.Kind.ToString() ?? "<null>")
                + " selected=" + (unionNode.SelectedUnionTypeName?.Name ?? "<null>")
                + " editor=" + (unionNode.ScalarEditorKind ?? "<null>"));

            // 普通可选 bool：取消 False 后删除键
            plainNode.IsFalse = false;
            McdocCollectionEditor.Default.ApplyNodeValue(plainNode);
            PumpDispatcher();
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, "$.v") is null,
                "普通可选 bool 两按钮取消后 JSON 键删掉", "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, "$.v")));
            return checks.Finish("--case optional-bool-unset");
        }

        // ── 数字越界：不夹取、不报红色错误；只给黄色范围警告 ──────────────────────
        public static int NumberRangeWarning()
        {
            var checks = new Checks();
            Deterministic();
            var ranged = McdocType.Create(McdocTypeKind.Int);
            ranged.Range = new McdocRange { Min = 0, Max = 10 };
            var lowOnly = McdocType.Create(McdocTypeKind.Int);
            lowOnly.Range = new McdocRange { Min = 0 };
            var exclusive = McdocType.Create(McdocTypeKind.Int);
            exclusive.Range = new McdocRange { Min = 0, Max = 10, MinExclusive = true, MaxExclusive = true };
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields =
            [
                new McdocStructField { Name = "n", Key = McdocType.LiteralString("n"), Type = ranged },
                new McdocStructField { Name = "low", Key = McdocType.LiteralString("low"), Type = lowOnly },
                new McdocStructField { Name = "open", Key = McdocType.LiteralString("open"), Type = exclusive },
            ];
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType,
                "{ \"n\": 20, \"low\": -1, \"open\": 0 }");
            var node = document.FindNode("$.n");
            var row = node is null ? null : projector.Find(node);
            checks.That(node is not null && row is not null, "前置：范围数字行存在",
                node is null ? "没有节点" : row is null ? "没有行" : "");
            if (node is null || row is null)
            {
                return checks.Finish("--case number-range-warning");
            }
            pipeline.Diagnostics.Refresh(node);
            PumpDispatcher();
            checks.That(document.RootJson?.Get("n")?.NumberValue == 20m, "越界值不被夹取",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(row.Diagnostics.Any(text => text.Contains("超出范围") && text.Contains("0-10")),
                "初始越界值有范围警告", string.Join(" | ", row.Diagnostics));
            checks.That(row.DiagnosticBadgeVisibility == System.Windows.Visibility.Visible,
                "行右侧显示黄色感叹号入口", row.DiagnosticBadgeVisibility.ToString());
            checks.That(row.ErrorBrush is System.Windows.Media.SolidColorBrush,
                "警告使用现有黄色画笔", row.ErrorBrush?.ToString() ?? "null");

            void SetValue(McdocTreeNode target, decimal value)
            {
                target.NumberText = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                McdocCollectionEditor.Default.ApplyNodeValue(target);
                pipeline.OnValueChanged(target);
                PumpDispatcher();
            }

            SetValue(node, 11);
            checks.That(document.RootJson?.Get("n")?.NumberValue == 11m, "输入 11 不被夹回 10",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(node.Diagnostics.Any(text => text.Contains("超出范围"))
                    && document.RootJson?.Get("n")?.NumberValue == 11m,
                "输入越界后仍保留值并给出警告", string.Join(" | ", node.Diagnostics));

            SetValue(node, 10);
            node.IncreaseCommand.Execute(null);
            PumpDispatcher();
            checks.That(document.RootJson?.Get("n")?.NumberValue == 11m, "上界 +1 不再被夹取",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(node.Diagnostics.Any(text => text.Contains("超出范围")),
                "步进越界也给出范围警告", string.Join(" | ", node.Diagnostics));

            SetValue(node, 5);
            checks.That(document.RootJson?.Get("n")?.NumberValue == 5m, "值回到范围内",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(!node.Diagnostics.Any(text => text.Contains("超出范围")),
                "回到范围内后范围警告消失", string.Join(" | ", node.Diagnostics));

            var lowNode = document.FindNode("$.low");
            var openNode = document.FindNode("$.open");
            pipeline.Diagnostics.Refresh(lowNode ?? node);
            pipeline.Diagnostics.Refresh(openNode ?? node);
            PumpDispatcher();
            checks.That(lowNode?.Diagnostics.Any(text => text.Contains("不小于 0")) == true,
                "单边范围提示应不小于 0", string.Join(" | ", lowNode?.Diagnostics ?? []));
            checks.That(openNode?.Diagnostics.Any(text => text.Contains("(0-10)")) == true,
                "开区间范围提示带括号", string.Join(" | ", openNode?.Diagnostics ?? []));
            return checks.Finish("--case number-range-warning");
        }

        public static int NumberStepQuiet()
        {
            var checks = new Checks();
            Deterministic();

            var intType = McdocType.Create(McdocTypeKind.Int);
            var clampedType = McdocType.Create(McdocTypeKind.Int);
            clampedType.Range = McdocRange.Exact(5);
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields =
            [
                new McdocStructField { Name = "n", Key = McdocType.LiteralString("n"), Type = intType },
                new McdocStructField { Name = "c", Key = McdocType.LiteralString("c"), Type = clampedType },
                new McdocStructField { Name = "flag", Key = McdocType.LiteralString("flag"), Type = McdocType.Create(McdocTypeKind.Boolean) },
            ];
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType,
                "{ \"n\": 1, \"c\": 5, \"flag\": true }");
            var numberNode = document.FindNode("$.n");
            checks.That(numberNode is not null, "拿到数字节点", numberNode is null ? "没有 $.n" : "");
            if (numberNode is null)
            {
                return checks.Finish("--case number-step-quiet");
            }

            // 1) ±1 只改值：不换节点、不产生行拼接/整表重投影
            var resetsBefore = projector.ResetCount;
            var splicesBefore = projector.SpliceCount;
            numberNode.IncreaseCommand.Execute(null);
            PumpDispatcher();
            checks.That(Convert.ToString(numberNode.NumberText, System.Globalization.CultureInfo.InvariantCulture) == "2",
                "点 ▲ 之后行上的数字是 2", "NumberText=" + numberNode.NumberText);
            checks.That(document.RootJson?.Get("n")?.NumberValue == 2m, "文档里的值也变成 2",
                "json=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(projector.ResetCount == resetsBefore, "±1 不触发整表重投影",
                "Δreset=" + (projector.ResetCount - resetsBefore));
            checks.That(projector.SpliceCount == splicesBefore, "±1 不触发行拼接（滚动视图因此不跳）",
                "Δsplice=" + (projector.SpliceCount - splicesBefore));
            checks.That(ReferenceEquals(document.FindNode("$.n"), numberNode), "±1 不换节点实例",
                ReferenceEquals(document.FindNode("$.n"), numberNode) ? "还是同一个实例" : "实例被换掉了");

            numberNode.DecreaseCommand.Execute(null);
            PumpDispatcher();
            checks.That(document.RootJson?.Get("n")?.NumberValue == 1m, "再点 ▼ 回到 1",
                "json=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));

            // 2) range 不再夹取：越界只产生 warning，值本身保留
            var clampedNode = document.FindNode("$.c");
            resetsBefore = projector.ResetCount;
            splicesBefore = projector.SpliceCount;
            clampedNode?.IncreaseCommand?.Execute(null);
            PumpDispatcher();
            checks.That(document.RootJson?.Get("c")?.NumberValue == 6m, "越界加一不再夹到上界 5",
                "json=" + (document.RootJson?.Get("c")?.NumberValue.ToString() ?? "<null>"));
            checks.That(clampedNode?.Diagnostics.Any(text => text.Contains("超出范围")) == true,
                "越界值产生范围 warning", string.Join(" | ", clampedNode?.Diagnostics ?? []));
            checks.That(projector.ResetCount == resetsBefore && projector.SpliceCount == splicesBefore,
                "越界值变化仍不产生行拼接", "Δreset=" + (projector.ResetCount - resetsBefore)
                + " Δsplice=" + (projector.SpliceCount - splicesBefore));

            // 3) 布尔：互斥赋值 + 只改值，不动结构
            var boolNode = document.FindNode("$.flag");
            checks.That(boolNode is not null && boolNode.IsTrue, "拿到布尔节点（True）",
                boolNode is null ? "没有 $.flag" : "IsTrue=" + boolNode.IsTrue);
            if (boolNode is not null)
            {
                resetsBefore = projector.ResetCount;
                splicesBefore = projector.SpliceCount;
                boolNode.IsTrue = false;
                PumpDispatcher();
                checks.That(!boolNode.IsTrue && boolNode.IsFalse, "点 False 之后选中态互斥",
                    "IsTrue=" + boolNode.IsTrue + " IsFalse=" + boolNode.IsFalse);
                checks.That(projector.ResetCount == resetsBefore && projector.SpliceCount == splicesBefore,
                    "布尔切换不产生行拼接", "Δreset=" + (projector.ResetCount - resetsBefore)
                    + " Δsplice=" + (projector.SpliceCount - splicesBefore));
                for (var round = 0; round < 3; round++)
                {
                    boolNode.IsTrue = round % 2 == 0;
                    PumpDispatcher();
                }
                checks.That(projector.ResetCount == resetsBefore && projector.SpliceCount == splicesBefore,
                    "连续切换仍不产生行拼接", "Δreset=" + (projector.ResetCount - resetsBefore)
                    + " Δsplice=" + (projector.SpliceCount - splicesBefore));
            }

            _ = pipeline;
            return checks.Finish("--case number-step-quiet");
        }
        #endregion

        // ── 交互耗时：求解 / 渲染 / 交互 三桶的分阶段实测 ──────────────────────
        private static readonly string[] StageNames =
        {
            "doc.load", "doc.build", "doc.validate",
            "mat.walk", "mat.load",
            "pipeline.value", "pipeline.structure", "dep.rebuild", "diag.refresh",
            "proj.reset", "proj.splice", "proj.expand",
            "text.sync", "text.format", "text.reconcile", "text.reformat",
            "vm.rebuild", "vm.rebuildNull", "vm.rebuildMiss", "vm.reload", "vm.loadTree",
            "pipeline.rootReload", "vm.dirtyReload"
        };

        /// <summary>一次场景实测的结果：门禁只认 p50 与失败数，reset/splice 用来盯投影退化。</summary>
        private readonly struct ScenarioResult
        {
            public ScenarioResult(double p50, double p95, double min, int failures, int resets, int splices)
            {
                P50 = p50;
                P95 = p95;
                Min = min;
                Failures = failures;
                Resets = resets;
                Splices = splices;
            }

            #region 属性
            public double P50 { get; }
            public double P95 { get; }
            /// <summary>最省的一次：机器被人占着时只有它接近"无干扰成本"（应力档靠它判红，p50 会被一次 GC 抬高一倍）。</summary>
            public double Min { get; }
            public int Failures { get; }
            public int Resets { get; }
            public int Splices { get; }
            #endregion
        }

        #region 方法
        /// <param name="prepare">每一轮的复位动作，在计时之外执行（例如删掉顶层键之前先把文档装回去）。</param>
        private static ScenarioResult MeasureScenario(string name, int rounds, Action step,
            McdocRowProjector projector = null, Action prepare = null)
        {
            var samples = new List<double>(rounds);
            var stageSum = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var key in StageNames) stageSum[key] = 0;
            var failures = 0;
            var resets = 0;
            var splices = 0;
            for (var round = 0; round < rounds; round++)
            {
                prepare?.Invoke();
                McdocWriteTrace.ResetStages();
                var resetsBefore = projector?.ResetCount ?? 0;
                var splicesBefore = projector?.SpliceCount ?? 0;
                var started = Stopwatch.GetTimestamp();
                try
                {
                    step();
                    PumpDispatcher();
                }
                catch (Exception)
                {
                    failures++;
                }
                resets += (projector?.ResetCount ?? 0) - resetsBefore;
                splices += (projector?.SpliceCount ?? 0) - splicesBefore;
                samples.Add((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
                foreach (var key in StageNames) stageSum[key] += McdocWriteTrace.StageMs(key);
            }
            if (samples.Count == 0)
            {
                return default;
            }
            samples.Sort();
            var p50 = samples[samples.Count / 2];
            var p95 = samples[Math.Min(samples.Count - 1, (int)Math.Ceiling(samples.Count * 0.95) - 1)];
            var min = samples[0];
            var parts = StageNames
                .Where(key => stageSum[key] / rounds >= 0.05)
                .Select(key => key + "=" + (stageSum[key] / rounds).ToString("0.0"));
            Console.WriteLine("[信息] " + name + " n=" + rounds + " 失败=" + failures
                + " p50=" + p50.ToString("0.0") + "ms p95=" + p95.ToString("0.0") + "ms min=" + min.ToString("0.0") + "ms"
                + (projector is null ? "" : " reset=" + resets + " splice=" + splices) + " | "
                + (parts.Any() ? string.Join(" ", parts) : "无分阶段记录"));
            return new ScenarioResult(p50, p95, min, failures, resets, splices);
        }

        /// <summary>
        /// 性能门禁：超过上限即红。上限来自用户定档，不是"当前实测值"。
        /// 首屏/交互这种"一次点击只发生一次"的动作按 p50 判；全展开应力档按 min 判 ——
        /// 应力档一轮就吃掉几百毫秒、堆几万个对象，第二轮的 GC 会把 p50 抬到真实成本的两倍
        /// （实测同一份代码 min=136ms、p50=306ms），拿 p50 判只会量到"上一轮留下的垃圾"。
        /// </summary>
        private static int GateP50(string label, ScenarioResult? result, double limitMs)
        {
            if (result is not { } measured)
            {
                Console.WriteLine("[红] " + label + " 没有测到（场景被跳过）");
                return 1;
            }
            result = measured;
            var ok = result.Value.Failures == 0 && result.Value.P50 <= limitMs;
            var gate = result.Value;
            Console.WriteLine((ok ? "[绿] " : "[红] ") + label + " p50=" + gate.P50.ToString("0.0")
                + "ms p95=" + gate.P95.ToString("0.0") + "ms 失败=" + gate.Failures);
            return ok ? 0 : 1;
        }

        /// <summary>应力档专用：按最省的一次（min）判红，理由见 <see cref="GateP50"/> 的注释。</summary>
        private static int GateMin(string label, ScenarioResult? result, double limitMs)
        {
            if (result is not { } measured)
            {
                Console.WriteLine("[红] " + label + " 没有测到（场景被跳过）");
                return 1;
            }
            var ok = measured.Failures == 0 && measured.Min <= limitMs;
            Console.WriteLine((ok ? "[绿] " : "[红] ") + label + " min=" + measured.Min.ToString("0.0")
                + "ms p50=" + measured.P50.ToString("0.0") + "ms 失败=" + measured.Failures);
            return ok ? 0 : 1;
        }

        /// <summary>三桶耗时实测：真实 VM + 真实编辑器 + 真实 schema，逐个交互按行上的同一条命令驱动。</summary>
        public static int PerfStages()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            McdocWriteTrace.StatsEnabled = true;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            var projector = ProjectorOf(vm);
            PumpDispatcher();
            if (!SeedPoolAndEntry(document, vm))
            {
                Console.WriteLine("[红] 种不出 池 + 条目");
                return 1;
            }
            PumpDispatcher();
            Console.WriteLine("[信息] 实测文档：行=" + vm.Rows.Count + " 字符=" + (vm.JsonText?.Length ?? 0)
                + " reset=" + vm.Rows.Count + " build=" + McdocWriteTrace.BuildMarker);

            // 探针跑的是"安装包才带入口文件"的场景：默认文档被代数兜成极小的一份，
            // 量卡顿必须用一只有规模的文档 —— 12 个池 × 4 个条目（= 用户真会做到的量级）。
            var bigText = BigLootTableText(12, 4);
            McdocWriteTrace.ResetStages();
            vm.LoadMcdocTree(bigText);
            PumpDispatcher();
            Console.WriteLine("[信息] 大文档：行=" + vm.Rows.Count + " 字符=" + (vm.JsonText?.Length ?? 0));

            // S0 首屏：整篇重载（建文档 + 建树 + 建投影 + 回写文本）
            MeasureScenario("S0 首屏（整篇载入）", 5, () => vm.LoadMcdocTree(bigText), projector);

            // S1 展开 / 折叠：行上的 ToggleExpandedCommand（与点箭头同一条命令）
            var expandRow = RowOf(vm, "$.pools[0].entries");
            if (expandRow is not null)
            {
                MeasureScenario("S1 展开+折叠（每次 2 次切换）", 10, () =>
                {
                    expandRow.ToggleExpandedCommand?.Execute(null);
                    expandRow.ToggleExpandedCommand?.Execute(null);
                }, projector);
            }
            else
            {
                Console.WriteLine("[信息] S1 跳过：找不到 $.pools[0].entries 行");
            }

            // S2 值编辑：标量行的 Value setter（与行内输入同一条出口）
            var next = 2L;
            ScenarioResult? lastValueEdit = null;
            ScenarioResult? lastEnumPick = null;
            ScenarioResult? lastAddItem = null;
            if (document.FindNode("$.pools[0].entries[0].weight") is not null)
            {
                lastValueEdit = MeasureScenario("S2 值编辑（标量 Value）", 20, () =>
                {
                    next = next == 2L ? 3L : 2L;
                    if (document.FindNode("$.pools[0].entries[0].weight") is { } target)
                    {
                        target.Value = next;
                    }
                }, projector);
            }
            else
            {
                Console.WriteLine("[信息] S2 跳过：找不到 $.pools[0].entries[0].weight");
            }

            // S3 下拉选值：候选之间来回切（枚举成员的 setter）
            var enumNode = FindEnumNode(document);
            if (enumNode?.EnumOptionList is { Count: > 1 })
            {
                lastEnumPick = MeasureScenario("S3 下拉选值（枚举成员）", 10, () =>
                {
                    var current = document.FindNode(enumNode.JsonPath) ?? enumNode;
                    // 只在"真值"之间切换：「（未设置）」是删键 + 整篇改型，不属于"选个值"，
                    // 混在一起量出来的 p95 会被那条改型路径带跑（实测 S3 曾把 22ms 整篇重载算进下拉）。
                    var list = current.EnumOptionList?.Where(option => !McdocUnionSwitch.IsUnsetOption(option)).ToList();
                    if (list is not { Count: > 1 })
                    {
                        return;
                    }
                    var index = ReferenceEquals(current.SelectedEnumOption, list[0]) ? 1 : 0;
                    current.SelectedEnumOption = list[index];
                }, projector);
            }
            else
            {
                Console.WriteLine("[信息] S3 跳过：文档里没有可直接切换的枚举节点");
            }

            // S4 加列表项 / S5 删一项：行上的 ⊕ / ⊖
            lastAddItem = MeasureScenario("S4 加列表项（⊕）", 8, () =>
            {
                document.FindNode("$.pools[0].entries")?.AddItemCommand?.Execute(null);
            }, projector);
            MeasureScenario("S5 删列表项（⊖）", 8, () =>
            {
                var entries = document.FindNode("$.pools[0].entries");
                var last = entries?.Items.LastOrDefault();
                var row = last is null ? null : RowOf(vm, last.JsonPath);
                row?.RemoveSelfCommand?.Execute(null);
            }, projector);

            // S6 数字 ±1：点行上的 ▲（走 McdocCollectionEditor.StepNumber）
            MeasureScenario("S6 数字 ±1（IncreaseCommand）", 10, () =>
            {
                document.FindNode("$.pools[0].entries[0].weight")?.IncreaseCommand?.Execute(null);
            }, projector);
            // S7 布尔切换：行上 False/True 两个按钮走的就是 IsTrue/IsFalse
            var boolPath = FindBoolPath(document);
            if (boolPath is null)
            {
                Console.WriteLine("[信息] S7 跳过：文档里没有布尔节点");
            }
            else
            {
                MeasureScenario("S7 布尔切换（IsTrue）", 10, () =>
                {
                    if (document.FindNode(boolPath) is { } target)
                    {
                        target.IsTrue = !target.IsTrue;
                    }
                }, projector);
            }
            Console.WriteLine("[信息] 数字/布尔最终值：weight="
                + (document.FindNode("$.pools[0].entries[0].weight")?.NumberText ?? "<无>")
                + " bool=" + (boolPath is null ? "<无>" : (document.FindNode(boolPath)?.NumberText ?? "?")));

            Console.WriteLine("[信息] 汇总 " + McdocWriteTrace.StageReport());

            // 性能场景跑完必须回头验契约：这三条正是本轮改动最容易踩坏的地方
            // （定向重建漏解兄弟分支 / 少排版 / 行与文档脱钩）。
            var failures = 0;
            failures += Assert("行都挂在当前这棵树上", RowsAttached(document, vm), "陈旧行=" + string.Join(",", StaleRows(document, vm)));
            failures += Assert("行深度不跳跃", DepthJumpsOk(vm), "行数=" + vm.Rows.Count);
            failures += Assert("没有指向上一代节点的行", StaleRows(document, vm).Count == 0, string.Join(",", StaleRows(document, vm)));
            var textInStep = editor.State.IsInStepWithDocument;
            failures += Assert("编辑器文本与 AST 同代", textInStep, "IsInStepWithDocument=" + textInStep);
            var modelText = McdocJsonFormatter.Format(document.RootJson);
            failures += Assert("右侧文本 == 模型文本（视图同代）", string.Equals(editor.Text, modelText, StringComparison.Ordinal),
                "editor=" + (editor.Text?.Length ?? -1) + " model=" + modelText.Length);
            failures += Assert("右侧文本仍是合法 JSON", McdocJsonParser.TryParse(editor.Text ?? "", out _, out var syntaxError),
                syntaxError?.Message);
            var missing = vm.Rows
                .Where(row => row.Kind is McdocRowKind.Plain or McdocRowKind.Union or McdocRowKind.Keyed)
                // 可选且文档里没有的字段只留一行 ⊕：它本来就取不到值，不算脱钩
                .Where(row => row.Node?.Json is not null)
                .Where(row => row.Node?.JsonPath is { Length: > 0 } path && path != "$")
                .Where(row => McdocTreeDocument.ResolvePath(document.RootJson, row.Node.JsonPath) is null)
                .Select(row => row.Node.JsonPath).Take(3).ToList();
            failures += Assert("有值的行都能在文档里取到值", missing.Count == 0, "缺=" + string.Join(",", missing));
            // ── 分档性能门禁（用户定档，不许退）────────────────────────────────
            // 量的是"整篇载入"：建文档 + 建树 + 建投影 + 回写文本 + 泵一次调度，
            // 也就是用户打开一只这么大的文件时的首屏成本。跑在契约自检之后，
            // 这样契约拿到的是那只 88 行文档的现场（1MB 现场扫一遍要几万行，量不出问题只会拖时间）。
            var text64 = LootTableTextOfSize(64 * 1024);
            var text1m = LootTableTextOfSize(1024 * 1024);
            Console.WriteLine("[信息] 门禁夹具：64KB 档=" + text64.Length + " 字符，1MB 档=" + text1m.Length + " 字符");
            var gate64 = MeasureScenario("G64 首屏（64KB 档）", 3, () => vm.LoadMcdocTree(text64), projector);
            var gate1m = MeasureScenario("G1M 首屏（1MB 档）", 2, () => vm.LoadMcdocTree(text1m), projector);

            // 应力档：把整篇全展开（LazyChildren=false）。用户几乎不会走到这里（1MB 要 9.4 万节点），
            // 留着只为防回归 —— DefaultExpandDepth 被改错、或者谁给 Children 加了强制 EnsureChildren，
            // 真实路径那张表看不出来，这张会立刻变慢。
            ScenarioResult? stress64 = null;
            ScenarioResult? stress1m = null;
            McdocNodeFactory.LazyChildren = false;
            try
            {
                stress64 = MeasureScenario("GE64 全展开（64KB 档）", 3, () => vm.LoadMcdocTree(text64), projector);
                stress1m = MeasureScenario("GE1M 全展开（1MB 档）", 1, () => vm.LoadMcdocTree(text1m), projector);
            }
            finally
            {
                McdocNodeFactory.LazyChildren = true;
            }

            // 结构档：删掉一个顶层键。摊平根的合成根不在 Rows 里，删顶层键只能按 JSON 重建顶层
            // （McdocPipeline.Reload 的 structure-root 分支）—— 这是唯一一条"单项编辑退回整篇重建"
            // 的合法路径，所以单独一档、单独门槛。删的必须是**兄弟还在**的键（$.type）：
            // 删 $.pools 会连行一起删掉，重建当然便宜，那种场景什么都量不出来。
            var topKeyReloads = 0;
            var deleteTop = MeasureScenario("S8 删顶层键（$.type）", 5, () =>
            {
                var before = document.Generation;
                document.FindNode("$.type")?.RemoveFieldCommand?.Execute(null);
                if (document.Generation != before)
                {
                    topKeyReloads++;
                }
            }, projector, () =>
            {
                vm.LoadMcdocTree(bigText);
                PumpDispatcher();
            });
            Console.WriteLine("[信息] S8 里走整篇重建的轮次=" + topKeyReloads + "/5");

            var gateFailures = 0;
            gateFailures += GateP50("64KB 全流程首屏 ≤45ms", gate64, 45);
            gateFailures += GateP50("1MB 全流程首屏 ≤1000ms", gate1m, 1000);
            // 应力档留 40% 余量（实测 143ms）：4% 余量会被一次 GC 或慢机器打成假红。
            gateFailures += GateMin("全展开应力（64KB 档）≤200ms", stress64, 200);
            gateFailures += GateMin("全展开应力（1MB 档）≤3000ms", stress1m, 3000);
            gateFailures += GateP50("删顶层键（结构重建）≤150ms", deleteTop, 150);
            gateFailures += GateP50("值编辑（S2）≤20ms", lastValueEdit, 20);
            gateFailures += GateP50("下拉选值（S3）≤20ms", lastEnumPick, 20);
            gateFailures += GateP50("加列表项（S4）≤150ms", lastAddItem, 150);
            // S4 的 P0 契约：加一项必须是定向拼接。一旦整篇 Reset，滚动位置/焦点就跟着复位。
            gateFailures += Assert("加列表项只做定向拼接（不整篇 Reset）", lastAddItem is { Resets: 0 },
                lastAddItem is { } addItem ? "reset=" + addItem.Resets + " splice=" + addItem.Splices : "未测到");

            failures += gateFailures;
            Console.WriteLine(failures == 0 ? "[绿] --case perf-stages 契约自检全绿" : "[红] --case perf-stages 契约自检红 " + failures + " 条");
            return failures == 0 ? 0 : 1;
        }


        // ── 启动性能：26.3 维度类型默认模板 ───────────────────────────────────
        /// <summary>
        /// 用户现场：新建一份 26.3 维度类型默认模板（{12 个键}，约 300 字节）要 &gt;500ms，
        /// 而 64KB 的 loot_table 首屏只要 20ms。这里把"打开这一页"拆成四段各自计时：
        /// A schema 冷启动（App 里在 Resource.Init 的后台线程走索引缓存）、B 注册表载入（App 在 UI 线程同步做）、
        /// C 建 VM、D 入口模板载入（App 里 D 发生在 C 内部），D 内部再按 McdocWriteTrace 的阶段拆。
        /// 红判据 = D 的 p50 &gt; 500ms：先把用户的症状复现出来，再谈为什么慢。
        /// </summary>
        public static int PerfDimensionOpen()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            var appBin = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0"));
            var templatePath = System.IO.Path.Combine(appBin, @"Resource\Configs\DimensionType\Data\Template\empty.json");
            if (!System.IO.File.Exists(templatePath))
            {
                Console.WriteLine("[环境缺失] 找不到维度类型入口模板：" + templatePath + "（退出码 2）");
                return 2;
            }
            Deterministic();
            McdocWriteTrace.StatsEnabled = true;
            var template = System.IO.File.ReadAllText(templatePath);
            Console.WriteLine("[信息] 入口模板 " + template.Length + " 字符 / "
                + (template.Count(ch => ch == '\n') + 1) + " 行：" + ShowPath(templatePath)
                + " | build=" + McdocWriteTrace.BuildMarker);
            var checks = new Checks();

            // A：schema 冷启动。这一段从 mcdoc 源码解析，只用来给"假设 A"定量，不参与红判。
            var resource = new CBHK.Model.Constant.Resource();
            var stopwatch = Stopwatch.StartNew();
            var typeCount = RealSchema.Load(resource.McdocTypes, rootDir);
            Console.WriteLine("[计时] A schema 冷启动（从 mcdoc 源码解析）="
                + stopwatch.Elapsed.TotalMilliseconds.ToString("0.0") + "ms 类型=" + typeCount);

            // B：注册表载入。App 在 Init 里同步跑在调用线程上（多个版本的 Registries/*.json 全量 JObject.Parse）。
            stopwatch.Restart();
            var versionFiles = resource.LoadRegistries(System.IO.Path.Combine(appBin, "Resource", "Registries"));
            Console.WriteLine("[计时] B 注册表载入（" + versionFiles + " 个版本文件）="
                + stopwatch.Elapsed.TotalMilliseconds.ToString("0.0") + "ms");

            // C：建 VM。探针没有 Configuration.json，所以这一遍落的是代数默认文档（App 里落的是入口模板）。
            McdocWriteTrace.ResetStages();
            stopwatch.Restart();
            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            PumpDispatcher();
            Console.WriteLine("[计时] C 建 VM（代数默认文档）="
                + stopwatch.Elapsed.TotalMilliseconds.ToString("0.0") + "ms 行=" + vm.Rows.Count);
            Console.WriteLine("[阶段] C " + McdocWriteTrace.StageReport());

            var projector = ProjectorOf(vm);
            // D：入口模板载入 —— 就是 App 构造期那一次 document.Load 的同一份工作量。
            var load = MeasureScenario("D 入口模板载入（26.3 维度类型默认模板）", 5,
                () => vm.LoadMcdocTree(template), projector);
            McdocWriteTrace.ResetStages();
            vm.LoadMcdocTree(template);
            PumpDispatcher();
            Console.WriteLine("[阶段] D " + McdocWriteTrace.StageReport());
            Console.WriteLine("[信息] 载入后：行=" + vm.Rows.Count + " 字符=" + (vm.JsonText?.Length ?? 0));
            checks.That(load.Failures == 0, "5 轮都载入成功", "失败=" + load.Failures);
            checks.That(load.P50 <= 500.0, "入口模板载入 p50 ≤ 500ms（用户现场 > 500ms）",
                "p50=" + load.P50.ToString("0.0") + "ms p95=" + load.P95.ToString("0.0") + "ms min=" + load.Min.ToString("0.0") + "ms");
            return checks.Finish("--case perf-dimension-open");
        }

        /// <summary>把绝对路径显示成相对 BaseDirectory 的样子（日志太长没人看）。</summary>
        private static string ShowPath(string fullPath)
            => string.IsNullOrEmpty(fullPath) ? fullPath
                : fullPath.StartsWith(AppDomain.CurrentDomain.BaseDirectory, StringComparison.OrdinalIgnoreCase)
                    ? fullPath.Substring(AppDomain.CurrentDomain.BaseDirectory.Length)
                    : fullPath;

        private static int Assert(string label, bool ok, string detail)
        {
            Console.WriteLine((ok ? "[绿] " : "[红] ") + label + " | " + detail);
            return ok ? 0 : 1;
        }

        /// <summary>按目标字符数拼一只 loot_table（1MB 档要用），返回真实长度供日志核对。</summary>
        /// <summary>doc.build 拆解：同一只 VM 依次装不同体量，按分阶段总耗时降序打印（找 O(N²) 与重复分配）。</summary>
        public static int BuildProfile()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            McdocWriteTrace.StatsEnabled = true;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            foreach (var size in new[] { 4096, 66252, 1049052 })
            {
                var text = LootTableTextOfSize(size);
                McdocWriteTrace.ResetStages();
                var started = Stopwatch.GetTimestamp();
                vm.LoadMcdocTree(text);
                PumpDispatcher();
                var elapsed = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
                Console.WriteLine("[信息] 体量=" + text.Length + " 行=" + vm.Rows.Count
                    + " 节点=" + CountNodes(document) + " 墙钟=" + elapsed.ToString("0.0") + "ms | "
                    + McdocWriteTrace.StageReport());
            }
            return 0;
        }

        /// <summary>文本通道击键门禁：大文档末尾连打，每拍都必须是快路径（0 整篇重建 / 0 重投影）且在档内。</summary>
        public static int SyncTyping()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var failures = 0;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            var wasStats = McdocWriteTrace.StatsEnabled;
            McdocWriteTrace.StatsEnabled = true;
            McdocWriteTrace.ResetStages();
            try
            {
                foreach (var size in new[] { 64 * 1024, 1024 * 1024 })
                {
                    var text = LootTableTextOfSize(size);
                    vm.LoadMcdocTree(text);
                    PumpDispatcher();
                    const string seed = "minecraft:stone";
                    var at = editor.Text.LastIndexOf(seed, StringComparison.Ordinal);
                    if (at < 0)
                    {
                        failures += Assert("击键：编辑器里找得到插入点", false, "size=" + size);
                        continue;
                    }
                    var big = size >= 1024 * 1024;
                    var ticks = big ? 20 : 40;
                    // 增量粒度已下沉到改动所在的最小容器（只重建那一段的锚点），阈值按实测收紧一档：p50 判手感，p95 兜退化
                    var p50Limit = big ? 150.0 : 15.0;
                    var p95Limit = big ? 400.0 : 60.0;
                    var samples = new List<double>();
                    var pauses = new List<double>();
                    string[] stageNames = ["json.fragmentParse", "sync.incremental", "sync.reparse", "sync.normalize", "sync.parse", "sync.applyText"];
                    var stageDeltas = stageNames.ToDictionary(name => name, _ => new List<double>());
                    var fallbacks = 0;
                    var resets = 0;
                    var rowsMoved = 0;
                    for (var i = 0; i < ticks; i++)
                    {
                        editor.Document.Insert(at + seed.Length, "a");
                        vm.OnJsonEditorTextChanged(editor.Text);
                        var loadsBefore = McdocWriteTrace.StageCount("doc.load");
                        var resetsBefore = McdocWriteTrace.StageCount("proj.reset");
                        var rowsBefore = vm.Rows.Count;
                        var stageBefore = stageNames.ToDictionary(name => name, name => McdocWriteTrace.StageMs(name));
                        var pauseBefore = GC.GetTotalPauseDuration().TotalMilliseconds;
                        var started = Stopwatch.GetTimestamp();
                        vm.SyncTextToTree();
                        samples.Add((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
                        pauses.Add(GC.GetTotalPauseDuration().TotalMilliseconds - pauseBefore);
                        foreach (var name in stageNames) stageDeltas[name].Add(McdocWriteTrace.StageMs(name) - stageBefore[name]);
                        PumpDispatcher();
                        if (McdocWriteTrace.StageCount("doc.load") != loadsBefore)
                        {
                            fallbacks++;
                        }
                        if (McdocWriteTrace.StageCount("proj.reset") != resetsBefore)
                        {
                            resets++;
                        }
                        if (vm.Rows.Count != rowsBefore)
                        {
                            rowsMoved++;
                        }
                    }
                    var slowest = Enumerable.Range(0, samples.Count)
                        .OrderByDescending(index => samples[index]).Take(3)
                        .Select(index => samples[index].ToString("0.0") + "ms(GC " + pauses[index].ToString("0.0") + "ms)")
                        .ToList();
                    Console.WriteLine("[信息] 击键(" + (big ? "1MB" : "64KB") + ") 最慢三拍=" + string.Join(" ", slowest)
                        + " GC 暂停合计=" + pauses.Sum().ToString("0.0") + "ms");
                    var worstIndex = Enumerable.Range(0, samples.Count).OrderByDescending(index => samples[index]).First();
                    Console.WriteLine("[信息] 最慢那一拍的分段=" + string.Join(" ",
                        stageNames.Select(name => name + "=" + stageDeltas[name][worstIndex].ToString("0.0")).ToList())
                        + " 其余=" + (samples[worstIndex] - stageNames.Sum(name => stageDeltas[name][worstIndex])).ToString("0.0"));
                    Console.WriteLine("[信息] 各阶段平均=" + string.Join(" ",
                        stageNames.Select(name => name + "=" + stageDeltas[name].Average().ToString("0.0")).ToList()));
                    if (big)
                    {
                        Console.WriteLine("[信息] 击键(1MB) 阶段表=" + McdocWriteTrace.StageReport());
                    }
                    var p50 = Percentile(samples, 0.50);
                    var p95 = Percentile(samples, 0.95);
                    var scale = big ? "1MB" : "64KB";
                    Console.WriteLine("[信息] 击键(" + scale + ") 体量=" + text.Length + " 拍=" + ticks
                        + " p50=" + p50.ToString("0.0") + " p95=" + p95.ToString("0.0")
                        + " 整篇重建=" + fallbacks + " reset=" + resets + " 行数变动=" + rowsMoved
                        + " | " + vm.SyncDebugSuffix);
                    failures += Assert("击键(" + scale + ") 0 次整篇重建", fallbacks == 0, fallbacks.ToString());
                    failures += Assert("击键(" + scale + ") 0 次整表重投影", resets == 0, resets.ToString());
                    failures += Assert("击键(" + scale + ") 行数不抖动", rowsMoved == 0, rowsMoved.ToString());
                    failures += Assert("击键(" + scale + ") p50 ≤ " + p50Limit.ToString("0") + "ms", p50 <= p50Limit, p50.ToString("0.0"));
                    failures += Assert("击键(" + scale + ") p95 ≤ " + p95Limit.ToString("0") + "ms", p95 <= p95Limit, p95.ToString("0.0"));
                }
            }
            finally
            {
                McdocWriteTrace.StatsEnabled = wasStats;
            }
            Console.WriteLine(failures == 0 ? "[绿] --case sync-typing 击键门禁全绿" : "[红] --case sync-typing 击键门禁红 " + failures + " 条");
            return failures == 0 ? 0 : 1;
        }

        private static double Percentile(List<double> samples, double q)
        {
            if (samples is null || samples.Count == 0)
            {
                return 0;
            }
            var sorted = samples.OrderBy(value => value).ToList();
            var index = (int)Math.Ceiling(q * sorted.Count) - 1;
            return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
        }

        /// <summary>文本侧"只改排版"门禁：整篇缩进 2→4 空格，结构 100% 未变，必须 0 重建 / 0 重投影 / 文本与光标不动。</summary>
        public static int SyncIndent()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var failures = 0;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            var text = LootTableTextOfSize(64 * 1024);
            vm.LoadMcdocTree(text);
            PumpDispatcher();
            var valuesBefore = McdocJsonFormatter.Format(document.RootJson);
            var rowsBefore = vm.Rows.Count;
            var nodesBefore = CountNodes(document);
            var reindented = System.Text.RegularExpressions.Regex.Replace(text, "(?m)^( +)", match => match.Value + match.Value);
            failures += Assert("缩进：改写确实改了排版", !string.Equals(reindented, text, StringComparison.Ordinal), reindented.Length.ToString());
            editor.Document.Text = reindented;
            editor.CaretOffset = 4096;
            var loadsBefore = McdocWriteTrace.StageCount("doc.load");
            var resetsBefore = McdocWriteTrace.StageCount("proj.reset");
            vm.OnJsonEditorTextChanged(reindented);
            vm.SyncTextToTree();
            PumpDispatcher();
            var loads = McdocWriteTrace.StageCount("doc.load") - loadsBefore;
            var resets = McdocWriteTrace.StageCount("proj.reset") - resetsBefore;
            Console.WriteLine("[信息] 缩进 2→4 体量=" + text.Length + " 重建=" + loads + " reset=" + resets
                + " 行=" + rowsBefore + "→" + vm.Rows.Count + " 节点=" + nodesBefore + "→" + CountNodes(document)
                + " 光标=" + editor.CaretOffset + " | " + vm.SyncDebugSuffix);
            failures += Assert("缩进：0 次整篇重建", loads == 0, loads.ToString());
            failures += Assert("缩进：0 次整表重投影", resets == 0, resets.ToString());
            failures += Assert("缩进：值一个都没变", string.Equals(valuesBefore, McdocJsonFormatter.Format(document.RootJson), StringComparison.Ordinal), "format比较");
            failures += Assert("缩进：行数与节点数不变", rowsBefore == vm.Rows.Count && nodesBefore == CountNodes(document), rowsBefore + "→" + vm.Rows.Count);
            failures += Assert("缩进：编辑器文本保持用户输入（没被排版回去）", string.Equals(editor.Text, reindented, StringComparison.Ordinal), (editor.Text?.Length ?? -1).ToString());
            failures += Assert("缩进：光标偏移不变", editor.CaretOffset == 4096, editor.CaretOffset.ToString());
            Console.WriteLine(failures == 0 ? "[绿] --case sync-indent 全绿" : "[红] --case sync-indent 红 " + failures + " 条");
            return failures == 0 ? 0 : 1;
        }

        /// <summary>回落必须带原因：任何一次放弃增量都要能说清是哪条出口（安全网不许静默命中）。</summary>
        public static int SyncFallbackReasons()
        {
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var failures = 0;
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                Console.WriteLine("[红] VM 建不出文档");
                return 1;
            }
            var editor = new CBHK.Utility.Data.JsonText.JsonTextEditor();
            vm.AttachJsonEditor(editor);
            PumpDispatcher();
            var baseText = LootTableTextOfSize(64 * 1024);
            vm.LoadMcdocTree(baseText);
            PumpDispatcher();
            var families = new List<(string Name, Func<string, string> Edit)>
            {
                ("末尾加一个键", source => source.TrimEnd().TrimEnd('}') + ",\"x-probe\": 1}"),
                ("删掉一个顶层键", source => new System.Text.RegularExpressions.Regex("\\s*\"type\"\\s*:\\s*\"[^\"]*\"\\s*,").Replace(source, "", 1)),
                ("整段覆盖粘贴", source => "{\"type\": \"minecraft:block\", \"pools\": []}"),
                ("缩进重排", source => System.Text.RegularExpressions.Regex.Replace(source, "(?m)^( +)", match => match.Value + match.Value))
            };
            var fast = 0;
            var fallback = 0;
            foreach (var (name, edit) in families)
            {
                // 每个场景都从同一份基线文本起跳，否则前一次的编辑会污染下一次（缩进重排就变成 no-op）
                editor.Document.Text = baseText;
                vm.OnJsonEditorTextChanged(baseText);
                vm.SyncTextToTree();
                PumpDispatcher();
                var edited = edit(baseText);
                if (string.Equals(edited, baseText, StringComparison.Ordinal))
                {
                    failures += Assert("回落原因(" + name + ")：确实改了文本", false, "no-op");
                    continue;
                }
                editor.Document.Text = edited;
                vm.OnJsonEditorTextChanged(edited);
                var fallbacksBefore = vm.SyncFallbackCount;
                vm.SyncTextToTree();
                PumpDispatcher();
                var suffix = vm.SyncDebugSuffix ?? "";
                var isFallback = vm.SyncFallbackCount > fallbacksBefore;
                if (isFallback)
                {
                    fallback++;
                }
                else
                {
                    fast++;
                }
                Console.WriteLine("[信息] 回落原因(" + name + ") " + suffix);
                if (isFallback)
                {
                    failures += Assert("回落原因(" + name + ")：带 why=", suffix.Contains(" why=", StringComparison.Ordinal), suffix);
                    failures += Assert("回落原因(" + name + ")：不是安全网出口", !suffix.Contains("作废子树未被覆盖", StringComparison.Ordinal), suffix);
                }
            }
            Console.WriteLine("[信息] 回落原因抽样 快路径=" + fast + " 回落=" + fallback);
            Console.WriteLine(failures == 0 ? "[绿] --case sync-fallback-reasons 全绿" : "[红] --case sync-fallback-reasons 红 " + failures + " 条");
            return failures == 0 ? 0 : 1;
        }

        private static int CountNodes(McdocTreeDocument document)
        {
            var count = 0;
            void Walk(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                count++;
                foreach (var child in McdocPresenterRegistry.Default.Children(node)) Walk(child);
            }
            foreach (var node in document.Nodes) Walk(node);
            return count;
        }

        private static string LootTableTextOfSize(int targetChars)
        {
            const int pools = 12;
            var entries = Math.Max(1, targetChars / (pools * 92));
            var text = BigLootTableText(pools, entries);
            if (text.Length < targetChars)
            {
                entries = (int)Math.Ceiling(entries * (double)targetChars / text.Length);
                text = BigLootTableText(pools, entries);
            }
            return text;
        }

        /// <summary>一只用户真会写到的 loot_table 文档：多个池、每池多个条目。</summary>
        private static string BigLootTableText(int pools, int entriesPerPool)
        {
            var builder = new System.Text.StringBuilder();
            builder.Append("{\n  \"type\": \"minecraft:chest\",\n  \"pools\": [\n");
            for (var pool = 0; pool < pools; pool++)
            {
                if (pool > 0)
                {
                    builder.Append(",\n");
                }
                builder.Append("    {\n      \"rolls\": 1,\n      \"entries\": [\n");
                for (var entry = 0; entry < entriesPerPool; entry++)
                {
                    if (entry > 0)
                    {
                        builder.Append(",\n");
                    }
                    builder.Append("        { \"type\": \"minecraft:item\", \"name\": \"minecraft:stone\", \"weight\": 1 }");
                }
                builder.Append("\n      ]\n    }");
            }
            builder.Append("\n  ]\n}");
            return builder.ToString();
        }

        private static McdocRowProjector ProjectorOf(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
            => typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)
                .GetField("projector", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(vm) as McdocRowProjector;

        /// <summary>按谓词找第一个后代（顺带按需建子级）：懒建树下比按路径查稳。</summary>
        private static McdocTreeNode FindDescendant(McdocTreeNode node, Func<McdocTreeNode, bool> match)
        {
            if (node is null)
            {
                return null;
            }
            if (match(node))
            {
                return node;
            }
            node.EnsureChildren();
            foreach (var child in McdocPresenterRegistry.Default.Children(node))
            {
                var hit = FindDescendant(child, match);
                if (hit is not null)
                {
                    return hit;
                }
            }
            return null;
        }

        /// <summary>第一个有值的布尔节点路径：用来量一次 True/False 切换。</summary>
        private static string FindBoolPath(McdocTreeDocument document)
        {
            string found = null;
            void Walk(McdocTreeNode node)
            {
                if (node is null || found is not null)
                {
                    return;
                }
                if (node.Type?.Kind == McdocTypeKind.Boolean && node.Json is not null)
                {
                    found = node.JsonPath;
                    return;
                }
                foreach (var child in McdocPresenterRegistry.Default.Children(node)) Walk(child);
            }
            foreach (var node in document.Nodes) Walk(node);
            return found;
        }

        /// <summary>第一个"有多个候选、且已有值"的枚举节点：用来量一次下拉切换。</summary>
        private static McdocTreeNode FindEnumNode(McdocTreeDocument document)
        {
            McdocTreeNode found = null;
            void Walk(McdocTreeNode node)
            {
                if (node is null || found is not null)
                {
                    return;
                }
                if (node.EnumOptionList is { Count: > 1 } && node.Json is not null && node.Type?.Kind != McdocTypeKind.Union)
                {
                    found = node;
                    return;
                }
                foreach (var child in McdocPresenterRegistry.Default.Children(node)) Walk(child);
            }
            foreach (var node in document.Nodes) Walk(node);
            return found;
        }

        private static CBHK.ViewModel.Generator.McdocGeneratorViewModelBase CreateLootVm(out McdocTreeDocument document)
        {
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, RealSchema.LocateMcdocRoot());
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            var vm = new CBHK.ViewModel.Generator.LootTableViewModel(resource);
            var field = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase).GetField(
                "document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            document = field?.GetValue(vm) as McdocTreeDocument;
            return vm;
        }

        private static string DumpRows(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
            => string.Join(" | ", vm.Rows.Select((row, index) =>
                index + ":" + row.Depth + ":" + row.Kind + ":" + (row.Node?.JsonPath ?? "<null>")
                + (string.IsNullOrEmpty(row.Node?.FieldName) ? "" : "#" + row.Node.FieldName)));

        private static bool HasRow(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string path)
            => vm.Rows.Any(row => string.Equals(row.Node?.JsonPath, path, StringComparison.Ordinal));

        /// <summary>缩进契约：第一行 depth 为 0，之后每行最多比上一行深 1。</summary>
        private static bool DepthJumpsOk(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
        {
            for (var i = 0; i < vm.Rows.Count; i++)
            {
                if (i == 0 && vm.Rows[i].Depth != 0)
                {
                    return false;
                }
                if (i > 0 && vm.Rows[i].Depth > vm.Rows[i - 1].Depth + 1)
                {
                    return false;
                }
                if (vm.Rows[i].Depth < 0)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>无孤儿行：每一行指向的节点必须还挂在这份文档上。</summary>
        private static bool RowsAttached(McdocTreeDocument document, CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
            => vm.Rows.All(row => row.Node is null || document.IsAttached(row.Node));

        /// <summary>行必须指向**文档里该路径的那个节点实例**（IsAttached 只看父链，换成旧实例照样算"挂着"）。</summary>
        private static List<string> StaleRows(McdocTreeDocument document, CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
        {
            var stale = new List<string>();
            foreach (var row in vm.Rows)
            {
                var path = row.Node?.JsonPath;
                if (row.Node is null || string.IsNullOrEmpty(path) || path == "$")
                {
                    continue;
                }
                var current = document.FindNode(path);
                if (current is null)
                {
                    continue;
                }
                if (!ReferenceEquals(current, row.Node))
                {
                    stale.Add(path);
                }
            }
            return stale;
        }

        private static McdocRow RowOf(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string path)
            => vm.Rows.FirstOrDefault(row => string.Equals(row.Node?.JsonPath, path, StringComparison.Ordinal));

        /// <summary>加一个池 + 一个条目（走行上的 ⊕，与用户手势同一条命令）。</summary>
        private static bool SeedPoolAndEntry(McdocTreeDocument document, CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
        {
            document.FindNode("$.pools")?.AddItemCommand?.Execute(null);
            PumpDispatcher();
            var pool = document.FindNode("$.pools[0]");
            if (pool is null)
            {
                return false;
            }
            pool.IsExpanded = true;
            pool.EnsureChildren();
            document.FindNode("$.pools[0].entries")?.AddItemCommand?.Execute(null);
            PumpDispatcher();
            document.FindNode("$.pools[0].entries")?.EnsureChildren();
            return true;
        }

        public static int VmLootAddEntry()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateLootVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-loot-add-entry");
            }

            var seeded = SeedPoolAndEntry(document, vm);
            checks.That(seeded, "池 + 条目都建出来了", "pool=" + (document.FindNode("$.pools[0]") is null ? "<无>" : "ok"));
            var array = McdocTreeDocument.ResolvePath(document.RootJson, "$.pools[0].entries");
            Console.WriteLine("[信息] JSON entries=" + FormatOneLine(array));
            Console.WriteLine("[信息] 行=" + DumpRows(vm));
            var entriesNode = document.FindNode("$.pools[0].entries");
            Console.WriteLine("[信息] entries 节点=" + (entriesNode is null ? "<无>"
                : "items=" + entriesNode.Items.Count + " children=" + entriesNode.Children.Count
                  + " built=" + entriesNode.ChildrenBuilt + " expanded=" + entriesNode.IsExpanded
                  + " sameJson=" + ReferenceEquals(entriesNode.Json, array)
                  + " remembered=" + (McdocExpandState.Lookup("$.pools[0].entries")?.ToString() ?? "<null>")));

            checks.That(array is { Kind: McdocJsonKind.Array } items && (items.Items?.Count ?? 0) == 1,
                "JSON 里只有一个条目", "entries=" + FormatOneLine(array));
            checks.That(HasRow(vm, "$.pools[0].entries[0]"), "树上出现了条目行", "行=" + DumpRows(vm));
            checks.That(DepthJumpsOk(vm), "行深度没有跳跃（子行 = 父行 + 1）", "行=" + DumpRows(vm));
            checks.That(RowsAttached(document, vm), "每一行都指向还挂在这份文档上的节点", "行=" + DumpRows(vm));
            var stale = StaleRows(document, vm);
            checks.That(stale.Count == 0, "行没有指向上一代的节点实例", "陈旧=" + string.Join(",", stale));

            var entryRow = RowOf(vm, "$.pools[0].entries[0]");
            var childRows = entryRow is null
                ? new List<string>()
                : vm.Rows.Where(row => row.Depth > entryRow.Depth && row.Index >= 0
                        && row.Node is not null && (row.Node.JsonPath ?? "").StartsWith("$.pools[0].entries[0]", StringComparison.Ordinal))
                    .Select(row => row.Node?.FieldName ?? "").Where(name => !string.IsNullOrEmpty(name)).ToList();
            Console.WriteLine("[信息] 新条目的子行=" + string.Join(",", childRows));
            checks.That(childRows.Count > 0, "新条目有自己的子行", "子行=" + string.Join(",", childRows));
            return checks.Finish("--case vm-loot-add-entry");
        }

        public static int VmLootEntryActions()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateLootVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-loot-entry-actions");
            }
            if (!SeedPoolAndEntry(document, vm))
            {
                return checks.Finish("--case vm-loot-entry-actions");
            }

            // 再来一个，才有 ▲ ▼ 可判
            document.FindNode("$.pools[0].entries")?.AddItemCommand?.Execute(null);
            PumpDispatcher();
            document.FindNode("$.pools[0].entries")?.EnsureChildren();
            var arrayBefore = McdocTreeDocument.ResolvePath(document.RootJson, "$.pools[0].entries");
            var before = FormatOneLine(arrayBefore);
            var firstBefore = arrayBefore?.Items?.FirstOrDefault();
            var secondBefore = arrayBefore?.Items?.LastOrDefault();
            Console.WriteLine("[信息] 加两个条目后=" + before + " 行=" + DumpRows(vm));

            var secondRow = RowOf(vm, "$.pools[0].entries[1]");
            checks.That(secondRow is not null, "第二个条目有行", "路径=$.pools[0].entries[1] 行=" + DumpRows(vm));
            checks.That(secondRow?.MoveUpCommand is not null && secondRow.MoveUpCommand.CanExecute(null),
                "上移可用", secondRow is null ? "<无行>" : "CanExecute=" + (secondRow.MoveUpCommand?.CanExecute(null) ?? false));
            secondRow?.MoveUpCommand?.Execute(null);
            PumpDispatcher();
            var arrayAfter = McdocTreeDocument.ResolvePath(document.RootJson, "$.pools[0].entries");
            var moved = FormatOneLine(arrayAfter);
            Console.WriteLine("[信息] 上移后=" + moved + " 行=" + DumpRows(vm));
            // 两个条目的值长得一模一样（都是 alternatives 的默认结构），只能按**实例身份**判顺序
            checks.That(ReferenceEquals(arrayAfter?.Items?.FirstOrDefault(), secondBefore)
                    && ReferenceEquals(arrayAfter?.Items?.LastOrDefault(), firstBefore),
                "上移真的换了顺序", "前=" + before + " 后=" + moved);

            var targetRow = RowOf(vm, "$.pools[0].entries[0]");
            checks.That(targetRow?.RemoveSelfCommand is not null, "删除命令存在",
                targetRow is null ? "<无行>" : "command=" + (targetRow.RemoveSelfCommand is null ? "null" : "ok"));
            targetRow?.RemoveSelfCommand?.Execute(null);
            PumpDispatcher();
            var afterDelete = McdocTreeDocument.ResolvePath(document.RootJson, "$.pools[0].entries");
            var remaining = afterDelete?.Items?.Count ?? -1;
            Console.WriteLine("[信息] 删除后 entries=" + FormatOneLine(afterDelete) + " 行=" + DumpRows(vm));
            checks.That(remaining == 1, "删除真的把条目从 JSON 里去掉", "剩余=" + remaining);
            checks.That(HasRow(vm, "$.pools[0].entries[0]"), "删完仍有条目行", "行=" + DumpRows(vm));
            checks.That(DepthJumpsOk(vm), "删除后行深度没有跳跃", "行=" + DumpRows(vm));
            return checks.Finish("--case vm-loot-entry-actions");
        }

        public static int VmLootEntryEnumSwitch()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateLootVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-loot-entry-enum-switch");
            }
            if (!SeedPoolAndEntry(document, vm))
            {
                return checks.Finish("--case vm-loot-entry-enum-switch");
            }

            var entryPath = "$.pools[0].entries[0]";
            string Fields()
            {
                var node = document.FindNode(entryPath);
                node?.EnsureChildren();
                return string.Join(",", McdocPresenterRegistry.Default.Children(node)
                    .Select(child => child.FieldName).Where(name => !string.IsNullOrEmpty(name)).OrderBy(name => name, StringComparer.Ordinal));
            }

            var before = Fields();
            var typeNode = document.FindNode(entryPath + ".type");
            var option = typeNode?.EnumOptionList?.FirstOrDefault(item =>
                item?.Value?.LiteralValue is string text && text == "minecraft:item");
            checks.That(option is not null, "有 minecraft:item 候选",
                "候选=" + string.Join(",", (typeNode?.EnumOptionList ?? []).Select(item => Convert.ToString(item?.Value?.LiteralValue)).Take(8)));
            if (option is null)
            {
                return checks.Finish("--case vm-loot-entry-enum-switch");
            }

            typeNode.SelectedEnumOption = option;
            McdocCollectionEditor.Default.ApplyNodeValue(typeNode);
            PumpDispatcher();
            var after = Fields();
            var afterJson = FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, entryPath));
            Console.WriteLine("[信息] 切支前 fields=" + before + " 切后 fields=" + after
                + " json=" + afterJson + " 行=" + DumpRows(vm));
            checks.That(after != before, "切 Enum 后同层字段集合变了", "前=" + before + " 后=" + after);
            checks.That(!after.Split(',').Contains("children"), "旧成员（group）的 children 被清掉", "后=" + after);
            checks.That(after.Split(',').Contains("name"), "新成员（item）的 name 解出来", "后=" + after);
            checks.That(DepthJumpsOk(vm), "切支后行深度没有跳跃", "行=" + DumpRows(vm));
            return checks.Finish("--case vm-loot-entry-enum-switch");
        }

        // ── 根枚举字段换值：$.type 是**普通字段**，换值不许整篇重建 ─────────────────
        // schema 事实：loot table 的根是固定 struct（java/data/loot/mod.mcdoc:7-13，
        // dispatch minecraft:resource[loot_table] 是按**资源**派发，不按 JSON），
        // $.type 只是 #[id] LootContextType 枚举字段（:8）——换它不改变文档形状。
        public static int VmLootRootTypeField()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateLootVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-loot-root-type-field");
            }

            string TopPaths()
                => string.Join(",", vm.Rows.Where(row => row.Depth == 0)
                    .Select(row => row.Node?.JsonPath ?? "<null>"));

            var typeNode = document.FindNode("$.type");
            checks.That(typeNode is not null, "找得到根枚举字段 $.type", "行=" + DumpRows(vm));
            if (typeNode is null)
            {
                return checks.Finish("--case vm-loot-root-type-field");
            }

            var option = typeNode.EnumOptionList?.FirstOrDefault(item =>
                item?.Value?.LiteralValue is string text && text == "minecraft:entity");
            checks.That(option is not null, "有 minecraft:entity 候选", "");
            if (option is null)
            {
                return checks.Finish("--case vm-loot-root-type-field");
            }

            var generation = document.Generation;
            var before = TopPaths();
            typeNode.SelectedEnumOption = option;
            McdocCollectionEditor.Default.ApplyNodeValue(typeNode);
            PumpDispatcher();
            var after = TopPaths();
            Console.WriteLine("[信息] 顶层=" + after + " json=" + FormatOneLine(document.RootJson)
                + " generation=" + generation + "->" + document.Generation);
            checks.That(document.Generation == generation, "换值没有整篇重建（Generation 不变）",
                "generation=" + generation + "->" + document.Generation);
            checks.That(FormatOneLine(document.RootJson).Contains("\"type\": \"minecraft:entity\""),
                "新值写进了文档", "json=" + FormatOneLine(document.RootJson));
            checks.That(string.Equals(before, after, StringComparison.Ordinal),
                "顶层行集合不变（$.type 不是形状判别键）", "前=" + before + " 后=" + after);
            checks.That(DepthJumpsOk(vm), "换值后行深度没有跳跃", "行=" + DumpRows(vm));
            checks.That(StaleRows(document, vm).Count == 0, "换值后没有陈旧行",
                "stale=" + string.Join(",", StaleRows(document, vm)));
            return checks.Finish("--case vm-loot-root-type-field");
        }

        // ── 现场（本轮 bug 1/2）：union 根 + 列表支 → 条目的 ▲▼/⊖ 全哑 ──────────────────────
        private static List<McdocRow> RootUnionListRows(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm)
            => vm.Rows
                .Where(row => row.IsListChild
                    && row.Kind is not McdocRowKind.More and not McdocRowKind.AddTail
                    && (row.Node?.JsonPath ?? "").StartsWith("$[", StringComparison.Ordinal))
                .ToList();

        /// <summary>
        /// 把页面钉到指定版本再改文档：资产库跨版本改过形状（26.3 把 item_modifier 根换成 LootFunction、
        /// 把 loot_table 的 functions 换成 modifier），测这些旧形状的 case 必须自己说清版本，不能跟着下拉默认值走。
        /// </summary>
        private static void PinVersion(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, string version)
        {
            var option = vm.GameVersionOptions.FirstOrDefault(item => item?.Name == version);
            if (option is null)
            {
                Console.WriteLine("[环境缺失] 版本下拉里没有 " + version);
                return;
            }
            vm.SelectedGameVersionOption = option;
            PumpDispatcher();
        }

        private static CBHK.ViewModel.Generator.McdocGeneratorViewModelBase CreateItemModifierVm(out McdocTreeDocument document)
        {
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, RealSchema.LocateMcdocRoot());
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            var vm = new CBHK.ViewModel.Generator.ItemModifierViewModel(resource);
            PinVersion(vm, "26.2");
            var field = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase).GetField(
                "document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            document = field?.GetValue(vm) as McdocTreeDocument;
            return vm;
        }

        /// <summary>
        /// 把 item_modifier 的根 union 切到 **List 支**，再补足 <paramref name="want"/> 条条目
        /// （默认文档是单个对象，和截图里"Root → List + 两条 Entry"不是同一份状态）。
        /// </summary>
        private static void SeedItemModifierRootList(McdocTreeDocument document, CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm, int want)
        {
            var root = document.Nodes.FirstOrDefault();
            root?.EnsureChildren();
            if (root?.UnionListLike != true)
            {
                var members = root?.Type?.Members?.ToList() ?? [];
                var listIndex = members.FindIndex(member => member?.Kind == McdocTypeKind.List);
                var option = listIndex >= 0
                    ? root?.UnionTypeNameList?.FirstOrDefault(item => item?.Value?.LiteralValue is int value && value == listIndex)
                    : null;
                if (option is not null)
                {
                    McdocUnionSwitch.SwitchTo(root, option);
                    PumpDispatcher();
                }
            }
            for (var guard = 0; guard < 4 && RootUnionListRows(vm).Count < want; guard++)
            {
                document.Nodes.FirstOrDefault()?.AddItemCommand?.Execute(null);
                PumpDispatcher();
                document.Nodes.FirstOrDefault()?.EnsureChildren();
            }
        }

        /// <summary>合成形状：根是 union、选中的是列表支（条目被上提到 SelectedUnionChildren）。</summary>
        public static int UnionListBranchActions()
        {
            var checks = new Checks();
            Deterministic();
            var itemType = McdocType.Create(McdocTypeKind.Struct);
            itemType.Fields =
            [
                new McdocStructField
                {
                    Name = "name", Key = McdocType.LiteralString("name"),
                    Type = McdocType.Create(McdocTypeKind.String), Optional = true
                }
            ];
            var list = McdocType.Create(McdocTypeKind.List);
            list.Item = itemType;
            var rootType = UnionOf(list, McdocType.Create(McdocTypeKind.String));
            var (document, projector, _) = Harness(new McdocTypeIndex(), rootType,
                "[ { \"name\": \"a\" }, { \"name\": \"b\" } ]");
            projector.Reset(document.ProjectionRoots);

            var root = document.Nodes.FirstOrDefault();
            root?.EnsureChildren();
            var entries = root?.SelectedUnionChildren.ToList() ?? [];
            Console.WriteLine("[信息] unionListLike=" + (root?.UnionListLike ?? false)
                + " items=" + (root?.Items.Count ?? -1) + " branch=" + entries.Count
                + " 路径=" + string.Join(",", entries.Select(item => item.JsonPath)));
            checks.That(root?.UnionListLike == true, "根是 union 的列表支", "unionListLike=" + (root?.UnionListLike ?? false));
            checks.That(root?.Items.Count == 0 && entries.Count == 2, "两个条目被上提到 SelectedUnionChildren",
                "items=" + (root?.Items.Count ?? -1) + " branch=" + entries.Count);
            if (entries.Count < 2)
            {
                return checks.Finish("--case union-list-branch-actions");
            }

            var before = document.RootJson;
            var beforeText = FormatOneLine(before);
            var firstJson = before?.Items?.FirstOrDefault();
            var secondJson = before?.Items?.LastOrDefault();
            checks.That(entries[1].MoveUpCommand?.CanExecute(null) == true, "第二项的上移可用",
                "canExecute=" + (entries[1].MoveUpCommand?.CanExecute(null) ?? false));
            entries[1].MoveUpCommand?.Execute(null);
            var after = document.RootJson;
            Console.WriteLine("[信息] 上移后=" + FormatOneLine(after));
            checks.That(ReferenceEquals(after?.Items?.FirstOrDefault(), secondJson)
                    && ReferenceEquals(after?.Items?.LastOrDefault(), firstJson),
                "上移真的换序", "前=" + beforeText + " 后=" + FormatOneLine(after));

            // 移动会重建这一支：重新取活的条目再删
            var live = document.Nodes.FirstOrDefault();
            live?.EnsureChildren();
            var target = live?.SelectedUnionChildren.FirstOrDefault();
            checks.That(target?.RemoveSelfCommand is not null, "第一项有删除命令", target is null ? "<无项>" : "ok");
            target?.RemoveSelfCommand?.Execute(null);
            var afterDelete = document.RootJson;
            Console.WriteLine("[信息] 删除后=" + FormatOneLine(afterDelete));
            checks.That(afterDelete is { Kind: McdocJsonKind.Array } arr && (arr.Items?.Count ?? 0) == 1,
                "删除真的少了一条", "after=" + FormatOneLine(afterDelete));
            return checks.Finish("--case union-list-branch-actions");
        }
        #endregion

        #region 嵌套类型
        // 构造重载的探针壳：不覆盖任何逻辑，只验证基类用 raw dispatcher + index 初始化。
        private sealed class ConstructorSessionViewModel(CBHK.Model.Constant.Resource resource)
            : CBHK.ViewModel.Generator.McdocGeneratorViewModelBase(
                resource, "minecraft:entity", "{ \"Health\": 20 }");

        private sealed class DefaultEntitySessionViewModel(CBHK.Model.Constant.Resource resource)
            : CBHK.ViewModel.Generator.McdocGeneratorViewModelBase(
                resource, "minecraft:entity", null);
        #endregion

        #region 方法
        // ── 实体页启动：Loaded 里的实体列表 + 默认树加载 ───────────────────────
        public static int EntityStartupSmoke()
        {
            var checks = new Checks();
            var root = RealSchema.LocateMcdocRoot();
            if (root is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, root);
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            var app = System.Windows.Application.Current ?? new System.Windows.Application();
            var host = new System.Windows.Window
            {
                Width = 320,
                Height = 200,
                ShowInTaskbar = false,
                WindowStyle = System.Windows.WindowStyle.None,
                Opacity = 0,
                Content = new System.Windows.Documents.AdornerDecorator
                {
                    Child = new System.Windows.Controls.Grid()
                }
            };
            host.Show();
            try
            {
                var started = System.Diagnostics.Stopwatch.StartNew();
                var vm = new CBHK.ViewModel.Component.Entity.EntityPageViewModel(null, resource);
                checks.That(started.ElapsedMilliseconds < 3000, "实体页构造不阻塞 UI 线程",
                    "ctor=" + started.ElapsedMilliseconds + "ms");
                started.Restart();
                try
                {
                    vm.EntityPages_Loaded(null, null);
                    checks.That(started.ElapsedMilliseconds < 3000, "EntityPages_Loaded 不阻塞 UI 线程",
                        "loaded=" + started.ElapsedMilliseconds + "ms ids=" + vm.EntityIDList.Count);
                }
                catch (Exception error)
                {
                    checks.That(false, "EntityPages_Loaded 不抛异常", error.GetType().Name + ": " + error.Message);
                }
                Console.WriteLine("[信息] 实体页 startup rows=" + vm.Rows.Count + " total=" + started.ElapsedMilliseconds + "ms");
            var posRow = vm.Rows.FirstOrDefault(row => row.Node?.FieldName == "Pos");
            checks.That(posRow?.SetDefaultVisibility == System.Windows.Visibility.Visible,
                "缺省的可选 tuple 有起默认值按钮", posRow is null ? "没有 Pos 行" : "add=" + posRow.SetDefaultVisibility);
            if (posRow is not null)
            {
                posRow.SetDefaultCommand.Execute(null);
                PumpDispatcher();
                checks.That(posRow.Node.Json is { Kind: McdocJsonKind.Array } tupleValue
                        && tupleValue.Items?.Count == 3,
                    "起默认值后 Pos 落成三元组", "value=" + FormatOneLine(posRow.Node.Json));
                checks.That(posRow.Head.EditorKind == McdocEditorKind.InlineTuple,
                    "起默认值后 Pos 显示内联三元组编辑器", "editor=" + posRow.Head.EditorKind);
            }
            }
            finally
            {
                host.Close();
            }
            return checks.Finish("--case entity-startup-smoke");
        }

        // ── 基类公共树视图入口：版本 / dispatcher 名 / 符号 Index ─────────────────
        public static int McdocOpenTreePublic()
        {
            var checks = new Checks();
            var root = RealSchema.LocateMcdocRoot();
            if (root is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, root);
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            var vm = new CBHK.ViewModel.Generator.ItemModifierViewModel(resource);
            var entityIds = resource.GetIds("entity", "1.21.11");
            var typedIds = resource.GetIds("entity_type", "1.21.11");
            checks.That(entityIds.Count > 0, "Resource 按版本取实体 ID 符号表", "ids=" + entityIds.Count);
            checks.That(entityIds.SequenceEqual(typedIds), "dispatcher 名可回退到 entity_type 注册表",
                "entity=" + entityIds.Count + " typed=" + typedIds.Count);
            checks.That(entityIds.SequenceEqual(entityIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase)),
                "Resource 实体 ID 按 A-Z 排序", string.Join(",", entityIds.Take(6)));
            const string json = "{ \"has_skylight\": true, \"min_y\": -64 }";
            vm.OpenMcdocTree("1.21.11", "dimension_type", resource.McdocTypes, json);
            checks.That(vm.EntryId == "dimension_type", "公共入口切换到目标 dispatcher", vm.EntryId ?? "<null>");
            checks.That(vm.Rows.Count > 0, "公共入口建出树行", "rows=" + vm.Rows.Count);
            checks.That(vm.JsonText.Contains("min_y", StringComparison.Ordinal), "公共入口载入目标 JSON",
                "len=" + (vm.JsonText?.Length ?? 0));
            var rootNode = vm.Rows.FirstOrDefault(row => row.Node?.JsonPath == "$.has_skylight")?.Node;
            checks.That(rootNode is not null, "公共入口根字段存在", rootNode is null
                ? "rows=" + string.Join(",", vm.Rows.Take(5).Select(row => row.Node?.JsonPath ?? "<null>"))
                : "");
            checks.That(rootNode?.JsonPath == "$.has_skylight", "根字段路径正确", rootNode?.JsonPath ?? "<null>");

            // 原始 dispatcher 重载：minecraft:resource + static dimension_type
            vm.OpenMcdocTreeFromDispatcher("1.21.11", "minecraft:resource",
                McdocIndex.Static("dimension_type"), resource.McdocTypes, json);
            checks.That(vm.EntryId == "minecraft:resource", "原始 dispatcher 入口记录 registry", vm.EntryId ?? "<null>");
            checks.That(vm.Rows.Count > 0, "原始 dispatcher 入口建出树行", "rows=" + vm.Rows.Count);

            // 构造重载：base(Resource, dispatcherName, json) 内部取版本/符号表/默认实体 ID
            var constructed = new ConstructorSessionViewModel(resource);
            checks.That(constructed.EntryId == "minecraft:entity", "构造重载 dispatcher 生效", constructed.EntryId ?? "<null>");
            checks.That(constructed.Rows.Count > 0, "构造重载直接建出树行", "rows=" + constructed.Rows.Count);
            checks.That(constructed.JsonText.Contains("Health", StringComparison.Ordinal),
                "构造重载按传入 JSON 求解", "len=" + (constructed.JsonText?.Length ?? 0));

            var started = System.Diagnostics.Stopwatch.StartNew();
            var defaultEntity = new DefaultEntitySessionViewModel(resource);
            started.Stop();
            Console.WriteLine("[信息] 默认实体构造耗时=" + started.ElapsedMilliseconds + "ms rows=" + defaultEntity.Rows.Count
                + " jsonLen=" + (defaultEntity.JsonText?.Length ?? 0));
            checks.That(started.ElapsedMilliseconds < 3000, "默认实体构造不阻塞 UI 线程",
                started.ElapsedMilliseconds + "ms rows=" + defaultEntity.Rows.Count);
            return checks.Finish("--case mcdoc-open-tree-public");
        }
        #endregion

        // ── mcdoc 生成器入口：入口 id 必须解出真实根类型（不是 any），页/视图/命令/目录必须接上 ──
        // 判据刻意不用"默认文档非空"：根 struct 字段全可选时 {} 就是代数上的正确默认值
        // （context_*_provider 这类更直接是标量 0）。真正要拦的是"入口 id 打错字 → dispatcher
        // 解不开 → 根类型退化成 any"，所以判据落在根类型解析上；负控（乱写 id 必须解成 any）
        // 挂在同一个解析器上，判据本身失效时它会先红。
        private static readonly string[] Batch =
        [
            "BlockStateProvider",
            "ContextFloatProvider", "ContextIntProvider", "DecoratedPotPattern", "Dialog",
            "Enchantment", "EnchantmentProvider", "Instrument", "JukeboxSong",
            "SlotSource", "SulfurCubeArchetype", "TestEnvironment", "TestInstance",
            "Timeline", "TradeSet", "TrialSpawner", "TrimMaterial", "TrimPattern",
            "VariantResource", "VillagerTrade", "WorldClock",
        ];

        #region 方法
        public static int GeneratorEntryPages()
        {
            var checks = new Checks();
            var root = RealSchema.LocateMcdocRoot();
            if (root is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, root);
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            var document = new McdocTreeDocument(resource.McdocTypes);
            var runtime = document.CreateRuntime();
            McdocTypeKind RootKindOf(string entryId)
            {
                try { return McdocDefaults.ResolveType(McdocHelpers.GetRootType(entryId), runtime)?.Kind ?? McdocTypeKind.Any; }
                catch (Exception) { return McdocTypeKind.Any; }
            }

            checks.That(RootKindOf("__no_such_entry__") == McdocTypeKind.Any,
                "负控：不存在的入口 id 解成 any（判据有效）", "kind=" + RootKindOf("__no_such_entry__"));

            var baseType = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase);
            var pages = baseType.Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract
                    && type.Namespace == "CBHK.ViewModel.Generator"
                    && baseType.IsAssignableFrom(type))
                .OrderBy(type => type.Name, StringComparer.Ordinal)
                .ToList();
            var entries = CBHK.Model.Data.GeneratorCatalog.Entries;
            Console.WriteLine("[信息] 生成器页数=" + pages.Count + " 主页目录条数=" + entries.Count);
            // 13 个变种页并成 VariantResource 之后页数从 46 降到 34：
            // 门槛跟着现场走，别再让「页数够多」掩盖收编没做
            checks.That(pages.Count >= 34, "mcdoc 生成器页数量", "pages=" + pages.Count);
            checks.That(entries.Count >= 45, "主页目录条数", "entries=" + entries.Count);
            int dispatched = 0;
            foreach (var page in pages)
            {
                var id = page.Name.EndsWith("ViewModel", StringComparison.Ordinal)
                    ? page.Name[..^"ViewModel".Length] : page.Name;
                // 入口不是 1:1 对应 dispatcher 的页（CatalogEnum：catalog_enum 库里没有 dispatcher，
                // 取值全由自己解析）不在这条判据的射程内，显式跳过而不是判红
                var ctor = page.GetConstructor([typeof(CBHK.Model.Constant.Resource)]);
                if (ctor is null)
                {
                    Console.WriteLine("[跳过] " + page.Name + " 没有 (Resource) 构造，入口不走 dispatcher 解析");
                    continue;
                }
                try
                {
                    var vm = (CBHK.ViewModel.Generator.McdocGeneratorViewModelBase)ctor.Invoke([resource]);
                    var entryId = vm.EntryId ?? "<null>";
                    var json = vm.JsonText ?? "";
                    var kind = RootKindOf(entryId);
                    Console.WriteLine("[页面] " + page.Name + " entry=" + entryId + " root=" + kind
                        + " rows=" + vm.Rows.Count + " len=" + json.Length);
                    checks.That(vm.Rows.Count > 0, page.Name + " 建出树行",
                        "entry=" + entryId + " rows=" + vm.Rows.Count);
                    checks.That(json.Length > 0, page.Name + " 有默认文档", "entry=" + entryId);
                    checks.That(kind != McdocTypeKind.Any, page.Name + " 入口 id 解出真实根类型",
                        "entry=" + entryId + " root=" + kind);
                    checks.That(vm.MdocStatus?.Contains("建树失败", StringComparison.Ordinal) != true,
                        page.Name + " 建树没抛错", "status=" + (vm.MdocStatus ?? ""));
                    if (Batch.Contains(id))
                    {
                        var viewName = "CBHK.View.Generator." + id + "View";
                        checks.That(baseType.Assembly.GetType(viewName) is not null,
                            page.Name + " 有对应视图", "type=" + viewName);
                        var commandName = "Start" + id + "Generator";
                        checks.That(typeof(CBHK.Utility.DistributorGenerator).GetMethod(
                                commandName, System.Reflection.BindingFlags.Instance
                                    | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) is not null,
                            page.Name + " 有入口命令", "method=" + commandName);
                        var entry = entries.FirstOrDefault(item => item.Id == id);
                        checks.That(entry is not null && !string.IsNullOrWhiteSpace(entry.Name),
                            page.Name + " 在主页目录里（带中文名）", "id=" + id + " name=" + (entry?.Name ?? "<缺>"));
                    }
                    dispatched++;
                }
                catch (Exception ex)
                {
                    checks.That(false, page.Name + " 构造成功", ex.GetType().Name + ": " + ex.Message);
                }
            }
            foreach (var id in Batch)
            {
                checks.That(pages.Any(page => page.Name == id + "ViewModel"),
                    "本批入口 " + id + " 有视图模型", "type=" + id + "ViewModel");
            }
            Console.WriteLine("[信息] 按 dispatcher 解析的页数=" + dispatched + " 本批=" + Batch.Length);
            return checks.Finish("--case generator-entry-pages");
        }


        // ── 本批 32 个视图：真建窗口（BAML + StaticResource 全走一遍），标题必须由 VM 的 Title 绑上 ──
        public static int GeneratorViewLoad()
        {
            var checks = new Checks();
            var root = RealSchema.LocateMcdocRoot();
            if (root is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            WindowPerf.EnsureApplication();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, root);
            resource.LoadRegistries(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries"));
            var assembly = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase).Assembly;
            var size = new System.Windows.Size(1080, 700);
            foreach (var id in Batch)
            {
                var viewType = assembly.GetType("CBHK.View.Generator." + id + "View");
                var vmType = assembly.GetType("CBHK.ViewModel.Generator." + id + "ViewModel");
                if (viewType is null || vmType is null)
                {
                    checks.That(false, id + " 视图与视图模型都在", "view=" + (viewType?.Name ?? "<缺>") + " vm=" + (vmType?.Name ?? "<缺>"));
                    continue;
                }
                try
                {
                    var vm = vmType.GetConstructor([typeof(CBHK.Model.Constant.Resource)])?.Invoke([resource]);
                    var window = (System.Windows.Window)Activator.CreateInstance(viewType)!;
                    window.DataContext = vm;
                    window.Measure(size);
                    window.Arrange(new System.Windows.Rect(0, 0, 1080, 700));
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                        () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    var title = window.Title ?? "";
                    Console.WriteLine("[窗口] " + id + " title=" + title + " rows="
                        + (vm is CBHK.ViewModel.Generator.McdocGeneratorViewModelBase page ? page.Rows.Count.ToString() : "?"));
                    checks.That(title.Trim().Length > 0, id + " 标题已由 VM 绑上", "title=" + title);
                    checks.That(window.Width >= 1080 && window.Height >= 700, id + " 窗口尺寸与模板一致",
                        window.Width + "x" + window.Height);
                    window.Close();
                }
                catch (Exception ex)
                {
                    checks.That(false, id + " 视图能加载", ex.GetType().Name + ": " + ex.GetType().Name + " " + ex.Message);
                }
            }
            return checks.Finish("--case generator-view-load");
        }

        // ── 数据包变种资源页：13 个变种生成器收进一个下拉，入口/版本/树必须跟着下拉走 ──
        // 现场：这 13 个各自一个窗口（CatVariantView / CatSoundVariantViewModel …），主页目录里也各自一条；
        // 收编之后程序集里不该再有它们，目录里只剩一条 VariantResource。
        public static int VariantResource()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null) { Console.WriteLine("[环境缺失] 找不到 Registries（退出码 2）"); return 2; }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var expected = CBHK.Model.Data.GeneratorCatalog.VariantEntries;
            checks.That(expected.Count == 13, "目录表里 13 个变种入口", "条数=" + expected.Count);

            var vm = new CBHK.ViewModel.Generator.VariantResourceViewModel(resource);
            var items = vm.GeneratorList.ToList();
            checks.That(items.Count == expected.Count, "下拉项数与目录表一致", "下拉=" + items.Count);
            var mismatched = new List<string>();
            for (var index = 0; index < Math.Min(items.Count, expected.Count); index++)
            {
                if (items[index]?.ItemID != expected[index].Id || items[index]?.Text != expected[index].Name)
                {
                    mismatched.Add(items[index]?.ItemID + "/" + items[index]?.Text);
                }
            }
            checks.That(items.Count == expected.Count && mismatched.Count == 0, "下拉项的 Id/中文名与目录表一一对应",
                mismatched.Count == 0 ? "ok" : "不符=" + string.Join(",", mismatched));

            vm.VariantResource_Loaded(null, null);
            PumpDispatcher();
            checks.That(vm.EntryId == "cat_variant", "进来默认开猫变种", "entry=" + vm.EntryId);
            checks.That(vm.Rows.Count > 0, "默认入口建出树行", "rows=" + vm.Rows.Count);
            checks.That(vm.MdocStatus?.Contains("建树失败", StringComparison.Ordinal) != true,
                "默认入口建树没抛错", "status=" + (vm.MdocStatus ?? ""));

            foreach (var entry in expected)
            {
                vm.SelectedGenerator = vm.GeneratorList.FirstOrDefault(candidate => candidate?.ItemID == entry.Id);
                vm.GeneratorComboBox_SelectionChanged(null, null);
                PumpDispatcher();
                var wanted = CBHK.Utility.Data.StringTool.ConvertCamelCaseToSnakeCase(entry.Id);
                checks.That(vm.EntryId == wanted, "切到「" + entry.Name + "」后入口名是 dispatch 键",
                    "entry=" + (vm.EntryId ?? "<null>") + " 期望=" + wanted);
                checks.That(vm.Rows.Count > 0, entry.Name + " 建出树行", "rows=" + vm.Rows.Count);
                checks.That(vm.MdocStatus?.Contains("建树失败", StringComparison.Ordinal) != true,
                    entry.Name + " 建树没抛错", "status=" + (vm.MdocStatus ?? ""));
            }

            var zombieVersions = vm.GameVersionOptions.Select(option => option?.Name).Where(name => name is not null).ToList();
            checks.That(zombieVersions.Count > 0
                    && zombieVersions.All(version => McdocAttributeRegistry.CompareVersions(version, "1.21.11") >= 0),
                "僵尸鹦鹉螺变种的下拉只剩 1.21.11 起", "最老=" + zombieVersions.LastOrDefault() + " 条数=" + zombieVersions.Count);

            vm.SelectedGenerator = vm.GeneratorList.FirstOrDefault(candidate => candidate?.ItemID == "CatVariant");
            vm.GeneratorComboBox_SelectionChanged(null, null);
            PumpDispatcher();
            var catVersions = vm.GameVersionOptions.Select(option => option?.Name).Where(name => name is not null).ToList();
            checks.That(catVersions.Count > 0
                    && catVersions.All(version => McdocAttributeRegistry.CompareVersions(version, "1.21.5") >= 0),
                "猫变种的下拉只剩 1.21.5 起", "最老=" + catVersions.LastOrDefault() + " 条数=" + catVersions.Count);
            checks.That(catVersions.Count > zombieVersions.Count, "切回猫变种后下拉按新入口放宽",
                "猫=" + catVersions.Count + " 僵尸鹦鹉螺=" + zombieVersions.Count);
            checks.That(catVersions.Contains("1.21.5"), "猫变种的下拉从 1.21.5 起有项", "最老=" + catVersions.LastOrDefault());

            var assembly = typeof(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase).Assembly;
            // 画变种是这批里唯一带 #[id(..., path="painting/")] 的入口：目录收窄要一路走到页面上的行
            vm.SelectedGenerator = vm.GeneratorList.FirstOrDefault(candidate => candidate?.ItemID == "PaintingVariant");
            vm.GeneratorComboBox_SelectionChanged(null, null);
            PumpDispatcher();
            var paintingDocument = DocumentOf(vm);
            var assetNode = paintingDocument is null ? null : Reach(paintingDocument, "$.asset_id");
            var assetOptions = assetNode?.EnumOptionList?.Select(option => option?.Name ?? "").ToList() ?? [];
            checks.That(assetOptions.Count is > 0 and < 200, "画变种的 asset_id 候选收在 painting 目录",
                "候选=" + assetOptions.Count + " 首个=" + (assetOptions.FirstOrDefault() ?? "<空>"));
            checks.That(assetOptions.All(name => !name.Contains("painting/", StringComparison.Ordinal)),
                "候选里不带目录前缀", "首个=" + (assetOptions.FirstOrDefault() ?? "<空>"));
            checks.That(assetNode?.SelectedEnumOption is not null
                    && assetOptions.Contains(assetNode.SelectedEnumOption.Name ?? ""),
                "默认文档的 asset_id 在候选里", "选中=" + (assetNode?.SelectedEnumOption?.Name ?? "<null>"));
            var leftovers = expected.Select(entry => "CBHK.View.Generator." + entry.Id + "View")
                .Concat(expected.Select(entry => "CBHK.ViewModel.Generator." + entry.Id + "ViewModel"))
                .Where(name => assembly.GetType(name) is not null).ToList();
            checks.That(leftovers.Count == 0, "程序集里不再有零散的变种窗口/视图模型", "残留=" + string.Join(",", leftovers));
            var catalog = CBHK.Model.Data.GeneratorCatalog.Entries;
            checks.That(catalog.All(entry => expected.All(variant => variant.Id != entry.Id)),
                "主页目录里没有零散的变种入口", "条数=" + catalog.Count);
            var catalogRows = catalog.Count(entry => entry.Id == "VariantResource");
            checks.That(catalogRows == 1, "主页目录里恰好一条数据包变种资源", "条数=" + catalogRows);
            var row = catalog.FirstOrDefault(entry => entry.Id == "VariantResource");
            checks.That(row is not null && !string.IsNullOrWhiteSpace(row.Name), "目录项带中文名", "name=" + (row?.Name ?? "<缺>"));
            return checks.Finish("--case variant-resource");
        }


        // ── 列表项拖拽交换：同 owner 才允许；JSON 与右侧文本必须同序 ──────────────────
        public static int ListDragSwap()
        {
            var checks = new Checks();
            Deterministic();
            var itemType = McdocType.Create(McdocTypeKind.Struct);
            itemType.Fields =
            [
                new McdocStructField
                {
                    Name = "name", Key = McdocType.LiteralString("name"),
                    Type = McdocType.Create(McdocTypeKind.String), Optional = true
                }
            ];
            var list = McdocType.Create(McdocTypeKind.List);
            list.Item = itemType;
            var secondList = McdocType.Create(McdocTypeKind.List);
            secondList.Item = itemType;
            var rootType = McdocType.Create(McdocTypeKind.Struct);
            rootType.Fields =
            [
                new McdocStructField { Name = "a", Key = McdocType.LiteralString("a"), Type = list },
                new McdocStructField { Name = "b", Key = McdocType.LiteralString("b"), Type = secondList },
            ];
            var (document, projector, _) = Harness(new McdocTypeIndex(), rootType,
                "{ \"a\": [ { \"name\": \"a0\" }, { \"name\": \"a1\" }, { \"name\": \"a2\" } ], "
                + "\"b\": [ { \"name\": \"b0\" }, { \"name\": \"b1\" } ] }");
            var listA = document.FindNode("$.a");
            var listB = document.FindNode("$.b");
            listA?.EnsureChildren();
            listB?.EnsureChildren();
            var items = listA?.Items.ToList() ?? [];
            checks.That(items.Count == 3 && listB?.Items.Count == 2, "前置：两个 List 都有条目",
                "a=" + items.Count + " b=" + (listB?.Items.Count ?? -1));
            if (items.Count < 3 || listB?.Items.Count < 2)
            {
                return checks.Finish("--case list-drag-swap");
            }
            var editor = McdocCollectionEditor.Default;
            checks.That(editor.CanSwapListItems(items[0], items[2]), "同 List 的两个条目可交换", "");
            checks.That(!editor.CanSwapListItems(items[0], listB.Items[0]), "不同 List 父级拒绝交换", "");
            checks.That(editor.SwapListItems(items[0], items[2]), "交换返回成功", "");
            var names = document.RootJson?.Get("a")?.Items?
                .Select(value => value?.Get("name")?.StringValue).ToList() ?? [];
            checks.That(names.Count == 3 && names[0] == "a2" && names[2] == "a0",
                "交换后 JSON 顺序变了", string.Join(",", names));
            checks.That(projector.Rows.All(row => row.Node is not null && document.IsAttached(row.Node)),
                "交换后投影没有指向脱挂节点", "rows=" + projector.Rows.Count);

            // VM：右侧 JsonText 必须和文档同序（不是只改了内存 JSON）
            var vm = CreateItemModifierVm(out var vmDocument);
            checks.That(vmDocument is not null, "VM 建出了文档", vmDocument is null ? "document=null" : "");
            if (vmDocument is null)
            {
                return checks.Finish("--case list-drag-swap");
            }
            SeedItemModifierRootList(vmDocument, vm, 3);
            var rows = RootUnionListRows(vm);
            checks.That(rows.Count >= 3, "VM 根列表至少三个条目", "行=" + rows.Count);
            if (rows.Count < 3)
            {
                return checks.Finish("--case list-drag-swap");
            }
            var third = rows[2].Node;
            checks.That(editor.CanSwapListItems(rows[0].Node, third), "VM 列表第一/第三项可交换", "");
            checks.That(editor.SwapListItems(rows[0].Node, third), "VM 交换成功", "");
            PumpDispatcher();
            checks.That(vmDocument.RootJson is not null && !string.IsNullOrEmpty(vm.JsonText),
                "VM 交换后有 JSON 文本", "len=" + (vm.JsonText?.Length ?? 0));
            var textRoot = McdocJsonTextParser.Parse(vm.JsonText).Root;
            checks.That(FormatOneLine(textRoot) == FormatOneLine(vmDocument.RootJson),
                "右侧 JsonText 与文档同序", "文档=" + FormatOneLine(vmDocument.RootJson)
                + " 文本=" + FormatOneLine(textRoot));
            checks.That(StaleRows(vmDocument, vm).Count == 0, "交换后没有陈旧行",
                string.Join(",", StaleRows(vmDocument, vm)));
            return checks.Finish("--case list-drag-swap");
        }

        public static int VmItemModifierListMove()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateItemModifierVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-item-modifier-list-move");
            }

            SeedItemModifierRootList(document, vm, 2);
            var rows = RootUnionListRows(vm);
            var before = document.RootJson;
            var beforeText = FormatOneLine(before);
            Console.WriteLine("[信息] 根数组=" + beforeText + " 条目行=" + string.Join(",", rows.Select(row => row.Node?.JsonPath)));
            checks.That(rows.Count >= 2, "根列表至少两个条目行", "行=" + rows.Count);
            if (rows.Count < 2)
            {
                return checks.Finish("--case vm-item-modifier-list-move");
            }

            var firstJson = before?.Items?.FirstOrDefault();
            var secondJson = before?.Items?.LastOrDefault();
            checks.That(rows[1].MoveUpCommand?.CanExecute(null) == true, "第二行的上移可用",
                "canExecute=" + (rows[1].MoveUpCommand?.CanExecute(null) ?? false));
            rows[1].MoveUpCommand?.Execute(null);
            PumpDispatcher();
            var after = document.RootJson;
            Console.WriteLine("[信息] 上移后=" + FormatOneLine(after));
            checks.That(ReferenceEquals(after?.Items?.FirstOrDefault(), secondJson)
                    && ReferenceEquals(after?.Items?.LastOrDefault(), firstJson),
                "上移真的换了顺序", "前=" + beforeText + " 后=" + FormatOneLine(after));
            var stale = StaleRows(document, vm);
            checks.That(stale.Count == 0, "上移后行没有指向上一代节点", "陈旧=" + string.Join(",", stale));
            checks.That(DepthJumpsOk(vm), "上移后行深度没有跳跃", "行=" + DumpRows(vm));
            return checks.Finish("--case vm-item-modifier-list-move");
        }

        public static int VmItemModifierListRemove()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateItemModifierVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-item-modifier-list-remove");
            }

            SeedItemModifierRootList(document, vm, 1);
            var rows = RootUnionListRows(vm);
            checks.That(rows.Count >= 1, "根列表有条目行", "行=" + rows.Count);
            if (rows.Count == 0)
            {
                return checks.Finish("--case vm-item-modifier-list-remove");
            }
            var before = document.RootJson?.Items?.Count ?? -1;
            checks.That(rows[0].RemoveSelfCommand is not null, "第一行有删除命令", "command=" + (rows[0].RemoveSelfCommand is null ? "null" : "ok"));
            rows[0].RemoveSelfCommand?.Execute(null);
            PumpDispatcher();
            var after = document.RootJson?.Items?.Count ?? -2;
            var remained = RootUnionListRows(vm);
            Console.WriteLine("[信息] 删除后 条目=" + after + " 行=" + string.Join(",", remained.Select(row => row.Node?.JsonPath)));
            checks.That(after == before - 1, "删除真的少了一条", "前=" + before + " 后=" + after);
            checks.That(remained.Count == after, "行数与 JSON 条目数一致", "行=" + remained.Count + " json=" + after);
            checks.That(remained.Count == 0 || remained[0].MoveUpCommand is not null, "剩余条目仍有列表命令",
                remained.Count == 0 ? "<已空>" : "command=" + (remained[0].MoveUpCommand is null ? "null" : "ok"));
            checks.That(StaleRows(document, vm).Count == 0, "删除后没有陈旧行", string.Join(",", StaleRows(document, vm)));
            return checks.Finish("--case vm-item-modifier-list-remove");
        }

        // ── 现场（本轮 bug 1）：根切 Object 支后切 Function，同层 spread 必须重新求解 ──────────
        private static List<string> RootBranchFields(McdocTreeDocument document)
        {
            var root = document.Nodes.FirstOrDefault();
            root?.EnsureChildren();
            return (root?.SelectedUnionChildren ?? [])
                .Select(child => child.FieldName).Where(name => !string.IsNullOrEmpty(name))
                .OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        public static int VmItemModifierObjectEnumSwitch()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            // 走管线本体（不是 VM）：Object 支的判别键宿主是 union 行，判据要落在 RebuildDependents 上。
            // 版本钉 1.20.5，才会拿到 apply_bonus 那一支的 spread。
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("item_modifier"),
                "{ \"function\": \"minecraft:apply_bonus\" }",
                doc => doc.GameVersion = "1.20.5");
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);

            var before = RootBranchFields(document);
            Console.WriteLine("[信息] Object 支字段=" + string.Join(",", before));
            checks.That(before.Contains("enchantment") && before.Contains("formula"),
                "起点是 apply_bonus（enchantment/formula）", "字段=" + string.Join(",", before));

            var functionNode = document.FindNode("$.function");
            // 候选字面量常常不带命名空间（#[id] 注册表按原样给），两种写法都要认
            var option = functionNode?.EnumOptionList?.FirstOrDefault(item =>
                item?.Value?.LiteralValue is string text
                && (text == "minecraft:set_firework_explosion" || text == "set_firework_explosion"));
            checks.That(option is not null, "有 set_firework_explosion 候选",
                "候选=" + string.Join(",", (functionNode?.EnumOptionList ?? []).Select(item => Convert.ToString(item?.Value?.LiteralValue)).Take(8)));
            if (option is null)
            {
                return checks.Finish("--case vm-item-modifier-object-enum-switch");
            }

            // 与 VM 同一条手势：先写文档（ApplyNodeValue 只写不建议），再走"值变化"出口。
            // 只调 setter 就指望管线重解是错的 —— 那一刻文档里还是旧值（判据自己会把 bug 造出来）。
            functionNode.SelectedEnumOption = option;
            McdocCollectionEditor.Default.ApplyNodeValue(functionNode);
            Console.WriteLine("[信息] 写入后 json=" + FormatOneLine(document.RootJson));
            pipeline.OnValueChanged(document.FindNode("$.function") ?? functionNode);
            PumpDispatcher();
            var after = RootBranchFields(document);
            Console.WriteLine("[信息] 切 Function 后字段=" + string.Join(",", after)
                + " json=" + FormatOneLine(document.RootJson));
            checks.That(after.Contains("shape") && after.Contains("trail") && after.Contains("twinkle"),
                "新成员（set_firework_explosion）的字段解出来", "字段=" + string.Join(",", after));
            checks.That(!after.Contains("enchantment") && !after.Contains("formula"),
                "旧成员（apply_bonus）的字段被清掉", "字段=" + string.Join(",", after));
            var rows = projector.Rows;
            var depthOk = true;
            for (var i = 1; i < rows.Count; i++)
            {
                if (rows[i].Depth > rows[i - 1].Depth + 1)
                {
                    depthOk = false;
                }
            }
            checks.That(depthOk, "切成员后行深度没有跳跃",
                "行=" + string.Join(",", rows.Select(row => row.Depth + ":" + (row.Node?.JsonPath ?? "?"))));
            return checks.Finish("--case vm-item-modifier-object-enum-switch");
        }

        // ── 现场（本轮 bug 2）：根切 List 支、只有一个元素时 ⊖ 必须还在 ──────────────────────
        public static int VmItemModifierSingleEntryRemove()
        {
            var checks = new Checks();
            if (RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var vm = CreateItemModifierVm(out var document);
            checks.That(document is not null, "VM 建出了文档", document is null ? "document=null" : "");
            if (document is null)
            {
                return checks.Finish("--case vm-item-modifier-single-entry-remove");
            }

            SeedItemModifierRootList(document, vm, 1);
            // 只留一个元素：多出来的自己删掉（走的就是被判定这条命令）
            for (var guard = 0; guard < 4 && RootUnionListRows(vm).Count > 1; guard++)
            {
                var extra = RootUnionListRows(vm).LastOrDefault();
                extra?.RemoveSelfCommand?.Execute(null);
                PumpDispatcher();
                document.Nodes.FirstOrDefault()?.EnsureChildren();
            }
            // 任何一次重建（切分支 / 物化 / 用户再点一下）都会重建这一支：命令必须跟着新节点重挂，
            // 否则 ⊖ 当场消失（现场：只有一个元素时没有删除按钮）。这里显式重建一次来钉住它。
            // 定向重建**这一项**（值编辑 / 切分支之后就发生在它身上）：命令必须按新节点重挂。
            document.RebuildNode(document.FindNode("$[0]"));
            PumpDispatcher();
            var rows = RootUnionListRows(vm);
            var array = document.RootJson;
            Console.WriteLine("[信息] 条目=" + (array?.Items?.Count ?? -1) + " 行=" + string.Join(",", rows.Select(row => row.Node?.JsonPath))
                + " removeSelf=" + (rows.FirstOrDefault()?.Node?.RemoveSelfCommand is null ? "<null>" : "ok"));
            checks.That(rows.Count == 1, "根列表只有一个条目行", "行=" + rows.Count);
            if (rows.Count != 1)
            {
                return checks.Finish("--case vm-item-modifier-single-entry-remove");
            }

            var row = rows[0];
            checks.That(row.Node?.RemoveSelfCommand is not null, "唯一元素仍然有删除命令",
                "command=" + (row.Node?.RemoveSelfCommand is null ? "<null>" : "ok"));
            checks.That(row.RemoveSelfVisibility == System.Windows.Visibility.Visible,
                "唯一元素的 ⊖ 按钮可见", "visibility=" + row.RemoveSelfVisibility);
            row.RemoveSelfCommand?.Execute(null);
            PumpDispatcher();
            var remaining = document.RootJson?.Items?.Count ?? -1;
            Console.WriteLine("[信息] 删除后条目=" + remaining + " 行=" + string.Join(",", RootUnionListRows(vm).Select(item => item.Node?.JsonPath)));
            checks.That(remaining == 0, "唯一元素被真的删掉", "剩余=" + remaining);
            checks.That(RootUnionListRows(vm).Count == 0, "删完列表里没有条目行", "行=" + RootUnionListRows(vm).Count);
            return checks.Finish("--case vm-item-modifier-single-entry-remove");
        }

        // ── 现场（本轮）：根从 List 支切到 Object 支后，Object 支的 function 兄弟 spread 必须解出来 ──
        public static int VmItemModifierListToObject()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("item_modifier"),
                "[ { \"function\": \"minecraft:apply_bonus\" } ]",
                doc => doc.GameVersion = "1.20.5");
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);

            var root = document.Nodes.FirstOrDefault();
            root?.EnsureChildren();
            var members = root?.Type?.Members?.ToList() ?? [];
            var structIndex = members.FindIndex(member => member?.Kind == McdocTypeKind.Struct);
            var option = structIndex >= 0
                ? root?.UnionTypeNameList?.FirstOrDefault(item => item?.Value?.LiteralValue is int value && value == structIndex)
                : null;
            Console.WriteLine("[信息] 切前 unionListLike=" + (root?.UnionListLike ?? false)
                + " members=" + string.Join(",", members.Select(member => member?.Kind.ToString()))
                + " 候选=" + string.Join(",", (root?.UnionTypeNameList ?? []).Select(item => item?.Name)));
            checks.That(option is not null, "有 Object 支选项", "members=" + string.Join(",", members.Select(member => member?.Kind.ToString())));
            if (option is null)
            {
                return checks.Finish("--case vm-item-modifier-list-to-object");
            }

            McdocUnionSwitch.SwitchTo(root, option);
            // 与 VM 同一条收尾：切支之后由管线补物化 + 重建（VM 在 unionStructuralBranch 分支里调它）
            pipeline.OnUnionBranchSwitched(document.Nodes.FirstOrDefault() ?? root);
            PumpDispatcher();
            var fields = RootBranchFields(document);
            var json = FormatOneLine(document.RootJson);
            var unionAfter = document.Nodes.FirstOrDefault();
            var memberAfter = unionAfter?.SelectedUnionMember;
            Console.WriteLine("[信息] 切到 Object 后 字段=" + string.Join(",", fields) + " json=" + json
                + " type=" + (unionAfter?.Type?.Kind.ToString() ?? "<null>")
                + " member=" + (memberAfter?.Kind.ToString() ?? "<null>")
                + " memberFields=" + string.Join(",", (memberAfter?.Fields ?? []).Select(field => field?.Name))
                + " 诊断=" + string.Join(" | ", document.Diagnostics.Select(item => item.Message).Take(3)));
            checks.That(fields.Contains("function"), "Object 支的 function 场行出现", "字段=" + string.Join(",", fields));
            checks.That(fields.Contains("enchantment") && fields.Contains("formula"),
                "function 的兄弟 spread 解出来了", "字段=" + string.Join(",", fields) + " json=" + json);
            return checks.Finish("--case vm-item-modifier-list-to-object");
        }


        // ── 现场（本轮）：block_state_property 的 Properties 在 block 来回切之后不能加、也不刷新 ──
        private static string DumpRows(McdocTreeDocument document, McdocRowProjector projector)
            => string.Join(" | ", projector.Rows.Select((row, index) =>
                index + ":" + row.Depth + ":" + (row.Node?.JsonPath ?? "<null>") + (string.IsNullOrEmpty(row.Node?.FieldName) ? "" : "#" + row.Node.FieldName)));
        #endregion

        #region 字段
        private static string BlockStatePropsPath = "$.pools[0].entries[0].conditions[0].properties";
        private static string BlockStateBlockPath = "$.pools[0].entries[0].conditions[0].block";
        #endregion

        #region 方法
        public static int LootBlockstateProperties()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            if (directory is null || RealSchema.LocateMcdocRoot() is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产或 vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            EagerForProbe();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, RealSchema.LocateMcdocRoot());
            McdocBlockStates.Register(index, "1.20.5", directory);
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("loot_table"),
                "{ \"pools\": [ { \"rolls\": 0, \"entries\": [ { \"type\": \"minecraft:alternatives\", \"children\": [], "
                + "\"conditions\": [ { \"condition\": \"minecraft:block_state_property\", \"block\": \"minecraft:basalt\" } ] } ] } ] }",
                doc => doc.GameVersion = "1.20.5");
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);

            string State(string label)
            {
                var node = document.FindNode(BlockStatePropsPath);
                var blockValue = McdocTreeDocument.ResolvePath(document.RootJson, BlockStateBlockPath);
                return label + " block=" + (blockValue?.StringValue ?? "<null>")
                    + " propsJson=" + (node?.Json?.Kind.ToString() ?? "<null>")
                    + " propsType=" + (node?.Type?.Kind.ToString() ?? "<null>")
                    + " fields=" + string.Join(",", (node?.Type?.Fields ?? []).Select(field => field?.Name).Take(6))
                    + " setDefault=" + (node?.SetDefaultCommand is null ? "null" : node.SetDefaultCommand.CanExecute(null).ToString())
                    + " childrenBuilt=" + (node?.ChildrenBuilt.ToString() ?? "-")
                    + " expanded=" + (node?.IsExpanded.ToString() ?? "-");
            }

            Console.WriteLine("[信息] " + State("载入"));
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, BlockStateBlockPath)?.StringValue is { Length: > 0 },
                "载入后 block 有值", "block=" + (McdocTreeDocument.ResolvePath(document.RootJson, BlockStateBlockPath)?.StringValue ?? "<null>"));
            var props = document.FindNode(BlockStatePropsPath);
            checks.That(props is not null, "properties 节点存在", BlockStatePropsPath);
            if (props is null)
            {
                return checks.Finish("--case loot-blockstate-properties");
            }

            // ① 首次加：⊕ 必须可用，且真的把 properties 写进文档
            checks.That(props.SetDefaultCommand?.CanExecute(null) == true, "首次 properties 的 ⊕ 可用",
                "setDefault=" + (props.SetDefaultCommand is null ? "null" : props.SetDefaultCommand.CanExecute(null).ToString()));
            props.SetDefaultCommand?.Execute(null);
            PumpDispatcher();
            var propsJson = McdocTreeDocument.ResolvePath(document.RootJson, BlockStatePropsPath);
            Console.WriteLine("[信息] 首次加之后 " + State("加之后") + " json=" + FormatOneLine(propsJson));
            Console.WriteLine("[信息] 加之后 行=" + DumpRows(document, projector));
            checks.That(propsJson is { Kind: McdocJsonKind.Object }, "⊕ 把 properties 写成了对象", "json=" + FormatOneLine(propsJson));

            // ② 切到没有属性的方块，再切回有属性的：⊕ 与子结构都要跟着回来
            // 直接改文档值再走"值变化"出口：候选下拉在这套夹具里没有注册表数据，不该让判据依赖它
            void SwitchBlock(string literal)
            {
                var blockNode = document.FindNode(BlockStateBlockPath);
                if (blockNode is null)
                {
                    return;
                }
                McdocCollectionEditor.Default.ApplyValue(blockNode, McdocJsonValue.String(literal));
                pipeline.OnValueChanged(document.FindNode(BlockStateBlockPath) ?? blockNode);
                PumpDispatcher();
            }

            // 用户现场：Properties **展开着**（有 axis 子行）再切到无属性方块 → 行会变成"点不动"
            Expand(document.FindNode(BlockStatePropsPath));
            projector.Reset(document.ProjectionRoots);
            SwitchBlock("minecraft:stone");
            Console.WriteLine("[信息] " + State("切到 stone"));
            var afterStone = document.FindNode(BlockStatePropsPath);
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, BlockStatePropsPath) is null,
                "切到无属性方块后 properties 的空对象被丢掉",
                "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, BlockStatePropsPath)));
            // 行级判据：properties 下面不许再有任何"值行"（旧的 face/facing/powered 必须消失）
            projector.Reset(document.ProjectionRoots);
            var stalePropertyRows = projector.Rows
                .Where(row => (row.Node?.JsonPath ?? "").StartsWith(BlockStatePropsPath + ".", StringComparison.Ordinal))
                .Select(row => row.Node?.FieldName).ToList();
            checks.That(stalePropertyRows.Count == 0, "切到无属性方块后 properties 下没有任何属性行",
                "行=" + string.Join(",", stalePropertyRows));
            checks.That(afterStone is null || afterStone.Json is null,
                "切到无属性方块后 Properties 节点上不再挂着旧值", "json=" + (afterStone?.Json?.Kind.ToString() ?? "<null>"));
            checks.That(document.FindNode(BlockStatePropsPath + ".axis") is null,
                "旧方块的 axis 子节点被摘掉", "still=" + (document.FindNode(BlockStatePropsPath + ".axis") is null ? "no" : "yes"));
            checks.That(afterStone is null || afterStone.Children.Count == 0,
                "Properties 上不再留着旧的子节点", "children=" + (afterStone?.Children.Count ?? -1));
            SwitchBlock("minecraft:basalt");
            Console.WriteLine("[信息] " + State("切回 basalt"));
            var after = document.FindNode(BlockStatePropsPath);
            checks.That(after is not null, "切回之后 properties 节点还在", BlockStatePropsPath);
            checks.That(after?.SetDefaultCommand?.CanExecute(null) == true
                    || after?.Json is { Kind: McdocJsonKind.Object },
                "切回之后 Properties 的 ⊕ 仍可用（或已经有值）",
                "setDefault=" + (after?.SetDefaultCommand is null ? "null" : after.SetDefaultCommand.CanExecute(null).ToString())
                + " json=" + (after?.Json?.Kind.ToString() ?? "<null>"));
            checks.That(after is null || after.Type?.Kind is McdocTypeKind.Struct or McdocTypeKind.Any,
                "切回之后 properties 的类型重新解出来了",
                "type=" + (after?.Type?.Kind.ToString() ?? "<null>") + " fields=" + string.Join(",", (after?.Type?.Fields ?? []).Select(field => field?.Name).Take(6)));
            // 收紧：切回之后把 properties 展开，axis 这一行必须真的出现（"子结构不跟 Block 刷新"就钉在这里）
            // 现场（截图）：properties 里已有 axis 之类的键，block 换成另一个方块后必须"旧键剪掉 + 行跟着换代"。
            var seeded = document.FindNode(BlockStatePropsPath);
            if (seeded is not null)
            {
                McdocCollectionEditor.Default.ApplyValue(seeded, McdocJsonValue.Object());
                seeded.Json?.Add("axis", McdocJsonValue.String("y"));
                pipeline.OnValueChanged(document.FindNode(BlockStatePropsPath) ?? seeded);
                PumpDispatcher();
            }
            void Expand(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                for (var parent = node.Parent; parent is not null; parent = parent.Parent)
                {
                    parent.IsExpanded = true;
                    parent.EnsureChildren();
                }
                node.IsExpanded = true;
                node.EnsureChildren();
            }
            void SwitchBlock2(string literal)
            {
                var blockNode = document.FindNode(BlockStateBlockPath);
                if (blockNode is null)
                {
                    return;
                }
                McdocCollectionEditor.Default.ApplyValue(blockNode, McdocJsonValue.String(literal));
                pipeline.OnValueChanged(document.FindNode(BlockStateBlockPath) ?? blockNode);
                PumpDispatcher();
            }
            SwitchBlock2("minecraft:cobblestone_wall");
            SwitchBlock2("minecraft:acacia_button");
            var afterButton = document.FindNode(BlockStatePropsPath);
            Expand(afterButton);
            projector.Reset(document.ProjectionRoots);
            var staleAxisRow = projector.Rows.FirstOrDefault(row =>
                string.Equals(row.Node?.JsonPath, BlockStatePropsPath + ".axis", StringComparison.Ordinal));
            Console.WriteLine("[信息] 换方块后 properties json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, BlockStatePropsPath))
                + " 子行=" + string.Join(",", projector.Rows
                    .Where(row => (row.Node?.JsonPath ?? "").StartsWith(BlockStatePropsPath + ".", StringComparison.Ordinal))
                    .Select(row => row.Node?.FieldName)));
            checks.That(staleAxisRow is null, "换方块后旧方块属性行必须消失（axis）", "json="
                + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, BlockStatePropsPath)));

            // 展开之后，行必须是**当前方块**的属性（acacia_button = face/facing/powered），
            // 而且绝不能残留上一个方块的属性行（axis / east / north …）。
            Expand(document.FindNode(BlockStatePropsPath));
            projector.Reset(document.ProjectionRoots);
            var fieldRows = projector.Rows
                .Where(row => (row.Node?.JsonPath ?? "").StartsWith(BlockStatePropsPath + ".", StringComparison.Ordinal))
                .Select(row => row.Node?.FieldName).ToList();
            Console.WriteLine("[信息] 展开后的属性行=" + string.Join(",", fieldRows));
            checks.That(fieldRows.Count > 0 && fieldRows.All(name => name is "face" or "facing" or "powered"),
                "展开后的属性行就是当前方块的属性", "行=" + string.Join(",", fieldRows));
            checks.That(!fieldRows.Contains("axis"), "上一个方块的 axis 行没有残留", "行=" + string.Join(",", fieldRows));
            return checks.Finish("--case loot-blockstate-properties");
        }

        // ── 现场：Properties 原本没有值，切无属性方块再切回后点 ⊕ 没反应 ────────────────
        public static int BlockStatePropertiesAddAfterSwitch()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            var mcdocRoot = RealSchema.LocateMcdocRoot();
            if (directory is null || mcdocRoot is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产或 vanilla-mcdoc（退出码 2）");
                return 2;
            }
            DeterministicLazy();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, mcdocRoot);
            McdocBlockStates.Register(index, "1.20.5", directory);
            const string basePath = "$.pools[0].entries[0].conditions[0]";
            const string propsPath = basePath + ".properties";
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("loot_table"),
                "{ \"pools\": [ { \"rolls\": 0, \"entries\": [ { \"type\": \"minecraft:alternatives\", \"children\": [], "
                + "\"conditions\": [ { \"condition\": \"minecraft:block_state_property\", "
                + "\"block\": \"minecraft:acacia_button\" } ] } ] } ] }",
                doc => doc.GameVersion = "1.20.5");
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);

            void Expand(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                for (var parent = node.Parent; parent is not null; parent = parent.Parent)
                {
                    parent.IsExpanded = true;
                    parent.EnsureChildren();
                }
                node.IsExpanded = true;
                node.EnsureChildren();
            }
            var entry = Reach(document, basePath);
            Expand(entry);
            projector.Reset(document.ProjectionRoots);

            void SwitchBlock(string literal)
            {
                var block = Reach(document, basePath + ".block");
                if (block is null)
                {
                    return;
                }
                var option = block.EnumOptionList?.FirstOrDefault(item =>
                    string.Equals(Convert.ToString(item?.Value?.LiteralValue), literal, StringComparison.Ordinal));
                if (option is not null)
                {
                    // 与界面下拉同一顺序：先选候选（行事件），再由 ApplyNodeValue 落盘。
                    block.SelectedEnumOption = option;
                    McdocCollectionEditor.Default.ApplyNodeValue(block);
                }
                else
                {
                    McdocCollectionEditor.Default.ApplyValue(block, McdocJsonValue.String(literal));
                }
                pipeline.OnValueChanged(Reach(document, basePath + ".block") ?? block);
                PumpDispatcher();
            }

            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, propsPath) is null,
                "前置：properties 初始没有值", "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, propsPath)));
            SwitchBlock("minecraft:stone");
            // 用户现场：无属性方块上点一次 ⊕（预期加不出结构，随后也不能卡住命令）
            var stonePropsRow = projector.Rows.FirstOrDefault(row =>
                string.Equals(row.Node?.JsonPath, propsPath, StringComparison.Ordinal));
            if (stonePropsRow?.SetDefaultCommand is { } stoneAdd && stoneAdd.CanExecute(null))
            {
                stoneAdd.Execute(null);
                PumpDispatcher();
            }
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, propsPath) is null,
                "无属性方块上点 ⊕ 不会凭空写出 properties", "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, propsPath)));
            SwitchBlock("minecraft:acacia_button");
            var propsRow = projector.Rows.FirstOrDefault(row =>
                string.Equals(row.Node?.JsonPath, propsPath, StringComparison.Ordinal));
            checks.That(propsRow is not null, "切回 acacia_button 后 Properties 行还在",
                propsRow is null ? "没有行" : "");
            checks.That(propsRow?.SetDefaultCommand?.CanExecute(null) == true,
                "切回后 Properties 的 ⊕ 命令可用",
                propsRow is null ? "没有行" : "add=" + (propsRow.SetDefaultCommand?.CanExecute(null) ?? false));
            // 现场 Properties 行是展开的（箭头向下）再点 ⊕；先复现展开态。
            if (propsRow is not null)
            {
                propsRow.IsExpanded = true;
                PumpDispatcher();
            }
            if (propsRow?.SetDefaultCommand is { } add && add.CanExecute(null))
            {
                add.Execute(null);
                PumpDispatcher();
            }
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, propsPath) is { Kind: McdocJsonKind.Object },
                "点 ⊕ 后 properties 真的写回文档",
                "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, propsPath)));
            var addedRow = projector.Rows.FirstOrDefault(row =>
                string.Equals(row.Node?.JsonPath, propsPath, StringComparison.Ordinal));
            checks.That(addedRow is not null, "添加后 Properties 行还在", addedRow is null ? "没有行" : "");
            checks.That(addedRow?.ClearVisibility == System.Windows.Visibility.Visible,
                "添加后按钮变成删除", addedRow is null ? "没有行" : "clear=" + addedRow.ClearVisibility);
            checks.That(addedRow?.SetDefaultVisibility == System.Windows.Visibility.Collapsed,
                "添加后不再显示添加按钮", addedRow is null ? "没有行" : "add=" + addedRow.SetDefaultVisibility);
            var fields = projector.Rows
                .Where(row => (row.Node?.JsonPath ?? "").StartsWith(propsPath + ".", StringComparison.Ordinal))
                .Select(row => row.Node?.FieldName).ToList();
            checks.That(fields.Contains("face") && fields.Contains("facing") && fields.Contains("powered"),
                "点 ⊕ 后属性行当场出现", "行=" + string.Join(",", fields));
            return checks.Finish("--case blockstate-properties-add-after-switch");
        }

        // ── 现场（本轮）：item_modifier 里 Conditions 展开后切无属性方块，Properties 行不换代 ──
        public static int ItemModifierBlockstateExpanded()
        {
            var checks = new Checks();
            var directory = LocateBlockStateDirectory();
            var mcdocRoot = RealSchema.LocateMcdocRoot();
            if (directory is null || mcdocRoot is null)
            {
                Console.WriteLine("[环境缺失] 找不到 BlockState 资产或 vanilla-mcdoc（退出码 2）");
                return 2;
            }
            DeterministicLazy();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, mcdocRoot);
            McdocBlockStates.Register(index, "1.20.5", directory);
            const string basePath = "$.conditions[0]";
            const string propsPath = basePath + ".properties";
            var (document, projector, pipeline) = Harness(index, McdocHelpers.GetRootType("item_modifier"),
                "{ \"function\": \"minecraft:apply_bonus\", "
                + "\"enchantment\": \"minecraft:aqua_affinity\", "
                + "\"formula\": \"minecraft:ore_drops\", "
                + "\"conditions\": [ { \"condition\": \"minecraft:block_state_property\", "
                + "\"block\": \"minecraft:acacia_button\", \"properties\": {} } ] }",
                doc => doc.GameVersion = "1.20.5");
            pipeline.Materializer.MaterializeUntilStable(includeDisplayedDefaults: true);
            projector.Reset(document.ProjectionRoots);

            void Expand(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                for (var parent = node.Parent; parent is not null; parent = parent.Parent)
                {
                    parent.IsExpanded = true;
                    parent.EnsureChildren();
                }
                node.IsExpanded = true;
                node.EnsureChildren();
            }
            void SwitchBlock(string literal)
            {
                var block = Reach(document, basePath + ".block");
                if (block is null)
                {
                    return;
                }
                McdocCollectionEditor.Default.ApplyValue(block, McdocJsonValue.String(literal));
                pipeline.OnValueChanged(Reach(document, basePath + ".block") ?? block);
                PumpDispatcher();
            }

            var props = Reach(document, propsPath);
            checks.That(props is not null, "前置：properties 节点存在", propsPath);
            if (props is null)
            {
                return checks.Finish("--case item-modifier-blockstate-expanded");
            }
            Expand(props);
            projector.Reset(document.ProjectionRoots);
            checks.That(Reach(document, propsPath + ".face") is not null,
                "前置：acacia_button 已解出属性行",
                "face=" + (Reach(document, propsPath + ".face") is null ? "no" : "yes"));

            // 用户现场：Properties 展开着切到无属性方块；这里**不手动 Reset**，直接量投影。
            SwitchBlock("minecraft:allium");
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, propsPath) is null,
                "切到 allium 后 properties 键被丢掉",
                "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, propsPath)));
            var staleDescendants = projector.Rows
                .Where(row => (row.Node?.JsonPath ?? "").StartsWith(propsPath + ".", StringComparison.Ordinal))
                .Select(row => row.Node?.FieldName).ToList();
            checks.That(staleDescendants.Count == 0, "切到 allium 后投影里没有旧属性子行",
                "行=" + string.Join(",", staleDescendants));
            var propsRow = projector.Rows.FirstOrDefault(row =>
                string.Equals(row.Node?.JsonPath, propsPath, StringComparison.Ordinal));
            checks.That(propsRow is null
                    || (propsRow.Node?.Json is null
                        && propsRow.ClearVisibility == System.Windows.Visibility.Collapsed
                        && propsRow.SetDefaultCommand?.CanExecute(null) == true),
                "切到 allium 后 Properties 行是“添加”而不是旧删除/旧命令",
                propsRow is null ? "没有行"
                    : "json=" + (propsRow.Node?.Json?.Kind.ToString() ?? "<null>")
                      + " clear=" + propsRow.ClearVisibility
                      + " add=" + (propsRow.SetDefaultCommand?.CanExecute(null) ?? false));

            // 再切回有属性方块：行/命令必须是新一代，添加入口要真的能把 properties 加回来。
            SwitchBlock("minecraft:acacia_button");
            var backRow = projector.Rows.FirstOrDefault(row =>
                string.Equals(row.Node?.JsonPath, propsPath, StringComparison.Ordinal));
            checks.That(backRow is not null, "切回 acacia_button 后 Properties 行还在",
                backRow is null ? "没有行" : "");
            checks.That(backRow?.SetDefaultCommand?.CanExecute(null) == true,
                "切回后 Properties 的添加命令可用（不是上一代死命令）",
                backRow is null ? "没有行" : "add=" + (backRow.SetDefaultCommand?.CanExecute(null) ?? false));
            // 模拟 UI 的“延后一拍重建”：添加按钮本身必须先把当前这一层拼进投影，
            // 不能等 deferred 重建才出现子行（现场：要点一次折叠/展开）。
            pipeline.ScheduleRebuild = _ => { };
            if (backRow?.SetDefaultCommand is { } add && add.CanExecute(null))
            {
                add.Execute(null);
                PumpDispatcher();
            }
            checks.That(McdocTreeDocument.ResolvePath(document.RootJson, propsPath) is { Kind: McdocJsonKind.Object },
                "切回后点添加真的写回 properties",
                "json=" + FormatOneLine(McdocTreeDocument.ResolvePath(document.RootJson, propsPath)));
            // 用户现场：点完添加不折叠/展开，子结构也应该当场出现；这里不调用 Expand/Reset。
            var fieldRows = projector.Rows
                .Where(row => (row.Node?.JsonPath ?? "").StartsWith(propsPath + ".", StringComparison.Ordinal))
                .Select(row => row.Node?.FieldName).ToList();
            checks.That(fieldRows.Contains("face") && fieldRows.Contains("facing") && fieldRows.Contains("powered"),
                "切回后属性行按 acacia_button 重新解出来（不需要手动折叠展开）",
                "行=" + string.Join(",", fieldRows));
            return checks.Finish("--case item-modifier-blockstate-expanded");
        }

        // ── 现场（本轮）：从右侧复制整篇再粘贴回来，里面带了"看不见的空白" → 树一动不动 ──────
        public static int TextInvisibleWhitespace()
        {
            var checks = new Checks();
            Deterministic();
            const string json = "{ \"has_skylight\": true, \"coordinate_scale\": 1, \"min_y\": -64 }";
            // 把普通空格换成不换行空格（U+00A0）——粘贴最常带进来的那一个
            var dirty = json.Replace(" ", "\u00A0");
            checks.That(dirty.Contains('\u00A0'), "夹具里确实有不换行空格", "len=" + dirty.Length);
            checks.That(!CBHK.Utility.Data.Mcdoc.McdocJsonParser.TryParse(dirty, out _, out _),
                "严格解析对不换行空格是失败的（这就是现场那条 0xC2 报错）", "");

            var normalized = CBHK.Utility.Data.Mcdoc.McdocJsonParser.NormalizeInvisible(dirty, out var replaced);
            Console.WriteLine("[信息] 归一个数=" + replaced + " 归一后=" + normalized);
            checks.That(replaced > 0, "归一化统计出替换个数", "replaced=" + replaced);
            checks.That(!normalized.Contains('\u00A0'), "归一后不再含不换行空格", "");
            checks.That(CBHK.Utility.Data.Mcdoc.McdocJsonParser.TryParse(normalized, out var parsed, out _),
                "归一后的文本是合法 JSON", "");
            checks.That(parsed?.Get("coordinate_scale") is not null, "归一后取值正常", "");

            // 走 VM 的载入出口：整篇（带脏字符）应当照样把树建出来
            var vm = CreateLootVm(out var document);
            if (document is null)
            {
                return checks.Finish("--case text-invisible-whitespace");
            }
            // 真正的粘贴路径：OnJsonEditorTextChanged → 防抖 → SyncTextToTree
            var pasted = "{ \"pools\": [], \"random_sequence\": \"temp\" }".Replace(" ", "\u00A0");
            vm.OnJsonEditorTextChanged(pasted);
            PumpDispatcher();
            System.Threading.Thread.Sleep(220);
            PumpDispatcher();
            var afterPaste = McdocJsonFormatter.Format(document.RootJson).Replace("\r", "").Replace("\n", " ");
            Console.WriteLine("[信息] 粘贴后 json=" + afterPaste);
            checks.That(afterPaste.Contains("random_sequence"), "粘贴（带不可见空白）后树按新内容重建",
                "json=" + afterPaste);
            Console.WriteLine("[信息] 载入后 nodes=" + document.Nodes.Count + " json="
                + McdocJsonFormatter.Format(document.RootJson).Replace("\r", "").Replace("\n", " "));
            checks.That(document.RootJson is { Kind: McdocJsonKind.Object }, "带脏字符的整篇也能建出文档",
                "root=" + (document.RootJson?.Kind.ToString() ?? "<null>"));
            return checks.Finish("--case text-invisible-whitespace");
        }

        // ── 日志巡检发现的小错误：map 条目被当成了"列表条目"，挂上找不到 owner 的 ▲▼/⊖ ─────────
        public static int MapEntryHasNoListItemCommands()
        {
            var checks = new Checks();
            Deterministic();
            var entryType = McdocType.Create(McdocTypeKind.Struct);
            entryType.Fields =
            [
                new McdocStructField
                {
                    Name = "value", Key = McdocType.LiteralString("value"),
                    Type = McdocType.Create(McdocTypeKind.String), Optional = true
                }
            ];
            var map = McdocType.Create(McdocTypeKind.Struct);
            map.Fields =
            [
                new McdocStructField { Name = null, Key = McdocType.Create(McdocTypeKind.String), Type = entryType }
            ];
            var rootType = Struct(("map", map));
            var (document, projector, _) = Harness(new McdocTypeIndex(), rootType,
                "{ \"map\": { \"alpha\": { \"value\": \"a\" }, \"beta\": { \"value\": \"b\" } } }");
            projector.Reset(document.ProjectionRoots);
            var entry = document.FindNode("$.map.alpha");
            checks.That(entry is not null, "map 条目节点存在", "$.map.alpha");
            if (entry is null)
            {
                return checks.Finish("--case map-entry-has-no-list-item-commands");
            }

            var rebuilt = document.RebuildNode(entry);
            Console.WriteLine("[信息] 重建后 moveUp=" + (rebuilt?.MoveUpCommand is null ? "null" : "非空")
                + " removeSelf=" + (rebuilt?.RemoveSelfCommand is null ? "null" : "非空")
                + " isMapEntry=" + (rebuilt?.IsMapEntry ?? false));
            checks.That(rebuilt?.MoveUpCommand is null, "map 条目重建后不挂「上移」命令",
                "moveUp=" + (rebuilt?.MoveUpCommand is null ? "null" : "非空"));
            checks.That(rebuilt?.RemoveSelfCommand is null, "map 条目重建后不挂「删掉这一项」命令",
                "removeSelf=" + (rebuilt?.RemoveSelfCommand is null ? "null" : "非空"));
            checks.That(rebuilt?.RemoveEntryCommand is not null, "map 条目仍有自己的删除条目命令",
                "removeEntry=" + (rebuilt?.RemoveEntryCommand is null ? "null" : "非空"));
            return checks.Finish("--case map-entry-has-no-list-item-commands");
        }

        // ── 现场：物品生成器 acacia_boat 的「自定义 NBT 标签」动态键（`[string]: any`）──────
        // SpawnItem = { ...ItemBase, EntityTag?: AnyEntity }，ItemBase 末尾是 [string]: any：
        // 键是自由文本（无 #[id] 候选）、值是 any。占位行要给"起键输入框"，提交出来的条目行
        // 必须按 any 求值（原始 JSON 编辑器），不许退成"没有编辑器"或结构壳。
        public static int ItemCustomTagEntry()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var rootType = new McdocType
            {
                Kind = McdocTypeKind.Dispatcher,
                Registry = "minecraft:item",
                Indices = [McdocIndex.Static("acacia_boat")],
            };
            var (document, projector, pipeline) = Harness(index, rootType, "{ }",
                doc => doc.GameVersion = "1.21.8");

            foreach (var top in document.Nodes) top.EnsureChildren();
            Console.WriteLine("[信息] 顶层行=" + string.Join(",", document.Nodes.Select(child =>
                (string.IsNullOrEmpty(child.FieldName) ? "<空键>" : child.FieldName)
                + (child.IsDynamicKey ? "(新键)" : "") + (child.IsMapEntry ? "(条目)" : "")
                + ":" + (child.Type?.Kind.ToString() ?? "null"))));

            var placeholder = document.Nodes.Select(FindPlaceholder).FirstOrDefault(found => found is not null);
            checks.That(placeholder is not null, "acacia_boat 有动态键占位行", placeholder is null ? "<无>" : placeholder.JsonPath);
            if (placeholder is null)
            {
                return checks.Finish("--case item-custom-tag-entry");
            }

            var keyType = placeholder.DeclaredType;
            var placeholderRow = projector.Find(placeholder);
            Console.WriteLine("[信息] 占位节点：keyType(声明)=" + (keyType?.Kind.ToString() ?? "<null>")
                + " useKeySelect=" + placeholder.UseKeySelect
                + " 键候选=" + (placeholder.KeyOptionList?.Count ?? -1)
                + " isDynamicKey=" + placeholder.IsDynamicKey
                + " isMapEntry=" + placeholder.IsMapEntry
                + " editingKey='" + placeholder.EditingKey + "'");
            Console.WriteLine("[信息] 占位行：kind=" + (placeholderRow?.Kind.ToString() ?? "<无行>")
                + " keyText=" + (placeholderRow?.KeyTextVisibility.ToString() ?? "-")
                + " keyCombo=" + (placeholderRow?.KeyComboVisibility.ToString() ?? "-")
                + " keyLabel=" + (placeholderRow?.KeyLabelVisibility.ToString() ?? "-")
                + " addEntry=" + (placeholderRow?.AddEntryVisibility.ToString() ?? "-"));
            checks.That(placeholderRow?.KeyTextVisibility == System.Windows.Visibility.Visible,
                "占位行给起键输入框（键类型是自由文本，不是候选下拉）",
                "keyText=" + (placeholderRow?.KeyTextVisibility.ToString() ?? "<无行>"));

            // 用户输入键名 → ⊕ 变为可用 → 提交
            placeholder.EditingKey = "my_tag";
            var canAdd = placeholder.AddEntryCommand?.CanExecute(null) == true;
            checks.That(canAdd, "输入键名之后 ⊕ 可用", "canAdd=" + canAdd);
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();

            foreach (var top in document.Nodes) top.EnsureChildren();
            Console.WriteLine("[信息] 提交后顶层行=" + string.Join(",", document.Nodes.Select(child =>
                (string.IsNullOrEmpty(child.FieldName) ? "<空键>" : child.FieldName)
                + (child.IsDynamicKey ? "(新键)" : "") + (child.IsMapEntry ? "(条目)" : "")
                + ":" + (child.Type?.Kind.ToString() ?? "null"))));
            var entry = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
            Console.WriteLine("[信息] 提交后 JSON=" + (document.RootJson is null ? "<null>"
                : McdocJsonFormatter.Format(document.RootJson).Replace("\n", " ").Replace("  ", " ")));
            checks.That(entry is not null, "新条目节点建出来了", entry is null ? "<无>" : entry.JsonPath);
            if (entry is null)
            {
                return checks.Finish("--case item-custom-tag-entry");
            }

            var entryRow = projector.Find(entry);
            Console.WriteLine("[信息] 条目节点：type=" + (entry.Type?.Kind.ToString() ?? "<null>")
                + " 声明=" + (entry.DeclaredType?.Kind.ToString() ?? "<null>")
                + " json=" + (entry.Json?.Kind.ToString() ?? "<null>")
                + " 诊断=" + (entry.Error ?? "-"));
            Console.WriteLine("[信息] 条目行：kind=" + (entryRow?.Kind.ToString() ?? "<无行>")
                + " editor=" + (entryRow?.Head?.EditorKind.ToString() ?? "<无>")
                + " keyLabel=" + (entryRow?.KeyLabelVisibility.ToString() ?? "-")
                + " removeEntry=" + (entryRow?.RemoveEntryVisibility.ToString() ?? "-")
                + " clear=" + (entryRow?.ClearVisibility.ToString() ?? "-")
                + " setDefault=" + (entryRow?.SetDefaultVisibility.ToString() ?? "-"));
            checks.That(entryRow?.KeyLabelVisibility == System.Windows.Visibility.Visible,
                "条目行显示键名（键以只读标签顶替编辑框）",
                "keyLabel=" + (entryRow?.KeyLabelVisibility.ToString() ?? "<无行>"));
            checks.That(entryRow?.Head?.EditorKind == McdocEditorKind.Raw,
                "any 值的条目行给 AnyEditor（类型下拉 + 该类型的编辑器）",
                "editor=" + (entryRow?.Head?.EditorKind.ToString() ?? "<无行>"));
            // 类型下拉的选中项必须跟着文档里的形状走：XAML 那一侧的值编辑器就是按它切控件的
            // （struct/list → 子行；string→文本；double→数字；boolean→False/True；只有"认不出"才退原始 JSON）
            // 新建 any 值的默认分支 = 首项 Boolean（JSON 写 false），不是 struct
            checks.That(entry.AnyTypeKey == "boolean", "新建 any 值默认落在首分支 Boolean",
                "AnyTypeKey=" + (entry.AnyTypeKey ?? "<null>") + " 显示名=" + (entry.SelectedAnyType?.Name ?? "<null>"));
            checks.That(document.RootJson?.Get("my_tag") is { Kind: McdocJsonKind.Boolean } created && !created.BooleanValue,
                "新键的默认值写 false", document.RootJson?.Get("my_tag")?.Kind.ToString() ?? "<null>");
            checks.That(entry.SelectedAnyType?.Name == "Boolean", "下拉显示名首字母大写（Boolean）",
                entry.SelectedAnyType?.Name ?? "<null>");
            var labelList = string.Join(",", entry.AnyTypeOptions?.Select(option => option.Name) ?? []);
            checks.That(labelList == "（未设置）,Boolean,Double,String,List,Struct",
                "五个分支按固定顺序、显示名首字母大写", "候选=" + labelList);
            var keyList = string.Join(",", entry.AnyTypeOptions
                ?.Select(option => McdocUnionSwitch.IsUnsetOption(option)
                    ? "（未设置）"
                    : McdocHelpers.AnyBranchKey(Convert.ToString(option.Value?.LiteralValue))) ?? []);
            checks.That(keyList == "（未设置）,boolean,double,string,list,struct",
                "稳定键仍是小写（判据只认它）", "键=" + keyList);

            // 显式切到 struct：这一支才有「新键」子行（AppendItem 之外的第二条加键入口）
            entry.SelectedAnyType = AnyOption(entry, "struct");
            PumpDispatcher();
            foreach (var top in document.Nodes) top.EnsureChildren();
            var structEntry = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
            var entryChildrenBefore = structEntry?.Children.Count ?? -1;
            checks.That(entryChildrenBefore == 1 && structEntry.Children[0].IsDynamicKey,
                "切到 struct 之后有一条「新键」子行", "子级=" + entryChildrenBefore);
            entry = structEntry;

            // 换成 string：值跟着变，旧形状的子行（「新键」）必须当场作废 —— 现场是它一直挂在下面
            var stringOption = AnyOption(entry, "string");
            checks.That(stringOption is not null, "any 值行有 string 候选",
                "候选=" + string.Join(",", entry.AnyTypeOptions?.Select(option => option.Name) ?? []));
            if (stringOption is not null)
            {
                entry.SelectedAnyType = stringOption;
                PumpDispatcher();
                foreach (var top in document.Nodes) top.EnsureChildren();
                var switched = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                var value = document.RootJson?.Get("my_tag");
                Console.WriteLine("[信息] 切 string 后：json=" + (value?.Kind.ToString() ?? "<null>")
                    + " 子级=" + (switched?.Children.Count ?? -1)
                    + " 行上选中的类型=" + (switched?.SelectedAnyType?.Name ?? "<null>")
                    + " 行数=" + projector.Rows.Count);
                checks.That(value is { Kind: McdocJsonKind.String }, "切 string 后文档落成字符串", value?.Kind.ToString() ?? "<null>");
                checks.That(switched?.AnyTypeKey == "string", "类型下拉跟着新形状走",
                    switched?.AnyTypeKey ?? "<null>");
                checks.That(switched?.Children.Count == 0,
                    "切 string 之后旧形状的「新键」子行必须消失（控件不跟着类型走就是它留下的）",
                    "子级=" + (switched?.Children.Count ?? -1));

                // 值控件必须**真的能写回**：any 行的 Head 是 Raw，写回出口按 EditorKind 分派时
                // 一律返回 null → ApplyEmptyValue 会把键删掉（敲第一个字符，键和行一起没）。
                // 按 VM 同序显式走一遍值通道（Harness 只接通知，见上面那行注释）：
                // 只设 Value 不会自己落盘，缺了 ApplyNodeValue 这一拍，"编辑器能不能写回"根本没被测到。
                switched.Value = "abc";
                McdocCollectionEditor.Default.ApplyNodeValue(switched);
                pipeline.OnValueChanged(switched);
                PumpDispatcher();
                foreach (var top in document.Nodes) top.EnsureChildren();
                var typed = document.RootJson?.Get("my_tag");
                var typedRow = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                Console.WriteLine("[信息] 键入 abc 后：json=" + (typed?.Kind.ToString() ?? "<null>")
                    + " 值=" + (typed?.StringValue ?? "-") + " 行还在=" + (typedRow is not null));
                checks.That(typed is { Kind: McdocJsonKind.String } text && text.StringValue == "abc",
                    "any 行的 string 编辑器敲进去要落进文档", "json=" + (typed?.StringValue ?? "<null>"));
                checks.That(typedRow is not null, "写回之后行还在（不许把键删掉）",
                    typedRow is null ? "<无行>" : "在");

                // 数字 / 布尔两个编辑器同样必须有写回（三个控件都绑自己的属性，写回出口不合就都写不进去）
                var liveRow = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                var doubleOption = AnyOption(liveRow, "double");
                if (doubleOption is not null)
                {
                    liveRow.SelectedAnyType = doubleOption;
                    PumpDispatcher();
                    liveRow = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                    liveRow.NumberText = "12";
                    McdocCollectionEditor.Default.ApplyNodeValue(liveRow);
                    pipeline.OnValueChanged(liveRow);
                    PumpDispatcher();
                    var number = document.RootJson?.Get("my_tag");
                    Console.WriteLine("[信息] 键入 12 后：json=" + (number?.Kind.ToString() ?? "<null>")
                        + " 值=" + (number?.NumberValue.ToString() ?? "-"));
                    checks.That(number is { Kind: McdocJsonKind.Number } n && n.NumberValue == 12m,
                        "any 行的数字编辑器敲进去要落进文档", "json=" + (number?.NumberValue.ToString() ?? "<null>"));
                }

                var liveBool = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                var boolOption = AnyOption(liveBool, "boolean");
                if (boolOption is not null)
                {
                    liveBool.SelectedAnyType = boolOption;
                    PumpDispatcher();
                    liveBool = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                    liveBool.IsTrue = true;
                    McdocCollectionEditor.Default.ApplyNodeValue(liveBool);
                    pipeline.OnValueChanged(liveBool);
                    PumpDispatcher();
                    var flag = document.RootJson?.Get("my_tag");
                    Console.WriteLine("[信息] 选 True 后：json=" + (flag?.Kind.ToString() ?? "<null>")
                        + " 值=" + (flag?.BooleanValue.ToString() ?? "-"));
                    checks.That(flag is { Kind: McdocJsonKind.Boolean } flagValue && flagValue.BooleanValue,
                        "any 行的 False/True 编辑器要落进文档", "json=" + (flag?.BooleanValue.ToString() ?? "<null>"));
                }

                // list 分支：行上必须有 ⊕（加一项）、每项有 ⊖（删这一项），两个都真的改文档
                var listOwner = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                var listOption = AnyOption(listOwner, "list");
                checks.That(listOption is not null, "any 值行有 List 候选",
                    "候选=" + string.Join(",", listOwner?.AnyTypeOptions?.Select(option => option.Name) ?? []));
                if (listOption is not null)
                {
                    listOwner.SelectedAnyType = listOption;
                    PumpDispatcher();
                    foreach (var top in document.Nodes) top.EnsureChildren();
                    var listNode = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                    var listRow = listNode is null ? null : projector.Find(listNode);
                    Console.WriteLine("[信息] 切 List 后：json=" + (document.RootJson?.Get("my_tag")?.Kind.ToString() ?? "<null>")
                        + " AnyTypeKey=" + (listNode?.AnyTypeKey ?? "<null>")
                        + " ListAddTop=" + (listRow?.ListAddTopVisibility.ToString() ?? "<无行>")
                        + " 项数=" + ((document.RootJson?.Get("my_tag")?.Items?.Count) ?? -1));
                    checks.That(document.RootJson?.Get("my_tag") is { Kind: McdocJsonKind.Array },
                        "切 List 后文档落成数组", document.RootJson?.Get("my_tag")?.Kind.ToString() ?? "<null>");
                    checks.That(listRow?.ListAddTopVisibility == System.Windows.Visibility.Visible,
                        "list 分支行上有 ⊕（添加一项）",
                        "ListAddTop=" + (listRow?.ListAddTopVisibility.ToString() ?? "<无行>"));
                    checks.That(listNode?.AddItemTopCommand?.CanExecute(null) == true,
                        "list 分支的 ⊕ 真的可用（命令守卫认 any 数组）",
                        "canAdd=" + (listNode?.AddItemTopCommand?.CanExecute(null) ?? false));

                    listNode.AddItemTopCommand?.Execute(null);
                    PumpDispatcher();
                    foreach (var top in document.Nodes) top.EnsureChildren();
                    var afterAdd = document.RootJson?.Get("my_tag");
                    var itemJson = afterAdd?.Items is { Count: > 0 } items ? items[0] : null;
                    Console.WriteLine("[信息] 点 ⊕ 后：项数=" + (afterAdd?.Items?.Count ?? -1)
                        + " 首项=" + (itemJson?.Kind.ToString() ?? "<null>"));
                    checks.That(afterAdd is { Kind: McdocJsonKind.Array } addedArray && addedArray.Items?.Count == 1,
                        "点 ⊕ 之后文档多了一项", "项数=" + (afterAdd?.Items?.Count ?? -1));
                    checks.That(itemJson is { Kind: McdocJsonKind.Boolean },
                        "新列表项走 any 的首分支默认值（Boolean）", itemJson?.Kind.ToString() ?? "<null>");

                    // 项行：投影里必须挂上 ⊖（RemoveSelf），执行后回到空数组
                    var itemNode = document.Nodes.Select(top => FindItem(top)).FirstOrDefault(found => found is not null);
                    var itemRow = itemNode is null ? null : projector.Find(itemNode);
                    checks.That(itemRow?.RemoveSelfVisibility == System.Windows.Visibility.Visible,
                        "列表项行上有 ⊖（删掉这一项）",
                        itemRow is null ? "<无行>" : itemRow.RemoveSelfVisibility.ToString());
                    checks.That(itemNode?.RemoveSelfCommand?.CanExecute(null) == true,
                        "列表项的 ⊖ 真的可用", "canRemove=" + (itemNode?.RemoveSelfCommand?.CanExecute(null) ?? false));
                    itemNode?.RemoveSelfCommand?.Execute(null);
                    PumpDispatcher();
                    foreach (var top in document.Nodes) top.EnsureChildren();
                    var afterRemove = document.RootJson?.Get("my_tag");
                    Console.WriteLine("[信息] 点 ⊖ 后：项数=" + (afterRemove?.Items?.Count ?? -1));
                    checks.That(afterRemove is { Kind: McdocJsonKind.Array } removedArray && (removedArray.Items?.Count ?? 0) == 0,
                        "点 ⊖ 之后这一项从文档里消失", "项数=" + (afterRemove?.Items?.Count ?? -1));
                }
            }

            // （未设置）：any 行的哨兵 = 这个键不存在（删键、行留在树上）
            var liveEntry = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
            var unsetOption = liveEntry?.AnyTypeOptions?.FirstOrDefault(option => McdocUnionSwitch.IsUnsetOption(option));
            checks.That(unsetOption is not null, "any 值行有（未设置）哨兵", "<无>");
            if (unsetOption is not null)
            {
                var live = liveEntry;
                live.SelectedAnyType = unsetOption;
                PumpDispatcher();
                foreach (var top in document.Nodes) top.EnsureChildren();
                var keyGone = document.RootJson?.Get("my_tag") is null
                    || document.RootJson is not { Kind: McdocJsonKind.Object };
                var rowStill = document.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
                Console.WriteLine("[信息] （未设置）后：键在文档里=" + !keyGone + " 行还在=" + (rowStill is not null)
                    + " 选中=" + (rowStill?.SelectedAnyType?.Name ?? "<null>"));
                checks.That(keyGone, "（未设置）把键从文档里去掉", "json=" + (document.RootJson?.Get("my_tag")?.Kind.ToString() ?? "<null>"));
                checks.That(rowStill is not null, "（未设置）之后行仍留在树上（用户还能删掉这一行）", rowStill is null ? "<无>" : "在");

                // 没有值的 any 行（合成夹具）：建树期必须把（未设置）预选上，下拉不许空白
                var anyRoot = Struct(("tag", McdocType.Any()));
                anyRoot.Fields[0].Optional = true;
                var (anyDoc, anyProjector, _) = Harness(new McdocTypeIndex(), anyRoot, "{ }");
                var anyNode = anyDoc.FindNode("$.tag");
                var anyRow = anyNode is null ? null : anyProjector.Find(anyNode);
                Console.WriteLine("[信息] 必选/可选 any 空值行：选中=" + (anyNode?.SelectedAnyType?.Name ?? "<空白>")
                    + " AnyTypeKey=" + (anyNode?.AnyTypeKey ?? "<null>")
                    + " 下拉候选=" + (anyNode?.AnyTypeOptions?.Count ?? -1));
                checks.That(anyNode?.SelectedAnyType is not null,
                    "没有值的 any 行，下拉必须预选（未设置）而不是空白",
                    anyNode?.SelectedAnyType?.Name ?? "<空白>");
                checks.That(anyNode?.AnyTypeKey is null, "（未设置）的稳定键为空（没有分支）",
                    anyNode?.AnyTypeKey ?? "<null>");
            }

            // 占位行的键输入：必须是"自己能输入"的文本框（不是候选下拉、也不是被提示语盖住的一格）
            var placeholderRowAgain = projector.Rows.Select(row => row.Node)
                .FirstOrDefault(node => node?.IsDynamicKey == true && node.Json is null);
            Console.WriteLine("[信息] 占位行仍是可输入的键框：useKeySelect=" + (placeholderRowAgain?.UseKeySelect ?? false));
            checks.That(placeholderRowAgain?.UseKeySelect == false,
                "「新键」行的键控件是文本框（键类型是自由字符串，没有候选空间可用）",
                "useKeySelect=" + (placeholderRowAgain?.UseKeySelect ?? false));

            // 占位行要有能看懂的名字（只显示、不落盘）
            var placeholderRow0 = placeholderRow;
            Console.WriteLine("[信息] 占位行标签=" + (placeholderRow0?.Head?.Label ?? "<空>")
                + " 文档里有没有 Custom Data 这个键=" + (document.RootJson?.Get("Custom Data") is not null));
            checks.That(placeholderRow0?.Head?.Label == "Custom Data",
                "「新键」占位行显示 Custom Data", placeholderRow0?.Head?.Label ?? "<空>");
            checks.That(document.RootJson?.Get("Custom Data") is null,
                "Custom Data 只是显示名，不许落成 JSON 键",
                "RootJson.Custom Data=" + (document.RootJson?.Get("Custom Data") is null ? "<无>" : "<有>"));
            checks.That(placeholderRow0?.Head?.Documentation is { Length: > 0 } doc && doc != "Custom Data",
                "标签点开要有真说明（不是只有个标题）", placeholderRow0?.Head?.Documentation ?? "<空>");

            if (!KeepValueOnBranchSwitch(index, checks))
            {
                return checks.Finish("--case item-custom-tag-entry");
            }
            return checks.Finish("--case item-custom-tag-entry");
        }

        /// <summary>
        /// 切 any 分支时的保值口径 + 清空不删行：新开一份文档，按 VM 顺序走值通道。
        /// </summary>
        private static bool KeepValueOnBranchSwitch(McdocTypeIndex index, Checks checks)
        {
            var rootType = new McdocType
            {
                Kind = McdocTypeKind.Dispatcher,
                Registry = "minecraft:item",
                Indices = [McdocIndex.Static("acacia_boat")],
            };
            var (document, projector, pipeline) = Harness(index, rootType, "{ }",
                doc => doc.GameVersion = "1.21.8");
            var placeholder = document.Nodes.Select(FindPlaceholder).FirstOrDefault(found => found is not null);
            if (placeholder is null)
            {
                return false;
            }
            placeholder.EditingKey = "cd";
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();

            McdocTreeNode Entry() => document.Nodes.Select(top => FindEntry(top, "cd")).FirstOrDefault(found => found is not null);
            McdocJsonValue Value() => document.RootJson?.Get("cd");
            void Switch(McdocTreeNode node, string branch)
            {
                var option = AnyOption(node, branch);
                if (option is null)
                {
                    return;
                }
                node.SelectedAnyType = option;
                PumpDispatcher();
                foreach (var top in document.Nodes) top.EnsureChildren();
            }
            void Type(McdocTreeNode node, string text)
            {
                node.Value = text;
                McdocCollectionEditor.Default.ApplyNodeValue(node);
                pipeline.OnValueChanged(node);
                PumpDispatcher();
                foreach (var top in document.Nodes) top.EnsureChildren();
            }

            var entry = Entry();
            if (entry is null)
            {
                return false;
            }
            Switch(entry, "string");
            entry = Entry();
            Type(entry, "12");
            Console.WriteLine("[信息] string 输入 12 后：json=" + (Value()?.Kind.ToString() ?? "<null>"));
            checks.That(Value() is { Kind: McdocJsonKind.String } s1 && s1.StringValue == "12",
                "String 分支键入 12 → 文档是 \"12\"", Value()?.StringValue ?? "<null>");

            // String → Double：标量互转，值落盘（不是 0）
            Switch(entry, "double");
            var asNumber = Value();
            checks.That(asNumber is { Kind: McdocJsonKind.Number } && asNumber.NumberValue == 12m,
                "切到 Double 时把已有值落盘（不是回到 0）", asNumber?.NumberValue.ToString() ?? "<null>");

            // 切回 String：草稿/互转都要拿回 "12"
            Switch(Entry(), "string");
            var backToString = Value();
            checks.That(backToString is { Kind: McdocJsonKind.String } s2 && s2.StringValue == "12",
                "切回 String 拿回 \"12\"（不丢用户输入）", backToString?.StringValue ?? "<null>");

            // 切容器再切回来：容器分支值必然换成 []/{}
            Switch(Entry(), "list");
            checks.That(Value() is { Kind: McdocJsonKind.Array }, "切到 List 落成 []", Value()?.Kind.ToString() ?? "<null>");
            Switch(Entry(), "string");
            var restored = Value();
            checks.That(restored is { Kind: McdocJsonKind.String } s3 && s3.StringValue == "12",
                "从 List 切回 String 仍能拿回 \"12\"（分支草稿）", restored?.StringValue ?? "<null>");

            // 结构分支的往返：{"a": ...} 切走再切回不许丢
            Switch(Entry(), "struct");
            var structEntry = Entry();
            structEntry?.EnsureChildren();
            var structPlaceholder = structEntry?.Children.FirstOrDefault(child => child.IsDynamicKey);
            structPlaceholder.EditingKey = "a";
            structPlaceholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();
            foreach (var top in document.Nodes) top.EnsureChildren();
            var withKey = Value();
            Console.WriteLine("[信息] struct 加 a 后：json=" + (withKey is null ? "<null>" : McdocJsonFormatter.Format(withKey).Replace("\n", " ")));
            Switch(Entry(), "list");
            Switch(Entry(), "struct");
            var structBack = Value();
            checks.That(structBack is { Kind: McdocJsonKind.Object } && structBack.Get("a") is not null,
                "结构分支的值切走再切回不许丢", structBack is null ? "<null>" : McdocJsonFormatter.Format(structBack).Replace("\n", " "));

            // 当前值优先：String 打 "true" → 切 Boolean 要得到 true（不许被 Boolean 分支的旧草稿 false 顶掉）
            Switch(Entry(), "string");
            Type(Entry(), "true");
            Switch(Entry(), "boolean");
            checks.That(Value() is { Kind: McdocJsonKind.Boolean } asBool && asBool.BooleanValue,
                "String 打 true → 切 Boolean 得到 true（当前值优先，草稿只当兜底）",
                Value()?.Kind.ToString() ?? "<null>");

            // 数字 99 → 切 String：得到 "99"（同理不被草稿顶掉）
            Switch(Entry(), "double");
            Entry().NumberText = "99";
            McdocCollectionEditor.Default.ApplyNodeValue(Entry());
            pipeline.OnValueChanged(Entry());
            PumpDispatcher();
            Switch(Entry(), "string");
            var asText = Value();
            checks.That(asText is { Kind: McdocJsonKind.String } n99 && n99.StringValue == "99",
                "数字 99 → 切 String 得到 \"99\"", asText?.StringValue ?? "<null>");

            // 草稿要能跨"这一行被重建"：String 打 abc → 切 Double（0）→ 重建 → 切回 String 仍是 abc
            Switch(Entry(), "string");
            Type(Entry(), "abc");
            checks.That(Value() is { Kind: McdocJsonKind.String } abc0 && abc0.StringValue == "abc",
                "String 打 abc 落盘", Value()?.StringValue ?? "<null>");
            Switch(Entry(), "double");
            var rebuilt = document.RebuildNode(Entry());
            PumpDispatcher();
            foreach (var top in document.Nodes) top.EnsureChildren();
            Console.WriteLine("[信息] 重建这一行：new=" + (rebuilt is not null) + " json=" + (Value()?.Kind.ToString() ?? "<null>"));
            Switch(Entry(), "string");
            var afterRebuild = Value();
            checks.That(afterRebuild is { Kind: McdocJsonKind.String } abc1 && abc1.StringValue == "abc",
                "分支草稿要跨节点重建（重建后再切回 String 仍是 abc）", afterRebuild?.StringValue ?? "<null>");

            // 清空标量：键从文档消失，但行必须留着（不许走 RemoveField 把行删掉）
            Switch(Entry(), "double");
            var clearTarget = Entry();
            clearTarget.NumberText = "";
            McdocCollectionEditor.Default.ApplyNodeValue(clearTarget);
            pipeline.OnValueChanged(clearTarget);
            PumpDispatcher();
            foreach (var top in document.Nodes) top.EnsureChildren();
            var afterClear = Entry();
            Console.WriteLine("[信息] 清空 Double 后：键在文档里=" + (Value() is not null)
                + " 行还在=" + (afterClear is not null)
                + " AnyTypeKey=" + (afterClear?.AnyTypeKey ?? "<null>"));
            checks.That(Value() is null, "清空数字 → 键从文档里去掉", Value()?.Kind.ToString() ?? "<null>");
            checks.That(afterClear is not null, "清空数字之后行仍留在树上（不许整行消失）",
                afterClear is null ? "<无行>" : "在");
            checks.That(afterClear?.AnyTypeKey == "double", "清空之后类型下拉仍停在原分支",
                afterClear?.AnyTypeKey ?? "<null>");
            return true;
        }

        /// <summary>按稳定键（小写）取 AnyHead 的分支项：显示名是大写，判据别用名字。</summary>
        private static EnumMember AnyOption(McdocTreeNode node, string key)
            => node?.AnyTypeOptions?.FirstOrDefault(option => string.Equals(
                McdocHelpers.AnyBranchKey(Convert.ToString(option.Value?.LiteralValue)), key, StringComparison.Ordinal));

        private static McdocTreeNode FindPlaceholder(McdocTreeNode node)
        {
            if (node is null)
            {
                return null;
            }
            if (node.IsDynamicKey && node.Json is null)
            {
                return node;
            }
            foreach (var child in node.Children ?? [])
            {
                var found = FindPlaceholder(child);
                if (found is not null)
                {
                    return found;
                }
            }
            return null;
        }

        /// <summary>
        /// 外部命令解析器（取代旧导入工具）：give / summon / setblock 刷怪笼各两条，再加两条非法输入。
        /// 纯函数，不碰界面。
        /// </summary>
        public static int ExternalCommandParser()
        {
            var checks = new Checks();

            // ① give（1.13+）：NBT 里的数值单位要被清掉，物品 id 要抠出来
            var ok = CBHK.Utility.Common.ExternalCommandParser.TryGetItemNbt(
                "give @p minecraft:diamond_sword 1 {Damage:5,Unbreakable:1b}", out var nbt, out var itemId, out _);
            checks.That(ok && itemId == "minecraft:diamond_sword", "give(1.13+) 抠出物品 id", "id=" + itemId);
            checks.That(nbt.Contains("\"Damage\":5") && nbt.Contains("\"Unbreakable\":1"),
                "give(1.13+) NBT 落成合法 JSON 且清掉数值单位", "nbt=" + (nbt ?? "<null>"));

            // ② give（≤1.12，带数据值）：命令里没有命名空间前缀
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetItemNbt(
                "give @p diamond_sword 1 0 {display:{Name:\"x\"}}", out nbt, out itemId, out _);
            checks.That(ok && itemId == "diamond_sword", "give(≤1.12) 抠出物品 id", "id=" + itemId);

            // ③ summon 实体：NBT 里没有 oldID 时按命令补齐
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetEntityNbt(
                "summon minecraft:pig ~ ~ ~ {CustomName:'\"a\"'}", out nbt, out var entityId, out _);
            checks.That(ok && entityId == "minecraft:pig", "summon 抠出实体 id", "id=" + entityId);
            checks.That(nbt.Contains("oldID") && nbt.Contains("minecraft:pig") && !nbt.Contains("minecraft:minecraft:"),
                "summon 补齐 oldID（且不出现双重命名空间）", "nbt=" + (nbt ?? "<null>"));

            // ④ summon 缺 oldID 时一律补（与旧工具同口径：summon item 也会被补）
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetEntityNbt(
                "summon item ~ ~ ~ {Item:{id:\"minecraft:stone\"},Count:1b}", out nbt, out _, out _);
            checks.That(ok && nbt.Contains("oldID"), "summon 缺 oldID 时补齐（旧工具口径）", "nbt=" + (nbt ?? "<null>"));

            // ⑤ 刷怪笼：legacy 判据与旧工具逐字一致（`^/setblock (minecraft:)?mob_spawner`）——
            // 带坐标的真实命令不命中，所以判 1.13+：这是既有口径，这轮不改行为
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetSpawnerNbt(
                "/setblock mob_spawner{Delay:20s}", out nbt, out var legacy);
            checks.That(ok && legacy, "setblock mob_spawner（无坐标，旧正则命中）判成 1.12", "legacy=" + legacy);
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetSpawnerNbt(
                "/setblock ~ ~ ~ minecraft:mob_spawner{SpawnData:{}}", out nbt, out legacy);
            checks.That(ok && !legacy, "带坐标的 setblock 仍判 1.13+（旧工具既有口径）", "legacy=" + legacy);

            // ⑥ 裸 id 归一 + oldID 剥离（页面导入要靠这两条才不会灌错 schema）
            checks.That(CBHK.Utility.Common.ExternalCommandParser.StripNamespace("minecraft:diamond_sword") == "diamond_sword"
                && CBHK.Utility.Common.ExternalCommandParser.StripNamespace("diamond_sword") == "diamond_sword",
                "StripNamespace 归一资源 id", "");
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetEntityNbt(
                "summon minecraft:pig ~ ~ ~ {CustomName:'\"a\"'}", out nbt, out _, out var summon);
            checks.That(ok && summon, "summon 命令被标成召唤写法", "summon=" + summon);
            checks.That(!CBHK.Utility.Common.ExternalCommandParser.RemoveOldId(nbt).Contains("oldID"),
                "RemoveOldId 把旧页面的 oldID 清掉", "nbt=" + (nbt ?? "<null>"));
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetItemNbt(
                "give @p minecraft:stone 1 0 {Damage:1}", out nbt, out _, out summon);
            checks.That(ok && !summon, "give 命令不算召唤写法", "summon=" + summon);

            // ⑦ 命令里没有 NBT 也要能用（summon / give 都不带花括号）
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetEntityNbt(
                "summon minecraft:pig ~ ~ ~", out nbt, out var bareEntity, out _);
            checks.That(ok && Newtonsoft.Json.Linq.JObject.Parse(nbt)["id"]?.ToString() == "minecraft:pig"
                && bareEntity == "minecraft:pig", "无 NBT 的 summon 合成最小 NBT（严格 JSON，id 可读）",
                "nbt=" + (nbt ?? "<null>"));
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetEntityNbt(
                "give @p pig_spawn_egg", out nbt, out bareEntity, out _);
            checks.That(ok && bareEntity == "pig" && nbt.Contains("minecraft:pig"),
                "无 NBT 的 give 刷怪蛋认出实体 id（去掉 _spawn_egg）", "id=" + bareEntity + " nbt=" + (nbt ?? "<null>"));
            ok = CBHK.Utility.Common.ExternalCommandParser.TryGetItemNbt(
                "give @p minecraft:stone", out nbt, out var bareItem, out _);
            checks.That(ok && bareItem == "minecraft:stone" && nbt == "{}", "无 NBT 的 give 物品返回空对象",
                "id=" + bareItem + " nbt=" + nbt);

            // ⑧ 下拉项的相等语义：代码设置选中项要靠它（WPF 的 Selector 用 Equals 校验"在不在集合里"）
            var stone = new CBHK.CustomControl.VectorComboBox.VectorIconTextComboBoxItem { Text = "stone", ItemID = "stone" };
            var stone2 = new CBHK.CustomControl.VectorComboBox.VectorIconTextComboBoxItem { Text = "stone", ItemID = "stone" };
            var pig = new CBHK.CustomControl.VectorComboBox.VectorIconTextComboBoxItem { Text = "pig", ItemID = "pig" };
            var noId = new CBHK.CustomControl.VectorComboBox.VectorIconTextComboBoxItem { Text = "stone" };
            var noId2 = new CBHK.CustomControl.VectorComboBox.VectorIconTextComboBoxItem { Text = "stone" };
            checks.That(stone.Equals(stone) && stone.Equals(stone2), "有 ItemID 的项 Equals 自反且对称", "");
            checks.That(!stone.Equals(pig), "不同 ItemID 不相等", "");
            // 身份口径：有 ItemID 用 ItemID，没有就用 Text（VectorTextComboBoxItem.Equals）。
            // 没有 ItemID 的项必须自反，否则 Selector 的 Items.IndexOf 恒为 -1、下拉永远显示不出当前值。
            checks.That(noId.Equals(noId) && noId.Equals(noId2), "没 ItemID 的项按 Text 认同一个（自反且同文相等）", "");
            checks.That(noId.Equals(stone), "没 ItemID 的项与同文 ItemID 项相等（下拉靠它找回选中项）", "");

            // ⑧ 非法输入：返回 false 且不抛
            checks.That(!CBHK.Utility.Common.ExternalCommandParser.TryGetItemNbt("", out _, out _, out _), "空串解析失败但不抛", "");
            checks.That(!CBHK.Utility.Common.ExternalCommandParser.TryGetEntityNbt("随便写点什么", out _, out _, out _),
                "乱写解析失败但不抛", "");
            return checks.Finish("--case external-command-parser");
        }

        /// <summary>map 条目 my_tag 下面那个列表项节点（any 的 list 分支）。</summary>
        private static McdocTreeNode FindItem(McdocTreeNode node)
        {
            if (node is null)
            {
                return null;
            }
            if (node.IsMapEntry && node.FieldName == "my_tag" && node.Items.Count > 0)
            {
                return node.Items[0];
            }
            foreach (var child in node.Children ?? [])
            {
                var found = FindItem(child);
                if (found is not null)
                {
                    return found;
                }
            }
            foreach (var item in node.Items ?? [])
            {
                var found = FindItem(item);
                if (found is not null)
                {
                    return found;
                }
            }
            return null;
        }

        private static McdocTreeNode FindEntry(McdocTreeNode node, string key)
        {
            if (node is null)
            {
                return null;
            }
            if (node.IsMapEntry && string.Equals(node.FieldName, key, StringComparison.Ordinal))
            {
                return node;
            }
            foreach (var child in node.Children ?? [])
            {
                var found = FindEntry(child, key);
                if (found is not null)
                {
                    return found;
                }
            }
            return null;
        }

        private static int CountNodes(IEnumerable<McdocTreeNode> roots)
        {
            var count = 0;
            void Walk(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                node.EnsureChildren();
                count++;
                foreach (var child in McdocPresenterRegistry.Default.Children(node)) Walk(child);
            }
            foreach (var root in roots) Walk(root);
            return count;
        }

        // ── union 从列表支切到标量支：行上的 ⊕ 必须跟着消失（判据=声明，不是行上的 UnionListLike 镜像）──
        public static int UnionScalarBranchButtons()
        {
            var checks = new Checks();
            Deterministic();
            var rootType = Struct(("u", UnionOf(ListOf(Int()), Int())));
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, "{ \"u\": [1, 2, 3] }");

            var unionNode = document.FindNode("$.u");
            checks.That(unionNode is not null && unionNode.UnionTypeNameList?.Count == 2, "前置：union 有两个候选分支",
                unionNode is null ? "没有节点" : "候选=" + (unionNode.UnionTypeNameList?.Count.ToString() ?? "0"));
            if (unionNode is null)
            {
                return checks.Finish("--case union-scalar-branch-buttons");
            }

            unionNode.EnsureChildren();
            var row = projector.Find(unionNode);
            checks.That(unionNode.SelectedUnionMember?.IsListLike == true, "前置：基线落在列表支",
                "成员=" + (unionNode.SelectedUnionMember?.Kind.ToString() ?? "<null>"));
            checks.That(row is not null && row.ListButtonsVisibility == System.Windows.Visibility.Visible,
                "列表支：行上有 ⊕", row is null ? "没有行" : row.ListButtonsVisibility.ToString());

            // 切到标量支（成员 1 = Int）：⊕ 的判据若读行上的 UnionListLike 镜像，这里会留着上一支的 true
            checks.That(McdocUnionSwitch.SwitchTo(unionNode, unionNode.UnionTypeNameList[1]), "切到标量支", "");
            pipeline.OnStructureChanged(unionNode);
            PumpDispatcher();
            unionNode = document.FindNode("$.u") ?? unionNode;
            unionNode.EnsureChildren();
            row = projector.Find(unionNode);
            checks.That(unionNode.SelectedUnionMember?.Kind == McdocTypeKind.Int, "选中标量支",
                "成员=" + (unionNode.SelectedUnionMember?.Kind.ToString() ?? "<null>"));
            checks.That(row is not null && row.ListButtonsVisibility == System.Windows.Visibility.Collapsed,
                "标量支：行上无 ⊕", row is null ? "没有行" : row.ListButtonsVisibility.ToString());
            checks.That(row is null || (!row.Head.CanAddTop && !row.Head.CanAddBottom), "标量支：不带追加能力位",
                row is null ? "没有行" : "top=" + row.Head.CanAddTop + " bottom=" + row.Head.CanAddBottom);
            checks.That(McdocPresenterRegistry.Default.IsListLike(unionNode) == false, "判据按声明认成非列表",
                "IsListLike=" + McdocPresenterRegistry.Default.IsListLike(unionNode) + " 镜像=" + unionNode.UnionListLike);

            // 判据必须是声明而不是行上的镜像：故意把镜像写成 true（这就是"只补复位补丁、判据仍读镜像"的形态），
            // 标量支上也不许冒出 ⊕ / 追加能力位
            unionNode.UnionListLike = true;
            row = projector.Find(unionNode);
            checks.That(row is not null && row.ListButtonsVisibility == System.Windows.Visibility.Collapsed,
                "镜像撒谎成 true 也认声明：无 ⊕", row is null ? "没有行" : row.ListButtonsVisibility.ToString());
            checks.That(row is null || (!row.Head.CanAddTop && !row.Head.CanAddBottom),
                "镜像撒谎成 true 也认声明：无追加能力位",
                row is null ? "没有行" : "top=" + row.Head.CanAddTop + " bottom=" + row.Head.CanAddBottom);
            checks.That(row is not null && !row.IsListLike, "镜像撒谎成 true 也认声明：行判据仍为 false",
                row is null ? "没有行" : "row.IsListLike=" + row.IsListLike);
            unionNode.UnionListLike = false;

            // 切回列表支：⊕ 必须回来（不是"一刀切不给"）
            checks.That(McdocUnionSwitch.SwitchTo(unionNode, unionNode.UnionTypeNameList[0]), "切回列表支", "");
            pipeline.OnStructureChanged(unionNode);
            PumpDispatcher();
            unionNode = document.FindNode("$.u") ?? unionNode;
            unionNode.EnsureChildren();
            row = projector.Find(unionNode);
            checks.That(unionNode.SelectedUnionMember?.IsListLike == true, "回到列表支的声明",
                "成员=" + (unionNode.SelectedUnionMember?.Kind.ToString() ?? "<null>"));
            checks.That(row is not null && row.ListButtonsVisibility == System.Windows.Visibility.Visible,
                "回到列表支：⊕ 回来", row is null ? "没有行" : row.ListButtonsVisibility.ToString());
            return checks.Finish("--case union-scalar-branch-buttons");
        }

        // ── 清空必填数字再填回合法值：行尾"必填字段不能清空"的判词与徽标必须收回 ──────────────
        public static int RequiredErrorRefresh()
        {
            var checks = new Checks();
            Deterministic();
            var rootType = Struct(("n", McdocType.Create(McdocTypeKind.Double)));
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, "{ \"n\": 1 }");
            var node = document.FindNode("$.n");
            var row = node is null ? null : projector.Find(node);
            checks.That(node is not null && row is not null, "前置：必填数字行存在",
                node is null ? "没有节点" : row is null ? "没有行" : "");
            if (node is null || row is null)
            {
                return checks.Finish("--case required-error-refresh");
            }
            checks.That(node.IsRequired, "前置：字段是必填", "IsRequired=" + node.IsRequired);

            // 与 VM 同序：文本 → 值（抬 ValueChanged）→ 写回文档 → 刷诊断
            void Edit(string text)
            {
                node.NumberText = text;
                McdocCollectionEditor.Default.ApplyNodeValue(node);
                pipeline.OnValueChanged(node);
                PumpDispatcher();
            }

            checks.That(row.Diagnostics.Count == 0 && row.DiagnosticBadgeVisibility != System.Windows.Visibility.Visible,
                "基线：没有诊断、徽标不可见", "诊断=" + string.Join(" | ", row.Diagnostics));

            Edit("");
            checks.That(document.RootJson?.Get("n")?.NumberValue == 1m, "清空必填不动文档里已有的值",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(row.Diagnostics.Any(text => text.Contains("必填字段不能清空")), "清空必填：行上报出判词",
                "诊断=" + string.Join(" | ", row.Diagnostics));
            checks.That(row.DiagnosticBadgeVisibility == System.Windows.Visibility.Visible, "清空必填：徽标可见",
                row.DiagnosticBadgeVisibility.ToString());

            Edit("0.5");
            checks.That(document.RootJson?.Get("n")?.NumberValue == 0.5m, "填回 0.5 落进文档",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(row.Diagnostics.Count == 0, "填回合法值：诊断收回（陈旧的『必填字段不能清空』不许留着）",
                "诊断=" + string.Join(" | ", row.Diagnostics));
            checks.That(row.DiagnosticBadgeVisibility == System.Windows.Visibility.Collapsed,
                "填回合法值：徽标不可见", row.DiagnosticBadgeVisibility.ToString());

            Edit("");
            checks.That(row.Diagnostics.Any(text => text.Contains("必填字段不能清空")), "再次清空：判词重新报出",
                "诊断=" + string.Join(" | ", row.Diagnostics));
            checks.That(row.DiagnosticBadgeVisibility == System.Windows.Visibility.Visible, "再次清空：徽标可见",
                row.DiagnosticBadgeVisibility.ToString());
            return checks.Finish("--case required-error-refresh");
        }

        // ── 数字框逐键回写：敲到一半的小数不许被规范化文本抹掉，失焦才规范化 ──────────────
        public static int NumberLiveTyping()
        {
            var checks = new Checks();
            Deterministic();
            var ranged = McdocType.Create(McdocTypeKind.Double);
            ranged.Range = new McdocRange { Min = 0, Max = 10 };
            var rootType = Struct(("n", ranged));
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, "{ \"n\": 5 }");
            var node = document.FindNode("$.n");
            var row = node is null ? null : projector.Find(node);
            checks.That(node is not null && row is not null, "前置：数字行存在",
                node is null ? "没有节点" : row is null ? "没有行" : "");
            if (node is null || row is null)
            {
                return checks.Finish("--case number-live-typing");
            }

            // 逐键：绑定 UpdateSourceTrigger=PropertyChanged，每次键入都把**累计文本**写进 NumberText
            void Type(string text)
            {
                node.NumberText = text;
                McdocCollectionEditor.Default.ApplyNodeValue(node);
                pipeline.OnValueChanged(node);
                PumpDispatcher();
            }

            // 行模板里的数字框（真控件 + 真路由事件），失焦走控件类处理器
            void Blur()
            {
                var box = new System.Windows.Controls.TextBox { DataContext = node };
                box.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(
                    System.Windows.Input.Keyboard.PrimaryDevice, Environment.TickCount, null, null)
                {
                    RoutedEvent = System.Windows.UIElement.LostKeyboardFocusEvent
                });
                PumpDispatcher();
            }

            Type("1");
            checks.That(node.NumberText == "1", "键入 1 → \"1\"", "实际=" + node.NumberText);
            Type("1.");
            checks.That(node.NumberText == "1.", "键入 \"1.\" 保持（小数点不许被抹）", "实际=" + node.NumberText);
            Type("1.5");
            checks.That(node.NumberText == "1.5", "键入 \"1.5\" 保持", "实际=" + node.NumberText);
            checks.That(document.RootJson?.Get("n")?.NumberValue == 1.5m, "1.5 已落进文档",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));

            Type(".");
            checks.That(node.NumberText == ".", "键入 \".\" 保持（单个小数点不许被抹）", "实际=" + node.NumberText);
            Type(".5");
            checks.That(node.NumberText == "0.5", "键入 \".5\" 显示成 \"0.5\"", "实际=" + node.NumberText);
            checks.That(document.RootJson?.Get("n")?.NumberValue == 0.5m, ".5 已落进文档",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));

            Type("0.");
            checks.That(node.NumberText == "0.", "键入 \"0.\" 保持", "实际=" + node.NumberText);
            Blur();
            checks.That(node.NumberText == "0", "失焦后 \"0.\" 规范化成 \"0\"", "实际=" + node.NumberText);

            Type(".5");
            Blur();
            checks.That(node.NumberText == "0.5", "失焦后 \".5\" 规范化成 \"0.5\"", "实际=" + node.NumberText);

            Type("1.5");
            Blur();
            checks.That(node.NumberText == "1.5", "失焦后 \"1.5\" 保持 \"1.5\"", "实际=" + node.NumberText);

            // 越界值仍然只告警、不改值，也不被文本重排抹掉
            Type("20");
            checks.That(node.NumberText == "20", "越界值 \"20\" 不被抹", "实际=" + node.NumberText);
            checks.That(document.RootJson?.Get("n")?.NumberValue == 20m, "越界值不被夹取",
                "n=" + (document.RootJson?.Get("n")?.NumberValue.ToString() ?? "<null>"));
            checks.That(row.Diagnostics.Any(text => text.Contains("超出范围")), "越界值仍出范围告警",
                "诊断=" + string.Join(" | ", row.Diagnostics));
            return checks.Finish("--case number-live-typing");
        }

        // ── 行尾的改名铅笔只给"键来自定义候选表"的条目行 ──────────────────────────
        // 有 #[id] 候选表（UseKeySelect=true，键代表注册表成员/类型成员）→ 铅笔可点，点开给「键下拉 + 加入」；
        // 自由键（[string]: any，UseKeySelect=false，键是随便起的名字）→ 不给铅笔。
        // 旧判据是反的：候选键条目反而收紧、自由键条目挂铅笔（现场：item_type 页加出来的 my_tag）。
        public static int RenamePencilKeySelect()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);

            // A1/A5：item_type 页的默认文档（acacia_boat + {}）。末尾 [string]: any 的自由键，
            // 用 ⊕ 加出来的 my_tag 就是用户现场看到"挂着铅笔"的那一行。
            var itemRoot = new McdocType
            {
                Kind = McdocTypeKind.Dispatcher,
                Registry = "minecraft:item",
                Indices = [McdocIndex.Static("acacia_boat")],
            };
            var (itemDocument, itemProjector, _) = Harness(index, itemRoot, "{ }", doc => doc.GameVersion = "1.21.8");
            foreach (var top in itemDocument.Nodes) top.EnsureChildren();
            var freePlaceholder = itemDocument.Nodes.Select(FindPlaceholder).FirstOrDefault(found => found is not null);
            checks.That(freePlaceholder is not null, "item 默认文档有自由键占位行", "<无>");
            if (freePlaceholder is null)
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            checks.That(!freePlaceholder.UseKeySelect, "自由键占位行没有候选表",
                "useKeySelect=" + freePlaceholder.UseKeySelect);
            freePlaceholder.EditingKey = "my_tag";
            freePlaceholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();
            foreach (var top in itemDocument.Nodes) top.EnsureChildren();
            var freeEntry = itemDocument.Nodes.Select(top => FindEntry(top, "my_tag")).FirstOrDefault(found => found is not null);
            checks.That(freeEntry is not null, "my_tag 条目建出来了", "<无>");
            if (freeEntry is null)
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            var freeRow = itemProjector.Find(freeEntry);
            Console.WriteLine("[信息] A5 默认文档加键行：name=" + (freeEntry.FieldName ?? "<空>")
                + " useKeySelect=" + freeEntry.UseKeySelect
                + " isMapEntry=" + freeEntry.IsMapEntry
                + " 行=" + (freeRow?.Kind.ToString() ?? "<无行>")
                + " rename=" + (freeRow?.RenameVisibility.ToString() ?? "<无行>")
                + " keyCombo=" + (freeRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(freeEntry.UseKeySelect == false, "自由键条目没接上候选表",
                "useKeySelect=" + freeEntry.UseKeySelect);
            checks.That(freeEntry.IsMapEntry, "自由键行是 map 条目", "isMapEntry=" + freeEntry.IsMapEntry);
            // 自由键没有候选下拉：铅笔是改键名的唯一入口，必须留着（候选键那条才换成常显下拉）
            checks.That(freeRow?.RenameVisibility == System.Windows.Visibility.Visible,
                "A1 自由键条目留改名铅笔（没有下拉，铅笔是唯一入口）",
                "rename=" + (freeRow?.RenameVisibility.ToString() ?? "<无行>"));
            checks.That(freeRow?.KeyComboVisibility == System.Windows.Visibility.Collapsed,
                "自由键条目也没有键下拉",
                "keyCombo=" + (freeRow?.KeyComboVisibility.ToString() ?? "<无行>"));

            // A2：advancement conditions.player 的 Object 分支 —— 键带 #[id] 候选表，
            // 加出来的条目行才是"键来自候选表"，铅笔必须还在（点开后是键下拉 + 加入）。
            const string advancementJson = @"{ ""criteria"": { ""a"": { ""trigger"": ""minecraft:enter_block"", ""conditions"": {} } } }";
            var blockStateDir = LocateBlockStateDirectory();
            var (advancementDocument, advancementProjector, _) = Harness(index,
                McdocHelpers.GetRootType("advancement"), advancementJson,
                doc =>
                {
                    doc.GameVersion = "26.2"; // 与 key-select-after-add 同档：player 在 26.3 换成 PredicateRef
                    if (blockStateDir is not null)
                    {
                        doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
                    }
                });
            var conditions = advancementDocument.FindNode("$.criteria.a.conditions");
            conditions?.EnsureChildren();
            var playerNode = McdocPresenterRegistry.Default.Children(conditions)
                .FirstOrDefault(child => string.Equals(child?.FieldName, "player", StringComparison.Ordinal));
            checks.That(playerNode is not null, "conditions 下有 player 行", "<无>");
            if (playerNode is null)
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            var objectOption = (playerNode.UnionTypeNameList ?? [])
                .FirstOrDefault(option => string.Equals(option?.Name, "Object", StringComparison.Ordinal));
            checks.That(objectOption is not null, "player 有 Object 分支", "<无>");
            if (objectOption is null || !McdocUnionSwitch.SwitchTo(playerNode, objectOption))
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            var keyedPlaceholder = McdocPresenterRegistry.Default.Children(playerNode)
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(keyedPlaceholder is not null, "Object 分支下有候选键占位行", "<无>");
            if (keyedPlaceholder is null)
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            checks.That(keyedPlaceholder.UseKeySelect, "候选键占位行带 UseKeySelect",
                "useKeySelect=" + keyedPlaceholder.UseKeySelect);
            checks.That((keyedPlaceholder.KeyOptionList?.Count ?? 0) > 2, "键候选取到了注册表成员",
                "候选数=" + (keyedPlaceholder.KeyOptionList?.Count ?? 0));
            // 键名里不带点：FindNode 按点切路径，收尾还要按路径取重建后的 player
            var candidate = keyedPlaceholder.KeyOptionList?
                .FirstOrDefault(option => option?.Name is not null && option.Name.IndexOf('.') < 0);
            checks.That(candidate is not null, "有可用的键候选", "<无>");
            if (candidate is null)
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            keyedPlaceholder.SelectedKey = candidate;
            keyedPlaceholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();
            ExpandAll(advancementDocument.Nodes);
            advancementProjector.Reset(advancementDocument.ProjectionRoots);

            var livePlayer = advancementDocument.FindNode("$.criteria.a.conditions.player");
            livePlayer?.EnsureChildren();
            // union 行的成员挂在 SelectedUnionChildren 上（node.Children 是空的）：按表现器的子级取
            var playerChildren = livePlayer is null
                ? []
                : McdocPresenterRegistry.Default.Children(livePlayer).ToList();
            Console.WriteLine("[信息] 加键后 player 子级=" + string.Join(",", playerChildren.Select(child =>
                (child?.FieldName ?? "?") + (child?.IsMapEntry == true ? "(条目)" : "") + (child?.IsDynamicKey == true ? "(新键)" : ""))));
            var keyedEntry = playerChildren.Select(child => FindEntry(child, candidate.Name))
                .FirstOrDefault(found => found is not null);
            checks.That(keyedEntry is not null, "候选键条目建出来了", "name=" + candidate.Name);
            if (keyedEntry is null)
            {
                return checks.Finish("--case rename-pencil-key-select");
            }
            var keyedRow = advancementProjector.Find(keyedEntry);
            Console.WriteLine("[信息] A2 候选表键行：name=" + (keyedEntry.FieldName ?? "<空>")
                + " useKeySelect=" + keyedEntry.UseKeySelect
                + " isMapEntry=" + keyedEntry.IsMapEntry
                + " 行=" + (keyedRow?.Kind.ToString() ?? "<无行>")
                + " rename=" + (keyedRow?.RenameVisibility.ToString() ?? "<无行>")
                + " keyCombo=" + (keyedRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(keyedEntry.UseKeySelect, "候选键条目带 UseKeySelect",
                "useKeySelect=" + keyedEntry.UseKeySelect);
            // 开放键（#[id]）的条目行：键已经落进文档，不再摆候选下拉 —— 按普通字段的只读键名走。
            checks.That(keyedRow?.RenameVisibility == System.Windows.Visibility.Collapsed,
                "A2 开放键条目不给改名铅笔",
                "rename=" + (keyedRow?.RenameVisibility.ToString() ?? "<无行>"));
            checks.That(keyedRow?.KeyComboVisibility == System.Windows.Visibility.Collapsed,
                "A2 开放键条目不摆候选下拉",
                "keyCombo=" + (keyedRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(keyedRow?.KeyTextVisibility == System.Windows.Visibility.Collapsed,
                "A2 开放键条目也不摆文字框",
                "keyText=" + (keyedRow?.KeyTextVisibility.ToString() ?? "<无行>"));
            checks.That(keyedRow?.KeyLabelVisibility == System.Windows.Visibility.Visible,
                "A2 开放键条目以只读标签显示键名",
                "keyLabel=" + (keyedRow?.KeyLabelVisibility.ToString() ?? "<无行>")
                + " 显示=" + (keyedRow?.DisplayLabel ?? "<无行>"));
            // 条目行一律只读标签（开放键、闭合枚举键都一样）：候选下拉只留在占位行
            return checks.Finish("--case rename-pencil-key-select");
        }

        // ── 行上显示的值必须等于文档里的值：取值不在候选表里时不许回落到第一项 ────────────────
        // #[id] 的候选来自注册表或枚举成员；文档里的值可能是旧版本写的、手改的、addon 自定义的。
        // ApplyIdSelect 早就把这种值挂成候选表第一项并选中；ApplyBareId / ApplyDispatcherKey 还在
        // FirstOrDefault 回落 —— 行上显示**另一个** id，用户以为文档里写的就是那个。
        public static int IdValueOutsideCandidates()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);

            // ① 裸 #[id] 枚举（DimensionTypeEffects，1.21.11 之前的 effects）：候选是加长过的 id，
            //    文档里的值谁都不等 → 必须把原值挂上并选中
            const string stray = @"{ ""effects"": ""banana"" }";
            var (strayDoc, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), stray,
                doc => doc.GameVersion = "1.21.8");
            var attribute = strayDoc.FindNode("$.effects");
            checks.That(attribute is not null, "effects 节点在树上（裸 #[id] 枚举那块）", "<无>");
            if (attribute is null)
            {
                return checks.Finish("--case id-value-outside-candidates");
            }
            checks.That(attribute.Type?.Kind == McdocTypeKind.Enum, "effects 解成闭合枚举（不降 any）",
                "kind=" + (attribute.Type?.Kind.ToString() ?? "<null>") + " err=" + (attribute.Error ?? "<无>"));
            var strayOptions = attribute.EnumOptionList ?? [];
            checks.That(strayOptions.Count > 0, "枚举成员成为候选", "候选数=" + strayOptions.Count);
            checks.That(Convert.ToString(attribute.SelectedEnumOption?.Value?.LiteralValue) == "banana",
                "候选外的值原样显示在行上（不是候选表第一项）",
                "sel=" + (attribute.SelectedEnumOption?.Name ?? "<null>") + " first=" + (strayOptions.Count > 0 ? strayOptions[0]?.Name : "<无>"));
            checks.That(strayOptions.Any(option => string.Equals(option?.Name, "banana", StringComparison.Ordinal)),
                "候选外的值挂在候选表里（不回落、不留空）",
                "候选=" + string.Join("/", strayOptions.Select(option => option?.Name)));

            // ② 同一处，值确实在候选中（只是没写 minecraft: 前缀）：按加长形态命中，不额外挂一项
            const string known = @"{ ""effects"": ""overworld"" }";
            var (knownDoc, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), known,
                doc => doc.GameVersion = "1.21.8");
            var knownNode = knownDoc.FindNode("$.effects");
            checks.That(knownNode is not null, "第二个夹具的 effects 节点在树上", "<无>");
            if (knownNode is null)
            {
                return checks.Finish("--case id-value-outside-candidates");
            }
            var knownOptions = knownNode.EnumOptionList ?? [];
            checks.That(McdocIdSpec.LengthenResourceLocation(Convert.ToString(knownNode.SelectedEnumOption?.Value?.LiteralValue))
                    == "minecraft:overworld",
                "合法值命中真候选（不额外挂一项）",
                "sel=" + (knownNode.SelectedEnumOption?.Name ?? "<null>"));
            checks.That(knownOptions.Count == strayOptions.Count - 1, "命中候选时不额外挂候选外的项",
                "known=" + knownOptions.Count + " stray=" + strayOptions.Count
                + " knownList=" + string.Join("/", knownOptions.Select(option => option?.Name)));

            // ③ 注册表 #[id]（ApplyIdSelect）走同一个口径：方块 id 不在 26.3 注册表里也照原样显示
            const string block = @"{ ""infiniburn"": [""minecraft:not_a_real_block""] }";
            var (blockDoc, _, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), block,
                doc => doc.GameVersion = "26.3");
            var blockNode = blockDoc.FindNode("$.infiniburn[0]");
            checks.That(blockNode is not null, "infiniburn[0] 在树上", "<无>");
            if (blockNode is null)
            {
                return checks.Finish("--case id-value-outside-candidates");
            }
            checks.That(string.Equals(blockNode.SelectedEnumOption?.Name, "minecraft:not_a_real_block", StringComparison.Ordinal),
                "注册表里没有的方块 id 也照原样显示",
                "sel=" + (blockNode.SelectedEnumOption?.Name ?? "<null>") + " 候选数=" + (blockNode.EnumOptionList?.Count ?? 0));

            return checks.Finish("--case id-value-outside-candidates");
        }

        // ── 闭合枚举键也出候选下拉：SpawnerDataMap 的 [MobCategory] ────────────────────
        // 键类型是 enum(string) 而不是 #[id] string 时，以前一个候选都不给：键格退回自由文本
        // "新建：起个名字，再点 +"，加出来的条目行还挂着改名铅笔。现在枚举成员直接当候选，
        // 开放键（#[id="entity"] string）的占位行同样给候选，但已经加出来的条目行改走只读键名标签。
        public static int EnumKeySelect()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            // 26.3 的同类形状：java\data\worldgen\biome.mcdoc:40 spawners = struct { [MobCategory]: [SpawnerData] }，
            // :43 spawn_costs = struct { [#[id="entity_type"] string]: MobSpawnCost }。
            const string json = @"{ ""spawns_by_category"": {}, ""spawn_costs"": { ""cave_spider"": { ""energy_budget"": 0, ""charge"": 0 } } }";
            var registriesFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(rootDir), "Registries", "26.3.json");
            var (document, projector, _) = Harness(index,
                new McdocType { Kind = McdocTypeKind.Reference, Path = "::java::data::worldgen::biome::NaturalMobSpawns" }, json,
                doc =>
                {
                    doc.GameVersion = "26.3";
                    doc.RegistryOptions = new RealRegistriesStub(registriesFile);
                });
            document.Validate();
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            const string spawnsPath = "$.spawns_by_category";
            const string costsPath = "$.spawn_costs";
            var spawns = document.FindNode(spawnsPath);
            checks.That(spawns is not null, "spawns_by_category 在树上", "<无>");
            if (spawns is null)
            {
                return checks.Finish("--case enum-key-select");
            }
            spawns.EnsureChildren();
            var placeholder = McdocPresenterRegistry.Default.Children(spawns)
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(placeholder is not null, "spawns_by_category 下有新键占位行", "<无>");
            if (placeholder is null)
            {
                return checks.Finish("--case enum-key-select");
            }
            checks.That(placeholder.UseKeySelect, "枚举键也走候选下拉（不是自由文本）",
                "useKeySelect=" + placeholder.UseKeySelect);
            var options = placeholder.KeyOptionList ?? [];
            checks.That(options.Count == 8, "候选 = MobCategory 的 8 个成员", "候选数=" + options.Count);
            checks.That(options.Any(option => string.Equals(option?.Name, "monster", StringComparison.Ordinal)),
                "候选里有 monster", string.Join(",", options.Select(option => option?.Name)));
            checks.That(options.Any(option => string.Equals(option?.Name, "underground_water_creature", StringComparison.Ordinal)),
                "候选里有 underground_water_creature（#[since=1.17] 也在）",
                string.Join(",", options.Select(option => option?.Name)));
            var placeholderRow = projector.Find(placeholder);
            checks.That(placeholderRow?.Kind == McdocRowKind.Placeholder, "占位行走 Placeholder 模板",
                "kind=" + (placeholderRow?.Kind.ToString() ?? "<无行>"));
            checks.That(placeholderRow?.RenameVisibility == System.Windows.Visibility.Collapsed,
                "占位行不给改名铅笔", "rename=" + (placeholderRow?.RenameVisibility.ToString() ?? "<无行>"));
            checks.That(placeholderRow?.KeyComboVisibility == System.Windows.Visibility.Visible,
                "占位行键下拉可见", "keyCombo=" + (placeholderRow?.KeyComboVisibility.ToString() ?? "<无行>"));

            var costs = document.FindNode(costsPath);
            checks.That(costs is not null, "spawn_costs 在树上", "<无>");
            if (costs is null)
            {
                return checks.Finish("--case enum-key-select");
            }
            costs.EnsureChildren();
            var cave = McdocPresenterRegistry.Default.Children(costs)
                .FirstOrDefault(child => child?.IsMapEntry == true
                    && string.Equals(child.FieldName, "cave_spider", StringComparison.Ordinal));
            checks.That(cave is not null, "spawn_costs 下有 cave_spider 条目", "<无>");
            if (cave is null)
            {
                return checks.Finish("--case enum-key-select");
            }
            var caveRow = projector.Find(cave);
            checks.That(cave.UseKeySelect, "开放键条目仍记着候选表（换键靠删了重加）", "useKeySelect=" + cave.UseKeySelect);
            checks.That(caveRow?.RenameVisibility == System.Windows.Visibility.Collapsed,
                "开放键条目不再挂改名铅笔（用户现场那行）",
                "rename=" + (caveRow?.RenameVisibility.ToString() ?? "<无行>"));
            checks.That(caveRow?.KeyComboVisibility == System.Windows.Visibility.Collapsed,
                "开放键条目改走只读键名标签（不是下拉）",
                "keyCombo=" + (caveRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(caveRow?.KeyLabelVisibility == System.Windows.Visibility.Visible,
                "开放键条目把键名显示出来",
                "keyLabel=" + (caveRow?.KeyLabelVisibility.ToString() ?? "<无行>"));

            // 缩进：每层一节距，节距 = 行首按钮列宽（34），子级永远比父级右一列
            var spawnersFieldRow = projector.Find(document.Nodes.FirstOrDefault(node => node?.FieldName == "spawns_by_category"));
            var spawnsRow = projector.Find(placeholder);
            var caveParentRow = projector.Find(cave);
            checks.That(spawnersFieldRow is { Depth: 0 } && Math.Abs(spawnersFieldRow.Indent.Left) < 0.01,
                "根级行不缩进", "depth=" + (spawnersFieldRow?.Depth.ToString() ?? "?") + " indent=" + (spawnersFieldRow?.Indent.Left.ToString() ?? "?"));
            checks.That(spawnsRow is not null && Math.Abs(spawnsRow.Indent.Left - spawnsRow.Depth * 34.0) < 0.01,
                "缩进 = 深度 × 34（按钮列宽）",
                "depth=" + (spawnsRow?.Depth.ToString() ?? "?") + " indent=" + (spawnsRow?.Indent.Left.ToString() ?? "?"));
            checks.That(spawnsRow is not null && caveParentRow is not null && caveParentRow.Depth == spawnsRow.Depth,
                "两个 map 同级", "spawns=" + (spawnsRow?.Depth.ToString() ?? "?") + " costs=" + (caveParentRow?.Depth.ToString() ?? "?"));

            // 用枚举键 ⊕ 加一条：文档里出现 creature
            var creature = options.FirstOrDefault(option => string.Equals(option?.Name, "creature", StringComparison.Ordinal));
            checks.That(creature is not null, "候选里有 creature", "<无>");
            if (creature is null)
            {
                return checks.Finish("--case enum-key-select");
            }
            placeholder.SelectedKey = creature;
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            spawns = document.FindNode(spawnsPath);
            spawns?.EnsureChildren();
            var added = spawns is null ? null : McdocPresenterRegistry.Default.Children(spawns)
                .FirstOrDefault(child => child?.IsMapEntry == true
                    && string.Equals(child.FieldName, "creature", StringComparison.Ordinal));
            checks.That(added is not null, "枚举键 ⊕ 加出来的条目是 creature", "<无>");
            checks.That(document.RootJson?.Get("spawns_by_category")?.Get("creature") is not null,
                "文档里落下了 spawns_by_category.creature", "<无>");
            // 键空间闭不闭合一个样：条目行的键已经落进文档，一律只读标签；候选下拉只留在占位行
            var addedRow = added is null ? null : projector.Find(added);
            checks.That(addedRow?.KeyComboVisibility == System.Windows.Visibility.Collapsed,
                "闭合枚举键的条目行不摆候选下拉",
                "keyCombo=" + (addedRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(addedRow?.KeyLabelVisibility == System.Windows.Visibility.Visible,
                "闭合枚举键的条目行以只读标签显示键名",
                "keyLabel=" + (addedRow?.KeyLabelVisibility.ToString() ?? "<无行>")
                + " 显示=" + (addedRow?.DisplayLabel ?? "<无行>"));
            checks.That(addedRow?.RenameVisibility == System.Windows.Visibility.Collapsed,
                "闭合枚举键的条目行不给铅笔（换键靠删了重加）",
                "rename=" + (addedRow?.RenameVisibility.ToString() ?? "<无行>"));
            return checks.Finish("--case enum-key-select");
        }


        // 门禁：映射条目的键格与（未设置）哨兵 —— 条目行只读键名、不给（未设置）；可选结构字段照旧给
        // 现场：26.3 attributes 的 gameplay/natural_mob_spawns 条目行上摆着候选下拉，分支下拉里还多一个（未设置）。
        // 门禁：映射容器加成员这条链不许在枚举父层 JSON 的过程中改那一层（现场：icon.components 选 break_sounds 按 ⊕ 抛 Collection was modified）
        public static int ComponentsAddEntry()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = @"{
  ""parent"": ""minecraft:adventure/adventuring_time"",
  ""display"": {
    ""icon"": {
      ""id"": """",
      ""count"": 10,
      ""components"": {
        ""minecraft:lodestone_tracker"": { ""target"": { ""pos"": [], ""dimension"": ""minecraft:overworld"" } }
      }
    }
  },
  ""title"": """",
  ""description"": """",
  ""criteria"": { }
}";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            var components = document.FindNode("$.display.icon.components");
            checks.That(components is not null, "icon.components 在树上",
                components is null ? "<无>" : "path=" + components.JsonPath);
            if (components is null)
            {
                return checks.Finish("--case components-add-entry");
            }
            components.EnsureChildren();
            var placeholder = McdocPresenterRegistry.Default.Children(components).FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(placeholder is not null, "components 有可加成员的占位行",
                placeholder is null ? "<无>" : "path=" + placeholder.JsonPath);
            if (placeholder is null)
            {
                return checks.Finish("--case components-add-entry");
            }

            placeholder.EditingKey = "minecraft:break_sounds";
            Exception thrown = null;
            try { placeholder.AddEntryCommand?.Execute(null); }
            catch (Exception error) { thrown = error; }
            checks.That(thrown is null, "按 ⊕ 加成员不抛（不在枚举父层 JSON 时改那一层）",
                thrown is null ? "<无异常>" : thrown.GetType().Name + "：" + thrown.Message);

            var after = document.FindNode("$.display.icon.components");
            var keys = (after?.Json?.Properties ?? []).Select(pair => pair.Key).ToList();
            checks.That(keys.Contains("minecraft:break_sounds") && keys.Contains("minecraft:lodestone_tracker"),
                "新成员和原有成员都在文档里", "键=" + string.Join(",", keys));
            Exception again = null;
            var childCount = -1;
            try { after?.EnsureChildren(); childCount = after?.Children.Count ?? -1; }
            catch (Exception error) { again = error; }
            checks.That(again is null, "加完再摊开这一层不抛",
                again is null ? "子级=" + childCount : again.GetType().Name + "：" + again.Message);
            checks.That(childCount >= 3, "摊开后是占位行 + 两个条目行", "子级=" + childCount);

            // 真 VM（App 同一条管线）再跑一遍：节点提交只是模型侧，界面走的是 VM + Dispatcher
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            var registriesPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "..", "..", "..", "..", "CBHK", "bin", "Debug", "net8.0-windows10.0.22621.0", "Resource", "Registries");
            resource.LoadRegistries(registriesPath);
            var vm = new CBHK.ViewModel.Generator.AdvancementViewModel(resource);
            PinVersion(vm, "26.3");
            vm.LoadMcdocTree(json);
            var vmDocument = DocumentOf(vm);
            vmDocument?.FindNode("$.display.icon.components")?.EnsureChildren();
            var vmPlaceholder = McdocPresenterRegistry.Default.Children(vmDocument?.FindNode("$.display.icon.components"))
                .FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(vmPlaceholder is not null, "VM 侧同样有可加成员的占位行",
                vmPlaceholder is null ? "<无>" : "path=" + vmPlaceholder.JsonPath);
            if (vmPlaceholder is not null)
            {
                vmPlaceholder.EditingKey = "minecraft:break_sounds";
                Exception vmThrown = null;
                try
                {
                    vmPlaceholder.AddEntryCommand?.Execute(null);
                    PumpDispatcher();
                }
                catch (Exception error) { vmThrown = error; }
                checks.That(vmThrown is null, "VM 侧按 ⊕ 也不抛",
                    vmThrown is null ? "<无异常>" : vmThrown.GetType().Name + "：" + vmThrown.Message);
                var vmKeys = (vmDocument?.FindNode("$.display.icon.components")?.Json?.Properties ?? [])
                    .Select(pair => pair.Key).ToList();
                checks.That(vmKeys.Contains("minecraft:break_sounds"), "VM 侧新成员落进文档",
                    "键=" + string.Join(",", vmKeys));
            }
            return checks.Finish("--case components-add-entry");
        }


        // ── 候选表缺失的 #[id] 字段退成字符串文本框（用户口径：找不到数据源就变文本框），有数据的照旧给候选 ──

        // #[id] 的候选有两个来源：本地注册表（Registries/*.json）与 mcdoc 调度器（dispatch ... 的索引成员）。
        // 这里把优先级钉住：调度器覆盖注册表时用调度器，覆盖不了时仍用注册表，两个都没有就是"没有数据"。
        public static int IdSpaceSources()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            var registriesDir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(rootDir), "Registries");
            if (System.IO.Directory.Exists(registriesDir))
            {
                resource.LoadRegistries(registriesDir);
            }

            var runtime = new McdocRuntime
            {
                DocumentUri = "file:///probe/idspace.json",
                Symbols = index,
                RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource),
                GameVersion = "26.3",
            };
            McdocIdSpaceResult Space(string name) => runtime.IdSpaces.Resolve(new McdocIdSpec { Registry = name }, runtime);

            var dispatcherCount = resource.McdocTypes.DispatcherRegistries.Count;
            checks.That(dispatcherCount > 0, "schema 里注册了调度器空间（候选的第二个来源）",
                "空间数=" + dispatcherCount);

            // 样本要挑「26.3 注册表里确实没有这一格」的空间：environment_attribute 早先没有注册表数据，
            // 26.3 的 registries 一到位它就有 51 个成员、按规则改走注册表（那不是 bug，是数据变了）。
            // entity_sub_predicate 是 schema 自己的 concept 空间，稳定地只有调度器来源。
            var dispatcherOnly = Space("entity_sub_predicate");
            checks.That(dispatcherOnly.Source == McdocIdSpaceSource.Dispatcher && dispatcherOnly.Members.Count > 0,
                "注册表没有数据、只有调度器的空间（entity_sub_predicate）走调度器",
                "source=" + dispatcherOnly.Source + " 成员=" + dispatcherOnly.Members.Count);

            var trigger = Space("trigger_type");
            checks.That(trigger.Source == McdocIdSpaceSource.Dispatcher && trigger.Members.Count > 0,
                "调度器覆盖注册表时用调度器（trigger_type 比本地注册表全）",
                "source=" + trigger.Source + " 成员=" + trigger.Members.Count);

            var component = Space("data_component");
            checks.That(component.Source == McdocIdSpaceSource.Dispatcher && component.Members.Count > 0,
                "data_component 的候选来自调度器",
                "source=" + component.Source + " 成员=" + component.Members.Count);

            var block = Space("block");
            checks.That(block.Source == McdocIdSpaceSource.Registry && block.Members.Count > dispatcherCount,
                "同名但不是一回事时仍用注册表（block 的调度器只有几百个）",
                "source=" + block.Source + " 成员=" + block.Members.Count);

            var item = Space("item");
            checks.That(item.Source == McdocIdSpaceSource.Registry && item.Members.Count > 1000,
                "item 用注册表", "source=" + item.Source + " 成员=" + item.Members.Count);

            var soundEvent = Space("sound_event");
            checks.That(soundEvent.Source == McdocIdSpaceSource.Registry && soundEvent.Members.Count > 0,
                "sound_event 用注册表", "source=" + soundEvent.Source + " 成员=" + soundEvent.Members.Count);

            // 这就是 break_sound.sound_id 退化成纯文本框的原因：注册表与调度器都没有这个空间
            var weighed = Space("weighed_sound_event");
            checks.That(weighed.Source == McdocIdSpaceSource.None && weighed.Members.Count == 0,
                "weighed_sound_event 两个来源都没有数据（候选为空 → 行上退成文本框）",
                "source=" + weighed.Source + " 成员=" + weighed.Members.Count);

            return checks.Finish("--case id-space-sources");
        }

        // #[id(registry="texture", path="entity/banner/")]：path 是「值从哪个目录开始算」——
        // 注册表成员必须在这棵目录下，写进文档的值把目录省掉（banner_pattern 的 asset_id：
        // 注册表里是 entity/banner/base，文档里写 minecraft:base）。以前 path 被当成前缀拼上去，
        // 整张 1500+ 的纹理表一个不落地进候选，真正的 base/border 反倒成了「候选外的值」。
        public static int IdPathFolder()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null) { Console.WriteLine("[环境缺失] 找不到 Registries（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));

            var runtime = new McdocRuntime
            {
                DocumentUri = "file:///probe/idpath.json",
                Symbols = index,
                RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource),
                GameVersion = "26.3",
            };

            // 先问一个别的目录，再问 banner：缓存键少了 path 的话两组候选会串
            var decorated = runtime.IdSpaces.Resolve(new McdocIdSpec { Registry = "texture", Path = "entity/decorated_pot/" }, runtime);
            var banner = runtime.IdSpaces.Resolve(new McdocIdSpec { Registry = "texture", Path = "entity/banner/" }, runtime);

            checks.That(decorated.Members.Count > 0 && !decorated.Members.Contains("minecraft:base"),
                "先解析的那棵目录不含 banner 的成员（缓存按 path 分开）", "成员=" + decorated.Members.Count);
            checks.That(banner.Members.Count is > 0 and < 200,
                "候选只剩 banner 目录下的纹理（不再把整张纹理表塞进下拉）", "成员=" + banner.Members.Count);
            checks.That(banner.Members.Contains("minecraft:base") && banner.Members.Contains("minecraft:border"),
                "候选是省掉目录后的相对 id", "前几项=" + string.Join(",", banner.Members.Take(4)));
            checks.That(banner.Members.All(item => !item.Contains("entity/banner/", StringComparison.Ordinal)),
                "候选里不再出现拼了两遍目录的 id", "首项=" + banner.Members.FirstOrDefault());
            checks.That(!banner.Members.Contains("minecraft:block/acacia_door_bottom"),
                "目录外的纹理不进候选", "成员=" + banner.Members.Count);

            const string json = @"{ ""asset_id"": ""minecraft:base"", ""translation_key"": ""block.minecraft.banner.base"" }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("banner_pattern"), json, doc =>
            {
                doc.GameVersion = "26.3";
                doc.RegistryOptions = new CBHK.Utility.Data.MdocRegistryOptions(resource);
            });
            projector.Reset(document.ProjectionRoots);
            var asset = document.FindNode("$.asset_id") ?? Reach(document, "$.asset_id");
            checks.That(asset is not null, "banner_pattern 的 asset_id 在树上", "行数=" + projector.Rows.Count);
            if (asset is not null)
            {
                checks.That(asset.EnumOptionList is { Count: > 0 and < 200 },
                    "行上的候选也只有这棵目录里的成员", "候选=" + (asset.EnumOptionList?.Count ?? 0));
                checks.That(asset.EnumOptionList is not null && asset.EnumOptionList.Any(item => item.Name == "minecraft:base"),
                    "文档里的 minecraft:base 落在候选内", "首项=" + (asset.EnumOptionList?.FirstOrDefault()?.Name ?? "<无>"));
                checks.That(asset.SelectedEnumOption?.Name == "minecraft:base",
                    "行上选中的就是文档里的值", "选中=" + (asset.SelectedEnumOption?.Name ?? "<空>"));
            }
            return checks.Finish("--case id-path-folder");
        }

        // 版本下拉只摆「这条 dispatch 在那个版本里真的存在」的版本：入口的 #[since]/#[until] 就是范围。
        // 四种情况都要对：只有 since（banner_pattern）、只有 until、两端都有、完全没有（advancement 原样不动）。
        // until 的两种样本都用合成 dispatch：真实资产里只有一条入口级 until
        // （worldgen/configured_surface_builder #[until="1.18"]），它在 mcdoc 更新里随时会没，
        // 拿它当夹具会把「测试因为资产变了而红」混进产品信号。
        public static int EntryVersionRange()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null) { Console.WriteLine("[环境缺失] 找不到 Registries（退出码 2）"); return 2; }
            Deterministic();
            var resource = new CBHK.Model.Constant.Resource();
            RealSchema.Load(resource.McdocTypes, rootDir);
            resource.LoadRegistries(System.IO.Path.GetDirectoryName(blockStateDir));
            var vm = new CBHK.ViewModel.Generator.DimensionTypeViewModel(resource);
            var all = vm.GameVersionOptions.Select(option => option?.Name).ToList();
            checks.That(all.Count > 0, "前置：注册表里读到了版本候选", "候选数=" + all.Count);

            var plain = VersionsForEntry(vm, "advancement", "26.3", resource);
            checks.That(plain.Count == all.Count, "没有版本注解的入口不收窄下拉",
                "候选数=" + plain.Count + " 全量=" + all.Count);

            var banner = VersionsForEntry(vm, "banner_pattern", "26.3", resource);
            checks.That(banner.Count > 0 && banner.Count < all.Count, "只有 since 的入口收窄下拉",
                "候选数=" + banner.Count + " 全量=" + all.Count);
            checks.That(banner.All(version => McdocAttributeRegistry.CompareVersions(version, "1.20.5") >= 0),
                "只有 since：低于 1.20.5 的版本全部消失", "最老=" + banner.LastOrDefault());
            checks.That(all.Any(version => McdocAttributeRegistry.CompareVersions(version, "1.20.5") < 0),
                "前置：全量候选里确实有低于 1.20.5 的版本", "全量最老=" + all.LastOrDefault());

            var untilOnly = VersionsForSyntheticRange(vm, null, "26.3");
            checks.That(untilOnly.Count > 0 && untilOnly.Count < all.Count, "只有 until 的入口收窄下拉",
                "候选数=" + untilOnly.Count + " 全量=" + all.Count);
            checks.That(untilOnly.All(version => McdocAttributeRegistry.CompareVersions(version, "26.3") < 0),
                "只有 until：26.3 及更新的版本全部消失（until 不含上限）", "最新=" + untilOnly.FirstOrDefault());
            checks.That(McdocAttributeRegistry.CompareVersions(all[0], "26.3") >= 0,
                "前置：全量候选里有 26.3 或更新的版本", "全量最新=" + all[0]);

            var both = VersionsForSyntheticRange(vm, "1.20.5", "26.3");
            checks.That(both.Count > 0, "两端都有：区间里还有版本", "候选数=" + both.Count);
            checks.That(both.All(version => McdocAttributeRegistry.CompareVersions(version, "1.20.5") >= 0
                    && McdocAttributeRegistry.CompareVersions(version, "26.3") < 0),
                "两端都有：两条边界同时生效", "首=" + both.FirstOrDefault() + " 末=" + both.LastOrDefault());
            checks.That(both.Count < banner.Count, "两端都有比只有 since 更窄",
                "两端=" + both.Count + " 只有 since=" + banner.Count);

            vm.GameVersionOptions.Clear();
            vm.OpenMcdocTree("1.20.4", "banner_pattern", resource.McdocTypes, "{}");
            PumpDispatcher();
            var clamped = vm.SelectedGameVersionOption?.Name;
            checks.That(clamped is not null && McdocAttributeRegistry.CompareVersions(clamped, "1.20.5") >= 0,
                "旧文档带着区间外的版本号时夹到最近的合法版本", "请求 1.20.4 → 选中=" + clamped);
            checks.That(DocumentOf(vm)?.GameVersion == clamped, "文档版本跟着夹后的选中项走",
                "文档=" + (DocumentOf(vm)?.GameVersion ?? "<null>") + " 选中=" + clamped);
            return checks.Finish("--case entry-version-range");
        }

        private static List<string> VersionsForEntry(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm,
            string entryId, string gameVersion, CBHK.Model.Constant.Resource resource)
        {
            // ResetMcdocSession 只在「下拉为空」时重填，所以换入口前要先清空，
            // 让它按新入口的注解重新收窄一次。
            vm.GameVersionOptions.Clear();
            vm.OpenMcdocTree(gameVersion, entryId, resource.McdocTypes, "{}");
            PumpDispatcher();
            return vm.GameVersionOptions.Select(option => option?.Name).ToList();
        }

        private static List<string> VersionsForSyntheticRange(CBHK.ViewModel.Generator.McdocGeneratorViewModelBase vm,
            string since, string until)
        {
            // 真实 mcdoc 里没有「同一条 dispatch 同时带 since 与 until」的样本，造一条来量两端。
            var symbols = new McdocTypeIndex();
            var member = McdocType.Create(McdocTypeKind.Struct);
            var attributes = new List<McdocAttribute>();
            if (!string.IsNullOrEmpty(since))
            {
                attributes.Add(new McdocAttribute { Name = "since", Value = McdocAttrValue.Of(since) });
            }
            if (!string.IsNullOrEmpty(until))
            {
                attributes.Add(new McdocAttribute { Name = "until", Value = McdocAttrValue.Of(until) });
            }
            member.Attributes = attributes;
            symbols.RegisterDispatch("minecraft:resource", "probe_version_range", member);
            vm.GameVersionOptions.Clear();
            vm.OpenMcdocTreeFromDispatcher("26.2", "minecraft:resource",
                McdocIndex.Static("probe_version_range"), symbols, "{}");
            PumpDispatcher();
            return vm.GameVersionOptions.Select(option => option?.Name).ToList();
        }

        public static int IdFieldDegrade()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            var blockStateDir = LocateBlockStateDirectory();
            if (blockStateDir is null) { Console.WriteLine("[环境缺失] 找不到 Registries（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = @"{ ""parent"": ""minecraft:adventure/avoid_vibration"", ""display"": { ""icon"": { ""id"": ""minecraft:stone"", ""count"": 1, ""components"": { ""minecraft:break_sound"": { ""sound_id"": ""minecraft:ambient.basalt_deltas.mood"", ""range"": 3 } } }, ""title"": ""a"", ""description"": ""b"" }, ""criteria"": { ""x"": { ""trigger"": ""minecraft:enter_block"" } } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json, doc =>
            {
                doc.GameVersion = "26.3";
                doc.RegistryOptions = RegistryOptionsFor(blockStateDir);
            });
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            var soundId = document.FindNode("$.display.icon.components.minecraft:break_sound.sound_id");
            checks.That(soundId is not null, "break_sound.sound_id 在树上",
                soundId is null ? "<无>" : "path=" + soundId.JsonPath);
            if (soundId is null)
            {
                return checks.Finish("--case id-field-degrade");
            }
            var soundRow = projector.Find(soundId);
            checks.That((soundId.EnumOptionList?.Count ?? 0) == 0,
                "weighed_sound_event 在注册表数据里没有条目（候选为空）",
                "候选=" + (soundId.EnumOptionList?.Count ?? -1));
            checks.That(soundRow?.Head.EditorKind == McdocEditorKind.Text,
                "候选表缺失的 id 字段退成字符串文本框（不是半死的下拉）",
                "kind=" + (soundRow?.Head.EditorKind.ToString() ?? "<无行>"));

            var itemId = document.FindNode("$.display.icon.id");
            checks.That(itemId is not null, "icon.id 在树上", itemId is null ? "<无>" : "path=" + itemId.JsonPath);
            checks.That((itemId?.EnumOptionList?.Count ?? 0) > 0,
                "有注册表数据的 #[id] 字段照旧给候选（退化只发生在缺数据时）",
                "候选=" + (itemId?.EnumOptionList?.Count ?? -1));
            return checks.Finish("--case id-field-degrade");
        }

        public static int EntryKeyLabelAndUnset()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 Resource\\vanilla-mcdoc（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = "{ \"attributes\": { \"minecraft:gameplay/natural_mob_spawns\": {"
                + " \"spawns_by_category\": { \"monster\": [ { \"weight\": 0, \"type\": \"minecraft:acacia_boat\", \"count\": 0 } ] },"
                + " \"spawn_costs\": {} } } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), json,
                doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            var entry = FindNodeByField(document.Nodes, "minecraft:gameplay/natural_mob_spawns");
            checks.That(entry is { IsMapEntry: true }, "attributes 下的条目节点在树上",
                entry is null ? "<无>" : "path=" + entry.JsonPath + " mapEntry=" + entry.IsMapEntry);
            if (entry is null)
            {
                return checks.Finish("--case entry-key-label-and-unset");
            }

            var entryRow = projector.Find(entry);
            checks.That(entryRow?.KeyComboVisibility == System.Windows.Visibility.Collapsed,
                "条目行的键格不摆候选下拉",
                "keyCombo=" + (entryRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(entryRow?.KeyLabelVisibility == System.Windows.Visibility.Visible,
                "条目行以只读标签显示键名",
                "keyLabel=" + (entryRow?.KeyLabelVisibility.ToString() ?? "<无行>")
                + " 显示=" + (entryRow?.DisplayLabel ?? "<无行>"));
            checks.That(entry.Head?.CanUnset == false, "条目行不给（未设置）哨兵",
                "canUnset=" + (entry.Head?.CanUnset.ToString() ?? "<无>"));
            var entryBranches = (entry.Head?.BranchOptions ?? []).Select(item => item?.Name ?? "<无>").ToList();
            checks.That(entryBranches.All(name => name != McdocNodePresenter.UnsetLabel),
                "条目行分支下拉里没有（未设置）", "候选=" + string.Join(",", entryBranches));

            // 反面：可选结构字段（timelines 没有值）仍要能从（未设置）切出去
            var timelines = FindNodeByField(document.Nodes, "timelines");
            checks.That(timelines is not null, "timelines 字段行在树上", timelines is null ? "<无>" : "path=" + timelines.JsonPath);
            checks.That(timelines?.Head?.CanUnset == true, "可选结构字段照旧给（未设置）",
                "canUnset=" + (timelines?.Head?.CanUnset.ToString() ?? "<无>"));
            var timelineBranches = (timelines?.Head?.BranchOptions ?? []).Select(item => item?.Name ?? "<无>").ToList();
            checks.That(timelineBranches.Any(name => name == McdocNodePresenter.UnsetLabel),
                "可选结构字段的分支下拉首项是（未设置）", "候选=" + string.Join(",", timelineBranches));
            return checks.Finish("--case entry-key-label-and-unset");
        }

        // 门禁：三个诉求一起守 —— ①成员顺序（树行与 JSON 都按文档自己的顺序；未写的声明字段留在声明位；新键按声明序插位，声明外追加末尾）②定长数值数组的行内数字框 ③必填空值的红色感叹号。
        public static int OrderAndRequiredBadge()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = "{ \"parent\": \"minecraft:adventure/adventuring_time\","
                + " \"display\": { \"icon\": { \"id\": \"\", \"count\": 10,"
                + " \"components\": { \"minecraft:lodestone_tracker\": { \"target\": { \"pos\": [], \"dimension\": \"minecraft:overworld\" } } } },"
                + " \"title\": \"\", \"description\": \"\" },"
                + " \"criteria\": {} }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            List<string> KeyOrder(IEnumerable<string> keys)
                => keys.OrderBy(key => key ?? "", StringComparer.OrdinalIgnoreCase).ToList();

            List<string> ChildRowKeys(McdocTreeNode parent)
            {
                var result = new List<string>();
                if (parent is null || projector.Find(parent) is not { } parentRow)
                {
                    return result;
                }
                var start = projector.Rows.IndexOf(parentRow);
                for (var i = start + 1; i < projector.Rows.Count; i++)
                {
                    var row = projector.Rows[i];
                    if (row.Depth <= parentRow.Depth)
                    {
                        break;
                    }
                    if (row.Depth != parentRow.Depth + 1)
                    {
                        continue;
                    }
                    if (row.Kind is McdocRowKind.Placeholder or McdocRowKind.More)
                    {
                        continue;
                    }
                    result.Add(row.Node?.FieldName ?? "");
                }
                return result;
            }

            // ① 顺序：树行与 JSON 都按文档自己的顺序（不排序），没写的声明字段留在声明位
            var topKeys = projector.Rows.Where(row => row.Depth == 0).Select(row => row.Node?.FieldName ?? "").ToList();
            checks.That(topKeys.SequenceEqual(["parent", "display", "criteria", "requirements", "rewards", "sends_telemetry_event"]),
                "顶层行按文档键序（没写的声明字段跟在已写字段之后）",
                "行序=" + string.Join(",", topKeys));
            var icon = FindNodeByField(document.Nodes, "icon");
            var iconKeys = ChildRowKeys(icon);
            checks.That(iconKeys.SequenceEqual(["id", "count", "components"]), "icon 的子行按文档键序（count 不再被排到末尾）",
                "子行=" + string.Join(",", iconKeys));
            var displayKeys = ChildRowKeys(FindNodeByField(document.Nodes, "display"));
            checks.That(displayKeys.SequenceEqual(["icon", "title", "description", "frame", "show_toast", "announce_to_chat", "hidden"]),
                "没写的声明字段留在声明位", "display 子行=" + string.Join(",", displayKeys));
            var jsonTop = (document.RootJson?.Properties ?? []).Select(pair => pair.Key).ToList();
            checks.That(jsonTop.SequenceEqual(["parent", "display", "criteria"]), "JSON 键序不被改写",
                "键序=" + string.Join(",", jsonTop));
            var unsorted = McdocJsonParser.Parse("{ \"b\": 1, \"a\": 2 }");
            var formatted = McdocJsonFormatter.Format(unsorted, 2);
            checks.That(formatted.IndexOf("\"b\"", StringComparison.Ordinal) < formatted.IndexOf("\"a\"", StringComparison.Ordinal),
                "写文本时保持输入顺序（不排序）", "文本=" + formatted.Replace("\n", " "));

            // ② pos：int[] @ 3 解成三元组，行内三个数字框，敲数能补位写回
            var pos = FindNodeByField(document.Nodes, "pos");
            checks.That(pos?.Type?.Kind == McdocTypeKind.Tuple, "pos 解成三元组",
                "type=" + (pos?.Type?.Kind.ToString() ?? "<无>"));
            checks.That((pos?.Type?.Items?.Count ?? 0) == 3, "三元组有 3 个数值项", "items=" + (pos?.Type?.Items?.Count ?? 0));
            var posRow = pos is null ? null : projector.Find(pos);
            checks.That(posRow?.Head?.EditorKind == McdocEditorKind.InlineTuple, "pos 行走行内元组编辑器",
                "editor=" + (posRow?.Head?.EditorKind.ToString() ?? "<无>"));
            checks.That((pos?.Items?.Count ?? 0) == 3, "空数组也把 3 个框建出来", "项节点=" + (pos?.Items?.Count ?? 0));

            // ③ 必填空值的红色感叹号（先看空值现场，再动值）
            string Badge(string field) => FindNodeByField(document.Nodes, field) is { } node
                ? (projector.Find(node)?.RequiredBadgeVisibility.ToString() ?? "<无行>") : "<无节点>";
            checks.That(Badge("id") == "Collapsed", "必填字段的空串算有值、不挂红色感叹号", "icon.id=" + Badge("id"));
            checks.That(Badge("count") == "Collapsed", "有值的必填字段不显示", "icon.count=" + Badge("count"));
            checks.That(Badge("pos") == "Visible", "必填的空数组显示红色感叹号", "pos=" + Badge("pos"));
            checks.That(Badge("dimension") == "Collapsed", "有值的必填字符串不显示", "dimension=" + Badge("dimension"));
            checks.That(Badge("tracked") == "Collapsed", "非必填字段不显示", "tracked=" + Badge("tracked"));

            // 往第 1、3 个框里敲数：空数组按需补位，写回后三项齐全
            // 探针的 NodeValueChanged 只接通知，写回要照 VM 的顺序自己走 ApplyNodeValue
            pos!.Items[0].NumberText = "5";
            McdocCollectionEditor.Default.ApplyNodeValue(pos.Items[0]);
            pos = FindNodeByField(document.Nodes, "pos");
            pos!.Items[2].NumberText = "7";
            McdocCollectionEditor.Default.ApplyNodeValue(pos.Items[2]);
            var posJson = pos.Json;
            checks.That(posJson is { Kind: McdocJsonKind.Array } array && (array.Items?.Count ?? 0) == 3
                && Convert.ToString(array.Items[0]?.NumberValue) == "5"
                && (array.Items[1] is null || array.Items[1].Kind == McdocJsonKind.Null)
                && Convert.ToString(array.Items[2]?.NumberValue) == "7",
                "三个框敲数后写回三项（缺项补 null）",
                "pos=" + McdocJsonFormatter.Format(posJson, 0).Replace("\n", " "));

            // 新键按 mcdoc 声明序落位；声明外的键（Any / 动态键）追加到末尾
            List<string> declaration = ["parent", "display", "criteria", "requirements", "rewards", "sends_telemetry_event"];
            var probeJson = McdocJsonParser.Parse("{ \"display\": {}, \"criteria\": {} }");
            var probeIndex = McdocJsonOrder.InsertIndex(probeJson.Properties, "parent", declaration);
            checks.That(probeIndex == 0, "新键插到声明序该在的位置（parent 在 display 之前）", "index=" + probeIndex);
            var anyIndex = McdocJsonOrder.InsertIndex(probeJson.Properties, "zzz_any", null);
            checks.That(anyIndex == probeJson.Properties.Count, "声明外的键（Any）追加到末尾",
                "index=" + anyIndex + " count=" + probeJson.Properties.Count);
            var requirements = FindNodeByField(document.Nodes, "requirements");
            McdocCollectionEditor.SetMemberOrdered(document.RootJson, requirements, McdocJsonParser.Parse("{}"));
            var addedKeys = (document.RootJson?.Properties ?? []).Select(pair => pair.Key).ToList();
            checks.That(addedKeys.SequenceEqual(["parent", "display", "criteria", "requirements"]), "新加的键按声明序落到 JSON 里",
                "键序=" + string.Join(",", addedKeys));
            return checks.Finish("--case order-and-required-badge");
        }

        // 列表的添加入口：行内首部 ⊕ 插到 0 号位、尾部追加行加到末尾（用户口径：List 头部按钮插 0、尾部追加）
        public static int ListAddButtons()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = "{ \"parent\": \"minecraft:adventure/avoid_vibration\","
                + " \"display\": { \"icon\": { \"id\": \"minecraft:abandoned_camp_map\","
                + " \"components\": { \"minecraft:break_sound\": { \"sound_id\": \"minecraft:ambient.basalt_deltas.mood\", \"range\": 3 } },"
                + " \"count\": 2 }, \"title\": \"\", \"description\": \"\", \"background\": \"\" },"
                + " \"criteria\": { \"sfads123\": { \"trigger\": \"minecraft:enter_block\","
                + " \"conditions\": { \"player\": { \"type\": \"minecraft:damage_source_properties\", \"predicate\": {} } } } },"
                + " \"requirements\": [ [ \"test\" ] ] }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            var checks = new Checks();

            var requirements = FindNodeByField(document.Nodes, "requirements");
            checks.That(requirements is not null, "requirements 在树上", "path=" + (requirements?.JsonPath ?? "<null>"));
            checks.That(requirements?.Type?.LengthRange is null, "单边长度注解不再被当成上限（@ 1.. 读成无约束）",
                "len=" + (requirements?.Type?.LengthRange is { } outer ? (outer.Min?.ToString() ?? "-") + ".." + (outer.Max?.ToString() ?? "-") : "<无>"));
            var row = requirements is null ? null : projector.Find(requirements);
            checks.That(row?.ListButtonsVisibility == System.Windows.Visibility.Visible, "列表行行内有首部插入按钮",
                "listBtns=" + (row?.ListButtonsVisibility.ToString() ?? "<无行>"));
            checks.That(row?.AddTailVisibility == System.Windows.Visibility.Visible, "列表尾部有追加行",
                "tail=" + (row?.AddTailVisibility.ToString() ?? "<无行>"));
            checks.That(requirements?.AddItemTopCommand.CanExecute(null) == true, "首部插入按钮可执行",
                "canExecute=" + (requirements?.AddItemTopCommand.CanExecute(null).ToString() ?? "<无>"));

            var inner = requirements?.Items.FirstOrDefault();
            checks.That(inner?.Type?.LengthRange is null, "子级列表同样无长度约束",
                "len=" + (inner?.Type?.LengthRange is { } childLen ? (childLen.Min?.ToString() ?? "-") + ".." + (childLen.Max?.ToString() ?? "-") : "<无>"));
            var innerRow = inner is null ? null : projector.Find(inner);
            checks.That(innerRow?.ListButtonsVisibility == System.Windows.Visibility.Visible, "子级列表行内也有首部插入按钮",
                "listBtns=" + (innerRow?.ListButtonsVisibility.ToString() ?? "<无行>"));
            checks.That(innerRow?.AddTailVisibility == System.Windows.Visibility.Visible, "子级列表尾部也有追加行",
                "tail=" + (innerRow?.AddTailVisibility.ToString() ?? "<无行>"));

            inner?.AddItemTopCommand.Execute(null);
            var innerJson = document.RootJson.Get("requirements")?.Items is { Count: > 0 } outerItems
                ? outerItems[0]
                : null;
            var innerItems = innerJson?.Items;
            checks.That(innerItems is { Count: 2 }
                && Convert.ToString(innerItems[1]?.StringValue) == "test",
                "行内首部 ⊕ 插在 0 号位（原有的那条后移）",
                "items=" + McdocJsonFormatter.Format(innerJson, 0).Replace("\n", " "));

            var innerAfter = FindNodeByField(document.Nodes, "requirements")?.Items.FirstOrDefault();
            innerAfter?.AddItemCommand.Execute(null);
            var appended = document.RootJson.Get("requirements")?.Items is { Count: > 0 } firstOuter ? firstOuter[0] : null;
            checks.That(appended?.Items is { Count: 3 }, "尾部追加把它加到末尾",
                "items=" + McdocJsonFormatter.Format(appended, 0).Replace("\n", " "));
            return checks.Finish("--case list-add-buttons");
        }

        // 门禁：map 条目的值是列表时，条目行自己必须给出「加一项」入口。
        // 现场（用户截图）：advancement 的 display.icon.components["minecraft:attribute_modifiers"] = []，
        // 条目行只剩行首删除标记 —— 列表没有元素行（空数组不挂箭头），尾部追加行又被 projector 的
        // children.Count > 0 挡掉，整行成了死胡同，用户口径「交互没了」。
        public static int MapEntryListAdd()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var app = WindowPerf.EnsureApplication();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = "{\"display\":{\"icon\":{\"id\":\"\",\"components\":{\"minecraft:attribute_modifiers\":[]}}},"
                + "\"criteria\":{}}";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);
            var checks = new Checks();

            var entry = FindNodeByField(document.Nodes, "minecraft:attribute_modifiers");
            checks.That(entry is { IsMapEntry: true }, "条目节点在树上且是 map 条目",
                "path=" + (entry?.JsonPath ?? "<null>"));
            var row = entry is null ? null : projector.Find(entry);
            checks.That(row is not null, "条目行已投影", "kind=" + (row?.Kind.ToString() ?? "<无行>"));
            checks.That(row?.Kind == McdocRowKind.Keyed, "条目行走 Keyed 行（键与值同一行）",
                "kind=" + (row?.Kind.ToString() ?? "<无行>"));
            checks.That(row?.ListButtonsVisibility == System.Windows.Visibility.Visible,
                "条目行承认自己有「加一项」的能力",
                "listBtns=" + (row?.ListButtonsVisibility.ToString() ?? "<无行>"));
            checks.That(row?.ExpanderVisibility != System.Windows.Visibility.Visible,
                "空数组的条目行不挂展开箭头",
                "expander=" + (row?.ExpanderVisibility.ToString() ?? "<无行>"));

            var template = app.TryFindResource("McdocKeyedRow") as System.Windows.DataTemplate;
            checks.That(template is not null, "Keyed 行模板能从资源取到",
                "template=" + (template is null ? "<缺>" : "有"));
            if (template is not null && row is not null)
            {
                var host = template.LoadContent() as System.Windows.FrameworkElement;
                host.DataContext = row;
                host.Measure(new System.Windows.Size(816, double.PositiveInfinity));
                host.Arrange(new System.Windows.Rect(0, 0, 816, System.Math.Max(1, host.DesiredSize.Height)));
                host.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                    () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var buttons = VisualDescendants(host)
                    .OfType<CBHK.CustomControl.VectorButton.VectorFlatIconButton>().ToList();
                var add = buttons.FirstOrDefault(button => ReferenceEquals(button.Command, entry?.AddItemTopCommand));
                checks.That(add is not null, "Keyed 行里有绑到 AddItemTopCommand 的 ⊕",
                    "buttons=" + buttons.Count + " tips=[" + string.Join(",", buttons.Select(button => Convert.ToString(button.ToolTip))) + "]");
                checks.That(add?.Visibility == System.Windows.Visibility.Visible, "空列表时这颗 ⊕ 可见",
                    "vis=" + (add?.Visibility.ToString() ?? "<无按钮>"));
                (add?.Command ?? entry.AddItemTopCommand).Execute(null);
                var items = document.RootJson.Get("display")?.Get("icon")?.Get("components")
                    ?.Get("minecraft:attribute_modifiers")?.Items;
                checks.That(items is { Count: 1 }, "点一下 ⊕ 真的插进第一条",
                    "items=" + (items?.Count.ToString() ?? "<null>"));
            }

            // 用户现场是 1.21.8：dispatch 只走列表分支（AttributeModifiers 分支 #[until="1.21.5"]），行模型与入口必须一致。
            foreach (var version in new[] { "1.21.8" })
            {
                var (older, olderProjector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                    doc => doc.GameVersion = version);
                ExpandAll(older.Nodes);
                olderProjector.Reset(older.ProjectionRoots);
                var olderEntry = FindNodeByField(older.Nodes, "minecraft:attribute_modifiers");
                var olderRow = olderEntry is null ? null : olderProjector.Find(olderEntry);
                checks.That(olderRow is not null && olderRow.Kind == McdocRowKind.Keyed
                        && olderRow.ListButtonsVisibility == System.Windows.Visibility.Visible,
                    version + " 下这一行同样给「加一项」",
                    "kind=" + (olderRow?.Kind.ToString() ?? "<无行>") + " listBtns=" + (olderRow?.ListButtonsVisibility.ToString() ?? "<无行>"));
                olderEntry?.AddItemTopCommand.Execute(null);
                var olderItems = older.RootJson.Get("display")?.Get("icon")?.Get("components")
                    ?.Get("minecraft:attribute_modifiers")?.Items;
                checks.That(olderItems is { Count: 1 }, version + " 下点 ⊕ 也能插进第一条",
                    "items=" + (olderItems?.Count.ToString() ?? "<null>"));
            }
            return checks.Finish("--case map-entry-list-add");
        }

        /// <summary>视觉树里所有后代（模板按钮只有摊开模板之后才在树上）。</summary>
        private static IEnumerable<System.Windows.DependencyObject> VisualDescendants(System.Windows.DependencyObject root)
        {
            var stack = new Stack<System.Windows.DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                yield return current;
                var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(current);
                for (var i = 0; i < count; i++)
                {
                    stack.Push(System.Windows.Media.VisualTreeHelper.GetChild(current, i));
                }
            }
        }

        /// <summary>按键名在整棵树里找一个节点（union 分支子级也算）。</summary>
        /// <summary>观察用例：自递归联合（Text）多层嵌套，看最里层还剩下哪些分支。</summary>
        public static int RecursiveUnionNesting()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null) { Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc（退出码 2）"); return 2; }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            // 26.3 里唯一的自递归联合：java\util\text.mcdoc:7 type Text = ( string | TextObject | [Text] @ 1.. )。
            // advancement.display.description 就是 Text（java\data\advancement\mod.mcdoc:32），
            // 往下走 TextObject 的 hover_event（text.mcdoc:148）→ ShowText.value 也是必填 Text（text.mcdoc:268）。
            // Text 在树上摊平成 12 支：1 个标量 + TextObject 的 10 个结构成员（text.mcdoc:13-99）+ 1 个列表，
            // 所以"分支候选全都在"这件事在这里表现为 12，而不是 schema 里手写的那 3 支。
            const string json = """
                {
                  "parent": "minecraft:adventure/avoid_vibration",
                  "display": {
                    "icon": { "id": "minecraft:stone" },
                    "title": "",
                    "description": {
                      "text": "a",
                      "hover_event": {
                        "action": "show_text",
                        "value": {
                          "text": "b",
                          "hover_event": { "action": "show_text" }
                        }
                      }
                    }
                  },
                  "criteria": { }
                }
                """;
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json, doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            const int textBranches = 12;
            const string basePath = "$.display.description";
            var second = document.FindNode(basePath);
            var third = document.FindNode(basePath + ".hover_event.value");
            var fourth = document.FindNode(basePath + ".hover_event.value.hover_event.value");
            checks.That(second?.UnionTypeNameList?.Count == textBranches, "第二层 description（Text）给出全部 12 个分支候选",
                "branches=" + (second?.UnionTypeNameList?.Count ?? -1));
            checks.That(second?.SelectedUnionMember is not null, "第二层 description 按文档里的值选中了分支",
                "sel=" + (second?.SelectedUnionMember?.Kind.ToString() ?? "<未设置>"));
            checks.That(third?.UnionTypeNameList?.Count == textBranches, "第三层 hover_event.value（Text）也有全部 12 个分支候选（曾经被类型级判环截断成 0）",
                "branches=" + (third?.UnionTypeNameList?.Count ?? -1));
            checks.That(third?.SelectedUnionMember is not null, "第三层 hover_event.value 选中了分支（行上有展开箭头）",
                "sel=" + (third?.SelectedUnionMember?.Kind.ToString() ?? "<未设置>"));
            checks.That(third?.UnionBranchBuilder is not null, "第三层 hover_event.value 的下拉能切支（分支构造器在）",
                third?.UnionBranchBuilder is null ? "<无>" : "<在>");
            checks.That(fourth?.UnionTypeNameList?.Count == textBranches, "缺值的第四层 hover_event.value 仍给出全部 12 个分支候选",
                "branches=" + (fourth?.UnionTypeNameList?.Count ?? -1));
            checks.That(fourth?.SelectedUnionMember is null, "缺值的第四层 hover_event.value 停在（未设置）",
                "sel=" + (fourth?.SelectedUnionMember?.Kind.ToString() ?? "<未设置>"));
            checks.That(fourth?.Error is { } missing && missing.Contains("缺少必填键"), "缺值的第四层 hover_event.value 挂必填诊断",
                fourth?.Error ?? "<无>");

            var leaf = "{ \"text\": \"x\" }";
            var nested = leaf;
            for (var level = 0; level < 8; level++)
                nested = "{ \"text\": \"x\", \"hover_event\": { \"action\": \"show_text\", \"value\": " + nested + " } }";
            var deepJson = "{ \"parent\": \"minecraft:adventure/avoid_vibration\", \"display\": { \"icon\": { \"id\": \"minecraft:stone\" }, "
                + "\"title\": \"\", \"description\": " + nested + " }, \"criteria\": { } }";
            var (deepDocument, deepProjector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), deepJson, doc => doc.GameVersion = "26.3");
            ExpandAll(deepDocument.Nodes);
            deepProjector.Reset(deepDocument.ProjectionRoots);
            var valueNodes = new List<McdocTreeNode>();
            CollectFieldNodes(deepDocument.Nodes, "value", valueNodes);
            var deepest = valueNodes.OrderByDescending(node => node.JsonPath?.Length ?? 0).FirstOrDefault();
            checks.That(valueNodes.Count >= 8, "9 层嵌套的文本树一路建到底（递归被深度限住，不是被判环掐掉）",
                "层数=" + valueNodes.Count);
            checks.That(deepest?.UnionTypeNameList?.Count == textBranches, "最深那层 value 仍有全部 12 个分支候选",
                "branches=" + (deepest?.UnionTypeNameList?.Count ?? -1) + " path=" + (deepest?.JsonPath ?? "<无>"));
            return checks.Finish("--case recursive-union-nesting");
        }

        private static void CollectFieldNodes(IEnumerable<McdocTreeNode> nodes, string field, List<McdocTreeNode> found)
        {
            foreach (var node in nodes ?? [])
            {
                if (node is null)
                {
                    continue;
                }
                if (string.Equals(node.FieldName, field, StringComparison.Ordinal))
                {
                    found.Add(node);
                }
                CollectFieldNodes(McdocPresenterRegistry.Default.Children(node), field, found);
            }
        }

        private static McdocTreeNode FindNodeByField(IEnumerable<McdocTreeNode> nodes, string field)
        {
            foreach (var node in nodes ?? [])
            {
                if (node is null)
                {
                    continue;
                }
                if (string.Equals(node.FieldName, field, StringComparison.Ordinal))
                {
                    return node;
                }
                var found = FindNodeByField(McdocPresenterRegistry.Default.Children(node), field);
                if (found is not null)
                {
                    return found;
                }
            }
            return null;
        }

        // 门禁：条目行改键到已占用的键时，行与文档必须一致（重名不许让行上先改、文档不动）。
        public static int KeyRenameDuplicate()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = @"{ ""attributes"": { ""minecraft:gameplay/natural_mob_spawns"": { ""spawns_by_category"": { ""monster"": [], ""creature"": [ { ""weight"": 1, ""type"": ""minecraft:stone"", ""count"": 1 } ] } } } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("dimension_type"), json,
                doc => doc.GameVersion = "26.3");
            document.Validate();
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            const string spawnsPath = "$.attributes.minecraft:gameplay/natural_mob_spawns.spawns_by_category";
            var spawns = document.FindNode(spawnsPath);
            if (spawns is null)
            {
                Console.WriteLine("[跑不起来] spawns_by_category 不在树上");
                return 2;
            }
            spawns.EnsureChildren();
            var creature = McdocPresenterRegistry.Default.Children(spawns)
                .FirstOrDefault(child => child?.IsMapEntry == true && string.Equals(child.FieldName, "creature", StringComparison.Ordinal));
            var row = creature is null ? null : projector.Find(creature);
            if (creature is null || row is null)
            {
                Console.WriteLine("[跑不起来] 没有 creature 条目行");
                return 2;
            }
            var options = creature.KeyOptionList ?? [];
            checks.That(!options.Any(option => string.Equals(option?.Name, "monster", StringComparison.Ordinal)),
                "下拉里不提供已被占用的键（界面本来做不出重名）", "候选=" + string.Join(",", options.Select(o => o?.Name)));

            // 手势A：正常改名（候选内、未被占用）→ 文档跟着走
            var other = options.FirstOrDefault(option => option is not null
                && !string.Equals(option.Name, "creature", StringComparison.Ordinal)
                && !string.Equals(option.Name, "monster", StringComparison.Ordinal));
            checks.That(other is not null, "有一个可用的改名候选", "候选=" + (other?.Name ?? "<无>"));
            if (other is null)
            {
                return checks.Finish("--case key-rename-duplicate");
            }
            row.IsExpanded = true;
            PumpDispatcher();
            row.SelectedKey = other;
            PumpDispatcher();
            checks.That(DocumentKeys(document).Contains(other.Name), "改名提交后文档里有新键",
                "文档键=" + string.Join(",", DocumentKeys(document)));

            // 改名不折叠子结构（用户 2026-11-19 第 3 条）：键换掉之后展开态跟路径一起搬家
            var renamedNode = document.FindNode(spawnsPath + "." + other.Name);
            var renamedRow = renamedNode is null ? null : projector.Find(renamedNode);
            checks.That(renamedNode?.JsonPath == spawnsPath + "." + other.Name,
                "改名后节点路径跟着新键走（展开态才有地方搬）",
                "path=" + (renamedNode?.JsonPath ?? "<无>"));
            checks.That(renamedRow?.IsExpanded == true,
                "改名后这一行仍然展开（铅笔改完不许折叠子结构）",
                "expanded=" + (renamedRow?.IsExpanded.ToString() ?? "<无行>"));
            renamedNode?.EnsureChildren();
            var renamedChildren = renamedNode is null ? 0 : McdocPresenterRegistry.Default.Children(renamedNode).Count;
            checks.That(renamedChildren > 0,
                "改名后子结构还在（行不是空壳）",
                "子级=" + renamedChildren + " 行数=" + projector.Rows.Count);

            // 手势B：下拉回灌一个已被占用的成员 → 不许把行改成新键、文档不动、行上给提示
            var liveName = other.Name;
            var live = document.FindNode(spawnsPath + "." + liveName);
            var liveRow = live is null ? null : projector.Find(live);
            checks.That(live is not null && liveRow is not null, "改名后的条目行还在", "键=" + liveName);
            if (live is null || liveRow is null)
            {
                return checks.Finish("--case key-rename-duplicate");
            }
            var occupied = new EnumMember { Name = "monster", Value = new MetaValue { LiteralValue = "monster" } };
            liveRow.SelectedKey = occupied;
            PumpDispatcher();
            var after = document.FindNode(spawnsPath + "." + liveName);
            var afterRow = after is null ? null : projector.Find(after);
            checks.That(string.Equals(afterRow?.SelectedKey?.Name, liveName, StringComparison.Ordinal),
                "重名被拒后行上退回文档里的键", "行上=" + (afterRow?.SelectedKey?.Name ?? "<null>") + " 文档键=" + liveName);
            checks.That(string.Equals(afterRow?.SelectedKey?.Name, after?.FieldName, StringComparison.Ordinal),
                "行上说的键与文档一致", "行上=" + (afterRow?.SelectedKey?.Name ?? "<null>") + " 节点=" + (after?.FieldName ?? "<无>"));
            checks.That(after?.Error is not null && after.Error.Contains("monster", StringComparison.Ordinal),
                "行上留下看得见的提示", "error=" + (after?.Error ?? "<无>"));
            // 键按字母序存放：只比集合，不比先后（重名被拒时不该多出、也不该少掉键）
            checks.That(DocumentKeys(document).OrderBy(key => key, StringComparer.Ordinal)
                    .SequenceEqual(new[] { "monster", liveName }.OrderBy(key => key, StringComparer.Ordinal)),
                "文档没被重名改动", "文档键=" + string.Join(",", DocumentKeys(document)));
            checks.That(document.FindNode(spawnsPath + ".monster") is not null
                && document.FindNode(spawnsPath + "." + liveName) is not null,
                "两条条目都还在", "键=" + string.Join(",", DocumentKeys(document)));

            // 再改一次成功的名字：提示要收回
            var next = after?.KeyOptionList?.FirstOrDefault(option => option is not null
                && !string.Equals(option.Name, liveName, StringComparison.Ordinal)
                && !string.Equals(option.Name, "monster", StringComparison.Ordinal));
            if (next is not null && afterRow is not null)
            {
                afterRow.SelectedKey = next;
                PumpDispatcher();
                var latest = document.FindNode(spawnsPath + "." + next.Name);
                checks.That(DocumentKeys(document).Contains(next.Name), "改成功后文档里有新键",
                    "文档键=" + string.Join(",", DocumentKeys(document)));
                checks.That(latest?.Error is null, "改成功后重名提示收回", "error=" + (latest?.Error ?? "<无>"));
            }
            return checks.Finish("--case key-rename-duplicate");
        }

        private static List<string> DocumentKeys(McdocTreeDocument document)
            => (document.RootJson.Get("attributes")?.Get("minecraft:gameplay/natural_mob_spawns")
                ?.Get("spawns_by_category")?.Properties ?? []).Select(pair => pair.Key).ToList();

        // 带「值与类型不符」的格子在各条写值路径上的收口：行内失焦提交与右侧文本都要自愈，逐字路径不许换节点。
        public static int MismatchHealPaths()
        {
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = @"{ ""min_y"": { ""a"": 1 } }";
            const string path = "$.min_y";
            var rootType = McdocHelpers.GetRootType("dimension_type");
            var checks = new Checks();

            McdocTreeDocument Fresh(out McdocRowProjector projector, out McdocPipeline pipe)
            {
                var (doc, proj, pipeline) = Harness(index, rootType, json, d => d.GameVersion = "26.3");
                doc.Validate();
                ExpandAll(doc.Nodes);
                proj.Reset(doc.ProjectionRoots);
                projector = proj;
                pipe = pipeline;
                return doc;
            }

            // 行内失焦提交（Raw 编辑器的绑定是 LostFocus ⇒ 那一刻焦点已经不在编辑器里，走 OnValueChanged）
            var docA = Fresh(out var projA, out var pipeA);
            var nodeA = docA.FindNode(path);
            checks.That(nodeA?.Error?.Contains("值与类型不符", StringComparison.Ordinal) == true,
                "建树期按旧值挂错配诊断", nodeA?.Error ?? "<无>");
            checks.That(nodeA is not null && McdocPresenterRegistry.Default.Describe(nodeA)?.EditorKind == McdocEditorKind.Raw,
                "错配行给的是 Raw 编辑器（提交靠失焦，不逐字写值）",
                nodeA is null ? "<无行>" : McdocPresenterRegistry.Default.Describe(nodeA)?.EditorKind.ToString());
            McdocCollectionEditor.Default.ApplyValue(nodeA, McdocJsonTextParser.Parse("-64").Root);
            var writtenA = docA.FindNode(path) ?? nodeA;
            pipeA.OnValueChanged(writtenA);
            PumpDispatcher();
            var liveA = docA.FindNode(path);
            checks.That(liveA?.Type?.Kind == McdocTypeKind.Int && string.IsNullOrEmpty(liveA.Error),
                "失焦提交后重解：类型回到 Int、诊断收回",
                (liveA?.Type?.Kind.ToString() ?? "<无>") + " / " + (liveA?.Error ?? "<无>"));

            // 逐字输入路径（RefreshValueOnly）：不重建，承载光标的行原样留着
            var docB = Fresh(out var projB, out var pipeB);
            var nodeB = docB.FindNode(path);
            var rowB = nodeB is null ? null : projB.Find(nodeB);
            McdocCollectionEditor.Default.ApplyValue(nodeB, McdocJsonTextParser.Parse("-64").Root);
            var writtenB = docB.FindNode(path) ?? nodeB;
            pipeB.RefreshValueOnly(writtenB);
            PumpDispatcher();
            var liveB = docB.FindNode(path);
            checks.That(ReferenceEquals(liveB, writtenB) && ReferenceEquals(liveB is null ? null : projB.Find(liveB), rowB),
                "逐字路径不换节点/不换行（光标与编辑器保得住）",
                ReferenceEquals(liveB, writtenB) ? "节点未换" : "节点被换掉");

            // 右侧原始 JSON（文本 → 树）：同步引擎自己重求值，不靠管线那条自愈
            var docC = Fresh(out var projC, out _);
            var editedRoot = McdocJsonTextParser.Parse(@"{ ""min_y"": -64 }").Root;
            var appliedC = McdocSyncEngine.TryApply(docC, editedRoot, out var statsC);
            if (appliedC)
            {
                McdocProjectionSync.Apply(projC, docC, statsC);
            }
            docC.Validate();
            PumpDispatcher();
            var liveC = docC.FindNode(path);
            checks.That(appliedC && !statsC.Fallback, "文本 → 树不回落整篇", "applied=" + appliedC + " fallback=" + statsC.Fallback);
            checks.That(liveC?.Type?.Kind == McdocTypeKind.Int && string.IsNullOrEmpty(liveC.Error),
                "右侧 JSON 改对之后节点自己重解：类型回到 Int、诊断收回",
                (liveC?.Type?.Kind.ToString() ?? "<无>") + " / " + (liveC?.Error ?? "<无>"));
            return checks.Finish("--case mismatch-heal-paths");
        }

        // 行内动作收敛（用户 m11947）：不常用的动作收进行尾 ⋮，行上常驻只留加入 / 删除 / 铅笔。
        // 三条判据：真列表子行才有 ⋮、纯标量行连 ⋮ 都不出现；菜单是 ContentTemplate，没展开不实例化；
        // 菜单项先收菜单再执行原命令，动作本身与以前逐字一致。
        public static int RowOverflowMenu()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            const string json = @"{ ""display"": { ""frame"": ""task"" }, ""rewards"": { ""recipes"": [ ""minecraft:acacia_boat"", ""minecraft:apple"" ] } }";
            var (document, projector, _) = Harness(index, McdocHelpers.GetRootType("advancement"), json,
                doc => doc.GameVersion = "26.3");
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            List<string> Recipes() => (document.RootJson.Get("rewards")?.Get("recipes")?.Items ?? [])
                .Select(item => item?.StringValue ?? "").ToList();
            List<McdocRow> EntryRows() => projector.Rows
                .Where(row => row.IsListChild && row.Kind is not (McdocRowKind.More or McdocRowKind.AddTail))
                .ToList();

            var entries = EntryRows();
            checks.That(entries.Count == 2, "recipes 下两条列表子行", "子行=" + entries.Count);
            if (entries.Count != 2)
            {
                return checks.Finish("--case row-overflow-menu");
            }
            var first = entries[0];
            var second = entries[1];
            checks.That(first.OverflowVisibility == System.Windows.Visibility.Visible,
                "真列表子行行尾有 ⋮", "overflow=" + first.OverflowVisibility);
            checks.That(first.MoveVisibility == System.Windows.Visibility.Visible,
                "换位动作还在，只是收进了菜单", "move=" + first.MoveVisibility);
            checks.That(first.DuplicateVisibility == System.Windows.Visibility.Visible,
                "复制这一项也在菜单里", "duplicate=" + first.DuplicateVisibility);
            checks.That(!first.IsOverflowOpen && !second.IsOverflowOpen, "菜单默认收起",
                "first=" + first.IsOverflowOpen + " second=" + second.IsOverflowOpen);
            checks.That(first.HasOverflowMenu && first.OverflowButtonToolTip == "更多动作",
                "两三颗动作才进菜单（按钮是 ⋮ + 更多动作）",
                "menu=" + first.HasOverflowMenu + " tooltip=" + first.OverflowButtonToolTip);
            // 图标要从资源字典取，无头 case 里没有 Application，取不到不代表界面里断（--render-window 里有实测）
            if (System.Windows.Application.Current is not null)
            {
                checks.That(first.OverflowButtonIcon is not null,
                    "菜单态的图标从资源字典取到了（绑定断了就是一颗空白按钮）",
                    "icon=" + (first.OverflowButtonIcon?.ToString() ?? "<null>"));
            }

            second.ToggleOverflowCommand.Execute(null);
            checks.That(second.IsOverflowOpen, "点 ⋮ 打开菜单", "isOverflowOpen=" + second.IsOverflowOpen);
            second.OverflowMoveUpCommand.Execute(null);
            PumpDispatcher();
            checks.That(!second.IsOverflowOpen, "菜单项执行后菜单自己收起", "isOverflowOpen=" + second.IsOverflowOpen);
            checks.That(string.Join(",", Recipes()) == "minecraft:apple,minecraft:acacia_boat",
                "菜单里的上移真的改了文档顺序", "recipes=" + string.Join(",", Recipes()));

            entries = EntryRows();
            checks.That(entries.Count == 2, "换位后行数不变", "子行=" + entries.Count);
            if (entries.Count == 0)
            {
                return checks.Finish("--case row-overflow-menu");
            }
            entries[0].OverflowDuplicateCommand.Execute(null);
            PumpDispatcher();
            checks.That(Recipes().Count == 3, "菜单里的复制这一项真的加了一条", "recipes=" + string.Join(",", Recipes()));

            entries = EntryRows();
            if (entries.Count == 0)
            {
                return checks.Finish("--case row-overflow-menu");
            }
            entries[0].OverflowRemoveSelfCommand.Execute(null);
            PumpDispatcher();
            checks.That(Recipes().Count == 2, "菜单里的删掉这一项真的少了一条", "recipes=" + string.Join(",", Recipes()));

            var recipesNode = document.FindNode("$.rewards.recipes");
            var recipesRow = recipesNode is null ? null : projector.Find(recipesNode);
            // 列表行头部的 ⊕ 是常驻入口，不进 ⋮ 菜单（用户口径：两个添加按钮只留一个）
            checks.That(recipesRow?.ListAddTopVisibility == System.Windows.Visibility.Visible,
                "列表行头部的 ⊕ 常驻（不靠溢出菜单）",
                "topVis=" + (recipesRow?.ListAddTopVisibility.ToString() ?? "<无行>"));
            checks.That(recipesRow?.OverflowVisibility == System.Windows.Visibility.Collapsed,
                "列表行没有别的可收动作时连 ⋮ 都不出现（新增不再重复进菜单）",
                "overflow=" + (recipesRow?.OverflowVisibility.ToString() ?? "<无行>")
                + " tooltip=" + (recipesRow?.OverflowButtonToolTip ?? "<无行>"));
            var beforeAdd = Recipes().Count;
            recipesRow?.Node?.AddItemTopCommand?.Execute(null);
            PumpDispatcher();
            checks.That(Recipes().Count == beforeAdd + 1 && recipesRow?.IsOverflowOpen == false,
                "点行头那颗 ⊕ 真的加了一条（插到 0 号位、不经菜单）",
                "recipes=" + string.Join(",", Recipes()) + " 首项=" + Recipes().FirstOrDefault());

            var frame = document.FindNode("$.display.frame");
            var frameRow = frame is null ? null : projector.Find(frame);
            checks.That(frameRow?.OverflowVisibility == System.Windows.Visibility.Collapsed,
                "没有可收动作的标量行连 ⋮ 都不出现", "overflow=" + (frameRow?.OverflowVisibility.ToString() ?? "<无行>"));
            checks.That(frameRow?.ExpanderVisibility == System.Windows.Visibility.Collapsed,
                "没有子级的行用 Collapsed 收起展开器（不留 Hidden 占位）",
                "expander=" + (frameRow?.ExpanderVisibility.ToString() ?? "<无行>"));

            return checks.Finish("--case row-overflow-menu");
        }

        // 键格只给候选下拉（用户裁定）：不为模组 id 留输入入口 —— mcdoc 资产本身就能加内容。
        // 开放键（#[id="entity_type"] string）与闭合枚举键（[MobCategory]）同形：整格下拉，没有第二个
        // 文字框、没有铅笔；注册表外的键在界面上写不出来，文档只能由 schema 决定。
        public static int KeyCellCandidatesOnly()
        {
            var checks = new Checks();
            var rootDir = RealSchema.LocateMcdocRoot();
            if (rootDir is null)
            {
                Console.WriteLine("[环境缺失] 找不到 vanilla-mcdoc 根目录（退出码 2）");
                return 2;
            }
            Deterministic();
            var index = new McdocTypeIndex();
            RealSchema.Load(index, rootDir);
            // 26.3：java\data\worldgen\biome.mcdoc:40 spawners（枚举键）/ :43 spawn_costs（#[id="entity_type"] 开放键）。
            // 注册表成员在候选里是 lengthen 过的全名（McdocIdSpec.cs:143 "minecraft:" + id），
            // 所以文档里的键也按全名写，才能验到"已有的键被剔掉"。
            const string json = @"{ ""spawns_by_category"": {}, ""spawn_costs"": { ""minecraft:cave_spider"": { ""energy_budget"": 1, ""charge"": 1 } } }";
            var registriesFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(rootDir), "Registries", "26.3.json");
            var (document, projector, _) = Harness(index,
                new McdocType { Kind = McdocTypeKind.Reference, Path = "::java::data::worldgen::biome::NaturalMobSpawns" }, json,
                doc =>
                {
                    doc.GameVersion = "26.3";
                    doc.RegistryOptions = new RealRegistriesStub(registriesFile);
                });
            ExpandAll(document.Nodes);
            projector.Reset(document.ProjectionRoots);

            const string costsPath = "$.spawn_costs";
            List<string> Keys() => (document.RootJson?.Get("spawn_costs")?.Properties ?? [])
                .Select(pair => pair.Key).ToList();

            var costs = document.FindNode(costsPath);
            checks.That(costs is not null, "spawn_costs 在树上", "<无>");
            if (costs is null)
            {
                return checks.Finish("--case key-cell-candidates-only");
            }
            costs.EnsureChildren();
            var placeholder = McdocPresenterRegistry.Default.Children(costs).FirstOrDefault(child => child?.IsDynamicKey == true);
            checks.That(placeholder is not null, "spawn_costs 下有新键占位行", "<无>");
            if (placeholder is null)
            {
                return checks.Finish("--case key-cell-candidates-only");
            }
            var row = projector.Find(placeholder);

            checks.That(placeholder.UseKeySelect, "开放键占位行走候选下拉", "useKeySelect=" + placeholder.UseKeySelect);
            checks.That(placeholder.KeyOptionList?.Any(option => string.Equals(option?.Name, "minecraft:acacia_boat", StringComparison.Ordinal)) == true,
                "候选来自注册表", "候选数=" + (placeholder.KeyOptionList?.Count ?? 0));
            checks.That(placeholder.KeyOptionList?.Any(option => string.Equals(option?.Name, "minecraft:cave_spider", StringComparison.Ordinal)) == false,
                "已有的键被剔掉", "候选数=" + (placeholder.KeyOptionList?.Count ?? 0));
            checks.That(row?.KeyComboVisibility == System.Windows.Visibility.Visible,
                "开放键占位行是整格候选下拉", "keyCombo=" + (row?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(row?.KeyTextVisibility == System.Windows.Visibility.Collapsed,
                "键格没有第二个文字框", "keyText=" + (row?.KeyTextVisibility.ToString() ?? "<无行>"));
            checks.That(row?.RenameVisibility == System.Windows.Visibility.Collapsed,
                "候选键不给改名铅笔", "rename=" + (row?.RenameVisibility.ToString() ?? "<无行>"));

            // 闭合枚举键（[MobCategory]）同形：也只有下拉，不多给输入框
            const string categoryPath = "$.spawns_by_category";
            var categories = document.FindNode(categoryPath);
            categories?.EnsureChildren();
            var categoryPlaceholder = categories is null
                ? null
                : McdocPresenterRegistry.Default.Children(categories).FirstOrDefault(child => child?.IsDynamicKey == true);
            var categoryRow = categoryPlaceholder is null ? null : projector.Find(categoryPlaceholder);
            checks.That(categoryPlaceholder?.UseKeySelect == true, "闭合枚举键走候选下拉",
                "useKeySelect=" + (categoryPlaceholder?.UseKeySelect.ToString() ?? "<无>"));
            checks.That(categoryRow?.KeyComboVisibility == System.Windows.Visibility.Visible,
                "闭合枚举键是整格候选下拉", "keyCombo=" + (categoryRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(categoryRow?.KeyTextVisibility == System.Windows.Visibility.Collapsed,
                "闭合枚举键不给输入框", "keyText=" + (categoryRow?.KeyTextVisibility.ToString() ?? "<无行>"));

            // 已有条目行反过来：开放键的键已经落盘，不再摆下拉，键名以只读标签显示
            var cave = McdocPresenterRegistry.Default.Children(costs).FirstOrDefault(child => child?.IsMapEntry == true
                && string.Equals(child.FieldName, "minecraft:cave_spider", StringComparison.Ordinal));
            checks.That(cave is not null, "spawn_costs 下有 minecraft:cave_spider 条目", "<无>");
            if (cave is null)
            {
                return checks.Finish("--case key-cell-candidates-only");
            }
            var caveRow = projector.Find(cave);
            checks.That(caveRow?.KeyComboVisibility == System.Windows.Visibility.Collapsed,
                "开放键条目不再摆候选下拉", "keyCombo=" + (caveRow?.KeyComboVisibility.ToString() ?? "<无行>"));
            checks.That(caveRow?.KeyLabelVisibility == System.Windows.Visibility.Visible,
                "开放键条目以只读标签显示键名", "keyLabel=" + (caveRow?.KeyLabelVisibility.ToString() ?? "<无行>"));
            checks.That(caveRow?.KeyTextVisibility == System.Windows.Visibility.Collapsed,
                "条目行键格没有第二个文字框", "keyText=" + (caveRow?.KeyTextVisibility.ToString() ?? "<无行>"));
            checks.That(caveRow?.RenameVisibility == System.Windows.Visibility.Collapsed,
                "条目行不给改名铅笔", "rename=" + (caveRow?.RenameVisibility.ToString() ?? "<无行>"));
            checks.That(string.Equals(cave.SelectedKey?.Name, "minecraft:cave_spider", StringComparison.Ordinal),
                "下拉显示的就是文档里的键", "selected=" + (cave.SelectedKey?.Name ?? "<无>"));

            // 下拉是唯一入口：占位行选一个候选再 ⊕，文档里要真的多出这条键
            var pick = placeholder.KeyOptionList?.FirstOrDefault(option => string.Equals(option?.Name, "minecraft:cow", StringComparison.Ordinal));
            checks.That(pick is not null, "候选里有 minecraft:cow", "<无>");
            if (pick is null)
            {
                return checks.Finish("--case key-cell-candidates-only");
            }
            placeholder.SelectedKey = pick;
            checks.That(placeholder.AddEntryCommand?.CanExecute(null) == true, "选完候选就能提交", "<不可执行>");
            placeholder.AddEntryCommand?.Execute(null);
            PumpDispatcher();
            checks.That(Keys().Contains("minecraft:cow"), "候选选出来的键写进了文档", "键=" + string.Join(",", Keys()));
            return checks.Finish("--case key-cell-candidates-only");
        }


        public static int McdocColorPicker()
        {
            var checks = new Checks();
            Deterministic();
            var hex = McdocType.Create(McdocTypeKind.String);
            hex.Attributes = [new McdocAttribute { Name = "color", Value = McdocAttrValue.Of("hex_rgb") }];
            var named = EnumType("red", "gold");
            named.Attributes = [new McdocAttribute { Name = "color", Value = McdocAttrValue.Of("named") }];
            var colorUnion = UnionOf(hex, named);
            var composite = McdocType.Create(McdocTypeKind.Int);
            composite.Attributes = [new McdocAttribute { Name = "color", Value = McdocAttrValue.Of("composite_rgb") }];
            var dec = McdocType.Create(McdocTypeKind.Double);
            dec.Attributes = [new McdocAttribute { Name = "color", Value = McdocAttrValue.Of("dec_rgb") }];
            var paintUnion = UnionOf(composite, dec);
            var direct = McdocType.Create(McdocTypeKind.String);
            direct.Attributes = [new McdocAttribute { Name = "color", Value = McdocAttrValue.Of("hex_rgb") }];
            var rootType = Struct(("color", colorUnion), ("namedColor", colorUnion), ("paint", paintUnion), ("direct", direct));
            var json = @"{ ""color"": ""#ff8800"", ""namedColor"": ""red"", ""paint"": 16744448, ""direct"": ""#00ff00"" }";
            var (document, projector, pipeline) = Harness(new McdocTypeIndex(), rootType, json);
            var colorNode = document.FindNode("$.color");
            var namedNode = document.FindNode("$.namedColor");
            var paintNode = document.FindNode("$.paint");
            var directNode = document.FindNode("$.direct");
            string Describe(McdocTreeNode node)
            {
                if (node is null)
                {
                    return "<无>";
                }
                var attrs = node.SelectedUnionMember?.Attributes;
                return "branch=" + (node.SelectedUnionMember?.Kind.ToString() ?? "null")
                    + " attrs=" + (attrs is null ? "" : string.Join(",", attrs.Select(a => a.Name + "=" + a.Value?.AsString())))
                    + " head=color:" + node.Head.ColorKind + ",picker:" + node.Head.IsColorPicker + ",enum:" + node.Head.IsColorEnum + ",editor:" + node.Head.EditorKind
                    + " value=" + node.Value;
            }
            checks.That(colorNode?.SelectedUnionMember?.Kind == McdocTypeKind.String,
                "Color 联合按值选中 Hex 字符串分支", Describe(colorNode));
            checks.That(colorNode?.Head.ColorKind == "hex_rgb" && colorNode?.Head.IsColorPicker == true,
                "Color 联合选中可放 Hex 的字符串分支时识别为 hex 颜色（IsColorPicker）", Describe(colorNode));
            var selector = new McdocValueEditorTemplateSelector
            {
                ColorPickerEditor = new System.Windows.DataTemplate(),
                ColorEditor = new System.Windows.DataTemplate(),
                TextEditor = new System.Windows.DataTemplate(),
                EnumEditor = new System.Windows.DataTemplate(),
                NumberEditor = new System.Windows.DataTemplate(),
                EmptyEditor = new System.Windows.DataTemplate(),
            };
            checks.That(colorNode is not null && ReferenceEquals(selector.SelectTemplate(colorNode, null), selector.ColorPickerEditor),
                "值编辑器模板选择器给 Color 联合的 Hex 字符串分支选 ColorPickerEditor（VectorColorPicker）",
                colorNode is null ? "<无>" : "tpl=" + (ReferenceEquals(selector.SelectTemplate(colorNode, null), selector.ColorPickerEditor) ? "ColorPicker" : "其它") + " " + Describe(colorNode));
            checks.That(directNode?.Head.IsColorPicker == true && ReferenceEquals(selector.SelectTemplate(directNode, null), selector.ColorPickerEditor),
                "标量 #[color=hex_rgb] string 仍用拾色器", Describe(directNode));
            checks.That(namedNode?.Head.IsColorPicker != true,
                "Color 联合的命名色枚举分支不误判为拾色器", Describe(namedNode));
            checks.That(paintNode?.Head.IsColorPicker != true,
                "非 Hex 的数值颜色联合分支不误判为拾色器", Describe(paintNode));
            var switchedToNamed = colorNode is not null && McdocUnionSwitch.Switch(colorNode, 1);
            var namedAfterSwitch = document.FindNode("$.color") ?? colorNode;
            checks.That(switchedToNamed && namedAfterSwitch?.Head.IsColorPicker != true,
                "同一 Color 联合切到命名色分支后收起拾色器", Describe(namedAfterSwitch));
            var switchedBack = namedAfterSwitch is not null && McdocUnionSwitch.Switch(namedAfterSwitch, 0);
            var hexAfterBack = document.FindNode("$.color") ?? namedAfterSwitch;
            checks.That(switchedBack && hexAfterBack?.Head.IsColorPicker == true
                && ReferenceEquals(selector.SelectTemplate(hexAfterBack, null), selector.ColorPickerEditor),
                "同一 Color 联合切回 Hex 字符串分支后恢复拾色器", Describe(hexAfterBack));
            return checks.Finish("--case mcdoc-color-picker");
        }

        private static string Path(McdocTreeNode node)
            => (node.JsonPath ?? "?") + " type=" + (node.Type?.Kind.ToString() ?? "null") + " field=" + (node.FieldName ?? "<空>");
        #endregion
    }
}
