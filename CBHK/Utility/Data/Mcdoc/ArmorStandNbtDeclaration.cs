using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text.RegularExpressions;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>
    /// 从 mcdoc 语料里读出盔甲架的 NBT 声明。
    /// <para>
    /// 只认三件事：<c>dispatch minecraft:entity[armor_stand] to struct ArmorStand</c>、
    /// 结构体里的字段行（含 <c>///</c> 说明与 <c>#[since]</c> / <c>#[until]</c> 属性），
    /// 以及 <c>...super::X</c> 指出的父结构。不做通用类型系统——
    /// 那份东西在 <c>McdocGeneratorViewModelBase</c> 里（两千行的表单骨架），此处按单实体读一份声明就够了。
    /// </para>
    /// <para>
    /// 父结构按名字找：先同目录，再父目录，最后整份语料。语料里 <c>LivingEntity</c> 就住在
    /// <c>mob\mod.mcdoc</c>、<c>EntityBase</c> 住在 <c>entity\mod.mcdoc</c>，这个顺序刚好够用，
    /// 也不必实现模块解析器。
    /// </para>
    /// </summary>
    public static class ArmorStandNbtDeclaration
    {
        #region Field
        /// <summary>继承链最多跟这么多层，防止语料写出环状声明时死循环。</summary>
        private const int MaxInheritanceDepth = 8;

        private static readonly Regex DispatchRegex = new(
            @"dispatch\s+minecraft:entity\s*\[\s*armor_stand\s*\]\s+to\s+struct\s+([A-Za-z_]\w*)",
            RegexOptions.Compiled);

        private static readonly Regex FieldRegex = new(
            @"^\s*([A-Za-z_]\w*)\??\s*:\s*(.+?)\s*,?\s*$",
            RegexOptions.Compiled);

        private static readonly Regex SpreadRegex = new(
            @"^\s*\.\.\.\s*([A-Za-z_:][\w:]*)\s*,?\s*$",
            RegexOptions.Compiled);

        private static readonly Regex DocRegex = new(@"^\s*///\s?(.*)$", RegexOptions.Compiled);

        private static readonly Regex SinceRegex = new("since\\s*=\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        private static readonly Regex UntilRegex = new("until\\s*=\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        /// <summary>补齐出来的开关在描述符里记这个名字，界面据此换一句提示。</summary>
        public const string GeneratorFlagsDeclaration = "GeneratorFlags";
        #endregion

        #region 方法
        /// <summary>
        /// 把生成器自己认识的开关补进声明：已经声明过的名字一律不补，所以版本过滤仍然说了算。
        /// <para>
        /// 为什么要补：盔甲架在语料里走 <c>...super::LivingEntity</c> 这一支（游戏里 ArmorStand 就是
        /// LivingEntity，不是 Mob），而 <c>NoAI</c> / <c>LeftHanded</c> 声明在 <c>struct MobBase</c>。
        /// 生成器一直提供这两个开关，界面完全照声明渲染就会把它们弄丢。
        /// </para>
        /// </summary>
        /// <param name="fields">从语料读出来的声明。</param>
        /// <param name="names">生成器认识的开关名，顺序即补出来的顺序。</param>
        public static ImmutableArray<NbtFieldDescriptor> CompleteWithGeneratorFlags(
            ImmutableArray<NbtFieldDescriptor> fields, IEnumerable<string> names)
        {
            ImmutableArray<NbtFieldDescriptor>.Builder builder = ImmutableArray.CreateBuilder<NbtFieldDescriptor>();
            builder.AddRange(fields);
            if (names is null)
            {
                return builder.ToImmutable();
            }

            HashSet<string> declared = new(StringComparer.Ordinal);
            foreach (NbtFieldDescriptor field in fields) declared.Add(field.Name);

            foreach (string name in names)
            {
                if (string.IsNullOrWhiteSpace(name) || !declared.Add(name))
                {
                    continue;
                }

                builder.Add(new NbtFieldDescriptor(name, "boolean", NbtFieldKind.Boolean, "false", "", "",
                    GeneratorFlagsDeclaration));
            }
            return builder.ToImmutable();
        }

        /// <summary>
        /// 读一份声明。失败时 <paramref name="error"/> 写清缺什么，供界面直接显示。
        /// </summary>
        public static bool TryLoad(string baseDirectory, string relativePath,
            out ImmutableArray<NbtFieldDescriptor> fields, out string error)
        {
            fields = ImmutableArray<NbtFieldDescriptor>.Empty;
            error = null;

            if (!McdocCorpus.TryResolve(baseDirectory, relativePath, out string directory, out string[] documents, out error))
            {
                return false;
            }

            Dictionary<string, string> cache = new(StringComparer.OrdinalIgnoreCase);
            string document = FindArmorStandDocument(documents, cache);
            if (document is null)
            {
                error = "mcdoc 语料里找不到 minecraft:entity[armor_stand] 的声明";
                return false;
            }

            List<NbtFieldDescriptor> collected = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            string currentDocument = document;
            string currentStruct = null;

            for (int depth = 0; depth < MaxInheritanceDepth; depth++)
            {
                string text = ReadDocument(currentDocument, cache);
                string structName = currentStruct ?? MatchStructName(text);
                if (structName is null ||
                    !TryParseStruct(text, structName, out string inherited, out List<RawField> rawFields))
                {
                    error = "读不出结构体 " + (currentStruct ?? "ArmorStand") + " 的声明：" + currentDocument;
                    return false;
                }

                foreach (RawField raw in rawFields)
                {
                    if (!seen.Add(raw.Name))
                    {
                        continue;
                    }

                    NbtFieldKind kind = InferKind(raw.TypeName);
                    collected.Add(new NbtFieldDescriptor(
                        raw.Name,
                        raw.TypeName,
                        kind,
                        DefaultOf(kind),
                        raw.Since,
                        raw.Until,
                        structName));
                }

                if (string.IsNullOrEmpty(inherited))
                {
                    break;
                }

                string parentName = LastSegment(inherited);
                if (!TryFindStructDocument(currentDocument, parentName, documents, cache, out string parentDocument)
                    || !IsDeclaredIn(parentDocument, parentName, cache))
                {
                    error = "找不到父结构 super::" + parentName + " 的声明（来自 " + Path.GetFileName(currentDocument) + "）";
                    return false;
                }

                currentDocument = parentDocument;
                currentStruct = parentName;
            }

            if (collected.Count == 0)
            {
                error = "盔甲架的 NBT 声明是空的：" + directory;
                return false;
            }

            fields = [.. collected];
            return true;
        }

        /// <summary>语料里带 <c>[armor_stand]</c> 分派的那份文档。</summary>
        private static string FindArmorStandDocument(string[] documents, IDictionary<string, string> cache)
        {
            foreach (string document in documents)
            {
                if (!Path.GetFileName(document).Equals("armor_stand.mcdoc", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (DispatchRegex.IsMatch(ReadDocument(document, cache)))
                {
                    return document;
                }
            }

            foreach (string document in documents)
            {
                if (DispatchRegex.IsMatch(ReadDocument(document, cache)))
                {
                    return document;
                }
            }
            return null;
        }

        private static string MatchStructName(string text)
        {
            Match match = DispatchRegex.Match(text);
            return match.Success ? match.Groups[1].Value : null;
        }

        /// <summary>
        /// 解析一个结构体的字段。只看第一层：嵌套结构体、枚举都跳过，
        /// 字段类型里出现的花括号（<c>struct {}</c>）在同一行内自相抵消，不影响层数。
        /// </summary>
        private static bool TryParseStruct(string text, string structName,
            out string inherited, out List<RawField> rawFields)
        {
            inherited = "";
            rawFields = [];

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            Regex declaration = new(@"\bstruct\s+" + Regex.Escape(structName) + @"\s*\{", RegexOptions.Compiled);

            int start = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (declaration.IsMatch(lines[i]))
                {
                    start = i;
                    break;
                }
            }
            if (start < 0)
            {
                return false;
            }

            string pendingSince = "";
            string pendingUntil = "";
            List<string> pendingDoc = [];
            int depth = 0;

            for (int i = start; i < lines.Length; i++)
            {
                string line = lines[i];
                int opens = CountChar(line, '{');
                int closes = CountChar(line, '}');

                if (i == start)
                {
                    depth += opens - closes;
                    continue;
                }

                if (depth == 1)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("...", StringComparison.Ordinal))
                    {
                        Match spread = SpreadRegex.Match(line);
                        if (spread.Success)
                        {
                            inherited = spread.Groups[1].Value;
                        }
                    }
                    else if (trimmed.StartsWith("///", StringComparison.Ordinal))
                    {
                        Match doc = DocRegex.Match(line);
                        if (doc.Success)
                        {
                            pendingDoc.Add(doc.Groups[1].Value.Trim());
                        }
                    }
                    else if (trimmed.StartsWith("#[", StringComparison.Ordinal))
                    {
                        Match since = SinceRegex.Match(trimmed);
                        if (since.Success)
                        {
                            pendingSince = since.Groups[1].Value;
                        }
                        Match until = UntilRegex.Match(trimmed);
                        if (until.Success)
                        {
                            pendingUntil = until.Groups[1].Value;
                        }
                    }
                    else if (trimmed.Length > 0 && !trimmed.StartsWith("//", StringComparison.Ordinal))
                    {
                        Match field = FieldRegex.Match(line);
                        if (field.Success)
                        {
                            rawFields.Add(new RawField(
                                field.Groups[1].Value,
                                field.Groups[2].Value.Trim(),
                                pendingSince,
                                pendingUntil));
                            pendingSince = "";
                            pendingUntil = "";
                            pendingDoc.Clear();
                        }
                    }
                }

                depth += opens - closes;
                if (depth <= 0)
                {
                    break;
                }
            }

            return true;
        }

        /// <summary>按"同目录 → 父目录 → 整份语料"的顺序找声明了 <paramref name="structName"/> 的文档。</summary>
        private static bool TryFindStructDocument(string currentDocument, string structName,
            string[] documents, IDictionary<string, string> cache, out string document)
        {
            document = null;
            List<string> candidates = [];

            string directory = Path.GetDirectoryName(currentDocument);
            if (!string.IsNullOrEmpty(directory))
            {
                candidates.AddRange(SafeGetFiles(directory));
                string parent = Path.GetDirectoryName(directory);
                if (!string.IsNullOrEmpty(parent))
                {
                    candidates.AddRange(SafeGetFiles(parent));
                }
            }
            candidates.AddRange(documents);

            HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                if (!visited.Add(candidate))
                {
                    continue;
                }
                if (!IsDeclaredIn(candidate, structName, cache))
                {
                    continue;
                }

                document = candidate;
                return true;
            }
            return false;
        }

        private static bool IsDeclaredIn(string document, string structName, IDictionary<string, string> cache)
        {
            string text = ReadDocument(document, cache);
            return Regex.IsMatch(text, @"\bstruct\s+" + Regex.Escape(structName) + @"\s*\{");
        }

        private static string[] SafeGetFiles(string directory)
        {
            try
            {
                return Directory.Exists(directory) ? Directory.GetFiles(directory, "*.mcdoc") : [];
            }
            catch (Exception)
            {
                return [];
            }
        }

        private static string ReadDocument(string document, IDictionary<string, string> cache)
        {
            if (cache.TryGetValue(document, out string cached))
            {
                return cached;
            }

            string text;
            try
            {
                text = File.ReadAllText(document);
            }
            catch (Exception)
            {
                text = "";
            }
            cache[document] = text;
            return text;
        }

        private static string LastSegment(string reference)
        {
            int index = reference.LastIndexOf("::", StringComparison.Ordinal);
            return index >= 0 ? reference[(index + 2)..] : reference;
        }

        private static int CountChar(string value, char symbol)
        {
            int count = 0;
            foreach (char each in value)
            {
                if (each == symbol)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>类型文本 → 界面控件类别。认不出的按复合标签处理，不猜。</summary>
        private static NbtFieldKind InferKind(string typeName)
        {
            string type = typeName.Trim();
            if (type.Equals("boolean", StringComparison.Ordinal))
            {
                return NbtFieldKind.Boolean;
            }
            if (type is "int" or "long" or "short" or "byte" or "float" or "double")
            {
                return NbtFieldKind.Number;
            }
            if (type.StartsWith("[", StringComparison.Ordinal))
            {
                return NbtFieldKind.List;
            }
            return NbtFieldKind.Compound;
        }

        /// <summary>可选字段缺席时的值。语料只写"可选"，语义由类型决定。</summary>
        private static string DefaultOf(NbtFieldKind kind)
        {
            return kind switch
            {
                NbtFieldKind.Boolean => "false",
                NbtFieldKind.Number => "0",
                _ => "省略",
            };
        }
        #endregion

        /// <summary>结构体里的一行字段，保留原始类型文本与版本属性。</summary>
        private readonly record struct RawField(string Name, string TypeName, string Since, string Until);
    }
}
