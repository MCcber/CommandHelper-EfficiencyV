using System;
using System.IO;
using CBHK.Utility.Data.Mcdoc;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 10：mcdoc 语料的位置校验。缺目录、空目录都要说清缺哪个路径，
        /// 而"干净构建之后语料就在部署目录里"这条也要钉住（否则界面只会一片空白）。
        /// 目录见 .scratch/armor-stand-rework/issues/10-probe-and-corpus.md。
        /// </summary>
        public static int McdocCorpusGate()
        {
            Checks checks = new();

            // 不用 Path.GetTempPath()：这台机器上它指向受限目录，建子目录会被拒。用探针自己的临时目录。
            string root = System.IO.Path.Combine(Environment.CurrentDirectory, ".probe-tmp",
                "mcdoc-corpus-" + Guid.NewGuid().ToString("N"));
            string corpus = System.IO.Path.Combine(root, "Resource", "vanilla-mcdoc", "java");
            string relative = System.IO.Path.Combine("Resource", "vanilla-mcdoc", "java");

            try
            {
                bool missing = McdocCorpus.TryResolve(root, relative, out string missingDirectory,
                    out string[] missingDocuments, out string missingError);
                checks.That(!missing && missingDirectory is null && missingDocuments.Length == 0,
                    "目录不存在时不返回路径与文档");
                checks.That(!missing && missingError is not null
                    && missingError.Contains(corpus, StringComparison.Ordinal)
                    && missingError.Contains("缺失", StringComparison.Ordinal),
                    "缺失要把完整路径写进原因里", missingError);

                Directory.CreateDirectory(corpus);
                bool empty = McdocCorpus.TryResolve(root, relative, out _, out string[] emptyDocuments,
                    out string emptyError);
                checks.That(!empty && emptyDocuments.Length == 0 && emptyError.Contains("空", StringComparison.Ordinal),
                    "目录在但没有文档也要算失败", emptyError);

                Directory.CreateDirectory(System.IO.Path.Combine(corpus, "world", "entity"));
                File.WriteAllText(System.IO.Path.Combine(corpus, "world", "entity", "armor_stand.mcdoc"), "{ }");
                File.WriteAllText(System.IO.Path.Combine(corpus, "pack.mcdoc"), "{ }");
                bool found = McdocCorpus.TryResolve(root, relative, out string foundDirectory,
                    out string[] foundDocuments, out string foundError);
                checks.That(found && foundError is null && foundDocuments.Length == 2,
                    "递归列出全部 mcdoc 文档", foundError ?? (foundDocuments.Length + " 份"));
                checks.That(found && string.Equals(foundDirectory, corpus, StringComparison.Ordinal),
                    "解析出来的就是语料目录本身", foundDirectory);

                bool noRoot = McdocCorpus.TryResolve("   ", relative, out _, out _, out string noRootError);
                checks.That(!noRoot && noRootError.Contains("部署根目录", StringComparison.Ordinal),
                    "部署根目录为空要说清是配置问题", noRootError);

                bool noPath = McdocCorpus.TryResolve(root, null, out _, out string[] noPathDocuments,
                    out string noPathError);
                checks.That(!noPath && noPathDocuments.Length == 0
                    && noPathError.Contains("相对路径", StringComparison.Ordinal),
                    "相对路径为空当配置问题处理，不抛异常也不把根目录当语料", noPathError);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }

            // 部署目录里必须真有语料：这条把"仓库里有、但没复制到输出目录"这种半成品挡下来。
            bool deployed = McdocCorpus.TryResolve(AppDomain.CurrentDomain.BaseDirectory,
                System.IO.Path.Combine("Resource", "vanilla-mcdoc", "java"), out string deployedDirectory,
                out string[] deployedDocuments, out string deployedError);
            checks.That(deployed && deployedDocuments.Length > 200,
                "构建之后语料就在部署目录里（干净克隆也能直接跑）",
                deployedError ?? (deployedDocuments.Length + " 份 / " + deployedDirectory));

            return checks.Finish("mcdoc-corpus");
        }
    }
}
