using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using System;
using System.Collections.Generic;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 仅根据 #region / #endregion 行维护折叠区间。
    /// </summary>
    public sealed class McFunctionFoldingController
    {
        private readonly FoldingManager manager;

        public McFunctionFoldingController(FoldingManager manager)
        {
            this.manager = manager;
        }

        public void Update(TextDocument document)
        {
            List<NewFolding> foldings = [];
            Stack<RegionStart> regions = new();
            foreach (DocumentLine line in document.Lines)
            {
                string text = document.GetText(line).Trim();
                if (text.StartsWith("#endregion", StringComparison.Ordinal))
                {
                    if (regions.Count > 0)
                    {
                        RegionStart start = regions.Pop();
                        foldings.Add(new NewFolding(start.Offset, line.EndOffset)
                        {
                            Name = start.Name
                        });
                    }
                }
                else if (text.StartsWith("#region", StringComparison.Ordinal))
                {
                    string name = text.Length > 7 ? text.Substring(7).Trim() : string.Empty;
                    if (name.Length == 0)
                    {
                        name = "#region";
                    }
                    regions.Push(new RegionStart(line.Offset, name));
                }
            }

            while (regions.Count > 0)
            {
                RegionStart start = regions.Pop();
                foldings.Add(new NewFolding(start.Offset, document.TextLength)
                {
                    Name = start.Name
                });
            }

            foldings.Sort((left, right) => left.StartOffset.CompareTo(right.StartOffset));
            manager.UpdateFoldings(foldings, -1);
        }

        private readonly record struct RegionStart(int Offset, string Name);
    }
}
