using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GitManager.Services;
using GitManager.ViewModels;

namespace GitManager.Checks;

internal static partial class Program
{
    private static async Task VerifyBusyFeedbackAsync(Window window, MainViewModel viewModel)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (viewModel.IsBusy && DateTimeOffset.UtcNow < deadline) await Task.Delay(30);
        var button = (Button)window.FindName("GenerateCommitMessageButton");
        var modalOverlay = (UIElement)window.FindName("StatusModalOverlay");
        var modalDock = (UIElement)window.FindName("StatusModalDock");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        Check(viewModel.IsIdle && button.IsEnabled && button.Opacity == 1, "空闲时按钮可用且不变灰");
        bool ran = false, shortEnabled = true, longEnabled = true, shortFeedback = true, longFeedback = false;
        bool modalShown = false, dockShown = false, modalRestored = false;
        double shortOpacity = 0, longOpacity = 1;
        await viewModel.ExecuteAsync("正在检查延迟忙碌外观", async () =>
        {
            ran = true;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            (shortEnabled, shortOpacity, shortFeedback) = (button.IsEnabled, button.Opacity, viewModel.IsBusyProgressVisible);
            await Task.Delay(500);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            (longEnabled, longOpacity, longFeedback) = (button.IsEnabled, button.Opacity, viewModel.IsBusyProgressVisible);
            modalShown = viewModel.IsStatusModalVisible && !viewModel.IsStatusDockVisible
                && modalOverlay.Visibility == Visibility.Visible && modalDock.Visibility == Visibility.Collapsed;

            viewModel.MinimizeStatusModal();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            dockShown = !viewModel.IsStatusModalVisible && viewModel.IsStatusDockVisible
                && modalOverlay.Visibility == Visibility.Collapsed && modalDock.Visibility == Visibility.Visible;

            viewModel.RestoreStatusModal();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            modalRestored = viewModel.IsStatusModalVisible && !viewModel.IsStatusDockVisible
                && modalOverlay.Visibility == Visibility.Visible && modalDock.Visibility == Visibility.Collapsed;

            viewModel.MinimizeStatusModal();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        });
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        Check(ran, "延迟忙碌外观检查的操作已实际执行");
        Check(!shortEnabled && shortOpacity == 1 && !shortFeedback, "短操作立即禁用输入但不闪灰");
        Check(!longEnabled && longOpacity < 0.5 && longFeedback, "操作超过延迟后显示禁用外观和进度");
        Check(modalShown, "耗时操作默认显示居中状态弹窗");
        Check(dockShown, "状态弹窗可最小化到程序底部状态条");
        Check(modalRestored, "底部状态条可重新展开为居中弹窗");
        Check(!viewModel.IsStatusModalMinimized && !viewModel.IsStatusModalVisible && !viewModel.IsStatusDockVisible
            && modalOverlay.Visibility == Visibility.Collapsed && modalDock.Visibility == Visibility.Collapsed,
            "操作结束后自动收起底部状态条并重置最小化状态");
        Check(button.IsEnabled && button.Opacity == 1 && !viewModel.IsBusyProgressVisible, "操作结束后立即恢复正常外观");
    }

    private static void RunStatusModalChecks()
    {
        string root = CheckDirectories.Create("StatusModalChecks");
        string repo = Path.Combine(root, "demo-repo");
        Directory.CreateDirectory(repo);
        Git.InitializeAsync(repo).GetAwaiter().GetResult();
        Git.SaveIdentityAsync(repo, "GitManager 校验", ChecksCommitEmail).GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(repo, "README.md"), "# Demo\n");
        CommitAllAsync(repo, "初始提交").GetAwaiter().GetResult();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string theme in new[] { "Dark", "Controls", "Workspace", "VersionTemplates" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/GitManager;component/Themes/{theme}.xaml", UriKind.Relative) });
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            var settings = new SettingsStore(Path.Combine(root, "settings.json"));
            settings.Value.RepositoryDiscovery.Enabled = false;
            settings.Value.Repositories = [repo];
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
                await viewModel.InitializeAsync(repo);
                await VerifyBusyFeedbackAsync(window, viewModel);
                // 再执行一次耗时操作，确认默认恢复为居中弹窗而非保持最小化。
                bool nextStartsExpanded = false;
                await viewModel.ExecuteAsync("正在生成提交说明", async () =>
                {
                    await Task.Delay(450);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
                    nextStartsExpanded = viewModel.IsStatusModalVisible && !viewModel.IsStatusDockVisible;
                });
                Check(nextStartsExpanded, "下一次耗时操作默认仍以居中弹窗展示");
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        };
        app.Run();
        if (failure is not null) throw new InvalidOperationException("状态弹窗最小化检查未通过。", failure);
        Console.WriteLine($"状态弹窗最小化检查通过，共 {_count} 项。");
    }
}
