using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories.Copies;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    public async Task<bool> RemoveRepositoryCopyAsync(RepositoryBookmark bookmark, bool deleteLocal,
        Func<IReadOnlyList<DirectoryLockHolder>, bool>? confirmRelease = null, GitHubRepositoryDeletionTarget? remoteTarget = null)
    {
        if (_autoUploadWriteRoot is not null && (remoteTarget is not null || string.Equals(_autoUploadWriteRoot, bookmark.Path, StringComparison.OrdinalIgnoreCase)))
        {
            Status = "正在自动同步，请完成后再删除";
            return false;
        }
        bool removed = false;
        string? result = null;
        string message = remoteTarget is not null ? "正在删除本地和远程仓库" : deleteLocal ? "正在删除本地仓库" : "正在移除仓库记录";
        await ExecuteAsync(message, async () =>
        {
            if (!Repositories.Contains(bookmark)) return;
            // 等预读退出，避免删除时仍有本程序打开的 Git 进程或索引文件。
            if (_workspaceWarmupTask is { } warmup) await warmup;
            var previousRepositories = Settings.Value.Repositories;
            var previousIgnored = Settings.Value.IgnoredRepositories;
            var previousManualDependencies = Settings.Value.ManuallyAddedDependencyRepositories;
            string? previousLast = Settings.Value.LastRepository;
            var remaining = Repositories.Where(item => item != bookmark).ToArray();
            Settings.Value.Repositories = remaining.Select(item => item.Path).ToList();
            Settings.Value.IgnoredRepositories = previousIgnored.Append(bookmark.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Settings.Value.ManuallyAddedDependencyRepositories = previousManualDependencies
                .Where(path => !string.Equals(path, bookmark.Path, StringComparison.OrdinalIgnoreCase)).ToList();
            if (Repository == bookmark) Settings.Value.LastRepository = remaining.FirstOrDefault()?.Path;
            try { Settings.Save(); }
            catch
            {
                Settings.Value.Repositories = previousRepositories;
                Settings.Value.IgnoredRepositories = previousIgnored;
                Settings.Value.ManuallyAddedDependencyRepositories = previousManualDependencies;
                Settings.Value.LastRepository = previousLast;
                throw;
            }
            bool remoteDeleted = false;
            async Task DeleteRemoteAsync()
            {
                await Git.DeleteGitHubRepositoryAsync(bookmark.Path, remoteTarget!, _lifetimeCancellation.Token);
                remoteDeleted = true;
                // 在回收本地目录前记住远程删除结果，阻止其他副本自动重建该仓库。
                Settings.Save();
            }
            try
            {
                if (deleteLocal) result = await new RepositoryLocalDeletion(Git).RecycleAsync(bookmark,
                    remaining.Select(item => item.Path).ToArray(), confirmRelease, remoteTarget is null ? null : DeleteRemoteAsync);
            }
            catch (Exception ex)
            {
                Settings.Value.Repositories = previousRepositories;
                Settings.Value.IgnoredRepositories = previousIgnored;
                Settings.Value.ManuallyAddedDependencyRepositories = previousManualDependencies;
                Settings.Value.LastRepository = previousLast;
                try { Settings.Save(); }
                catch (Exception saveError)
                {
                    AppLog.Write("恢复仓库记录失败", saveError);
                    string prefix = remoteDeleted ? $"GitHub 仓库 {remoteTarget!.Address.FullName} 已删除。" : "";
                    throw new InvalidOperationException(prefix + $"本地删除未完成，无法保存恢复的仓库记录：{saveError.Message}", ex);
                }
                if (remoteDeleted)
                    throw new InvalidOperationException($"GitHub 仓库 {remoteTarget!.Address.FullName} 已删除。本地删除未完成：{ex.Message}", ex);
                throw;
            }
            _workspaceCache.Remove(bookmark.Path);
            _workspaceReads.Remove(bookmark.Path);
            if (Repository == bookmark)
            {
                CancelCommitSummary();
                Repository = null;
                ClearWorkspace();
                SetWorkspaceLoading(false);
                SetWorkspaceLoadError("");
                _fetchAfterOperation = _refreshAfterOperation = false;
            }
            Repositories.Remove(bookmark);
            removed = true;
            AppLog.Write((deleteLocal ? "已删除本地仓库并移除记录：" : "已移除仓库记录：") + bookmark.Path);
            if (!HasRepository && remaining.FirstOrDefault() is { } next) await OpenCoreAsync(next.Path);
            if (result is not null) Status = remoteDeleted ? result + "，已删除 GitHub 仓库 " + remoteTarget!.Address.FullName : result;
        });
        return removed;
    }
}
