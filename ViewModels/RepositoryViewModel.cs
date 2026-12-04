using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    private async Task OpenCoreAsync(string path)
    {
        CancelCommitSummary();
        CacheCurrentWorkspace();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        string root = await Git.OpenAsync(path);
        var bookmark = Repositories.FirstOrDefault(item => string.Equals(item.Path, root, StringComparison.OrdinalIgnoreCase));
        if (bookmark is null)
        {
            DependencyRepositoryPolicy.RememberManualAddition(Settings.Value, root);
            bookmark = new(root);
            ApplyRemoteHostLabel(bookmark);
            Repositories.Add(bookmark);
        }
        else bookmark.RefreshPath();
        await RefreshRepositoryNameAsync(bookmark);
        Repository = bookmark;
        Settings.Value.IgnoredRepositories.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
        CommitMessage = string.Empty;
        Settings.Value.LastRepository = root;
        SaveBookmarks();
        await RefreshCoreAsync();
        IsShowingReadme = true;
        SetWorkspaceLoadError("");
        SetWorkspaceLoading(false);
        _fetchAfterOperation = true;
        _ = PreloadRepositoriesAsync();
        AppLog.Write($"仓库本地加载完成：{bookmark.Name}，耗时 {timer.ElapsedMilliseconds} 毫秒");
    }

    private void SaveBookmarks()
    {
        Settings.Value.Repositories = Repositories.Select(item => item.Path).ToList();
        Settings.Save();
    }

    public Task CreateRepositoryAsync(string path) => ExecuteAsync("正在建立仓库", async () => await OpenCoreAsync(await Git.InitializeAsync(path)));
    public Task CloneRepositoryAsync(string url, string destination) => ExecuteAsync("正在克隆仓库", async () => await OpenCoreAsync(await Git.CloneAsync(url, destination)));
    private async Task RefreshCoreAsync()
    {
        bool sameRepository = string.Equals(_snapshotRoot, Root, StringComparison.OrdinalIgnoreCase);
        var content = await GetWorkspaceRead(Root, sameRepository ? CaptureWorkspaceSelection() : new()).Content;
        ApplyWorkspace(new(content, CommitMessage, sameRepository ? UncheckedChangePaths() : []));
        SetWorkspaceLoadError("");
        SetWorkspaceLoading(false);
        _refreshAfterOperation = false;
    }

    public Task RemoveRepositoryAsync(RepositoryBookmark bookmark) => RemoveRepositoryCopyAsync(bookmark, false);

    public Task SwitchBranchAsync(string branch, bool create = false, bool stashChanges = false) => ExecuteAsync("正在切换分支", async () =>
    {
        try { await Git.SwitchBranchAsync(Root, branch, create, stashChanges); }
        finally { await RefreshCoreAsync(); }
    });

    public Task SynchronizeAsync(string operation) => RunVersionSyncAsync(operation);

    public Task SaveRemoteAsync(string url) => ExecuteAsync("正在保存远程地址", async () =>
    {
        await Git.SaveRemoteAsync(Root, url, _versions?.RemoteName is { Length: > 0 } name ? name : "origin");
        if (Repository is { } bookmark) await RefreshRepositoryNameAsync(bookmark);
        await RefreshCoreAsync();
        await FetchRemoteCoreAsync(tolerateFailure: true);
        await RefreshVersionsCoreAsync();
        await LoadComparisonCoreAsync();
    });

    public Task SaveSettingsAsync(string gitPath, string theme, string name, string email) => ExecuteAsync("正在保存设置", async () =>
    {
        if (!System.IO.File.Exists(gitPath)) throw new InvalidOperationException("请选择有效的 git.exe。");
        await new GitManager.Services.GitRunner(() => gitPath).RunAsync(null, ["--version"]);
        Settings.Value.GitExecutablePath = gitPath;
        Settings.Value.Theme = theme;
        bool github = !HasRepository || await Git.UsesGitHubCommitIdentityAsync(Root, _versions?.RemoteName);
        if (!github && (email.EndsWith("@users.noreply.github.com", StringComparison.OrdinalIgnoreCase) || email.EndsWith("@github.com", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("请为非 GitHub 仓库填写公司或该服务账号的邮箱。");
        if (github) Settings.Value.GitHub.CommitEmail = email;
        Settings.Save();
        UserEmail = email;
        GitManager.Services.ThemeService.Apply(theme);
        if (HasRepository)
        {
            await Git.SaveIdentityAsync(Root, name, email);
            await RefreshCoreAsync();
        }
    });

    internal async Task<bool> SaveCurrentRepositoryIdentityAsync(string root, string? name, string? email, Action<string> reportError)
    {
        bool saved = false;
        await ExecuteAsync("正在更新本仓库提交身份", async () =>
        {
            if (!IsCurrentRepository(root))
                throw new InvalidOperationException("当前仓库已切换，请重新打开设置修改提交身份。");
            await Git.UpdateLocalCommitIdentityAsync(root, name, email);
            await RefreshCoreAsync();
            saved = true;
        }, reportError);
        return saved;
    }
}
