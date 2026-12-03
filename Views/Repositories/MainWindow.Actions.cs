using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitManager.Models;
using GitManager.Views;
using GitManager.Views.Repositories;

namespace GitManager;

public partial class MainWindow
{
    private async void PrimarySyncClicked(object sender, RoutedEventArgs e)
        => await ViewModel.RunVersionSyncAsync(ViewModel.PrimarySyncOperation);

    private void SyncBadgeClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        var menu = new ContextMenu();
        if (ViewModel.RemoteBranches.Count > 0)
        {
            foreach (var remoteBranch in ViewModel.RemoteBranches)
            {
                var item = new MenuItem
                {
                    Header = remoteBranch.Display,
                    IsCheckable = true,
                    IsChecked = Equals(remoteBranch, ViewModel.SelectedRemoteBranch)
                };
                item.Click += async (_, _) =>
                {
                    ViewModel.SelectedRemoteBranch = remoteBranch;
                    await ViewModel.SelectRemoteBranchAsync();
                };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
        }

        if (ViewModel.CanMergeRemote)
        {
            var merge = new MenuItem { Header = "合并远程到当前分支", IsEnabled = ViewModel.CanWriteRepository };
            merge.Click += async (_, _) => await MergeRemoteInteractiveAsync();
            menu.Items.Add(merge);
        }

        var fetch = new MenuItem { Header = "获取远程更新", IsEnabled = ViewModel.HasRemote };
        fetch.Click += async (_, _) => await ViewModel.RunVersionSyncAsync("fetch");
        menu.Items.Add(fetch);

        var compare = new MenuItem { Header = "对比本地与远程", IsEnabled = ViewModel.HasRemote };
        compare.Click += async (_, _) => await ViewModel.CompareHeadsAsync();
        menu.Items.Add(compare);

        menu.Items.Add(new Separator());

        var autoCommitItem = new MenuItem { Header = "本仓自动提交到本地", IsCheckable = true, IsChecked = ViewModel.IsAutoCommitEnabled };
        autoCommitItem.Click += (_, _) => ViewModel.IsAutoCommitEnabled = autoCommitItem.IsChecked;
        menu.Items.Add(autoCommitItem);

        var autoPushItem = new MenuItem { Header = "本仓自动推送到远程", IsCheckable = true, IsChecked = ViewModel.IsAutoPushEnabled };
        autoPushItem.Click += (_, _) => ViewModel.IsAutoPushEnabled = autoPushItem.IsChecked;
        menu.Items.Add(autoPushItem);

        var autoMergeItem = new MenuItem { Header = "本仓自动拉取合并", IsCheckable = true, IsChecked = ViewModel.IsAutoMergeEnabled };
        autoMergeItem.Click += (_, _) => ViewModel.IsAutoMergeEnabled = autoMergeItem.IsChecked;
        menu.Items.Add(autoMergeItem);

        var syncSettings = new MenuItem { Header = "自动同步设置…" };
        syncSettings.Click += (_, _) => OpenSettingsWindow("Sync");
        menu.Items.Add(syncSettings);

        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    private void MoreActionsClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        var menu = new ContextMenu();

        if (ViewModel.HasRemote)
        {
            var fetch = new MenuItem { Header = "获取远程" };
            fetch.Click += async (_, _) => await ViewModel.SynchronizeAsync("fetch");
            menu.Items.Add(fetch);

            var pull = new MenuItem { Header = "拉取更新", IsEnabled = ViewModel.CanWriteRepository };
            pull.Click += async (_, _) => await ViewModel.SynchronizeAsync("pull");
            menu.Items.Add(pull);

            var push = new MenuItem { Header = "推送本地", IsEnabled = ViewModel.CanWriteRepository };
            push.Click += async (_, _) => await ViewModel.SynchronizeAsync("push");
            menu.Items.Add(push);

            if (ViewModel.CanMergeRemote)
            {
                var merge = new MenuItem { Header = "合并远程", IsEnabled = ViewModel.CanWriteRepository };
                merge.Click += async (_, _) => await MergeRemoteInteractiveAsync();
                menu.Items.Add(merge);
            }

            var compare = new MenuItem { Header = "对比本地与远程" };
            compare.Click += async (_, _) => await ViewModel.CompareHeadsAsync();
            menu.Items.Add(compare);

            menu.Items.Add(new Separator());
        }

        var recovery = new MenuItem { Header = "恢复点", IsEnabled = ViewModel.CanWriteRepository };
        recovery.Click += async (_, _) => await OpenRecoveryDialogAsync();
        menu.Items.Add(recovery);

        var remote = new MenuItem { Header = "编辑远程地址", IsEnabled = ViewModel.CanWriteRepository };
        remote.Click += async (_, _) => await EditRemoteDialogAsync();
        menu.Items.Add(remote);

        var readme = new MenuItem { Header = ViewModel.IsShowingReadme ? "返回代码差异" : "查看 README", IsEnabled = ViewModel.HasReadme || ViewModel.IsShowingReadme };
        readme.Click += (_, _) => ViewModel.IsShowingReadme = !ViewModel.IsShowingReadme;
        menu.Items.Add(readme);

        var folder = new MenuItem { Header = "打开文件夹" };
        folder.Click += async (_, _) => await OpenRepositoryFolderAsync();
        menu.Items.Add(folder);

        menu.Items.Add(new Separator());

        var details = new MenuItem { Header = "仓库详情与自动同步" };
        details.Click += (_, _) => OpenRepositoryDetailsWindow();
        menu.Items.Add(details);

        var openSyncSettings = new MenuItem { Header = "全局自动同步设置…" };
        openSyncSettings.Click += (_, _) => OpenSettingsWindow("Sync");
        menu.Items.Add(openSyncSettings);

        if (ViewModel.Repository is { IsRemote: false })
        {
            var delete = new MenuItem { Header = "删除仓库（移到回收站）…" };
            delete.SetResourceReference(ForegroundProperty, "DangerBrush");
            delete.Click += async (_, _) =>
            {
                if (ViewModel.Repository is { } repo) await DeleteRepositoryAsync(repo);
            };
            menu.Items.Add(delete);
        }

        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    private void RepositoryDetailsClicked(object sender, RoutedEventArgs e) => OpenRepositoryDetailsWindow();

    private void OpenRepositoryDetailsWindow()
    {
        if (!ViewModel.HasRepository) return;
        var window = new RepositoryDetailsWindow(
            ViewModel,
            OpenRepositoryFolderAsync,
            EditRemoteDialogAsync,
            ChangeGitHubVisibilityInteractiveAsync,
            async () =>
            {
                if (ViewModel.Repository is { } repo) await DeleteRepositoryAsync(repo);
            },
            () => OpenSettingsWindow("Sync"))
        { Owner = this };
        window.ShowDialog();
    }

    private async Task MergeRemoteInteractiveAsync()
    {
        if (MessageBox.Show(this, "将远程版本合并到当前本地分支。若出现冲突，可在“改动”中处理或取消合并。", "合并远程", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            await ViewModel.RunVersionSyncAsync("merge");
    }

    private async Task EditRemoteDialogAsync()
    {
        var dialog = new FormWindow("远程仓库", new FormField((ViewModel.SelectedRemoteBranch?.RemoteName ?? "origin") + " 地址", ViewModel.ActiveRemoteUrl)) { Owner = this };
        if (dialog.ShowDialog() == true) await ViewModel.SaveRemoteAsync(dialog.Fields[0].Value);
    }

    private async Task ChangeGitHubVisibilityInteractiveAsync()
    {
        if (ViewModel.GitHubVisibility is not { } current) { ViewModel.ReloadGitHubVisibility(); return; }
        string name = ViewModel.GitHubRepositoryName;
        string message = current.IsPrivate
            ? $"将 {name} 改为公开后，任何人都能查看全部代码和提交历史。\n确认改为公开？"
            : $"将 {name} 改为私有后，只有你和协作者可以访问，非协作者的星标和关注会被移除。\n确认改为私有？";
        if (MessageBox.Show(this, message, "修改 GitHub 可见性", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK)
            await ViewModel.ChangeGitHubVisibilityAsync();
    }

    private async void RestoreVersionClicked(object sender, RoutedEventArgs e) => await RestoreAsync(fileOnly: false);
    private async void RestoreFileClicked(object sender, RoutedEventArgs e) => await RestoreAsync(fileOnly: true);

    private async Task RestoreAsync(bool fileOnly)
    {
        if (ViewModel.SelectedCommit is not { } commit || fileOnly && ViewModel.SelectedHistoryFile is null) return;
        string target = fileOnly ? "此文件" : "整个工作区";
        if (MessageBox.Show(this, $"将{target}恢复到 {commit.ShortHash}。\n当前相关修改会先保存到“恢复点”，已有提交历史继续保留。", "恢复代码", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            await ViewModel.RestoreAsync(fileOnly);
    }

    private async Task OpenRecoveryDialogAsync()
    {
        RecoveryPoint? selected = null;
        await ViewModel.ExecuteAsync("正在读取恢复点", async () =>
        {
            var dialog = new RecoveryWindow(await ViewModel.Git.ReadRecoveryPointsAsync(ViewModel.Root)) { Owner = this };
            if (dialog.ShowDialog() == true) selected = dialog.Selected;
        });
        if (selected is not null) await ViewModel.ApplyRecoveryPointAsync(selected);
    }

    private async Task OpenRepositoryFolderAsync()
    {
        if (ViewModel.Repository is not { } repository) return;
        if (repository.IsRemote)
        {
            await ViewModel.ExecuteAsync("正在远端打开目录", async () => await ViewModel.Git.RemoteFiles.OpenInFinderAsync(repository.Path));
            return;
        }
        if (Directory.Exists(repository.Path))
            Process.Start(new ProcessStartInfo("explorer.exe", repository.Path) { UseShellExecute = true });
    }
}
