using System.Windows;
using System.Windows.Controls;
using GitManager.Models;
using GitManager.Services;
using GitManager.Views.Repositories;

namespace GitManager;

public partial class MainWindow
{
    private void RepositoryContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: RepositoryBookmark bookmark, ContextMenu: { } menu }) return;
        menu.Items.Clear();
        AddRepositoryOrganizationMenu(menu, bookmark);
        var compare = new MenuItem { Header = "比较同名仓库", CommandParameter = bookmark,
            IsEnabled = ViewModel.GetSameNameRepositories(bookmark).Count > 1 };
        compare.Click += CompareRepositoryCopiesClicked;
        var remove = new MenuItem { Header = "移除记录", CommandParameter = bookmark };
        remove.Click += RemoveRepositoryRecordClicked;
        menu.Items.Add(compare);
        if (ViewModel.HasRetainedRepositoryCopies(bookmark))
        {
            var restore = new MenuItem { Header = "恢复同名提醒", CommandParameter = bookmark };
            restore.Click += RestoreRepositoryCopyRemindersClicked;
            menu.Items.Add(restore);
        }
        menu.Items.Add(remove);
        if (!bookmark.IsRemote)
        {
            var delete = new MenuItem { Header = "删除仓库（移到回收站）…", CommandParameter = bookmark };
            delete.SetResourceReference(ForegroundProperty, "DangerBrush");
            delete.Click += DeleteRepositoryClicked;
            menu.Items.Add(delete);
        }
    }

    private async void DeleteRepositoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { CommandParameter: RepositoryBookmark bookmark }) await DeleteRepositoryAsync(bookmark);
    }

    private async void DeleteCurrentRepositoryClicked(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Repository is { } bookmark) await DeleteRepositoryAsync(bookmark);
    }

    private async Task DeleteRepositoryAsync(RepositoryBookmark bookmark)
    {
        if (ViewModel.IsBusy) return;
        if (bookmark.IsRemote)
        {
            MessageBox.Show(this, "远端主机上的仓库不支持从 Windows 直接删除，请在远端设备删除或右键选择“移除记录”。", "无法删除远端仓库", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var risks = new List<string>();
        GitHubRepositoryDeletionTarget? remote = null;
        try
        {
            string root = await ViewModel.Git.OpenAsync(bookmark.Path);
            int changes = (await ViewModel.Git.ReadChangesAsync(root)).Count;
            if (changes > 0) risks.Add($"· 有 {changes} 个未提交的改动，删除后只能从回收站找回");
            remote = await ViewModel.Git.ReadGitHubDeletionTargetAsync(root);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or TimeoutException)
        { risks.Add("· 无法读取仓库状态：" + AppLog.Clean(ex.Message)); }
        if (bookmark.PendingPushCount is > 0) risks.Add($"· 有 {bookmark.PendingPushCount} 个本地提交尚未推送，远程没有这些提交");
        var dialog = new RepositoryDeletionDialog(bookmark, risks, remote) { Owner = OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? this };
        dialog.DeleteAsync = (target, feedback) => ViewModel.RemoveRepositoryCopyAsync(bookmark, true,
            holders => ConfirmDirectoryRelease(dialog, holders), target, feedback);
        dialog.ShowDialog();
    }

    // 编译服务、资源管理器窗口等安全占用会自动解除；这里只询问需要结束的其他程序。
    private bool ConfirmDirectoryRelease(Window owner, IReadOnlyList<Services.Repositories.Copies.DirectoryLockHolder> holders) => Dispatcher.Invoke(() => MessageBox.Show(owner,
        "以下程序正在占用该目录：\n\n" + string.Join("\n", holders.Select(holder => "· " + holder))
        + "\n\n结束这些程序后继续删除？会先请求正常关闭，未响应再强制结束，未保存的内容可能丢失。",
        "目录被占用", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);

    private void RestoreRepositoryCopyRemindersClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { CommandParameter: RepositoryBookmark bookmark }) return;
        try { ViewModel.RestoreRepositoryCopyReminders(bookmark); }
        catch (Exception ex)
        {
            Services.AppLog.Write("恢复同名仓库提醒失败", ex);
            MessageBox.Show(this, Services.AppLog.Clean(ex.Message), "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CompareRepositoryCopiesClicked(object sender, RoutedEventArgs e)
    {
        var bookmark = sender switch
        {
            MenuItem { CommandParameter: RepositoryBookmark item } => item,
            FrameworkElement { Tag: RepositoryBookmark item } => item,
            _ => null
        };
        if (ViewModel.IsBusy || bookmark is null) return;
        var copies = ViewModel.GetSameNameRepositories(bookmark);
        if (copies.Count > 1) new RepositoryCopiesWindow(ViewModel, copies) { Owner = this }.ShowDialog();
        e.Handled = true;
    }

    private async void RemoveRepositoryRecordClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { CommandParameter: RepositoryBookmark bookmark })
            await ViewModel.RemoveRepositoryCopyAsync(bookmark, false);
    }

    private async void RetryLoadWorkspaceClicked(object sender, RoutedEventArgs e)
        => await ViewModel.RetryLoadWorkspaceAsync();

    private async void RemoveCurrentRepositoryRecordClicked(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Repository is { } bookmark)
            await ViewModel.RemoveRepositoryCopyAsync(bookmark, false);
    }
}
