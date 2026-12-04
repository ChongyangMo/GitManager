using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories;
using GitManager.ViewModels;
using GitManager.Views.Repositories;

namespace GitManager.Checks;

internal static partial class Program
{
    private static void RunRemoteGroupChecks()
    {
        Check(RepositoryRemoteGroup.FromRemote("", "", "") == RepositoryRemoteGroup.LocalOnly, "没有远程归入仅本地");
        Check(RepositoryRemoteGroup.FromRemote("git@github.com:a/b.git", "", "") == RepositoryRemoteGroup.GitHub, "SSH 形式的 GitHub 地址归入 GitHub");
        Check(RepositoryRemoteGroup.FromRemote("https://SDServer.example.com/git/a/b.git", "", "https://sdserver.example.com/") == RepositoryRemoteGroup.ServiceCloud, "与服务云地址同主机的归入服务云");
        Check(RepositoryRemoteGroup.FromRemote("ssh://git@10.18.32.67/team/p.git", "", "") == "10.18.32.67", "其他主机按主机名分组");
        Check(RepositoryRemoteGroup.FromRemote(@"C:\repos\shared.git", "", "") == RepositoryRemoteGroup.LocalPath
            && RepositoryRemoteGroup.FromRemote("file:///C:/repos/shared.git", "", "") == RepositoryRemoteGroup.LocalPath, "本地路径远程归入本地路径");
        Check(RepositoryTargetIdentity.FromRemote("https://github.com/example/maico.git")
            == RepositoryTargetIdentity.FromRemote("git@github.com:example/maico.git"), "同一 GitHub 仓库的不同地址格式使用同一目标");
        Check(RepositoryTargetIdentity.FromRemote(@"C:\repos\maico")
            == RepositoryTargetIdentity.FromRemote("file:///C:/repos/maico"), "本地目标地址格式使用同一目标");
        Check(RepositoryTargetIdentity.FromRemote("") != RepositoryTargetIdentity.FromRemote("https://github.com/example/maico.git"), "本地仓库与 GitHub 仓库使用不同目标");
        Check(RemoteWebAddress.FromRemote("https://github.com/ChongyangMo/TouchScreen.git") == "https://github.com/ChongyangMo/TouchScreen"
            && RemoteWebAddress.FromRemote("git@github.com:a/b.git") == "https://github.com/a/b"
            && RemoteWebAddress.FromRemote("ssh://git@10.18.32.67:2222/team/p.git") == "https://10.18.32.67/team/p"
            && RemoteWebAddress.FromRemote("https://user:token@sdserver.example.com/git/team/se.git") == "https://sdserver.example.com/git/team/se"
            && RemoteWebAddress.FromRemote(@"C:\repos\shared.git") is null && RemoteWebAddress.FromRemote("file:///C:/repos/shared.git") is null
            && RemoteWebAddress.FromRemote("") is null, "远程地址换成可点击的网页地址，本地路径不可点击");
        Check(string.Join(",", RepositorySystemName.Prefixes("YingChuiNAS")) == "ying,yingchui,yingchuinas"
            && string.Join(",", RepositorySystemName.Prefixes("yingchui-ios")) == "yingchui,yingchuiios"
            && string.Join(",", RepositorySystemName.Prefixes("SDServiceCloud")) == "sd,sdservice,sdservicecloud", "按词边界截出名称开头");
        int[] systemOrder = RepositorySystemName.ListOrder([("YingChuiNAS", "GitHub"), ("GitManager", "GitHub"), ("SE", "服务云"), ("DeviceStudio", "GitHub"),
            ("yingchui-ios", "GitHub"), ("se-core", "GitHub"), ("DeviceHardware", "GitHub"), ("MacStream", "GitHub"), ("Maico", "GitHub")]);
        string[] systemNames = ["YingChuiNAS", "GitManager", "SE", "DeviceStudio", "yingchui-ios", "se-core", "DeviceHardware", "MacStream", "Maico"];
        Check(string.Join(",", systemNames.Zip(systemOrder).Where(item => item.First != "SE").OrderBy(item => item.Second).Select(item => item.First))
            == "YingChuiNAS,yingchui-ios,GitManager,DeviceStudio,DeviceHardware,se-core,MacStream,Maico", "同一分组内同一套系统的仓库相邻，其余保持原有顺序");

        string root = CheckDirectories.Create("RemoteGroupChecks");
        string Repo(string name, params string[][] commands)
        {
            string path = Path.Combine(root, name);
            Directory.CreateDirectory(path);
            Runner.RunAsync(path, ["init", "-q"]).GetAwaiter().GetResult();
            foreach (var command in commands) Runner.RunAsync(path, command).GetAwaiter().GetResult();
            return path;
        }
        string local = Repo("local-a");
        string githubB = Repo("github-b", ["remote", "add", "origin", "https://github.com/example/github-b.git"]);
        string gitlab = Repo("gitlab-d", ["remote", "add", "origin", "git@gitlab.example.com:team/gitlab-d.git"]);
        string cloud = Repo("cloud-c", ["remote", "add", "origin", "https://sdserver.example.com/git/team/cloud-c.git"],
            ["config", "gitmanager.serviceCloudUrl", "https://sdserver.example.com/git/team/cloud-c.git"]);
        string githubE = Repo("github-e", ["remote", "add", "origin", "https://github.com/example/github-e.git"]);
        string upstream = Repo("upstream-f", ["remote", "add", "upstream", "https://github.com/example/upstream-f.git"]);
        string nas = Repo("yc-nas", ["remote", "add", "origin", "https://github.com/example/YingChuiNAS.git"]);
        string ios = Repo("yc-ios", ["remote", "add", "origin", "https://github.com/example/yingchui-ios.git"]);
        string quickTransfer = Repo("QuickTransfer", ["remote", "add", "origin", "https://github.com/example/QuickTransfer.git"]);
        Directory.CreateDirectory(Path.Combine(quickTransfer, "windows"));
        Directory.CreateDirectory(Path.Combine(quickTransfer, "apple", "Mac"));
        Directory.CreateDirectory(Path.Combine(quickTransfer, "apple", "iOS"));
        string interconnect = Repo("YingChuiInterconnect", ["remote", "add", "origin", "https://github.com/example/YingChuiInterconnect.git"]);
        Directory.CreateDirectory(Path.Combine(interconnect, "Windows"));
        Directory.CreateDirectory(Path.Combine(interconnect, "Mac"));
        Directory.CreateDirectory(Path.Combine(interconnect, "iPad"));
        Directory.CreateDirectory(Path.Combine(githubB, "windows"));
        Directory.CreateDirectory(Path.Combine(githubB, "mac"));
        Check(RepositoryMultiPlatform.DetectThreeInOne(quickTransfer) && RepositoryMultiPlatform.DetectThreeInOne(interconnect)
            && !RepositoryMultiPlatform.DetectThreeInOne(githubB) && !RepositoryMultiPlatform.DetectThreeInOne(local),
            "三合一检测准确识别 Windows+Mac+iOS/iPad 仓库且不误判双端仓库");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string theme in new[] { "Light", "Controls", "Workspace", "VersionTemplates" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/GitManager;component/Themes/{theme}.xaml", UriKind.Relative) });
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            var settings = new SettingsStore(Path.Combine(CheckDirectories.Create("Checks"), "settings.json"));
            settings.Value.RepositoryDiscovery.Enabled = false;
            settings.Value.Repositories = [githubB, local, nas, gitlab, cloud, githubE, upstream, ios];
            using var viewModel = new MainViewModel(settings);
            var window = new MainWindow(viewModel) { ShowInTaskbar = false, ShowActivated = false, Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            try
            {
                await CheckStartupRepositoryNamesAsync(Repo(
                    Path.Combine("A1", ".sdk"), ["remote", "add", "origin", "https://github.com/openwch/ch32v003.git"]),
                    Repo(Path.Combine("2835", ".sdk"), ["remote", "add", "origin", "https://github.com/openwch/ch570.git"]),
                    Repo(Path.Combine("A1", "本地仓库")), Repo(Path.Combine("2835", "本地仓库")));
                await viewModel.InitializeAsync(local);
                await viewModel.DiscoverRepositoriesAsync(showStatus: false);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var view = (ListCollectionView)CollectionViewSource.GetDefaultView(viewModel.Repositories);
                string actual = string.Join(" | ", view.Groups.Cast<CollectionViewGroup>().Select(group =>
                    group.Name + "：" + string.Join("、", group.Items.Cast<RepositoryBookmark>().Select(item => Path.GetFileName(item.Path)))));
                Check(actual == "服务云：cloud-c | GitHub：github-b、github-e、yc-nas、yc-ios、upstream-f | gitlab.example.com：gitlab-d | 仅本地：local-a",
                    "导航栏按远程服务分组，组内同一套系统相邻，其余保持原有顺序：" + actual);
                var localBookmark = viewModel.Repositories.Single(item => item.Path == local);
                var githubBookmark = viewModel.Repositories.Single(item => item.Path == githubB);
                localBookmark.UpdateDisplayName("Maico");
                githubBookmark.UpdateDisplayName("Maico");
                Check(!localBookmark.HasNameConflict && !githubBookmark.HasNameConflict
                    && viewModel.GetSameNameRepositories(localBookmark).Count == 1,
                    "不同目标仓库即使同名也不显示同名提醒");
                localBookmark.UpdateDisplayName(null);
                githubBookmark.UpdateDisplayName(null);
                var list = (ListBox)window.FindName("RepositoryList");
                Check(list.SelectedItem is RepositoryBookmark selected && selected.Path == viewModel.Repository?.Path && viewModel.Repository?.Path == local,
                    "移入分组后仍选中当前仓库");
                await CheckCachedSidebarAsync(settings.FilePath, githubB, cloud, gitlab);
                await CheckRepositoryDeletionChoiceAsync(window, githubB, local, gitlab);
                await CheckRemoteAddressRemovalAsync();
                await CheckRepositoryFoldersAsync(window, viewModel, view, ios, nas, quickTransfer, interconnect, local);
                SaveScreenshot(window, Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "sidebar-remote-groups.png"));
                await viewModel.SetThemeAsync("Dark");
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                SaveScreenshot(window, Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "sidebar-remote-groups.dark.png"));
                await viewModel.SetThemeAsync("Light");
                var current = viewModel.Repository!;
                File.WriteAllText(Path.Combine(current.Path, "源码.txt"), "未提交");
                Check(await viewModel.RemoveRepositoryCopyAsync(current, true) && !Directory.Exists(local)
                    && viewModel.Repositories.All(item => item.Path != local) && !settings.Value.Repositories.Contains(local)
                    && viewModel.Repository is { } next && next.Path != local,
                    "删除当前仓库会把目录移到回收站、移出列表并打开下一个仓库");
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        };
        app.Run();
        if (failure is not null) throw new InvalidOperationException("导航栏分组检查失败。", failure);
    }

