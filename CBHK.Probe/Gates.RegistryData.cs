using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CBHK.Domain;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 注册表数据服务：版本键的排序、最高可用版本，以及“版本键缺失就回落到最高版本”这条兜底。
        /// <para>
        /// 这条兜底以前是坏的：<c>LatestVersion = Versions.Count &gt; 0 ? null : Versions[^1]</c> 写反了——
        /// 读到版本时反而给 null，一份都没有时去索引空数组。所有不带版本的取数（<c>GetIds(registry)</c>、
        /// <c>GetRegistryNames(version)</c> 的回落）因此永远回落到 null，一律拿空列表，
        /// 界面上就是一堆只剩 "- unset -" 的下拉框。这里把修复后的语义钉住。
        /// </para>
        /// </summary>
        public static int RegistryDataGate()
        {
            Checks checks = new();

            RegistryDataService deployed = new(AppDomain.CurrentDomain.BaseDirectory);
            checks.That(deployed.IsLoaded && deployed.Versions.Count > 40, "部署目录里读得到注册表",
                deployed.IsLoaded ? deployed.Versions.Count + " 个版本" : deployed.RegistryDirectoryPath);
            if (!deployed.IsLoaded)
            {
                return checks.Finish("registry-data");
            }

            string latest = deployed.Versions[^1];
            checks.That(latest == "26.3", "最高可用版本是 26.3", latest);
            checks.That(deployed.LatestVersion == latest, "LatestVersion 就是最高可用版本",
                deployed.LatestVersion ?? "(null)");

            bool ascending = true;
            for (int i = 1; i < deployed.Versions.Count; i++)
            {
                if (Version.Parse(deployed.Versions[i - 1]) > Version.Parse(deployed.Versions[i]))
                {
                    ascending = false;
                    break;
                }
            }
            checks.That(ascending, "版本键按版本号升序（不是字符串序）");

            IReadOnlyList<string> names = deployed.GetRegistryNames(latest);
            checks.That(names.Count > 0, "最高版本里列得出注册表名", names.Count + " 个");
            checks.That(names.SequenceEqual(names.OrderBy(name => name, StringComparer.Ordinal)),
                "注册表名按序数升序");

            string registry = names.FirstOrDefault();
            if (registry is null)
            {
                return checks.Finish("registry-data");
            }

            IReadOnlyList<string> byVersion = deployed.GetIds(registry, latest);
            checks.That(byVersion.Count > 0, "按版本取得到成员", registry + "：" + byVersion.Count + " 个");

            // 下面三条就是修复前会红的地方：不带版本、或版本键不存在，都必须回落到最高可用版本。
            checks.That(deployed.GetIds(registry).SequenceEqual(byVersion),
                "不带版本时回落到最高可用版本", registry);
            checks.That(deployed.GetIds(registry, "99.9").SequenceEqual(byVersion),
                "版本键不存在时回落到最高可用版本", registry);
            checks.That(deployed.GetRegistryNames("99.9").Count > 0, "GetRegistryNames 同样会回落");
            checks.That(deployed.GetIds("no-such-registry").Count == 0, "未知注册表给空列表");

            #region 空目录与坏文件
            // 不用 Path.GetTempPath()：这台机器上它指向受限目录，建子目录会被拒。用探针自己的临时目录。
            string root = System.IO.Path.Combine(Environment.CurrentDirectory, ".probe-tmp",
                "registry-data-" + Guid.NewGuid().ToString("N"));
            string registries = System.IO.Path.Combine(root, "Resource", "Registries");
            try
            {
                // 目录在、文件不在：旧代码正是在这里索引 Versions[^1] 越界。
                Directory.CreateDirectory(registries);
                RegistryDataService empty = new(root);
                checks.That(!empty.IsLoaded && empty.Versions.Count == 0 && empty.LatestVersion is null,
                    "空目录：不抛、版本为空、LatestVersion 为 null（旧代码在这里越界）");
                checks.That(empty.GetIds("item").Count == 0 && empty.GetRegistryNames(null).Count == 0,
                    "空表时取数给空列表");

                File.WriteAllText(System.IO.Path.Combine(registries, "1.9.json"), "{\"item\":[\"a\"]}");
                File.WriteAllText(System.IO.Path.Combine(registries, "1.20.json"), "{\"item\":[\"b\",\"c\"]}");
                File.WriteAllText(System.IO.Path.Combine(registries, "broken.json"), "{ 不是 JSON");

                RegistryDataService mixed = new(root);
                checks.That(mixed.Versions.SequenceEqual(new[] { "1.9", "1.20" }),
                    "坏文件只跳过自己，其余照常可用，且按版本号排序（1.9 在 1.20 前）",
                    string.Join(",", mixed.Versions));
                checks.That(mixed.LatestVersion == "1.20", "LatestVersion 取最高那个",
                    mixed.LatestVersion ?? "(null)");
                checks.That(mixed.GetIds("item", "1.9").SequenceEqual(new[] { "a" }), "按指定版本取自己那份");
                checks.That(mixed.GetIds("item").SequenceEqual(new[] { "b", "c" }), "不带版本取最高那份");
                checks.That(mixed.GetIds("item", "99.9").SequenceEqual(new[] { "b", "c" }),
                    "版本键不存在时也取最高那份");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
            #endregion

            return checks.Finish("registry-data");
        }
    }
}
