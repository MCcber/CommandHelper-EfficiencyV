using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>
/// 文件操作补偿事务：登记的回滚动作按逆序执行、失败不中断并合并错误；提交动作负责清理暂存删除等收尾。
/// </summary>
public sealed class DisplayEntitiesFileTransaction
{
    private readonly List<Action> rollbacks = [];
    private readonly List<Action> commits = [];

    /// <summary>登记一个回滚动作（按登记逆序执行）。</summary>
    public void OnRollback(Action action)
    {
        if (action is not null)
        {
            rollbacks.Add(action);
        }
    }

    /// <summary>登记一个提交动作（全部成功时按登记顺序执行）。</summary>
    public void OnCommit(Action action)
    {
        if (action is not null)
        {
            commits.Add(action);
        }
    }

    /// <summary>登记新建文件：回滚时删除该文件。</summary>
    public void TrackCreatedFile(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }
        OnRollback(() =>
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        });
    }

    /// <summary>登记新建目录：回滚时递归删除该目录。</summary>
    public void TrackCreatedDirectory(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }
        OnRollback(() =>
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        });
    }

    /// <summary>登记移动后的路径：回滚时从 newPath 移回 oldPath。</summary>
    public void TrackMovedPath(string oldPath, string newPath)
    {
        if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath))
        {
            return;
        }
        OnRollback(() =>
        {
            if (File.Exists(newPath))
            {
                string directory = Path.GetDirectoryName(oldPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                File.Move(newPath, oldPath);
            }
            else if (Directory.Exists(newPath))
            {
                string directory = Path.GetDirectoryName(oldPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                Directory.Move(newPath, oldPath);
            }
        });
    }

    /// <summary>
    /// 暂存删除：把文件或目录移到同目录下的唯一暂存名，登记提交时删除暂存项、回滚时移回原位；返回暂存路径。
    /// </summary>
    public string StageDelete(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw new ArgumentException("路径不能为空", nameof(path));
        }
        string directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            throw new InvalidOperationException("无法确定暂存目录");
        }
        string stagedPath;
        do
        {
            stagedPath = Path.Combine(directory, ".cbhk-delete-" + Guid.NewGuid().ToString("N"));
        }
        while (File.Exists(stagedPath) || Directory.Exists(stagedPath));

        bool isDirectory = Directory.Exists(path);
        if (isDirectory)
        {
            Directory.Move(path, stagedPath);
            OnCommit(() =>
            {
                if (Directory.Exists(stagedPath))
                {
                    Directory.Delete(stagedPath, true);
                }
            });
            TrackMovedPath(path, stagedPath);
        }
        else if (File.Exists(path))
        {
            File.Move(path, stagedPath);
            OnCommit(() =>
            {
                if (File.Exists(stagedPath))
                {
                    File.Delete(stagedPath);
                }
            });
            TrackMovedPath(path, stagedPath);
        }
        else
        {
            throw new FileNotFoundException("要删除的文件或目录不存在", path);
        }
        return stagedPath;
    }

    /// <summary>逆序执行全部回滚动作，失败不中断并返回合并后的错误说明；无错误返回 null。</summary>
    public string Rollback()
    {
        StringBuilder errors = new();
        for (int i = rollbacks.Count - 1; i >= 0; i--)
        {
            try
            {
                rollbacks[i]();
            }
            catch (Exception ex)
            {
                if (errors.Length > 0)
                {
                    errors.Append("；");
                }
                errors.Append(ex.Message);
            }
        }
        rollbacks.Clear();
        commits.Clear();
        return errors.Length == 0 ? null : errors.ToString();
    }

    /// <summary>按登记顺序执行提交清理动作，失败不中断并返回合并后的警告说明；无警告返回 null。</summary>
    public string Commit()
    {
        StringBuilder errors = new();
        for (int i = 0; i < commits.Count; i++)
        {
            try
            {
                commits[i]();
            }
            catch (Exception ex)
            {
                if (errors.Length > 0)
                {
                    errors.Append("；");
                }
                errors.Append(ex.Message);
            }
        }
        commits.Clear();
        rollbacks.Clear();
        return errors.Length == 0 ? null : errors.ToString();
    }
}
