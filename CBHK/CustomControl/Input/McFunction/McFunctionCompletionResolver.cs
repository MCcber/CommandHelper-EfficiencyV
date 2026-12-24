using MinecraftLanguageServer.Completion;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 把语言服务器的语法分析结果、目录快照与文档事实合并为最终补全候选。
    /// 这里只做纯数据决策，不依赖 WPF 或编辑控件。
    /// </summary>
    public sealed class McFunctionCompletionResolver
    {
        private static readonly HashSet<string> TransparentRules = new(StringComparer.Ordinal)
        {
            "wordValue", "resourcePath", "resourceLocationValue", "resourceIdValue",
            "numberValue", "coordinateValue", "rangeValue", "keywordValue",
            "selectorValue", "selectorValueAtom"
        };

        private static readonly Regex PrefixTokenRegex = new(@"[\s\[\]\(\)\{\}.,=]+", RegexOptions.Compiled);

        private static readonly HashSet<string> SelectorTypeNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Number", "PositiveNumber", "Double", "DoubleInterval", "PositiveDouble", "PositiveDoubleInterval", "IntInterval",
            "AdvancementsValue", "advancementValue", "PredicateValue", "ScoresValue", "ScoreHolder", "Int", "TagValue", "TeamValue",
            "NameValue", "EntityId", "FileReferrerValue", "JsonValue", "Enum", "TargetObjective", "TriggerObjective"
        };

        public static bool IsMacroContext(McFunctionDocumentSnapshot document)
        {
            if (document == null)
            {
                return false;
            }
            string prefix = document.Prefix ?? string.Empty;
            int openIndex = prefix.LastIndexOf("$(", StringComparison.Ordinal);
            if (openIndex >= 0 && prefix.IndexOf(')', openIndex + 2) < 0)
            {
                return true;
            }
            int lastDollar = prefix.LastIndexOf('$');
            if (lastDollar <= 0)
            {
                return false;
            }
            string tail = prefix.Substring(lastDollar + 1);
            if (tail.IndexOfAny([' ', '\t', '\r', '\n', ',', '[', ']', '{', '}', '=', ')']) >= 0)
            {
                return false;
            }
            char previous = prefix[lastDollar - 1];
            return char.IsWhiteSpace(previous) || ",([{=".IndexOf(previous) >= 0;
        }

        public McFunctionCompletionResult Resolve(
            McFunctionDocumentSnapshot document,
            McFunctionDocumentFacts facts,
            McFunctionCompletionResponse response,
            McFunctionCompletionCatalog catalog)
        {
            if (document == null)
            {
                return EmptyResult(0);
            }
            facts ??= McFunctionDocumentFacts.Empty;
            McFunctionCatalogSnapshot data = catalog != null ? catalog.Snapshot : McFunctionCatalogSnapshot.Empty;

            if (document.IsCommentLine)
            {
                return ResolveComment(document, data);
            }
            if (IsMacroContext(document))
            {
                return ResolveMacro(document, facts);
            }
            if (response == null)
            {
                return ResolveRoot(document, data);
            }
            if (response.Status == McFunctionCompletionStatus.Error || response.Status == McFunctionCompletionStatus.UnsupportedVersion)
            {
                return EmptyResult(document.TypingStartOffset);
            }
            if (response.Selector != null)
            {
                return ResolveSelector(document, facts, response.Selector, data);
            }
            if (response.Coordinate != null)
            {
                return ResolveCoordinate(document, response.Coordinate);
            }
            if (response.Status == McFunctionCompletionStatus.Incomplete)
            {
                return ResolveExpected(document, facts, response, data);
            }
            return ResolveRoot(document, data);
        }

        private McFunctionCompletionResult ResolveComment(McFunctionDocumentSnapshot document, McFunctionCatalogSnapshot data)
        {
            List<McFunctionCompletionCandidate> items = [];
            string token = document.TypingContent ?? string.Empty;
            if (token.Length == 0)
            {
                return EmptyResult(document.TypingStartOffset);
            }
            bool isRegionPrefix = "#region".StartsWith(token, StringComparison.Ordinal);
            bool isEndRegionPrefix = "#endregion".StartsWith(token, StringComparison.Ordinal);
            if (isRegionPrefix && !isEndRegionPrefix)
            {
                items.Add(CreateCandidate("#region ", "#region", "#region", "折叠区域开始", McFunctionCompletionKind.Region));
            }
            if (isEndRegionPrefix)
            {
                items.Add(CreateCandidate("#endregion", "#endregion", "#endregion", "折叠区域结束", McFunctionCompletionKind.Region));
            }
            if ("###".StartsWith(token, StringComparison.Ordinal))
            {
                items.Add(CreateCandidate("### <param name=\"sender\"></param>", "param", "param", "### <param name=\"sender\"></param>", McFunctionCompletionKind.Snippet));
            }
            return new McFunctionCompletionResult
            {
                Items = items,
                TypingStartOffset = document.TypingStartOffset
            };
        }

        private McFunctionCompletionResult ResolveMacro(McFunctionDocumentSnapshot document, McFunctionDocumentFacts facts)
        {
            List<McFunctionCompletionCandidate> items = [];
            string prefix = document.Prefix ?? string.Empty;
            int caret = document.CaretOffset;
            int openIndex = prefix.LastIndexOf("$(", StringComparison.Ordinal);
            int startOffset;
            bool insideReference = openIndex >= 0 && prefix.IndexOf(')', openIndex + 2) < 0;
            if (insideReference)
            {
                string fragment = prefix.Substring(openIndex + 2);
                startOffset = Math.Max(0, caret - fragment.Length);
                foreach (McFunctionMacroParameter parameter in facts.MacroParameters)
                {
                    items.Add(CreateCandidate(parameter.Name + ")", "$(" + parameter.Name + ")", parameter.Name, parameter.Description, McFunctionCompletionKind.Macro));
                }
            }
            else
            {
                int lastDollar = prefix.LastIndexOf('$');
                string fragment = lastDollar >= 0 ? prefix.Substring(lastDollar + 1) : string.Empty;
                startOffset = Math.Max(0, caret - fragment.Length - (lastDollar >= 0 ? 1 : 0));
                foreach (McFunctionMacroParameter parameter in facts.MacroParameters)
                {
                    items.Add(CreateCandidate("$(" + parameter.Name + ")", "$(" + parameter.Name + ")", parameter.Name, parameter.Description, McFunctionCompletionKind.Macro));
                }
            }
            return new McFunctionCompletionResult
            {
                Items = items,
                TypingStartOffset = startOffset
            };
        }

        private McFunctionCompletionResult ResolveRoot(McFunctionDocumentSnapshot document, McFunctionCatalogSnapshot data)
        {
            if (!document.IsEmpty)
            {
                return EmptyResult(document.TypingStartOffset);
            }
            List<McFunctionCompletionCandidate> items = [];
            AddRootExtras(items, data);
            return new McFunctionCompletionResult
            {
                Items = items,
                TypingStartOffset = document.TypingStartOffset
            };
        }

        private McFunctionCompletionResult ResolveSelector(
            McFunctionDocumentSnapshot document,
            McFunctionDocumentFacts facts,
            McFunctionSelectorInfo selector,
            McFunctionCatalogSnapshot data)
        {
            List<McFunctionCompletionCandidate> items = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            if (selector.Position == McFunctionSelectorPosition.Key)
            {
                foreach (string parameter in data.SelectorParameters)
                {
                    bool isCompound = string.Equals(parameter, "advancements", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(parameter, "scores", StringComparison.OrdinalIgnoreCase);
                    string insertText = isCompound ? parameter + "={}" : parameter + "=";
                    AddCandidate(items, seen, insertText, insertText, parameter, "选择器参数", McFunctionCompletionKind.SelectorParameter, isCompound, false);
                }
            }
            else
            {
                string parameterName = selector.ParameterName ?? string.Empty;
                IReadOnlyList<string> values = ResolveSelectorValues(parameterName, facts, data);
                foreach (string value in values)
                {
                    AddCandidate(items, seen, value, value, value, string.Empty, McFunctionCompletionKind.Reference, false, false);
                }
            }
            return new McFunctionCompletionResult
            {
                Items = items,
                TypingStartOffset = document.TypingStartOffset
            };
        }

        private static IReadOnlyList<string> ResolveSelectorValues(string parameterName, McFunctionDocumentFacts facts, McFunctionCatalogSnapshot data)
        {
            string typeName = ResolveSelectorParameterName(parameterName, data);
            if (string.Equals(typeName, "gamemode", StringComparison.OrdinalIgnoreCase))
            {
                return ["survival", "creative", "adventure", "spectator"];
            }
            if (string.Equals(typeName, "sort", StringComparison.OrdinalIgnoreCase))
            {
                return ["arbitrary", "nearest", "furthest", "random"];
            }
            if (!string.IsNullOrEmpty(typeName) && data.SelectorParameterValues.TryGetValue(typeName, out IReadOnlyList<string> configured) && configured.Count > 0)
            {
                if (configured.Count > 1)
                {
                    return configured;
                }
                if (!SelectorTypeNames.Contains(configured[0]))
                {
                    return configured;
                }
                typeName = configured[0];
            }
            switch ((typeName ?? string.Empty).ToLowerInvariant())
            {
                case "advancementsvalue":
                case "advancementvalue":
                    return data.Advancements;
                case "entityid":
                case "type":
                    return data.EntityIds;
                case "tagvalue":
                case "tag":
                    return facts.Tags;
                case "teamvalue":
                case "team":
                    return facts.Teams;
                case "targetobjective":
                case "scores":
                case "scoresvalue":
                case "triggerobjective":
                case "objective":
                    return facts.Objectives;
                default:
                    return [];
            }
        }

        private static string ResolveSelectorParameterName(string parameterName, McFunctionCatalogSnapshot data)
        {
            if (string.IsNullOrEmpty(parameterName) || data.SelectorParameterValues.ContainsKey(parameterName))
            {
                return parameterName;
            }
            string matched = null;
            foreach (string key in data.SelectorParameterValues.Keys)
            {
                if (!key.StartsWith(parameterName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (string.Equals(key, parameterName, StringComparison.OrdinalIgnoreCase))
                {
                    return key;
                }
                if (matched != null)
                {
                    return string.Empty;
                }
                matched = key;
            }
            return matched ?? string.Empty;
        }

        private McFunctionCompletionResult ResolveCoordinate(McFunctionDocumentSnapshot document, McFunctionCoordinateInfo coordinate)
        {
            if (coordinate == null || coordinate.Total <= 0 || coordinate.Entered >= coordinate.Total)
            {
                return EmptyResult(document.TypingStartOffset);
            }
            string typing = document.TypingContent ?? string.Empty;
            int count;
            List<McFunctionCompletionCandidate> items = [];
            if (typing.Length > 0)
            {
                if (typing[0] != '~' && typing[0] != '^')
                {
                    return EmptyResult(document.TypingStartOffset);
                }
                count = coordinate.Total - coordinate.Entered + 1;
                string insertText = BuildCoordinate(typing[0], count);
                items.Add(new McFunctionCompletionCandidate
                {
                    InsertText = insertText,
                    DisplayText = insertText,
                    FilterText = insertText,
                    Description = "坐标",
                    Kind = McFunctionCompletionKind.Coordinate,
                    IsCoordinate = true
                });
            }
            else
            {
                count = coordinate.Total - coordinate.Entered;
                if (count > 0)
                {
                    string relative = BuildCoordinate('~', count);
                    string local = BuildCoordinate('^', count);
                    items.Add(new McFunctionCompletionCandidate
                    {
                        InsertText = relative,
                        DisplayText = relative,
                        FilterText = relative,
                        Description = "坐标",
                        Kind = McFunctionCompletionKind.Coordinate,
                        IsCoordinate = true
                    });
                    items.Add(new McFunctionCompletionCandidate
                    {
                        InsertText = local,
                        DisplayText = local,
                        FilterText = local,
                        Description = "坐标",
                        Kind = McFunctionCompletionKind.Coordinate,
                        IsCoordinate = true
                    });
                }
            }
            return new McFunctionCompletionResult
            {
                Items = items,
                TypingStartOffset = document.TypingStartOffset
            };
        }

        private McFunctionCompletionResult ResolveExpected(
            McFunctionDocumentSnapshot document,
            McFunctionDocumentFacts facts,
            McFunctionCompletionResponse response,
            McFunctionCatalogSnapshot data)
        {
            List<McFunctionCompletionCandidate> items = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            List<string> literals = response.ExpectedTokens
                .Where(token => token.Kind == McFunctionExpectedTokenKind.Literal && !string.IsNullOrEmpty(token.Literal))
                .Select(token => token.Literal)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            List<string> valueSymbols = response.ExpectedTokens
                .Where(token => token.Kind == McFunctionExpectedTokenKind.Value)
                .Select(token => token.Symbol)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            string helper = FindHelper(response.ContextPath);
            bool suppressLiterals = valueSymbols.Count > 0 && literals.Count >= 3;
            if (!suppressLiterals)
            {
                foreach (string literal in literals)
                {
                    AddCandidate(items, seen, literal, literal, literal, string.Empty, McFunctionCompletionKind.Literal, false, false);
                }
            }

            bool needsBoolean = helper == "boolArgument"
                || (valueSymbols.Count == 1 && valueSymbols[0] == "BooleanValue");
            if (needsBoolean)
            {
                AddCandidate(items, seen, "true", "true", "true", string.Empty, McFunctionCompletionKind.Boolean, false, false);
                AddCandidate(items, seen, "false", "false", "false", string.Empty, McFunctionCompletionKind.Boolean, false, false);
            }

            string typingContent = document.TypingContent ?? string.Empty;
            bool typingIsCoordinate = typingContent.Length > 0 && (typingContent[0] == '~' || typingContent[0] == '^');
            if (valueSymbols.Count > 0 && !typingIsCoordinate)
            {
                AddMappedValues(items, seen, helper, response.ContextPath, document.Prefix ?? string.Empty, data, facts);
            }

            if (document.IsEmpty)
            {
                AddRootExtras(items, data);
            }
            return new McFunctionCompletionResult
            {
                Items = items,
                TypingStartOffset = document.TypingStartOffset
            };
        }

        private static void AddMappedValues(
            List<McFunctionCompletionCandidate> items,
            HashSet<string> seen,
            string helper,
            IReadOnlyList<string> contextPath,
            string prefix,
            McFunctionCatalogSnapshot data,
            McFunctionDocumentFacts facts)
        {
            switch (helper)
            {
                case "itemId":
                case "itemStackArgument":
                case "itemPredicateArgument":
                    AddValues(items, seen, data.ItemIds, McFunctionCompletionKind.Reference);
                    break;
                case "blockId":
                case "blockArgument":
                case "blockStateArgument":
                case "blockPredicateArgument":
                    AddValues(items, seen, data.BlockIds, McFunctionCompletionKind.Reference);
                    break;
                case "particleArgument":
                    AddValues(items, seen, data.ParticleIds, McFunctionCompletionKind.Reference);
                    break;
                case "lootTableArgument":
                    AddValues(items, seen, data.LootTools, McFunctionCompletionKind.Reference);
                    break;
                case "dimensionArgument":
                    AddValues(items, seen, data.Dimensions, McFunctionCompletionKind.Reference);
                    break;
                case "itemSlotArgument":
                    AddValues(items, seen, data.ItemSlots, McFunctionCompletionKind.Reference);
                    break;
                case "teamColorArgument":
                    AddValues(items, seen, data.TeamColors, McFunctionCompletionKind.Reference);
                    break;
                case "hexColorArgument":
                    AddValues(items, seen, data.BossbarColors, McFunctionCompletionKind.Reference);
                    break;
                case "gamemodeArgument":
                    AddValues(items, seen, ["survival", "creative", "adventure", "spectator"], McFunctionCompletionKind.Literal);
                    break;
                case "timeRadical":
                    if (IsTimeSetPrefix(prefix))
                    {
                        AddValues(items, seen, ["day", "noon", "night", "midnight"], McFunctionCompletionKind.Literal);
                    }
                    else if (IsTimeQueryPrefix(prefix))
                    {
                        AddValues(items, seen, ["gametime", "time"], McFunctionCompletionKind.Literal);
                    }
                    break;
                case "objectiveCriteriaAtom":
                case "objectiveCriteriaArgument":
                    AddValues(items, seen, data.ScoreboardTypes, McFunctionCompletionKind.Reference);
                    AddValues(items, seen, data.ScoreboardCustomIds, McFunctionCompletionKind.Reference);
                    break;
                case "objectiveArgument":
                    AddValues(items, seen, facts.Objectives, McFunctionCompletionKind.Reference);
                    break;
                case "teamArgument":
                    AddValues(items, seen, facts.Teams, McFunctionCompletionKind.Reference);
                    break;
                case "entityArgument":
                case "scoreHolderArgument":
                case "selectorArgument":
                    AddValues(items, seen, data.Selectors, McFunctionCompletionKind.Reference);
                    break;
                case "wordArgument":
                    if (ContainsRule(contextPath, "tagRadical"))
                    {
                        AddValues(items, seen, facts.Tags, McFunctionCompletionKind.Reference);
                    }
                    break;
                case "resourceArgument":
                    if (ContainsRule(contextPath, "advancementRadical"))
                    {
                        AddValues(items, seen, data.Advancements, McFunctionCompletionKind.Reference);
                    }
                    else if (ContainsRule(contextPath, "attributeRadical"))
                    {
                        AddValues(items, seen, data.MobAttributes, McFunctionCompletionKind.Reference);
                    }
                    else if (ContainsRule(contextPath, "enchantRadical"))
                    {
                        AddValues(items, seen, data.Enchantments, McFunctionCompletionKind.Reference);
                    }
                    else if (ContainsRule(contextPath, "summonRadical"))
                    {
                        AddValues(items, seen, data.EntityIds, McFunctionCompletionKind.Reference);
                    }
                    break;
                case "resourceOrTagArgument":
                    if (ContainsRule(contextPath, "effectRadical"))
                    {
                        AddValues(items, seen, data.Effects, McFunctionCompletionKind.Reference);
                    }
                    break;
                case "resourceLocationArgument":
                    if (ContainsRule(contextPath, "bossbarRadical"))
                    {
                        AddValues(items, seen, facts.Bossbars, McFunctionCompletionKind.Reference);
                    }
                    else if (ContainsRule(contextPath, "dataRadical") || TokenEquals(prefix, "storage"))
                    {
                        AddValues(items, seen, facts.Storages, McFunctionCompletionKind.Reference);
                    }
                    break;
            }
        }

        private static bool IsTimeSetPrefix(string prefix)
        {
            return IsTimeSubcommandPrefix(prefix, "set");
        }

        private static bool IsTimeQueryPrefix(string prefix)
        {
            return IsTimeSubcommandPrefix(prefix, "query");
        }

        private static bool IsTimeSubcommandPrefix(string prefix, string subcommand)
        {
            string[] tokens = PrefixTokenRegex.Split(prefix ?? string.Empty)
                .Where(token => token.Length > 0)
                .ToArray();
            return tokens.Length >= 2
                && string.Equals(tokens[0], "time", StringComparison.OrdinalIgnoreCase)
                && string.Equals(tokens[1], subcommand, StringComparison.OrdinalIgnoreCase);
        }

        private static void AddRootExtras(List<McFunctionCompletionCandidate> items, McFunctionCatalogSnapshot data)
        {
            foreach (McFunctionCompletionSnippet snippet in data.Snippets)
            {
                items.Add(new McFunctionCompletionCandidate
                {
                    InsertText = snippet.Value,
                    DisplayText = snippet.Key,
                    FilterText = snippet.Key + " " + snippet.Value,
                    Description = snippet.Value,
                    Kind = McFunctionCompletionKind.Snippet
                });
            }
            items.Add(new McFunctionCompletionCandidate
            {
                InsertText = "#region ",
                DisplayText = "#region",
                FilterText = "#region",
                Description = "折叠区域开始",
                Kind = McFunctionCompletionKind.Region
            });
            items.Add(new McFunctionCompletionCandidate
            {
                InsertText = "#endregion",
                DisplayText = "#endregion",
                FilterText = "#endregion",
                Description = "折叠区域结束",
                Kind = McFunctionCompletionKind.Region
            });
        }

        private static void AddValues(List<McFunctionCompletionCandidate> items, HashSet<string> seen, IReadOnlyList<string> values, McFunctionCompletionKind kind)
        {
            if (values == null)
            {
                return;
            }
            foreach (string value in values)
            {
                AddCandidate(items, seen, value, value, value, string.Empty, kind, false, false);
            }
        }

        private static void AddCandidate(
            List<McFunctionCompletionCandidate> items,
            HashSet<string> seen,
            string insertText,
            string displayText,
            string filterText,
            string description,
            McFunctionCompletionKind kind,
            bool moveCaretBackOne,
            bool isCoordinate)
        {
            if (string.IsNullOrEmpty(insertText) || !seen.Add(insertText))
            {
                return;
            }
            items.Add(new McFunctionCompletionCandidate
            {
                InsertText = insertText,
                DisplayText = displayText,
                FilterText = filterText,
                Description = description,
                Kind = kind,
                MoveCaretBackOne = moveCaretBackOne,
                IsCoordinate = isCoordinate
            });
        }

        private static McFunctionCompletionCandidate CreateCandidate(string insertText, string displayText, string filterText, string description, McFunctionCompletionKind kind)
        {
            return new McFunctionCompletionCandidate
            {
                InsertText = insertText,
                DisplayText = displayText,
                FilterText = filterText,
                Description = description,
                Kind = kind
            };
        }

        private static string FindHelper(IReadOnlyList<string> contextPath)
        {
            if (contextPath == null)
            {
                return string.Empty;
            }
            foreach (string rule in contextPath)
            {
                if (!string.IsNullOrEmpty(rule) && !TransparentRules.Contains(rule))
                {
                    return rule;
                }
            }
            return string.Empty;
        }

        private static bool ContainsRule(IReadOnlyList<string> contextPath, string ruleName)
        {
            if (contextPath == null)
            {
                return false;
            }
            foreach (string rule in contextPath)
            {
                if (string.Equals(rule, ruleName, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TokenEquals(string prefix, string expected)
        {
            if (string.IsNullOrEmpty(prefix))
            {
                return false;
            }
            string[] tokens = PrefixTokenRegex.Split(prefix);
            foreach (string token in tokens)
            {
                if (string.Equals(token, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string BuildCoordinate(char prefix, int count)
        {
            string unit = prefix.ToString();
            return string.Join(" ", Enumerable.Repeat(unit, Math.Max(1, count)));
        }

        private static McFunctionCompletionResult EmptyResult(int startOffset)
        {
            return new McFunctionCompletionResult
            {
                Items = [],
                TypingStartOffset = startOffset
            };
        }
    }
}
