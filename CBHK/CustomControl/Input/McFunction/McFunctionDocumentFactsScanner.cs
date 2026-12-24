using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 全量重扫文档，从 ### 注释与数据类命令中收集可补全的事实名称。
    /// </summary>
    public sealed class McFunctionDocumentFactsScanner
    {
        private static readonly Regex ParamRegex = new(
            @"^###\s*<param\s+name\s*=\s*""([^""]+)""[^>]*>(.*?)</param>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public McFunctionDocumentFacts Scan(string text)
        {
            List<McFunctionMacroParameter> macroParameters = [];
            List<string> bossbars = [];
            List<string> storages = [];
            List<string> objectives = [];
            List<string> tags = [];
            List<string> teams = [];
            HashSet<string> macroNames = new(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text))
            {
                return McFunctionDocumentFacts.Empty;
            }

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                if (line.StartsWith("###", StringComparison.Ordinal))
                {
                    Match match = ParamRegex.Match(line);
                    if (match.Success)
                    {
                        string name = match.Groups[1].Value.Trim();
                        if (name.Length > 0 && macroNames.Add(name))
                        {
                            macroParameters.Add(new McFunctionMacroParameter
                            {
                                Name = name,
                                Description = match.Groups[2].Value.Trim()
                            });
                        }
                    }
                    continue;
                }

                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] tokens = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0)
                {
                    continue;
                }

                if (tokens[0] == "bossbar" && tokens.Length >= 3 && tokens[1] == "add")
                {
                    AddDistinct(bossbars, CleanToken(tokens[2]));
                }
                else if (tokens[0] == "data" && tokens.Length >= 4 && tokens[2] == "storage")
                {
                    AddDistinct(storages, CleanToken(tokens[3]));
                }
                else if (tokens[0] == "scoreboard" && tokens.Length >= 4 && tokens[1] == "objectives" && tokens[2] == "add")
                {
                    AddDistinct(objectives, CleanToken(tokens[3]));
                }
                else if (tokens[0] == "tag" && tokens.Length >= 4 && tokens[2] == "add")
                {
                    AddDistinct(tags, CleanToken(tokens[3]));
                }
                else if (tokens[0] == "team" && tokens.Length >= 3 && tokens[1] == "add")
                {
                    AddDistinct(teams, CleanToken(tokens[2]));
                }
            }

            return new McFunctionDocumentFacts
            {
                MacroParameters = macroParameters,
                Bossbars = bossbars,
                Storages = storages,
                Objectives = objectives,
                Tags = tags,
                Teams = teams
            };
        }

        private static string CleanToken(string token)
        {
            return token.Trim('"', '\'', ',', ']', '}', ')');
        }

        private static void AddDistinct(List<string> target, string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && !target.Contains(value))
            {
                target.Add(value);
            }
        }
    }
}
