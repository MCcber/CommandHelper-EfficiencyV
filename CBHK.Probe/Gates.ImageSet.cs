using System;
using System.IO;
using System.Reflection;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 图集目录（ImageSet）已从 &lt;bin&gt;\ImageSet 挪到 &lt;bin&gt;\Resource\ImageSet：
        /// 所有按宿主目录自算图集位置的代码（Resource、Timeline、McdocItemTextures 的回落、Perf 探针）都得跟着走。
        /// </summary>
        public static int ImageSetPathGate()
        {
            Checks checks = new();
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string expected = System.IO.Path.Combine(baseDirectory, "Resource", "ImageSet") + System.IO.Path.DirectorySeparatorChar;

            string resourcePath = new CBHK.Model.Constant.Resource().ImageSetDirectoryPath;
            checks.That(resourcePath == expected, "Resource.ImageSetDirectoryPath 指向 <bin>\\Resource\\ImageSet\\", resourcePath);

            FieldInfo timelineField = typeof(CBHK.CustomControl.Container.Timeline).GetField("ImageSetDirectoryPath", BindingFlags.NonPublic | BindingFlags.Static);
            string timelinePath = timelineField?.GetValue(null) as string ?? "";
            checks.That(timelinePath == expected, "Timeline 的图集目录指向 <bin>\\Resource\\ImageSet\\", timelinePath);

            CBHK.Utility.Data.Mcdoc.McdocItemTextures.Reload();
            string mcdocRoot = CBHK.Utility.Data.Mcdoc.McdocItemTextures.Root ?? "";
            checks.That(mcdocRoot == System.IO.Path.Combine(baseDirectory, "Resource", "ImageSet"),
                "McdocItemTextures 没配 ItemTextures 时的回落目录是 <bin>\\Resource\\ImageSet", mcdocRoot);

            string repositoryRoot = null;
            for (System.IO.DirectoryInfo directory = new(baseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            checks.That(repositoryRoot is not null, "找得到仓库根（源码扫描需要）", repositoryRoot ?? "<未找到>");
            if (repositoryRoot is not null)
            {
                string[] sources = new[]
                {
                    System.IO.Path.Combine(repositoryRoot, "CBHK", "Model", "Constant", "Resource.cs"),
                    System.IO.Path.Combine(repositoryRoot, "CBHK", "CustomControl", "Container", "Timeline.cs"),
                    System.IO.Path.Combine(repositoryRoot, "CBHK", "Utility", "Data", "Mcdoc", "McdocItemTextures.cs"),
                    System.IO.Path.Combine(repositoryRoot, "CBHK.Probe", "Perf.cs"),
                };
                bool allFixed = true;
                string stale = "";
                foreach (string sourcePath in sources)
                {
                    if (!System.IO.File.Exists(sourcePath))
                    {
                        allFixed = false;
                        stale += System.IO.Path.GetFileName(sourcePath) + "(缺) ";
                        continue;
                    }
                    string text = System.IO.File.ReadAllText(sourcePath);
                    bool oldFlat = text.Contains("BaseDirectory + \"ImageSet\"", StringComparison.Ordinal)
                        || text.Contains("System.IO.Path.Combine(baseDir, \"ImageSet\")", StringComparison.Ordinal)
                        || text.Contains("System.IO.Path.Combine(tfm, \"ImageSet\")", StringComparison.Ordinal)
                        || text.Contains("System.IO.Path.Combine(baseDirectory, \"ImageSet\")", StringComparison.Ordinal);
                    bool hasResource = text.Contains("\"Resource\", \"ImageSet\"", StringComparison.Ordinal);
                    if (oldFlat || !hasResource)
                    {
                        allFixed = false;
                        stale += System.IO.Path.GetFileName(sourcePath) + " ";
                    }
                }
                checks.That(allFixed, "四个自算图集路径的源文件都改成 Resource\\ImageSet 且不留旧路径", stale.Trim());

                string buildRoot = System.IO.Path.Combine(repositoryRoot, "CBHK", "bin", "Debug");
                string imageSet = null;
                if (System.IO.Directory.Exists(buildRoot))
                {
                    foreach (string tfm in System.IO.Directory.GetDirectories(buildRoot))
                    {
                        string candidate = System.IO.Path.Combine(tfm, "Resource", "ImageSet");
                        if (System.IO.Directory.Exists(candidate))
                        {
                            imageSet = candidate;
                            break;
                        }
                    }
                }
                checks.That(imageSet is not null, "构建输出的 Resource\\ImageSet 目录存在", imageSet ?? "<未找到>");
                if (imageSet is not null)
                {
                    int count = System.IO.Directory.GetFiles(imageSet, "*.png").Length;
                    checks.That(count > 1000, "Resource\\ImageSet 里平铺着物品图标", count + " 个 png");
                }
            }
            return checks.Finish("imageset-path");
        }
    }
}
