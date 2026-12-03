using System.IO;
using System.Windows;
using GitManager.Services;
using GitManager.ViewModels;

namespace GitManager.Checks;

internal static partial class Program
{
    private static void RunAutoUploadChecks(bool mergeOnly = false)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string theme in new[] { "Dark", "Controls", "Workspace", "VersionTemplates" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/GitManager;component/Themes/{theme}.xaml", UriKind.Relative) });
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                if (mergeOnly) await RunAutoMergeChecksAsync();
                else { await RunAutoUploadChecksAsync(); await RunAutoUploadResponsivenessChecksAsync(); }
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        };
        app.Run();
        if (failure is not null) throw new InvalidOperationException("自动同步检查失败。", failure);
    }

    private static async Task RunAutoUploadChecksAsync()
    {
        string directory = CheckDirectories.Create("AutoUploadChecks");
        string local = Path.Combine(directory, "本地"), remote = Path.Combine(directory, "远程.git"), other = Path.Combine(directory, "另一台电脑");
        Directory.CreateDirectory(local);
        await Git.InitializeAsync(local);
        await Git.SaveIdentityAsync(local, "自动上传校验", "auto-upload-checks@example.invalid");
        await File.WriteAllTextAsync(Path.Combine(local, "文档.txt"), "初始内容\n");
        await CommitAllAsync(local, "初始版本");
        await Runner.RunAsync(null, ["init", "--bare", "--initial-branch=main", remote]);
        await Git.SaveRemoteAsync(local, remote);
        await Git.SynchronizeVersionsAsync(local, null, "push");

        var settings = new SettingsStore(Path.Combine(directory, "settings", "settings.json"));
        settings.Value.RepositoryDiscovery.Enabled = false;
        settings.Value.Repositories = [local];
        settings.Value.AutoMerge.DisabledRepositories = [local];
        settings.Value.AutoUpload.QuietSeconds = 3600;
        using var model = new MainViewModel(settings);
        await model.InitializeAsync(local);
        Check(model.IsAutoUploadEnabled && model.AutoUploadStatus == "", "仓库默认开启自动上传");
        model.IsAutoUploadEnabled = false;
        Check(new SettingsStore(settings.FilePath).Value.AutoUpload.DisabledRepositories.Single() == model.Root, "手动关闭自动上传后写入配置");
        model.IsAutoUploadEnabled = true;
        Check(new SettingsStore(settings.FilePath).Value.AutoUpload.DisabledRepositories.Count == 0, "重新开启自动上传后清除关闭记录");

        await File.WriteAllTextAsync(Path.Combine(local, "文档.txt"), "正在编辑的内容\n");
        await model.RunAutoUploadAsync();
        Check((await Git.ReadChangesAsync(local)).Count == 1, "文件仍在修改期内时不提交");

        settings.Value.AutoUpload.QuietSeconds = 0;
        await File.WriteAllTextAsync(Path.Combine(local, "新增.txt"), "自动上传的新文件\n");
        model.CommitMessage = "自动上传期间保留的草稿";
        await model.RunAutoUploadAsync();
        await WaitWorkspaceReadsAsync(model);
        var state = await Git.ReadVersionsAsync(local);
        Check((await Git.ReadChangesAsync(local)).Count == 0 && state.LocalHead!.Hash == state.RemoteHead?.Hash && state.Ahead == 0,
            "改动停止后自动提交全部文件并推送到远程");
        Check(model.AutoUploadStatus.Contains("已提交 2 个文件") && model.Changes.Count == 0, "当前仓库页面显示自动上传结果并刷新改动");
        Check(model.CommitMessage == "自动上传期间保留的草稿" && model.CanWriteRepository, "自动上传完成后保留草稿并恢复写操作");
        Console.WriteLine("自动上传状态：" + model.AutoUploadStatus);

        await model.RunAutoUploadAsync();
        Check((await Git.ReadVersionsAsync(local)).LocalHead!.Hash == state.LocalHead!.Hash, "没有新改动时不产生空提交");

        await Git.CloneAsync(remote, other);
        await Git.SaveIdentityAsync(other, "另一端校验", "other-checks@example.invalid");
        await File.WriteAllTextAsync(Path.Combine(other, "远程新增.txt"), "另一端的内容\n");
        await CommitAllAsync(other, "远程新增文件");
        await Git.SynchronizeVersionsAsync(other, null, "push");
        string remoteHead = (await Git.ReadVersionsAsync(other)).LocalHead!.Hash;
        await File.WriteAllTextAsync(Path.Combine(local, "本地新增.txt"), "本地的内容\n");
        await model.RunAutoUploadAsync();
        state = await Git.ReadVersionsAsync(local);
        Check((await Git.ReadChangesAsync(local)).Count == 0 && state.Diverged && state.RemoteHead?.Hash == remoteHead,
            "远程有新提交时只提交到本地，不覆盖远程");
        Check(model.AutoUploadStatus.Contains("未完成"), "推送失败时显示原因");
        Console.WriteLine("自动上传状态：" + model.AutoUploadStatus);

        model.IsAutoUploadEnabled = false;
        Check(new SettingsStore(settings.FilePath).Value.AutoUpload.DisabledRepositories.Single() == model.Root && model.AutoUploadStatus == "", "关闭自动上传后保存关闭记录");

        // 倒计时计算与格式检查
        var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
        var delayUncommitted = Services.Repositories.RepositoryAutoUpload.ComputeNextPushDelay(
            now, now.AddSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60),
            now.AddSeconds(-10), null, hasUncommittedChanges: true, autoCommitEnabled: true, autoPushEnabled: true, aheadCount: 0);
        Check(delayUncommitted == TimeSpan.FromSeconds(70), "未提交改动按静止时长与扫描间隔对齐计算倒计时：" + delayUncommitted);
        Check(Services.Repositories.RepositoryAutoUpload.FormatCountdown(delayUncommitted!.Value) == "自动 1分10秒", "倒计时中文格式正确");

        var delayAhead = Services.Repositories.RepositoryAutoUpload.ComputeNextPushDelay(
            now, now.AddSeconds(18), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60),
            null, null, hasUncommittedChanges: false, autoCommitEnabled: false, autoPushEnabled: true, aheadCount: 2);
        Check(delayAhead == TimeSpan.FromSeconds(18) && Services.Repositories.RepositoryAutoUpload.FormatCountdown(delayAhead.Value) == "自动 18秒",
            "仅待推送提交按最近扫描周期计算倒计时");

        var delayClean = Services.Repositories.RepositoryAutoUpload.ComputeNextPushDelay(
            now, now.AddSeconds(18), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60),
            null, null, hasUncommittedChanges: false, autoCommitEnabled: true, autoPushEnabled: true, aheadCount: 0);
        Check(delayClean is null, "工作区干净且无待推送提交时不显示倒计时");

        var delayPushOff = Services.Repositories.RepositoryAutoUpload.ComputeNextPushDelay(
            now, now.AddSeconds(18), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60),
            now.AddSeconds(-5), null, hasUncommittedChanges: true, autoCommitEnabled: true, autoPushEnabled: false, aheadCount: 1);
        Check(delayPushOff is null, "关闭自动推送时不显示倒计时");

        // 真实窗口下检查收窄后的提交按钮与提交并推送倒计时
        settings.Value.AutoUpload.QuietSeconds = 60;
        settings.Value.AutoUpload.CheckIntervalSeconds = 30;
        model.IsAutoCommitEnabled = true;
        model.IsAutoPushEnabled = true;
        await File.WriteAllTextAsync(Path.Combine(local, "倒计时检查.txt"), "countdown\n");
        await model.RefreshAsync();
        Check(model.HasNextAutoPushCountdown && model.NextAutoPushCountdown.StartsWith("自动 "), "改动存在时界面属性显示下次自动推送倒计时：" + model.NextAutoPushCountdown);

        var window = new GitManager.MainWindow(model)
        {
            ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000
        };
        window.Show();
        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var commitBtn = (System.Windows.Controls.Button)window.FindName("CommitButton");
        var pushBtn = (System.Windows.Controls.Button)window.FindName("CommitAndPushButton");
        var badge = (System.Windows.Controls.Border)window.FindName("AutoPushCountdownBadge");
        Check(commitBtn.ActualWidth < pushBtn.ActualWidth && commitBtn.ActualWidth <= 80 && badge.Visibility == Visibility.Visible,
            $"提交按钮已收窄({commitBtn.ActualWidth:F0}px)且提交并推送({pushBtn.ActualWidth:F0}px)显示倒计时徽标");
        SaveScreenshot(window, Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "commit-countdown-dark.png"));
        window.Close();
    }
}
