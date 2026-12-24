#nullable enable

using System;
using System.Collections.Generic;

namespace GitCommitGraph;

/// <summary>引用徽标的类型。</summary>
public enum GitRefKind
{
    LocalBranch,
    RemoteBranch,
    Tag,
    Head
}

/// <summary>提交上挂着的引用徽标（本地/远程分支、标记、游离 HEAD）。</summary>
public sealed record CommitRef(string Name, GitRefKind Kind, bool IsHead = false);

/// <summary>一条提交记录。</summary>
public sealed record CommitInfo
{
    public required string Sha { get; init; }
    public required IReadOnlyList<string> Parents { get; init; }
    public required string Author { get; init; }
    public string AuthorEmail { get; init; } = "";
    public required string Subject { get; init; }
    public string Body { get; init; } = "";
    public required DateTimeOffset AuthorDate { get; init; }
    public required DateTimeOffset CommitDate { get; init; }
    public IReadOnlyList<CommitRef> Refs { get; init; } = [];

    public string ShortSha => Sha.Length <= 8 ? Sha : Sha[..8];
}