    private static async Task CheckRepositoryFoldersAsync(MainWindow window, MainViewModel model, ListCollectionView view, string ios, string nas, string quickTransfer, string interconnect, string restoreRepository)
    {
        var folder = model.CreateRepositoryFolder("YingChui");
        CollectionViewGroup FolderGroup() => view.Groups.Cast<CollectionViewGroup>().Single(group => group.Name == folder);
        static GroupItem? FindGroup(DependencyObject parent, CollectionViewGroup group)
        {
            if (parent is GroupItem { DataContext: CollectionViewGroup data } item && data == group) return item;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                if (FindGroup(VisualTreeHelper.GetChild(parent, i), group) is { } child) return child;
            return null;
        }
        Visibility? FolderContents(CollectionViewGroup? group = null)
        {
            window.UpdateLayout();
            var item = FindGroup(window, group ?? FolderGroup());
            return item is null ? null : (item.Template.FindName("FolderContents", item) as ItemsPresenter)?.Visibility;
        }
        Check(FolderGroup().ItemCount == 0 && model.ValidateRepositoryFolderName("yingchui") is not null, "空文件夹可见，避免建立同名文件夹");
        await model.OpenRepositoryAsync(quickTransfer);
        await model.OpenRepositoryAsync(interconnect);
        await model.DiscoverRepositoriesAsync(showStatus: false);
        var quickBookmark = model.Repositories.Single(item => item.Path == quickTransfer);
        var interconnectBookmark = model.Repositories.Single(item => item.Path == interconnect);
        var iosBookmark = model.Repositories.Single(item => item.Path == ios);
        var nasBookmark = model.Repositories.Single(item => item.Path == nas);
        Check(quickBookmark.IsThreeInOne && interconnectBookmark.IsThreeInOne && !iosBookmark.IsThreeInOne, "三合一仓库在侧栏自动带三合一标记");
        model.MoveRepositoryToFolder(iosBookmark, folder);
        model.MoveRepositoryToFolder(nasBookmark, folder);
        model.MoveRepositoryToFolder(interconnectBookmark, folder);
        model.SetRepositoryDirectoryName(iosBookmark, true);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        SaveScreenshot(window, Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "sidebar-folders-triplatform.png"));
        await model.SetThemeAsync("Dark");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        SaveScreenshot(window, Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "sidebar-folders-triplatform.dark.png"));
        await model.SetThemeAsync("Light");

        model.SetRepositoryFolderExpanded(folder, false);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(FolderGroup().Items.Cast<RepositoryBookmark>().ToHashSet().SetEquals([iosBookmark, nasBookmark, interconnectBookmark]), "移动仓库后分别归入同一个文件夹");
        Check(FolderContents() == Visibility.Collapsed, "折叠时侧栏隐藏文件夹中的仓库条目");
        Check(iosBookmark.Name == Path.GetFileName(ios), "显示名采用本地目录");
        model.SetRepositoryThreeInOne(iosBookmark, true);
        Check(iosBookmark.IsThreeInOne, "支持手动标记三合一仓库");
        model.SetRepositoryThreeInOne(iosBookmark, false);
        Check(!iosBookmark.IsThreeInOne, "支持取消手动标记并还原自动状态");
        var reopened = new SettingsStore(model.Settings.FilePath).Value;
        Check(reopened.RepositoryFolders.Single() is { IsExpanded: false } saved && saved.Repositories.ToHashSet().SetEquals([ios, nas, interconnect])
            && reopened.RepositoryDirectoryNames.Contains(ios) && reopened.RepositorySidebarCache[quickTransfer].IsThreeInOne, "文件夹成员、展开状态、目录名选项和三合一缓存保存到配置");

        model.RepositorySearchText = "三合一";
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(view.Cast<RepositoryBookmark>().ToHashSet().SetEquals([quickBookmark, interconnectBookmark]) && FolderContents() == Visibility.Visible, "搜索三合一可匹配文件夹内外的三合一仓库");
        model.RepositorySearchText = folder.Name;
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(FolderGroup().ItemCount == 3 && view.Count == 3 && FolderContents() == Visibility.Visible, "搜索时显示折叠文件夹中的匹配仓库");
        model.RepositorySearchText = "";

        void ClickRepositoryMenuItem(RepositoryBookmark bookmark, string header)
        {
            window.UpdateLayout();
            var list = (ListBox)window.FindName("RepositoryList");
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(bookmark);
            typeof(MainWindow).GetMethod("RepositoryContextMenuOpening", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(window, [row, null]);
            row.ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, header))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        ClickRepositoryMenuItem(quickBookmark, "归档");
        model.SetRepositoryArchived(iosBookmark, true);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var archive = view.Groups.Cast<CollectionViewGroup>().Last();
        Check(archive.Name is RepositorySidebarFolder { Name: "归档", IsExpanded: false }
            && archive.Items.OfType<RepositoryBookmark>().ToHashSet().SetEquals([quickBookmark, iosBookmark])
            && FolderContents(archive) == Visibility.Collapsed && FolderGroup().ItemCount == 2, "归档仓库收进侧栏最底部的折叠文件夹");
        using (var restarted = new MainViewModel(new SettingsStore(model.Settings.FilePath)))
            Check(restarted.Repositories.Single(item => item.Path == ios).SidebarFolder is { Name: "归档", IsExpanded: false },
                "重开后保留归档状态，归档文件夹默认折叠");
        model.SetRepositoryFolderExpanded((RepositorySidebarFolder)archive.Name, true);
        ClickRepositoryMenuItem(quickBookmark, "取消归档");
        model.SetRepositoryArchived(iosBookmark, false);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(iosBookmark.SidebarFolder == folder && quickBookmark.SidebarFolder is null
            && model.Settings.Value.ArchivedRepositories.Count == 0 && Directory.Exists(quickTransfer), "取消归档后返回原分组，仓库目录保留");

        model.RenameRepositoryFolder(folder, "鹰锤");
        model.RemoveRepositoryFolder(folder);
        await model.RemoveRepositoryCopyAsync(quickBookmark, false);
        await model.RemoveRepositoryCopyAsync(interconnectBookmark, false);
        await model.OpenRepositoryAsync(restoreRepository);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(iosBookmark.SidebarFolder is null && nasBookmark.SidebarFolder is null
            && Directory.Exists(ios) && Directory.Exists(nas), "移除侧栏文件夹保留仓库并返回原分组");
    }

    private static async Task CheckRemoteAddressRemovalAsync()
    {
        string root = CheckDirectories.Create("RemoteAddressRemoval");
        string repo = Path.Combine(root, "本地");
        string origin = Path.Combine(root, "上游.git"), secondary = Path.Combine(root, "副本.git");
        Directory.CreateDirectory(repo);
        await Git.InitializeAsync(repo);
        await Git.SaveIdentityAsync(repo, "地址移除检查", ChecksCommitEmail);
        string file = Path.Combine(repo, "源码.txt");
        await File.WriteAllTextAsync(file, "初始版本");
        await CommitAllAsync(repo, "初始版本");
        foreach (string path in new[] { origin, secondary })
            await Runner.RunAsync(repo, ["init", "--bare", "--initial-branch=main", path]);
        await Git.SaveRemoteAsync(repo, origin);
        await Git.SaveRemoteAsync(repo, secondary, "github");
        await Runner.RunAsync(repo, ["push", "-u", "origin", "main"]);
        await Runner.RunAsync(repo, ["push", "github", "main"]);
        await Runner.RunAsync(repo, ["remote", "set-url", "--add", "github", origin]);
        await Runner.RunAsync(repo, ["config", "gitmanager.serviceCloudUrl", origin]);

        var settings = new SettingsStore(Path.Combine(root, "settings.json"));
        settings.Value.RepositoryDiscovery.Enabled = false;
        settings.Value.Repositories = [repo];
        using var model = new MainViewModel(settings);
        await model.OpenRepositoryAsync(repo);
        await WaitForWorkspaceRefreshAsync(model, "读取远程地址");
        var details = new RepositoryDetailsWindow(model, () => Task.CompletedTask, () => Task.CompletedTask,
            () => Task.CompletedTask, () => Task.CompletedTask) { ShowInTaskbar = false, ShowActivated = false, Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual };
        details.Show();
        try
        {
            var list = (ItemsControl)details.FindName("RemoteAddressList");
            Check(list.Items.Count == 3, "仓库详情显示多个远程地址");
            Task RemoveAsync(RemoteAddress address) => model.RemoveRemoteAddressAsync(model.Root, address,
                message => throw new InvalidOperationException(message));

            await RemoveAsync(list.Items.OfType<RemoteAddress>().Last(item => item.Name == "github"));
            Check(list.Items.Count == 2 && (await Git.ReadConfigAsync(repo, "remote.github.url")) == secondary,
                "移除一条地址后，同名远程的其他地址仍可用，窗口即时刷新");
            await RemoveAsync(list.Items.OfType<RemoteAddress>().Single(item => item.Name == "github"));
            Check(list.Items.OfType<RemoteAddress>().Single().Name == "origin"
                && (await Runner.RunAsync(repo, ["rev-parse", "--abbrev-ref", "@{upstream}"])).Output.Trim() == "origin/main"
                && (await Git.ReadVersionsAsync(repo)).Branches.All(item => item.RemoteName != "github")
                && (await Git.ReadConfigAsync(repo, "gitmanager.serviceCloudUrl")) == origin,
                "移除 github 后保留 origin、实际上游和服务云地址记录");
            await RemoveAsync(list.Items.OfType<RemoteAddress>().Single());
            Check(list.Items.Count == 0 && model.Repository?.RemoteGroup == RepositoryRemoteGroup.LocalOnly
                && (await Git.ReadConfigAsync(repo, "gitmanager.serviceCloudUrl")).Length == 0
                && (await Git.ReadAsync(repo)).HasHead && File.Exists(file)
                && (await Runner.RunAsync(secondary, ["rev-parse", "--verify", "HEAD"])).ExitCode == 0,
                "移除最后一个地址后仅保留本地仓库，工作区、提交和服务器仓库均保留");
        }
        finally { details.Close(); }
    }

    private static async Task CheckRepositoryDeletionChoiceAsync(Window owner, string githubPath, string localPath, string gitlabPath)
    {
        var target = await Git.ReadGitHubDeletionTargetAsync(githubPath);
        Check(target?.RemoteName == "origin" && target.Address.FullName == "example/github-b",
            "按本地配置识别明确的 GitHub 删除目标");
        var dialog = new RepositoryDeletionDialog(new RepositoryBookmark(githubPath), [], target);
        var option = (CheckBox)dialog.FindName("OptionBox");
        var submit = (Button)dialog.FindName("SubmitButton");
        Check(option.Visibility == Visibility.Visible && !dialog.OptionValue && !submit.IsDefault
            && option.Content is TextBlock label && label.Text.Contains(target!.Address.FullName),
            "远程删除默认不选，确认窗显示具体 GitHub 仓库");
        dialog.Close();

        Check(await Git.ReadGitHubDeletionTargetAsync(localPath) is null, "无远程的仓库只允许删除本地");
        string differentPush = await Git.ReadConfigAsync(gitlabPath, "remote.origin.url");
        await Runner.RunAsync(githubPath, ["remote", "set-url", "--push", "origin", differentPush]);
        try
        {
            Check(await Git.ReadGitHubDeletionTargetAsync(githubPath) is null, "推送与拉取目标不一致时不能同时删除远程");
            await CheckRepositoryDeletionFailureAsync(owner, githubPath, target!);
        }
        finally { await Runner.RunAsync(githubPath, ["config", "--unset-all", "remote.origin.pushurl"]); }
    }

    private static async Task CheckRepositoryDeletionFailureAsync(Window owner, string path, GitHubRepositoryDeletionTarget previousTarget)
    {
        var settings = new SettingsStore(Path.Combine(CheckDirectories.Create("RepositoryDeletion"), "settings.json"));
        settings.Value.Repositories = [path];
        using var model = new MainViewModel(settings);
        var bookmark = model.Repositories.Single();
        var dialog = new RepositoryDeletionDialog(bookmark, [], previousTarget) { Owner = owner };
        var deletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var verified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.DeleteAsync = async (target, feedback) =>
        {
            bool removed = await model.RemoveRepositoryCopyAsync(bookmark, true, remoteTarget: target, feedback: feedback);
            deletion.SetResult(removed);
            return removed;
        };
        dialog.Loaded += async (_, _) =>
        {
            try
            {
                var option = (CheckBox)dialog.FindName("OptionBox");
                var submit = (Button)dialog.FindName("SubmitButton");
                option.IsChecked = true;
                submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var progress = (FrameworkElement)dialog.FindName("ProgressPanel");
                var stage = (TextBlock)dialog.FindName("ProgressText");
                var elapsed = (TextBlock)dialog.FindName("ProgressTime");
                Check(progress.IsVisible && stage.Text.StartsWith("正在") && elapsed.Text.StartsWith("已用"),
                    "确认后在弹窗内显示当前删除阶段和已用时间");
                Check(!await deletion.Task.WaitAsync(TimeSpan.FromSeconds(10)) && dialog.IsVisible
                    && progress.Visibility == Visibility.Collapsed
                    && ((TextBlock)dialog.FindName("ErrorText")).Text.Contains("远程地址已变化")
                    && Directory.Exists(path) && model.Repositories.Contains(bookmark),
                    "确认后发生实际的远程配置变更时保留弹窗和本地仓库，并在窗内显示原因");
                verified.SetResult();
            }
            catch (Exception ex) { verified.SetException(ex); }
            finally { dialog.Close(); }
        };
        dialog.ShowDialog();
        await verified.Task;
    }

    private static async Task CheckCachedSidebarAsync(string settingsPath, string githubPath, string cloudPath, string gitlabPath)
    {
        string githubUrl = await Git.ReadConfigAsync(githubPath, "remote.origin.url");
        string gitlabUrl = await Git.ReadConfigAsync(gitlabPath, "remote.origin.url");
        await Runner.RunAsync(githubPath, ["remote", "set-url", "origin", gitlabUrl]);
        try
        {
            using var reloaded = new MainViewModel(new SettingsStore(settingsPath));
            var github = reloaded.Repositories.Single(item => item.Path == githubPath);
            var cloud = reloaded.Repositories.Single(item => item.Path == cloudPath);
            Check(github.RemoteGroup == RepositoryRemoteGroup.GitHub && github.Name == "github-b"
                && cloud.RemoteGroup == RepositoryRemoteGroup.ServiceCloud && cloud.Name == "cloud-c"
                && github.RepositoryTarget is null, "启动首屏直接读取缓存的名称和分组，未校验时暂不提示同名");
            await reloaded.DiscoverRepositoriesAsync(showStatus: false);
            Check(github.RemoteGroup == "gitlab.example.com" && github.Name == "gitlab-d"
                && new SettingsStore(settingsPath).Value.RepositorySidebarCache[githubPath].RemoteGroup == "gitlab.example.com",
                "后台校验发现远程地址变化后更新侧栏和磁盘缓存");
        }
        finally { await Runner.RunAsync(githubPath, ["remote", "set-url", "origin", githubUrl]); }
    }

    private static async Task CheckStartupRepositoryNamesAsync(string sdkA, string sdkB, string localA, string localB)
    {
        var settings = new SettingsStore(Path.Combine(CheckDirectories.Create("StartupRepositoryNames"), "settings.json"));
        settings.Value.RepositoryDiscovery.Enabled = false;
        settings.Value.Repositories = [sdkA, sdkB, localA, localB];
        using var model = new MainViewModel(settings);
        var sdkBookmarks = model.Repositories.Take(2).ToArray();
        Check(model.Repositories.All(item => !item.HasNameConflict) && model.GetSameNameRepositories(sdkBookmarks[0]).Count == 0,
            "启动时仓库配置尚未读取，同名目录不显示提醒，也不能打开比较");
        bool sdkConflict = false;
        foreach (var item in sdkBookmarks)
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(RepositoryBookmark.HasNameConflict) && item.HasNameConflict) sdkConflict = true;
            };
        await model.DiscoverRepositoriesAsync(showStatus: false);
        Check(!sdkConflict && sdkBookmarks.Select(item => item.Name).SequenceEqual(["ch32v003", "ch570"]),
            "两个固件依赖仓库读取配置后显示实际名称，过程中没有闪出同名提醒");
        Check(model.Repositories.Skip(2).All(item => item.HasNameConflict && model.GetSameNameRepositories(item).Count == 2),
            "已确认没有远程地址的同名本地仓库仍然显示提醒");
    }
}
