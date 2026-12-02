using System.IO;
using GitManager.Models;
using GitManager.Services;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    private string? _autoUploadWriteRoot;
    public bool IsRepositoryAutoUploading => _autoUploadWriteRoot is not null && IsCurrentRepository(_autoUploadWriteRoot);
    public bool CanWriteRepository => CanOperate && !IsRepositoryAutoUploading;

    private void NotifyAutoUploadActivity()
    {
        Notify(nameof(IsRepositoryAutoUploading));
        Notify(nameof(CanWriteRepository));
        Notify(nameof(CanResolveSelected));
        NotifyBusyFeedback();
    }

    private async Task WriteAutoUploadAsync(string root, IReadOnlyList<ChangedFile> files, bool hasRemote, CancellationToken token)
    {
        // 自动上传和合并共用写保护，不占用前台导航和其他仓库的操作。
        _autoUploadWriteRoot = root;
        NotifyAutoUploadActivity();
        try
        {
            if (IsCurrentRepository(root))
            {
                Status = "正在自动同步";
                await StopBackgroundFetchAsync();
            }
            bool upload = AutoUploadEnabledFor(root), merge = AutoMergeEnabledFor(root);
            bool hasChanges = files.Count > 0;
            if (_disposed || (!upload && !merge) || (hasChanges && !upload)
                || Settings.Value.IgnoredRepositories.Contains(root, StringComparer.OrdinalIgnoreCase)) return;
            string? result = await Task.Run(async () =>
            {
                if (hasChanges)
                {
                    var latest = await Git.ReadChangesAsync(root, token);
                    if (!latest.Select(file => file.Path).ToHashSet(StringComparer.Ordinal).SetEquals(files.Select(file => file.Path))) return null;
                    await Git.CommitAsync(root, latest, GitRepositoryService.DefaultCommitMessage(latest.Count));
                    AppLog.Write($"自动上传已提交 {latest.Count} 个文件：{root}");
                }
                string message = hasChanges ? $"已提交 {files.Count} 个文件" : "已推送";
                if (hasRemote)
                {
                    var outcome = await Git.SynchronizeAutomaticallyAsync(root, upload, merge, token);
                    if (outcome.HasConflicts)
                    {
                        AppLog.Write("自动合并遇到冲突，已暂停同步，请在改动中处理：" + root);
                        outcome = outcome with { Message = outcome.Message + "，自动同步已暂停" };
                    }
                    message = hasChanges ? message + "，" + outcome.Message : outcome.Message;
                }
                else message += "，未设置远程，仅保存到本地";
                return message;
            }, token);
            if (result is null) return;
            _autoUploadRetryAt.Remove(root);
            SetAutoUploadState(root, $"{DateTime.Now:MM-dd HH:mm} {result}");
            if (!_disposed && IsCurrentRepository(root) && !IsBusy)
                Status = $"{Path.GetFileName(root.TrimEnd('\\', '/'))} 自动同步：{result}";
        }
        finally
        {
            _autoUploadWriteRoot = null;
            NotifyAutoUploadActivity();
            if (!_disposed)
            {
                // 丢弃提交前开始的读取；完成时重新判断当前仓库，避免切换后串页或覆盖草稿。
                _workspaceReads.Remove(root);
                if (IsCurrentRepository(root))
                {
                    if (IsBusy) _refreshAfterOperation = true;
                    else StartWorkspaceRefresh(fetchAfter: false);
                }
                _ = RefreshRepositoryPushIndicatorsAsync();
            }
        }
    }
}
