using System.IO;
using System.Windows;
using System.Windows.Threading;
using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories;
using GitManager.ViewModels;

namespace GitManager.Checks;

internal static partial class Program
{
    private static void RunMissingRepositoryChecks()
    {
        string root = CheckDirectories.Create("MissingRepositoryChecks");
        string validRepo = Path.Combine(root, "valid-repo");
        string deletedAtStartup = Path.Combine(root, "deleted-at-startup");
        string brokenRepo = Path.Combine(root, "broken-repo");
        string vanishedRepo = Path.Combine(root, "vanished-repo");
        string discoveryDeletedRepo = Path.Combine(root, "discovery-deleted");

        Directory.CreateDirectory(validRepo);
        Git.InitializeAsync(validRepo).GetAwaiter().GetResult();
        Git.SaveIdentityAsync(validRepo, "GitManager 校验", ChecksCommitEmail).GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(validRepo, "README.md"), "# Valid\n");
        CommitAllAsync(validRepo, "初始提交").GetAwaiter().GetResult();

        Directory.CreateDirectory(brokenRepo);
        File.WriteAllText(Path.Combine(brokenRepo, ".git"), "corrupted-git-file\n");

        Directory.CreateDirectory(vanishedRepo);
        Git.InitializeAsync(vanishedRepo).GetAwaiter().GetResult();

        Directory.CreateDirectory(discoveryDeletedRepo);
        Git.InitializeAsync(discoveryDeletedRepo).GetAwaiter().GetResult();

