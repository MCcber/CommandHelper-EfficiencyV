#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GitCommitGraph;

/// <summary>仓库里的一个引用（本地分支、远程分支或标记）。</summary>
public sealed record RefInfo(string FullName, string DisplayName, GitRefKind Kind, string TargetSha, bool IsCurrent);

/// <summary>一次 <c>for-each-ref</c> 的结果。</summary>
public sealed class GitRepositoryRefs
{
    public required IReadOnlyList<RefInfo> Refs { get; init; }
    public string? CurrentBranch { get; init; }
    public string? DetachedHeadSha { get; init; }
    public required IReadOnlyDictionary<string, IReadOnlyList<CommitRef>> BadgesBySha { get; init; }
}

public sealed class GitRepositoryException : Exception
{
    public GitRepositoryException(string message) : base(message)
    {
    }
}

/// <summary>通过本机 <c>git</c> 命令行读取仓库引用与提交历史，不依赖任何第三方库。</summary>
public static class GitCliRepository
{
    public const string AllScope = "--all";

    private const char FieldSeparator = '\u001f';
    private const string CommitFormat =
        "--format=%H%x1f%P%x1f%an%x1f%ae%x1f%aI%x1f%cI%x1f%s%x1f%b";

    /// <summary>解析仓库根目录（<c>git rev-parse --show-toplevel</c>）。</summary>
    public static string GetRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new GitRepositoryException("仓库路径为空。");
        }

        string fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath))
        {
            throw new GitRepositoryException($"目录不存在：{fullPath}");
        }

        GitResult result = RunGit(fullPath, ["rev-parse", "--show-toplevel"]);
        if (result.ExitCode != 0)
        {
            throw new GitRepositoryException($"不是有效的 Git 仓库：{fullPath}{Environment.NewLine}{result.Error.Trim()}");
        }

        string root = result.Output.Trim();
        if (root.Length == 0)
        {
            throw new GitRepositoryException($"不是有效的 Git 仓库：{fullPath}");
        }

        return Path.GetFullPath(root);
    }

    /// <summary>读取仓库引用，并整理成提交上挂的徽标映射。</summary>
    public static GitRepositoryRefs GetRefs(string repositoryRoot)
    {
        string? currentBranch = null;
        GitResult symbolic = RunGit(repositoryRoot, ["symbolic-ref", "--quiet", "--short", "HEAD"]);
        if (symbolic.ExitCode == 0)
        {
            currentBranch = symbolic.Output.Trim();
        }

        string? detachedHeadSha = null;
        if (currentBranch is null)
        {
            GitResult head = RunGit(repositoryRoot, ["rev-parse", "--verify", "HEAD"]);
            if (head.ExitCode == 0)
            {
                detachedHeadSha = head.Output.Trim();
            }
        }

        GitResult result = RunGit(
            repositoryRoot,
            ["for-each-ref", "--format=%(refname)%1f%(objectname)%1f%(*objectname)%1f%(HEAD)"]);
        if (result.ExitCode != 0)
        {
            throw new GitRepositoryException($"读取引用失败：{result.Error.Trim()}");
        }

        var refs = new List<RefInfo>();
        var badges = new Dictionary<string, List<CommitRef>>(StringComparer.Ordinal);

        foreach (string rawLine in result.Output.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            string[] parts = line.Split(FieldSeparator);
            if (parts.Length < 4)
            {
                continue;
            }

            string fullName = parts[0];
            string objectName = parts[1];
            string peeledName = parts[2];
            string headMarker = parts[3].Trim();

            GitRefKind kind;
            string displayName;
            if (fullName.StartsWith("refs/heads/", StringComparison.Ordinal))
            {
                kind = GitRefKind.LocalBranch;
                displayName = fullName["refs/heads/".Length..];
            }
            else if (fullName.StartsWith("refs/remotes/", StringComparison.Ordinal))
            {
                if (fullName.EndsWith("/HEAD", StringComparison.Ordinal))
                {
                    continue; // origin/HEAD 之类的符号引用不单独显示
                }

                kind = GitRefKind.RemoteBranch;
                displayName = fullName["refs/remotes/".Length..];
            }
            else if (fullName.StartsWith("refs/tags/", StringComparison.Ordinal))
            {
                kind = GitRefKind.Tag;
                displayName = fullName["refs/tags/".Length..];
            }
            else
            {
                continue;
            }

            string targetSha = peeledName.Length > 0 ? peeledName : objectName;
            bool isCurrent = kind == GitRefKind.LocalBranch
                && string.Equals(displayName, currentBranch, StringComparison.Ordinal);

            refs.Add(new RefInfo(fullName, displayName, kind, targetSha, isCurrent));

            if (!badges.TryGetValue(targetSha, out List<CommitRef>? list))
            {
                list = [];
                badges[targetSha] = list;
            }

            list.Add(new CommitRef(displayName, kind, isCurrent || headMarker.Length > 0));
        }

        if (detachedHeadSha is not null)
        {
            if (!badges.TryGetValue(detachedHeadSha, out List<CommitRef>? list))
            {
                list = [];
                badges[detachedHeadSha] = list;
            }

            list.Insert(0, new CommitRef("HEAD", GitRefKind.Head, true));
        }

        var frozenBadges = new Dictionary<string, IReadOnlyList<CommitRef>>(badges.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, List<CommitRef>> pair in badges)
        {
            frozenBadges[pair.Key] = pair.Value;
        }

        return new GitRepositoryRefs
        {
            Refs = refs,
            CurrentBranch = currentBranch,
            DetachedHeadSha = detachedHeadSha,
            BadgesBySha = frozenBadges
        };
    }

    /// <summary>
    /// 读取提交历史。scope 为 null / 空 / <see cref="AllScope"/> 时读取全部分支（--all），
    /// 否则传入完整引用名（如 refs/heads/main）。
    /// 输出按 --topo-order 排列，保证子提交总在父提交之前。
    /// </summary>
    public static IReadOnlyList<CommitInfo> GetCommits(
        string repositoryRoot,
        string? scope,
        GitRepositoryRefs refs)
    {
        var args = new List<string>
        {
            "log",
            "--topo-order",
            "--no-color",
            "--encoding=UTF-8",
            "-z",
            CommitFormat
        };

        if (string.IsNullOrWhiteSpace(scope) || string.Equals(scope, AllScope, StringComparison.Ordinal))
        {
            args.Add("--all");
        }
        else
        {
            args.Add(scope);
        }

        GitResult result = RunGit(repositoryRoot, args);
        if (result.ExitCode != 0)
        {
            throw new GitRepositoryException($"读取提交历史失败：{result.Error.Trim()}");
        }

        var commits = new List<CommitInfo>();
        foreach (string record in result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (record.Length == 0)
            {
                continue;
            }

            commits.Add(ParseCommitRecord(record, refs.BadgesBySha));
        }

        return commits;
    }

    private static CommitInfo ParseCommitRecord(
        string record,
        IReadOnlyDictionary<string, IReadOnlyList<CommitRef>> badgesBySha)
    {
        string[] fields = SplitLeadingFields(record, 8);
        string sha = fields[0];
        string[] parents = fields[1].Length == 0
            ? []
            : fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return new CommitInfo
        {
            Sha = sha,
            Parents = parents,
            Author = fields[2],
            AuthorEmail = fields[3],
            AuthorDate = ParseDate(fields[4]),
            CommitDate = ParseDate(fields[5]),
            Subject = fields[6],
            Body = fields[7].TrimEnd('\r', '\n'),
            Refs = badgesBySha.TryGetValue(sha, out IReadOnlyList<CommitRef>? refs) ? refs : []
        };
    }

    private static string[] SplitLeadingFields(string text, int fieldCount)
    {
        var fields = new string[fieldCount];
        int start = 0;
        for (int i = 0; i < fieldCount - 1; i++)
        {
            int separator = text.IndexOf(FieldSeparator, start);
            if (separator < 0)
            {
                fields[i] = text[start..];
                start = text.Length;
                for (int j = i + 1; j < fieldCount; j++)
                {
                    fields[j] = "";
                }

                return fields;
            }

            fields[i] = text[start..separator];
            start = separator + 1;
        }

        fields[fieldCount - 1] = start < text.Length ? text[start..] : "";
        return fields;
    }

    private static DateTimeOffset ParseDate(string text)
    {
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset value))
        {
            return value;
        }

        return DateTimeOffset.UnixEpoch;
    }

    private sealed record GitResult(int ExitCode, string Output, string Error);

    private static string? resolvedGitExecutable;

    /// <summary>
    /// 优先使用随程序分发的 MinGit（输出目录 Utility\MinGit-*\cmd\git.exe），
    /// 找不到时回退到 PATH 中的系统 git。
    /// </summary>
    private static string ResolveGitExecutable()
    {
        string? cached = resolvedGitExecutable;
        if (cached is not null)
        {
            return cached;
        }

        string? bundled = FindBundledGitExecutable(AppContext.BaseDirectory);
        string resolved = bundled ?? "git";
        resolvedGitExecutable = resolved;
        return resolved;
    }

    private static string? FindBundledGitExecutable(string baseDirectory)
    {
        string utilityDirectory = Path.Combine(baseDirectory, "Utility");
        if (!Directory.Exists(utilityDirectory))
        {
            return null;
        }

        try
        {
            string[] candidates = Directory.GetDirectories(utilityDirectory, "MinGit*");
            Array.Sort(candidates, StringComparer.OrdinalIgnoreCase);
            for (int i = candidates.Length - 1; i >= 0; i--)
            {
                string? executable = FindGitInMinGitDirectory(candidates[i]);
                if (executable is not null)
                {
                    return executable;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static string? FindGitInMinGitDirectory(string directory)
    {
        string cmdPath = Path.Combine(directory, "cmd", "git.exe");
        if (File.Exists(cmdPath))
        {
            return cmdPath;
        }

        string ucrtPath = Path.Combine(directory, "ucrt64", "bin", "git.exe");
        if (File.Exists(ucrtPath))
        {
            return ucrtPath;
        }

        string mingwPath = Path.Combine(directory, "mingw64", "bin", "git.exe");
        if (File.Exists(mingwPath))
        {
            return mingwPath;
        }

        return null;
    }

    private static GitResult RunGit(string workingDirectory, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ResolveGitExecutable(),
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("safe.directory=*");
        startInfo.ArgumentList.Add("-C");
        startInfo.ArgumentList.Add(workingDirectory);
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        startInfo.Environment["GIT_PAGER"] = "cat";

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new GitRepositoryException($"无法启动 git 进程：{ex.Message}");
        }

        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        string output = outputTask.GetAwaiter().GetResult();
        string error = errorTask.GetAwaiter().GetResult();
        return new GitResult(process.ExitCode, output, error);
    }
}
