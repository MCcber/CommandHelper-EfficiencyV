using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace CBHK.Utility.Common
{
    public class SolutionNameComparer : IComparer<string>
    {
        public int Compare(string x, string y)
        {
            string xName = Path.GetFileNameWithoutExtension(x);
            string yName = Path.GetFileNameWithoutExtension(y);
            bool xHasNumber = int.TryParse(Regex.Match(xName, @"\d+$").ToString(), out int xNumber);
            bool yHasNumber = int.TryParse(Regex.Match(yName, @"\d+$").ToString(), out int yNumber);
            if (xHasNumber && yHasNumber)
            {
                int result = yNumber.CompareTo(xNumber);
                if (result != 0)
                {
                    return result;
                }
            }
            else if (xHasNumber != yHasNumber)
            {
                return xHasNumber ? -1 : 1;
            }
            return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        }
    }
}
