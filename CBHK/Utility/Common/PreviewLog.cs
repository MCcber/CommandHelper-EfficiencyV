using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Media.Media3D;

namespace CBHK.Utility
{
    /// <summary>
    /// 盔甲架预览的实机诊断日志：追加写到部署目录的 <c>logs\armorstand-preview.log</c>。
    /// 只做记录：写不进去也不影响界面，失败静默。
    /// </summary>
    public static class PreviewLog
    {
        private static readonly object Gate = new();

        public static string FilePath { get; } =
            Path.Combine(AppContext.BaseDirectory, "logs", "armorstand-preview.log");

        #region 方法
        public static void Write(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message;
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
                // 诊断日志只是辅助，磁盘或权限出问题时不能拖垮预览。
            }

            Trace.WriteLine(line);
        }

        public static string Point(Point3D value)
        {
            return "(" + Number(value.X) + "," + Number(value.Y) + "," + Number(value.Z) + ")";
        }

        public static string Number(double value) => value.ToString("F3", CultureInfo.InvariantCulture);
        #endregion
    }
}
