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
                else
                {
                    await RunCommitWorkflowChecksAsync();
                    await RunAutoUploadChecksAsync();
                    await RunAutoUploadResponsivenessChecksAsync();
                }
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
        Check((await Runner.RunAsync(local, ["log", "-1", "--format=%B"])).Output.Trim() == "更新 2 个文件",
            "自动上传使用一行提交说明");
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
    }

    private static async Task RunCommitWorkflowChecksAsync()
    {
        string directory = CheckDirectories.Create("CommitWorkflow");
        string local = Path.Combine(directory, "local"), remote = Path.Combine(directory, "remote.git");
        Directory.CreateDirectory(local);
        await Git.InitializeAsync(local);
        await Git.SaveIdentityAsync(local, "提交检查", ChecksCommitEmail);
        await File.WriteAllTextAsync(Path.Combine(local, "README.md"), "初始版本\n");
        await CommitAllAsync(local, "初始版本");
        await Runner.RunAsync(null, ["init", "--bare", "--initial-branch=main", remote]);
        await Runner.RunAsync(local, ["remote", "add", "servicecloud", remote]);
        await Runner.RunAsync(local, ["push", "-u", "servicecloud", "HEAD"]);
        await File.WriteAllTextAsync(Path.Combine(local, "准备上传.txt"), "提交并推送\n");
        await File.WriteAllTextAsync(Path.Combine(local, "暂不上传.txt"), "后续提交\n");

        var settings = new SettingsStore(Path.Combine(directory, "settings.json"));
        settings.Value.RepositoryDiscovery.Enabled = false;
        settings.Value.AutoUpload.DisabledRepositories = [local];
        settings.Value.AutoMerge.DisabledRepositories = [local];
        using var model = new MainViewModel(settings);
        await model.InitializeAsync(local);
        foreach (var file in model.Changes) file.Selected = file.Path == "准备上传.txt";
        model.CommitMessage = "调整服务云上传流程";
        await model.CommitAsync(pushAfter: true);
        Check((await Runner.RunAsync(remote, ["log", "-1", "--format=%B"])).Output.Trim() == "调整服务云上传流程",
            "提交并推送使用手动说明");
        Check((await Git.ReadChangesAsync(local)).Single().Path == "暂不上传.txt", "提交并推送只处理勾选的文件");

        model.Changes.Single().Selected = true;
        await model.CommitAsync();
        Check((await Runner.RunAsync(local, ["log", "-1", "--format=%B"])).Output.Trim() == "更新 1 个文件",
            "提交说明留空时按勾选数量填写一行说明");
    }
}
