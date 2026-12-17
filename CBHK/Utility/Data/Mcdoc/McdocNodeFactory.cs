using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MinecraftLanguageModelLibrary.Data;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>一次构建共享的节点预算（跨子树累计，不是按路径深度）。</summary>
    internal sealed class McdocNodeBudget
    {
        private int remaining;
        public McdocNodeBudget(int limit) => remaining = limit;
        public bool TryConsume() => remaining-- > 0;
    }

    /// <summary>
    /// 节点工厂：只管"求值 + 构建策略（深度 / 预算 / 环）+ 交给表现器生成子级"。
    /// 原来 BuildChildren 的五个 switch 分支已移入表现器族（McdocPresenters.cs）。
    /// </summary>
    public sealed class McdocNodeFactory
    {
        #region Field
        /// <summary>递归上限：mcdoc 允许自引用结构，视图侧必须设硬上限。</summary>
        public const int MaxDepth = 32;

        /// <summary>缺省结构是"一个字段带出整棵子树"的指数展开，必须有总闸。</summary>
        public const int MaxNodes = 3000;
        #endregion

        #region Property
        /// <summary>懒建子级：默认展开深度以内的节点仍然急切构建，深处的节点等展开再建。</summary>
        public static bool LazyChildren { get; set; } = true;

        /// <summary>默认展开深度（misode 是全展开；这里是性能取向的 WPF 偏差，文档里记录）。</summary>
        public static int DefaultExpandDepth { get; set; } = 3;
        #endregion

        private readonly McdocPresenterRegistry registry;

        public McdocNodeFactory(McdocPresenterRegistry registry = null)
            => this.registry = registry ?? McdocPresenterRegistry.Default;

        #region Property
        public McdocPresenterRegistry Registry => registry;

        /// <summary>最近一次 BuildResult 造出的合成根节点：摊平后它不进 Nodes，但仍是顶层节点的父容器。</summary>
        public McdocTreeNode RootNode { get; private set; }

        /// <summary>
        /// 保留区合成容器（"当前版本不存在（N）"）：由文档在 Load 时创建并注入每个工厂实例。
        /// 未声明键在这里被搬走 —— 它们不进 Nodes、也不进 rootNode.Children，主视图因此不会到处冒黄叹号行。
        /// </summary>
        public McdocTreeNode PreservedGroup { get; set; }

        /// <summary>
        /// 子级构建完成的回调（饿建与懒建都会经过这里）。文档用它把刚建出来的子树补进路径索引 ——
        /// 懒建不走 RefreshNode，索引不补的话"界面上刚展开的子级在 FindNode 里是不存在的"。
        /// </summary>
        public Action<McdocTreeNode> OnChildrenBuilt { get; set; }
        #endregion

        #region 方法
        /// <summary>只构建根节点（不摊平）。narrow=false 供"纯 simplify"对拍使用。</summary>
        public McdocTreeNode BuildRoot(McdocType rootType, McdocJsonValue json, McdocRuntime runtime,
            bool narrow = true, Action<McdocTreeNode> onValueChanged = null, Action<McdocTreeNode> onStructureChanged = null)
            => CreateNode("root", rootType, json, runtime, null, null, 0, narrow, onValueChanged, "$", null, onStructureChanged);

        public ObservableCollection<McdocTreeNode> Build(McdocType rootType, string jsonText, McdocRuntime runtime,
            Action<McdocTreeNode> onValueChanged = null, Action<McdocTreeNode> onStructureChanged = null)
            => Build(rootType, McdocJsonParser.Parse(jsonText), runtime, onValueChanged, onStructureChanged);

        public ObservableCollection<McdocTreeNode> Build(McdocType rootType, McdocJsonValue json, McdocRuntime runtime,
            Action<McdocTreeNode> onValueChanged = null, Action<McdocTreeNode> onStructureChanged = null)
        {
            var result = new ObservableCollection<McdocTreeNode>();
            var rootNode = CreateNode("root", rootType, json, runtime, null, null, 0, true, onValueChanged, "$", null, onStructureChanged);
            RootNode = rootNode;

            // 与 misode 的 McdocRoot 一致：根是 struct 且节点是 object 时，直接取子级，不再多包一层
            if (registry.For(rootNode.Type).FlattensRoot && rootNode.Children.Count > 0)
            {
                foreach (var child in rootNode.Children) result.Add(child);
                return result;
            }
            result.Add(rootNode);
            return result;
        }

        /// <summary>
        /// 把 <paramref name="node"/> 里刚建出的未声明键搬进保留区。子级构建（饿建与懒建）只有 RefreshChildren 一个出口，
        /// 所以这里挂一次就覆盖全部路径。同一 JsonPath 的旧实例先摘掉（节点重建会换实例），
        /// 倒序插到最前面 —— 与文档里的原始相对顺序一致。
        /// </summary>
        private void PreserveUnknownChildren(McdocTreeNode node)
        {
            if (PreservedGroup is null || node is null || node.IsPreservedGroup || node.IsUnknownField)
            {
                return;
            }
            List<string> undeclared = null;
            for (var index = node.Children.Count - 1; index >= 0; index--)
            {
                var child = node.Children[index];
                if (child is null || !child.IsUnknownField)
                {
                    continue;
                }
                node.Children.RemoveAt(index);
                // 载入时就存在的版本外键不进名单：父行那句"这些键当前版本不存在"会一次点出一串，
                // 用户看到的是满屏黄字，而不是"我刚切分支切掉了什么"
                if (!child.IsQuietUnknown && !string.IsNullOrEmpty(child.FieldName))
                {
                    (undeclared ??= new List<string>(2)).Insert(0, child.FieldName);
                }
                if (!string.IsNullOrEmpty(child.JsonPath))
                {
                    for (var existing = PreservedGroup.Children.Count - 1; existing >= 0; existing--)
                    {
                        if (string.Equals(PreservedGroup.Children[existing]?.JsonPath, child.JsonPath, StringComparison.Ordinal))
                        {
                            PreservedGroup.Children[existing].Parent = null;
                            PreservedGroup.Children.RemoveAt(existing);
                        }
                    }
                }
                child.Parent = PreservedGroup;
                PreservedGroup.Children.Insert(0, child);
            }
            // 重算而不是追加：重建后旧名单作废，键清干净了这条诊断要跟着消失。
            node.UndeclaredKeys = undeclared;
        }

        /// <summary>
        /// 求值前把"必填 + 有闭合候选 + 文档里没值"的字段写进 JSON（misode 的必填默认值语义）。
        /// 候选走 IdMembers 那条出口（IdSpec → IdSpaces）：用演示节点问 presenter 的方法在 union 标量支上
        /// 拿不到 IdMembers，会静默什么都不写（type_specific 展开后没有 variant 就是这么留下的）。
        /// </summary>
        private static int MaterializeDiscriminators(McdocType structType, McdocJsonValue json, McdocRuntime runtime)
        {
            var fields = structType?.Fields;
            if (fields is null || fields.Count == 0)
            {
                return 0;
            }
            var written = 0;
            foreach (var field in fields)
            {
                if (field is null || field.Optional || field.IsSpread)
                {
                    continue;
                }
                // 版本门控同样适用于判别键：旧版本的必填字段（如 AdvancementIcon.item）不能
                // 在当前版本被"按声明预写"重新塞回 JSON，否则删掉之后一重建又长回来。
                if (field.Attributes is { Count: > 0 }
                    && runtime?.Attributes is { } fieldAttributes
                    && !fieldAttributes.ShouldKeep(field.Attributes, runtime))
                {
                    continue;
                }
                var name = field.Name;
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }
                // JSON 里写的是 null 也算"没有值"：不补的话同层 spread 拿到 %none，
                // 整支只出 type 一行（现场：weighted_list 条目里 data.type = null）。
                var existing = json.Get(name);
                // 空串同样算"没有值"：McdocDefaults 对必填字符串给的就是 ""，把它当成"有值"
                // 会让判别键永远不落盘（[[type]] 读成 %none → 同层 spread 一个成员都解不出来）。
                var absent = existing is null
                    || existing.Kind == McdocJsonKind.Null
                    || (existing.Kind == McdocJsonKind.String && string.IsNullOrWhiteSpace(existing.StringValue));
                if (!absent)
                {
                    continue;
                }
                var literal = FirstCandidateLiteral(field.Type, runtime);
                if (string.IsNullOrEmpty(literal))
                {
                    continue;
                }
                if (existing is null)
                {
                    json.Add(name, McdocJsonValue.String(literal));
                }
                else
                {
                    for (var i = 0; i < json.Properties.Count; i++)
                    {
                        if (json.Properties[i].Key != name)
                        {
                            continue;
                        }
                        json.Properties[i] = new KeyValuePair<string, McdocJsonValue>(name, McdocJsonValue.String(literal));
                        break;
                    }
                }
                written++;
            }
            return written;
        }

        /// <summary>按 #[id] 的注册表候选取首项（自身 + union 标量支都试）。</summary>
        /// <summary>
        /// 沿**声明**找"判别键挂哪个结构"，全程不求值：Mapped 按 mapping 换形参、Concrete/Template 拆壳、
        /// Reference 查符号表、Union 按 JSON 形状取结构成员。
        /// 不能先求值再找：泛型实参里带 [[type]] 时，求值会先把它读成 %none，整支烤成 any，
        /// 那时连"哪个字段是判别键"都看不到了（现场：data.type = null）。
        /// </summary>
        private static McdocType DeclaredDiscriminatorHost(McdocType declaredType, McdocJsonValue json, McdocRuntime runtime)
            => WalkDeclaredHost(declaredType, json, runtime, null, null, 0);

        private static Dictionary<string, McdocType> MergeBindings(Dictionary<string, McdocType> bindings)
            => bindings is null
                ? new Dictionary<string, McdocType>(StringComparer.Ordinal)
                : new Dictionary<string, McdocType>(bindings, StringComparer.Ordinal);

        private static McdocType WalkDeclaredHost(McdocType declaredType, McdocJsonValue json, McdocRuntime runtime,
            Dictionary<string, McdocType> bindings, List<McdocType> pendingArgs, int depth, bool exact = false)
        {
            if (declaredType is null || depth > 12)
            {
                return null;
            }
            switch (declaredType.Kind)
            {
                case McdocTypeKind.Struct:
                    // 精确模式（union 里挑宿主）只认"能原样装下 JSON 现有键"的结构；
                    // 顶层按声明找宿主时不受限，保持原有语义。
                    return !exact || StructDeclaresExactly(declaredType, json, runtime) ? declaredType : null;
                case McdocTypeKind.Mapped:
                {
                    var merged = MergeBindings(bindings);
                    foreach (var pair in declaredType.Mapping ?? []) merged[pair.Key] = pair.Value;
                    return WalkDeclaredHost(declaredType.Item, json, runtime, merged, null, depth + 1, exact);
                }
                case McdocTypeKind.Concrete:
                    // 实参登记一次，交给紧接着的 Template 绑形参（与求值期的 TypeArgs 同一条规则）
                    return WalkDeclaredHost(declaredType.Item, json, runtime, bindings, declaredType.Items, depth + 1, exact);
                case McdocTypeKind.Indexed:
                    // Indexed 不清实参（README §2.3：Concrete{Item=Indexed(Dispatcher)} 靠它传参）
                    return WalkDeclaredHost(declaredType.Item, json, runtime, bindings, pendingArgs, depth + 1, exact);
                case McdocTypeKind.Template:
                {
                    var merged = MergeBindings(bindings);
                    var parameters = declaredType.TypeParams ?? [];
                    for (var i = 0; i < parameters.Count && i < (pendingArgs?.Count ?? 0); i++)
                    {
                        merged[parameters[i]] = pendingArgs[i];
                    }
                    return WalkDeclaredHost(declaredType.Item, json, runtime, merged, null, depth + 1, exact);
                }
                case McdocTypeKind.Reference:
                {
                    if (bindings is not null && declaredType.Path is { Length: > 0 } name
                        && bindings.TryGetValue(name, out var bound))
                    {
                        return WalkDeclaredHost(bound, json, runtime, bindings, pendingArgs, depth + 1, exact);
                    }
                    McdocType target = null;
                    try
                    {
                        target = string.IsNullOrEmpty(declaredType.Path)
                            ? null
                            : runtime?.Symbols?.GetTypeDef(declaredType.Path, runtime.DocumentUri ?? "",
                                string.IsNullOrEmpty(declaredType.Module) ? runtime.ModulePath : declaredType.Module);
                    }
                    catch (Exception)
                    {
                        // 符号表对相对名/未绑定形参不保证返回 null，可能直接抛：预写只是启发式，查不到就算了
                        target = null;
                    }
                    return target is null
                        ? null
                        : WalkDeclaredHost(target, json, runtime, bindings, pendingArgs, depth + 1, exact);
                }
                case McdocTypeKind.Union:
                {
                    if (json is not { Kind: McdocJsonKind.Object })
                    {
                        return null;
                    }
                    // 两轮挑宿主：先找"能原样装下 JSON 现有键"的成员，找不到才退回"第一个结构成员"。
                    // 只做第一轮会漏判别键（"必选 type + 同层 spread"的结构接不住空对象以外的形状）；
                    // 只做第二轮会给 {"absolute": 0} 挑中 HeightProvider 的 { type, ... } 宿主、凭空写进 type。
                    for (var pass = 0; pass < (exact ? 1 : 2); pass++)
                    {
                        var wantExact = exact || pass == 0;
                        foreach (var member in declaredType.Members ?? [])
                        {
                            // 按声明找宿主也必须过版本门控：旧成员（#[until]）在当前版本已经不存在，
                            // 拿它当宿主会把旧字段名预写回文档（AdvancementIcon.item 就是这样复活的）。
                            if (member is null)
                            {
                                continue;
                            }
                            if (runtime?.Attributes is { } unionAttributes
                                && !unionAttributes.ShouldKeep(member.Attributes, runtime))
                            {
                                continue;
                            }
                            var host = WalkDeclaredHost(member, json, runtime, bindings, pendingArgs, depth + 1, wantExact);
                            if (host is { Kind: McdocTypeKind.Struct })
                            {
                                return host;
                            }
                        }
                    }
                    return null;
                }
                default:
                    return null;
            }
        }
        /// <summary>
        /// 这个结构能不能**原样**装下 JSON 现有的键：不许靠 spread（什么键都能接，等于证明不了形状）、
        /// 不许有动态键字段（同样什么键都能接），且每个键都对得上一条版本门控放行的字段名。
        /// 判别键预写靠它挑宿主：HeightProvider 首支是 <c>{ type, ...minecraft:height_provider[[type]] }</c>，
        /// 不分形状就选它，会给 <c>{"absolute": 0}</c> 平白写进一个 type —— 而那一支根本声明不了 type，
        /// 于是它被当成"当前版本不存在的键"收进保留区（现场：structure 模板 start_height）。
        /// </summary>
        private static bool StructDeclaresExactly(McdocType structType, McdocJsonValue json, McdocRuntime runtime)
        {
            if (json is not { Kind: McdocJsonKind.Object })
            {
                return false;
            }
            var fields = structType.Fields ?? [];
            foreach (var field in fields)
            {
                if (field is null)
                {
                    continue;
                }
                if (field.IsSpread || field.Type is { Kind: McdocTypeKind.Tuple })
                {
                    return false;
                }
            }
            foreach (var pair in json.Properties)
            {
                var declared = false;
                foreach (var field in fields)
                {
                    if (field is null || field.IsSpread || string.IsNullOrEmpty(field.Name))
                    {
                        continue;
                    }
                    if (!string.Equals(field.Name, pair.Key, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (field.Attributes is { Count: > 0 } && runtime?.Attributes is { } attributes
                        && !attributes.ShouldKeep(field.Attributes, runtime))
                    {
                        continue;
                    }
                    declared = true;
                    break;
                }
                if (!declared)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>按**声明**把"必填 + 有闭合候选"的判别键先写进 JSON。</summary>
        private static int WriteDeclarationDiscriminators(McdocType declaredType, McdocJsonValue json, McdocRuntime runtime)
        {
            if (declaredType is null || json is null)
            {
                return 0;
            }
            var host = DeclaredDiscriminatorHost(declaredType, json, runtime);
            if (host?.Kind != McdocTypeKind.Struct)
            {
                return 0;
            }
            return MaterializeDiscriminators(host, json, runtime);
        }

        private static string FirstCandidateLiteral(McdocType type, McdocRuntime runtime)
        {
            if (type is null || runtime?.IdSpaces is null)
            {
                return null;
            }
            foreach (var candidate in WithUnionMembers(type, member => runtime?.Attributes is null
                || runtime.Attributes.ShouldKeep(member.Attributes, runtime)))
            {
                var spec = McdocIdSpec.FromAttributes(candidate.Attributes);
                if (spec is null || string.IsNullOrEmpty(spec.Registry))
                {
                    continue;
                }
                // 不看 IsSelect：那只是"闭合下拉 vs 可输入"的分派，决定的是编辑器形态，
                // 不是"有没有候选"。调度器空间（int_provider_type 这类）永远不在闭合白名单里，
                // 但它的候选正是判别键要用的那个（物化阶段用的是同一条 IdSpaces 出口）。
                var resolved = runtime.IdSpaces.Resolve(spec, runtime);
                if (resolved?.Members is { Count: > 0 })
                {
                    return resolved.Members[0];
                }
            }
            return null;

            static IEnumerable<McdocType> WithUnionMembers(McdocType type, Func<McdocType, bool> applies)
            {
                // 模板字段替换后 #[id] 常常被 Mapped/Concrete/Indexed/Template 包着：
                // 只看顶层 Attributes 会整条漏掉（候选取不到，判别键就不写）。
                var current = type;
                for (var depth = 0; current is not null && depth < 8; depth++)
                {
                    yield return current;
                    if (!current.IsDirective)
                    {
                        break;
                    }
                    current = current.Item;
                }
                if (type.Kind != McdocTypeKind.Union)
                {
                    yield break;
                }
                foreach (var member in type.Members ?? [])
                {
                    if (member is null)
                    {
                        continue;
                    }
                    // union 的成员常常是**同一字段的版本变体**（infiniburn 就有 4 支，各自的 #[id] 语义不同：
                    // implicit 允许方块 id、required 只认 tag）。不问版本就把第一支的候选写进文档，
                    // 会得到一个"当前版本不合法"的默认值（现场 infiniburn=minecraft:acacia_button + 值不在候选内）。
                    if (!applies(member))
                    {
                        continue;
                    }
                    yield return member;
                }
            }
        }


        internal McdocTreeNode CreateNode(string name, McdocType declaredType, McdocJsonValue json,
            McdocRuntime runtime, McdocValueNode parent, McdocRuntimeNode keyNode, int depth,
            bool narrow = true, Action<McdocTreeNode> onValueChanged = null, string jsonPath = "$",
            List<McdocType> visiting = null, Action<McdocTreeNode> onStructureChanged = null,
            McdocNodeBudget budget = null, bool deferChildren = false, bool unknownField = false)
        {
            var runtimeNode = new McdocRuntimeNode(json, json?.InferType() ?? McdocType.Any());
            var self = McdocValueNode.Of(runtimeNode, parent, keyNode);

            // 判别键必须在**第一次求值之前**落盘：结构常被 Concrete/Reference/Template/Union 包着，
            // 等求值完再写就晚了 —— 求值期 [[type]] 已经读成 %none，字段的闭合候选一起丢了
            // （现场：distribution[0].data = { "type": null } 时同层 spread 永远不出现）。
            if (json is { Kind: McdocJsonKind.Object } earlyJson)
            {
                // 判别键必须在这份 JSON 上、且赶在第一次求值前写进去
                WriteDeclarationDiscriminators(declaredType, earlyJson, runtime);
            }
            var simplifyContext = new McdocSimplifyContext
            {
                Runtime = runtime,
                Node = self,
                Tag = (McdocSimplifier.IndexTrace is null ? null : name + "@" + jsonPath),
            };
            McdocType type;
            var dependsOnRuntimeData = false;
            string evaluationError = null;
            try
            {
                var simplified = McdocSimplifier.Simplify(declaredType, simplifyContext);
                type = simplified.TypeDef;
                dependsOnRuntimeData = simplified.DynamicData;
                if (simplifyContext.Diagnostics.Count > 0)
                {
                    // 一条链上可能连挂十几条：行上只留前 5 条，剩下的给个计数（ToolTip 撑爆比丢信息更糟）
                    var distinctDiagnostics = simplifyContext.Diagnostics.Distinct().ToList();
                    evaluationError = string.Join("；", distinctDiagnostics.Take(5))
                        + (distinctDiagnostics.Count > 5 ? "；…等 " + distinctDiagnostics.Count + " 条" : "");
                }
                // union 保留（UI 上要能切换分支），默认分支由 UnionNodePresenter 挑
            }
            catch (Exception error)
            {
                // 单个字段求值失败不应拖垮整棵树，但要在行上露出来（misode 的 ErrorIndicator）
                type = McdocType.Any();
                evaluationError = error.Message;
            }
            // 派发器/动态索引是在**求值期**读同层取值的：判别键（必填 + 闭合候选）必须在求值前就在 JSON 里，
            // 否则 spread 解析成 %none，父结构"看着渲染完了、其实成员一个都没解出来"（type_specific 没有 variant）。
            // union 也要预写：data 这种"必选 type + 同层 spread"的节点，求值结果是 union，
            // 判别键没值（缺失或 null）时 spread 直接解成 %none，而那时已经无法再靠物化补（没有候选）。
            // 取**按形状选中的结构成员**来预写，写完用同一份 JSON 重求值一次。
            if (json is { Kind: McdocJsonKind.Object } objectJson
                && type?.Kind == McdocTypeKind.Struct
                && MaterializeDiscriminators(type, objectJson, runtime) > 0)
            {
                try
                {
                    var again = new McdocSimplifyContext { Runtime = runtime, Node = self };
                    type = McdocSimplifier.Simplify(declaredType, again).TypeDef;
                }
                catch (Exception)
                {
                    // 重求值失败就保留第一轮结果：宁可行上挂诊断，不静默把树改坏
                }
            }

            if (type?.IsDirective == true)
            {
                // 映射替换可能把"待求值的声明"原样交回来（刻意保留的泛型实参）：在**本节点**再求值一次，
                // 而不是在替换点提前求值（那会打乱泛型实参的作用域）。
                try
                {
                    type = McdocSimplifier.Simplify(type, simplifyContext).TypeDef;
                }
                catch (Exception)
                {
                    // 保持原样，下面按指令降级处理
                }
            }
            if (type?.IsDirective == true)
            {
                // NF 强制：求值后不允许指令逃到节点上（渲染层只认归一形态）。
                // 换成 any 并保留诊断——行会变成"原始 JSON 编辑 + 错误徽标"，而不是把 Reference/Template 当标量文本框。
                evaluationError ??= "未解开的类型包装：" + type.Kind;
                type = McdocType.Any();
            }
            if (evaluationError is null && type?.Kind == McdocTypeKind.Union && (type.Members?.Count ?? 0) == 0)
            {
                evaluationError = "文档里该字段声明为 ()：没有结构（存在性谓词）";
            }
            // 声明/求值是容器、文档里却是标量（或反过来）：这是**非法文档**，树上必须给"诚实的形状" ——
            // 一行原始 JSON + 错误诊断，绝不按声明类型摊开子级（否则会长出"父是字符串、子却在展开"的幽灵行）。
            // 容器之间也会错配（声明 Struct、文档却是数组 —— 现场：loot_table 根是一份"函数数组"，
            // 引擎照样把 type/pools/functions/random_sequence 四个字段摊在一份数组上，行全是幽灵行）。
            var containerMismatch = json is not null && type is not null && IsContainerKind(type.Kind)
                && !ContainerMatchesJson(type.Kind, json.Kind);
            if (json is not null && type is not null && IsContainerKind(type.Kind)
                && (IsScalarJson(json.Kind) || containerMismatch))
            {
                evaluationError ??= "值与类型不符：期望 " + type.Kind + "，实际 " + json.Kind + "（在右侧 JSON 修正）";
                type = McdocType.Any();
            }
            else if (json is not null && type is not null && IsScalarKind(type.Kind)
                && json.Kind is McdocJsonKind.Object or McdocJsonKind.Array)
            {
                evaluationError ??= "值与类型不符：期望 " + type.Kind + "，实际 " + json.Kind + "（在右侧 JSON 修正）";
                // 枚举是闭合候选：降成 any 会把候选一起丢掉，行上只剩一个"挑类型"的下拉（现场：
                // 26.3 natural_mob_spawns.modifier = {}）。保留枚举让行给出真正的候选，选中即自愈；
                // 诊断照挂，值仍留在 JSON 里，也绝不按声明摊开子级。
                if (type.Kind != McdocTypeKind.Enum)
                {
                    type = McdocType.Any();
                }
            }

            // misode：定长 list 当 tuple 处理（每个下标独立成节点）
            if (McdocHelpers.IsFixedList(type) && McdocHelpers.AsFixedTuple(type) is { } fixedTuple)
            {
                type = fixedTuple;
            }

            var node = new McdocTreeNode
            {
                FieldName = name,
                // 未声明键要在 Prepare / 建子级之前就打上标记：表现器与工厂都按它改道
                IsUnknownField = unknownField,
                // 载入时就存在的版本外键静默：文档开着就有的一堆遗留键不该在每行挂黄点
                IsQuietUnknown = unknownField && (runtime?.QuietUnknownPaths?.Contains(jsonPath ?? "") ?? false),
                DeclaredType = declaredType,
                Type = type,
                ValueNode = self,
                Depth = depth,
                Json = json,
                ValueChanged = onValueChanged,
                JsonPath = jsonPath,
                DependsOnRuntimeData = dependsOnRuntimeData,
                Key = name ?? "",
                StructureChanged = onStructureChanged,
                Error = evaluationError,
                Runtime = runtime,
            };
            // 只在"**静默**解不出来"时自报：已经有诊断（形状不符 / 未解开的包装）的降级是**有意**的，
            // 再记一条 resolved=False 会让 --check-trace 把"非法文档的诚实降级"当成求解失败。
            if (McdocWriteTrace.Enabled
                && evaluationError is null && declaredType?.Kind is McdocTypeKind.Dispatcher or McdocTypeKind.Indexed)
        {
            // 靠兄弟键/调度器解出来的类型：解不出来时求值退成 any —— 行上就是空下拉或动态键占位
            McdocWriteTrace.Trace("index-resolve", "path=" + (jsonPath ?? "?")
                + " registry=" + (declaredType.Registry ?? "-")
                + " resolved=" + (type?.Kind is not (McdocTypeKind.Any or McdocTypeKind.Unsafe))
                + " kind=" + (type?.Kind.ToString() ?? "null"));
        }

        budget ??= new McdocNodeBudget(MaxNodes);
        visiting ??= [];
            var context = new McdocBuildContext
            {
                Runtime = runtime,
                Factory = this,
                Registry = registry,
                Self = self,
                KeyNode = keyNode,
                Depth = depth,
                Narrow = narrow,
                JsonPath = jsonPath,
                Visiting = visiting,
                Budget = budget,
                SimplifyContext = simplifyContext,
                OnValueChanged = onValueChanged,
                OnStructureChanged = onStructureChanged,
            };
            // 行自身状态必须在任何早退之前备好：深度/预算/环只省"子级"，不能省"这行用什么控件/显示什么值"
            registry.For(node).Prepare(node, type, json, context);
            // 取证：声明是枚举/带候选，却一个候选都没建出来 —— 首次建树"哑下拉"的现场特征
            if (McdocWriteTrace.Enabled && node.DeclaredType?.Kind == McdocTypeKind.Enum
                && (node.EnumOptionList is null || node.EnumOptionList.Count == 0))
            {
                McdocWriteTrace.Trace("enum-empty", "path=" + (node.JsonPath ?? "?")
                    + " declared=" + node.DeclaredType.Kind + " values=" + (node.DeclaredType.EnumValues?.Count ?? 0));
            }
            // 取证：把行上现存的提醒原文记下来（哪条消息让感叹号下不去）
            if (McdocWriteTrace.Enabled && (!string.IsNullOrEmpty(node.Error) || node.Diagnostics is { Count: > 0 }))
            {
                McdocWriteTrace.Trace("diag", "path=" + (node.JsonPath ?? "?")
                    + " err=" + (node.Error ?? "")
                    + " msgs=" + (node.Diagnostics is { Count: > 0 } list ? string.Join(" | ", list) : ""));
            }

            if (depth >= MaxDepth)
            {
                return node;
            }
            // 预算只约束"缺省展开"（json == null）：真实 JSON 节点不吃预算，
            // 否则导入大文件会变成"文件里有、树里没有"的静默丢数据
            if (json is null && !budget.TryConsume())
            {
                return node;
            }

            // 类型级环检测：按**声明类型**判环（simplify 每次都造新对象，按求值后类型判必然失效）。
            // 只兜"缺省值递归合成"（json == null）：文档里真有值时递归深度由 JSON 自己限住，
            // 谓词树 terms.terms.terms… 是合法的递归数据模型，按声明类型判环会在第 3 层把真数据当环，
            // 行上只剩一个空下拉、连展开箭头都不给（现场 26.3 advancement 的 criteria.*.conditions）。
            // 联合也不吃这道闸：缺值（json == null）的联合不会递归（不挑分支就不建子树），
            // 但它的分支候选是"行的状态"——吞掉候选，用户连想填哪个分支都选不了。
            if (json is null && declaredType is not null && type?.Kind != McdocTypeKind.Union
                && visiting.Contains(declaredType))
            {
                if (McdocWriteTrace.Enabled)
                {
                    McdocWriteTrace.Trace("type-cycle", "path=" + (jsonPath ?? "?") + " declared=" + declaredType.Kind);
                }
                return node;
            }
            if (declaredType is not null)
            {
                visiting.Add(declaredType);
            }
            try
            {

                // 局部队列重建：结构变更只重建这一层子树（避免整树 Load）
                node.RefreshChildren = () =>
                {
                    node.Children.Clear();
                    node.Items.Clear();
                    node.SelectedUnionChildren.Clear();
                    node.SelectedUnionBranchNode = null;   // 重组后由 ApplyBranch 重新记
                    registry.For(node).PopulateChildren(node, type, node.Json, context);
                    foreach (var child in node.Children) child.Parent = node;
                    foreach (var item in node.Items) item.Parent = node;
                    foreach (var item in node.SelectedUnionChildren) item.Parent = node;
                    node.ChildrenBuilt = true;
                    // 未声明键搬进保留区：必须在 Parent 全部写好之后（这时才知道谁是被摘下来的那一批）
                    PreserveUnknownChildren(node);
                    OnChildrenBuilt?.Invoke(node);
                };

                // 懒建：越深的子树越晚构建；union 例外（分支名在 Head 里要用）。
                // deferChildren：父级已经知道"这是缺省成员"（文档里没有这个键）——
                // 投影对这类节点一列子行都不画（缺省字段只留一行 ⊕），此时建出来的子级全是"看不见的节点"。
                // 但 union 不能 defer：分支候选是行的状态（下拉要能切支），不是"值的子级"。
                // 内联元组（≤4 项全数值）的项节点是**这一行的编辑器内容**，不是子行：懒建把它们省掉，
                // 行上就是三个空槽（一个数字框都不出现），而内联又按设计不产子行、没有展开箭头 ——
                // 嵌套层级的 pos 这类定长三元组永远点不动。所以内联元组一律不受懒建闸门影响。
                var inlineTuple = McdocHelpers.IsInlineTuple(node);
                var eager = inlineTuple
                    || ((!deferChildren || type.Kind == McdocTypeKind.Union)
                        && (!LazyChildren || depth < DefaultExpandDepth || type.Kind == McdocTypeKind.Union));
                if (eager)
                {
                    node.RefreshChildren();
                }
                else
                {
                    node.ChildrenBuilt = false;
                }

                // misode：默认展开（只有 IsDefaultCollapsedType 例外）+ 深度上限（WPF 性能偏差）
                var hasChildren = eager
                    ? node.Children.Count + node.Items.Count + node.SelectedUnionChildren.Count > 0
                    : registry.For(node).CanHaveChildren(node);
                // 先看页面级折叠记忆（misode useToggles），没有记录才走"默认展开深度"
                var remembered = McdocExpandState.Lookup(jsonPath);
                if (remembered.HasValue)
                {
                    // 缺省字段只留一行 ⊕（与 misode 一致）：json 为 null 时"记住的展开态"不许把子级撑开，
                    // 否则关窗体重开后会看到"树上凭空多出子行、父行还是个 ⊕"。
                    // 但**不许**再按 hasChildren 拦：加项那一刻是"先把展开态记在路径上、节点随后才重建"，
                    // 这一拍的 hasChildren 可能是 false（数组刚写进去、子级还没建），
                    // 拦下来就变成"点了 ⊕，右侧 JSON 多一条、左侧树一动不动"。
                    node.IsExpanded = remembered.Value && json is not null;
                }
                else if (json is not null && hasChildren && depth < DefaultExpandDepth
                    && !McdocHelpers.IsDefaultCollapsedType(declaredType ?? type))
                {
                    node.IsExpanded = true;
                }
            }
            finally
            {
                if (declaredType is not null)
                {
                    visiting.RemoveAt(visiting.Count - 1);
                }
            }

            return node;
        }

        /// <summary>能装子级的类型（声明成这些却拿到标量 = 非法文档）。</summary>
        private static bool IsContainerKind(McdocTypeKind kind)
            => kind is McdocTypeKind.Struct or McdocTypeKind.List or McdocTypeKind.Tuple
                or McdocTypeKind.ByteArray or McdocTypeKind.IntArray or McdocTypeKind.LongArray;

        /// <summary>叶子类型（声明成这些却拿到对象/数组 = 非法文档）。</summary>
        private static bool IsScalarKind(McdocTypeKind kind)
            => kind is McdocTypeKind.Boolean or McdocTypeKind.String or McdocTypeKind.Literal or McdocTypeKind.Enum
                or McdocTypeKind.Byte or McdocTypeKind.Short or McdocTypeKind.Int or McdocTypeKind.Long
                or McdocTypeKind.Float or McdocTypeKind.Double;

        private static bool IsScalarJson(McdocJsonKind kind)
            => kind is McdocJsonKind.String or McdocJsonKind.Number or McdocJsonKind.Boolean or McdocJsonKind.Null;

        /// <summary>容器的期望形状：结构要对象，列表/元组/原始数组要数组。错配就是非法文档。</summary>
        private static bool ContainerMatchesJson(McdocTypeKind typeKind, McdocJsonKind jsonKind)
            => typeKind == McdocTypeKind.Struct
                ? jsonKind == McdocJsonKind.Object
                : jsonKind == McdocJsonKind.Array;
        #endregion
    }

    /// <summary>老入口的过渡壳：对拍工具（e2e）与探针无需改动即可继续使用。</summary>
    public static class McdocTreeBuilder
    {
        #region Field
        public const int MaxDepth = McdocNodeFactory.MaxDepth;
        public const int MaxNodes = McdocNodeFactory.MaxNodes;
        #endregion

        #region 方法
        public static McdocTreeNode BuildRoot(McdocType rootType, McdocJsonValue json, McdocRuntime runtime,
            bool narrow = true, Action<McdocTreeNode> onValueChanged = null, Action<McdocTreeNode> onStructureChanged = null)
            => new McdocNodeFactory().BuildRoot(rootType, json, runtime, narrow, onValueChanged, onStructureChanged);

        public static ObservableCollection<McdocTreeNode> Build(McdocType rootType, string jsonText, McdocRuntime runtime,
            Action<McdocTreeNode> onValueChanged = null)
            => new McdocNodeFactory().Build(rootType, jsonText, runtime, onValueChanged);

        public static ObservableCollection<McdocTreeNode> Build(McdocType rootType, McdocJsonValue json, McdocRuntime runtime,
            Action<McdocTreeNode> onValueChanged = null, Action<McdocTreeNode> onStructureChanged = null)
            => new McdocNodeFactory().Build(rootType, json, runtime, onValueChanged, onStructureChanged);
        #endregion
    }
}