        Check(!RepositoryPaths.IsMissingLocalDirectory(validRepo), "存在的本地目录不判为缺失");
        Check(RepositoryPaths.IsMissingLocalDirectory(deletedAtStartup), "已挂载本机磁盘上不存在的目录判为缺失");
        Check(!RepositoryPaths.IsMissingLocalDirectory(Services.Remote.RemoteRepositoryPath.Format("macmini", "/Users/demo/repo")), "远端仓库路径不会误判为本地缺失");
        Check(!RepositoryPaths.IsMissingLocalDirectory(@"\\nonexistent-host\share\repo"), "网络共享路径不会误判为本地缺失");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string theme in new[] { "Light", "Controls", "Workspace", "VersionTemplates" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/GitManager;component/Themes/{theme}.xaml", UriKind.Relative) });
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            var settings = new SettingsStore(Path.Combine(root, "settings.json"));
            settings.Value.RepositoryDiscovery.Enabled = false;
            settings.Value.Repositories = [deletedAtStartup, validRepo];
            settings.Value.LastRepository = deletedAtStartup;
            settings.Save();

            using var viewModel = new MainViewModel(settings);
            var window = new MainWindow(viewModel)
            {
                ShowInTaskbar = false,
                ShowActivated = false,
                Left = -30000,
                Top = -30000,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            window.Show();
            try
            {
                // 1. 启动时自动清理已删除的本地仓库，并回退打开有效仓库。
                await viewModel.InitializeAsync(null);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(viewModel.Repositories.Count == 1 && string.Equals(viewModel.Repositories[0].Path, validRepo, StringComparison.OrdinalIgnoreCase),
                    "启动时自动清理不存在的本地仓库记录");
                var persisted = new SettingsStore(settings.FilePath).Value;
                Check(!persisted.Repositories.Contains(deletedAtStartup, StringComparer.OrdinalIgnoreCase)
                    && !persisted.IgnoredRepositories.Contains(deletedAtStartup, StringComparer.OrdinalIgnoreCase)
                    && string.Equals(persisted.LastRepository, validRepo, StringComparison.OrdinalIgnoreCase),
                    "自动清理同步更新配置且不写入忽略列表");
                Check(string.Equals(viewModel.Repository?.Path, validRepo, StringComparison.OrdinalIgnoreCase)
                    && !viewModel.IsWorkspaceLoading && !viewModel.HasWorkspaceLoadError && viewModel.CanOperate,
                    "失效的 LastRepository 自动回退到可用仓库且不卡在加载态");

                // 2. 损坏的仓库（目录存在但 Git 无效）：退出“正在读取仓库”并显示错误卡片，修复后重试可恢复。
                var brokenBookmark = new RepositoryBookmark(brokenRepo);
                viewModel.Repositories.Add(brokenBookmark);
                await viewModel.OpenRepositoryAsync(brokenRepo);
                await WaitForWorkspaceRefreshAsync(viewModel, "读取损坏仓库");
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var errorOverlay = (UIElement)window.FindName("WorkspaceLoadErrorOverlay");
                Check(!viewModel.IsWorkspaceLoading && viewModel.HasWorkspaceLoadError && viewModel.WorkspaceLoadError.Length > 0
                    && !viewModel.CanOperate && errorOverlay.Visibility == Visibility.Visible,
                    "读取失败时退出加载遮罩并显示错误提示卡片");

                File.Delete(Path.Combine(brokenRepo, ".git"));
                await Git.InitializeAsync(brokenRepo);
                await viewModel.RetryLoadWorkspaceAsync();
                await WaitForWorkspaceRefreshAsync(viewModel, "修复后重试读取仓库");
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(!viewModel.IsWorkspaceLoading && !viewModel.HasWorkspaceLoadError && viewModel.CanOperate
                    && errorOverlay.Visibility == Visibility.Collapsed,
                    "仓库恢复正常后点击重试可成功加载");

                // 3. 运行期间外部删除目录：切换后立即展示“仓库目录不存在”错误，点击移除记录可清理并切回可用仓库。
                var vanishedBookmark = new RepositoryBookmark(vanishedRepo);
                viewModel.Repositories.Add(vanishedBookmark);
                Directory.Delete(vanishedRepo, recursive: true);
                await viewModel.OpenRepositoryAsync(vanishedRepo);
                await WaitForWorkspaceRefreshAsync(viewModel, "读取外部已删除仓库");
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(!viewModel.IsWorkspaceLoading && viewModel.HasWorkspaceLoadError
                    && viewModel.WorkspaceLoadError.Contains("仓库目录不存在", StringComparison.Ordinal)
                    && errorOverlay.Visibility == Visibility.Visible,
                    "外部删除目录后打开不再卡死在“正在读取仓库”，直接提示目录不存在");
                await viewModel.RemoveRepositoryAsync(vanishedBookmark);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(viewModel.Repositories.All(item => !string.Equals(item.Path, vanishedRepo, StringComparison.OrdinalIgnoreCase))
                    && !viewModel.IsWorkspaceLoading && !viewModel.HasWorkspaceLoadError && viewModel.HasRepository,
                    "从失败态移除记录后清理状态并切回可用仓库");

                // 4. 后台扫描时自动清理运行期间外部删除的当前仓库，并自动切到剩余可用仓库。
                var discoveryBookmark = new RepositoryBookmark(discoveryDeletedRepo);
                viewModel.Repositories.Add(discoveryBookmark);
                await viewModel.OpenRepositoryAsync(discoveryDeletedRepo);
                await WaitForWorkspaceRefreshAsync(viewModel, "打开待删除仓库");
                Directory.Delete(discoveryDeletedRepo, recursive: true);
                settings.Value.RepositoryDiscovery.Enabled = true;
                settings.Value.RepositoryDiscovery.Roots = [root];
                await viewModel.DiscoverRepositoriesAsync();
                await WaitForWorkspaceRefreshAsync(viewModel, "后台扫描清理失效仓库");
                Check(viewModel.Repositories.All(item => !string.Equals(item.Path, discoveryDeletedRepo, StringComparison.OrdinalIgnoreCase))
                    && viewModel.HasRepository && !viewModel.HasWorkspaceLoadError && !viewModel.IsWorkspaceLoading,
                    "后台扫描自动清理已删除的当前仓库并回退到可用仓库");
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        };
        app.Run();
        if (failure is not null) throw new InvalidOperationException("失效仓库与加载失败状态检查未通过。", failure);
        Console.WriteLine($"失效仓库与加载失败状态检查通过，共 {_count} 项。");
    }

    private static async Task WaitForWorkspaceRefreshAsync(MainViewModel viewModel, string label, int seconds = 15)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(seconds);
        while ((viewModel.IsWorkspaceRefreshing || viewModel.IsBusy) && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(20);
        if (viewModel.IsWorkspaceRefreshing || viewModel.IsBusy)
            throw new TimeoutException($"{label}：等待 {seconds} 秒后刷新仍未结束。");
    }
}
