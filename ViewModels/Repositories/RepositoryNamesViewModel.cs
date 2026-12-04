using System.IO;
using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    private bool _repositorySidebarCacheDirty;

    private async Task RefreshRepositoryNameAsync(RepositoryBookmark bookmark)
    {
        await ReadRepositorySidebarAsync(bookmark);
        SaveRepositorySidebarCache();
    }

    private async Task ReadRepositorySidebarAsync(RepositoryBookmark bookmark)
    {
        string path = bookmark.Path;
        if (RepositoryPaths.IsMissingLocalDirectory(path)) return;
        int version = ++bookmark.SidebarRefreshVersion;
        try
        {
            var cloud = Settings.Value.ServiceCloud;
            var (address, group) = await RepositoryRemoteGroup.ReadAsync(Git, path, cloud.BaseUrl, cloud.GitBaseUrl);
            bool isThreeInOne = await Task.Run(() => RepositoryMultiPlatform.DetectThreeInOne(path));
            if (_disposed || version != bookmark.SidebarRefreshVersion || path != bookmark.Path || !Repositories.Contains(bookmark)) return;

            var metadata = new RepositorySidebarMetadata(RepositoryDisplayName.FromRemote(address), group, isThreeInOne);
            bookmark.UpdateRepositoryIdentity(address, metadata.DisplayName);
            bookmark.UpdateRemoteGroup(group);
            bookmark.UpdateDetectedThreeInOne(isThreeInOne);
            var cache = Settings.Value.RepositorySidebarCache;
            if (cache.TryGetValue(path, out var cached) && cached == metadata) return;
            cache[path] = metadata;
            _repositorySidebarCacheDirty = true;
        }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
        { AppLog.Write("读取仓库分组失败：" + path, ex); }
    }

    private async Task RefreshRepositoryNamesAsync(IReadOnlyCollection<RepositoryBookmark> bookmarks)
    {
        bool changed = false;
        foreach (var bookmark in bookmarks) changed |= bookmark.RefreshPath();
        if (changed)
        {
            if (Settings.Value.LastRepository is { } last) Settings.Value.LastRepository = RepositoryPaths.Actual(last);
            SaveBookmarks();
        }
        // 本机仓库的结果先写入，远端离线时也能在下次启动使用。
        await Task.WhenAll(bookmarks.GroupBy(bookmark => bookmark.IsRemote).Select(async group =>
        {
            await Task.WhenAll(group.Select(ReadRepositorySidebarAsync));
            SaveRepositorySidebarCache();
        }));
    }

    private void SaveRepositorySidebarCache()
    {
        if (_disposed || !_repositorySidebarCacheDirty) return;
        try
        {
            Settings.Save();
            _repositorySidebarCacheDirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { AppLog.Write("保存仓库分组缓存失败", ex); }
    }
}
