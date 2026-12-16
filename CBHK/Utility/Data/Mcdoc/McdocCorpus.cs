using System;
using System.IO;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>
    /// mcdoc 语料的位置与校验。
    /// <para>
    /// 语料随发布包分发，仓里带的是 java 子树与 LICENSE。以前目录不存在时由
    /// <c>Directory.GetFileSystemEntries</c> 直接抛，异常被上层吞掉之后就变成"所有类型都查不到"，
    /// 界面空白却看不出是缺文件。这里把"缺失"变成一个能直接显示的原因。
    /// </para>
    /// </summary>
    public static class McdocCorpus
    {
        /// <summary>
        /// 定位语料目录并列出里面的全部文档。
        /// </summary>
        /// <param name="baseDirectory">部署根目录（<see cref="AppDomain.BaseDirectory"/>）。</param>
        /// <param name="relativePath">语料相对部署根目录的位置，来自 <c>Resource.MCDocumentLeadingPath</c>。</param>
        /// <param name="directory">解析出来的绝对路径，失败时为空。</param>
        /// <param name="documents">目录下全部 mcdoc 文档，失败时为空数组。</param>
        /// <param name="error">失败原因，含完整路径，可直接显示在界面上。</param>
        public static bool TryResolve(string baseDirectory, string relativePath,
            out string directory, out string[] documents, out string error)
        {
            directory = null;
            documents = [];
            error = null;

            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                error = "mcdoc 语料无法定位：部署根目录为空";
                return false;
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                // 相对路径为空是配置问题，不是"目录不存在"：这时拼出来的就是部署根目录本身，
                // 照常枚举会把整棵目录当成语料，问题被掩盖到"类型莫名其妙变多"。
                error = "mcdoc 语料无法定位：相对路径为空（MCDocumentLeadingPath 没有配置）";
                return false;
            }

            string path = Path.Combine(baseDirectory, relativePath);
            if (!Directory.Exists(path))
            {
                error = "mcdoc 语料缺失：" + path + "（发布包应带这一份，缺失时所有类型都查不到）";
                return false;
            }

            try
            {
                documents = Directory.GetFiles(path, "*.mcdoc", SearchOption.AllDirectories);
            }
            catch (Exception exception)
            {
                error = "mcdoc 语料读不出来：" + path + "：" + exception.Message;
                return false;
            }

            if (documents.Length == 0)
            {
                error = "mcdoc 语料目录是空的：" + path;
                return false;
            }

            directory = path;
            return true;
        }
    }
}
