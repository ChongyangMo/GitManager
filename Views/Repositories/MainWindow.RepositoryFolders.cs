using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GitManager.Models;
using GitManager.Services;
using GitManager.Views;

namespace GitManager;

public partial class MainWindow
{
    private void RefreshRepositoryFolderGroups()
    {
        if (_repositoriesView is null) return;
        using (_repositoriesView.DeferRefresh())
        {
            var names = _repositoriesView.GroupDescriptions[0].GroupNames;
            names.Clear();
            foreach (var folder in ViewModel.RepositoryFolders) names.Add(folder);
        }
    }

    private void NewRepositoryFolderClicked(object sender, RoutedEventArgs e) => EditRepositoryFolderName();

    private void EditRepositoryFolderName(RepositorySidebarFolder? folder = null)
    {
        var field = new FormField("文件夹名", folder?.Name ?? "");
        var dialog = new FormWindow(folder is null ? "新建文件夹" : "重命名文件夹", field)
        {
            Owner = this,
            Validate = () => ViewModel.ValidateRepositoryFolderName(field.Value, folder)
        };
        if (dialog.ShowDialog() != true) return;
        SaveRepositoryOrganization(() =>
        {
            if (folder is null) ViewModel.CreateRepositoryFolder(field.Value);
            else ViewModel.RenameRepositoryFolder(folder, field.Value);
        });
    }

    private void RepositoryFolderClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CollectionViewGroup { Name: RepositorySidebarFolder folder } })
            SaveRepositoryOrganization(() => ViewModel.SetRepositoryFolderExpanded(folder, !folder.IsExpanded));
    }

    private void RepositoryFolderMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not Button { DataContext: CollectionViewGroup { Name: RepositorySidebarFolder folder }, ContextMenu: { } menu }) return;
        if (folder.IsArchive)
        {
            e.Handled = true;
            return;
        }
        menu.Items.Clear();
        var rename = new MenuItem { Header = "重命名文件夹…" };
        rename.Click += (_, _) => EditRepositoryFolderName(folder);
        var remove = new MenuItem { Header = "移除文件夹", ToolTip = "仓库将返回侧栏原分组" };
        remove.Click += (_, _) => SaveRepositoryOrganization(() => ViewModel.RemoveRepositoryFolder(folder));
        menu.Items.Add(rename);
        menu.Items.Add(remove);
    }

    private void AddRepositoryOrganizationMenu(ContextMenu menu, RepositoryBookmark bookmark)
    {
        bool archived = bookmark.SidebarFolder?.IsArchive == true;
        var archive = new MenuItem { Header = archived ? "取消归档" : "归档", CommandParameter = bookmark };
        archive.Click += (_, _) => SaveRepositoryOrganization(() => ViewModel.SetRepositoryArchived(bookmark, !archived));
        menu.Items.Add(archive);

        if (!archived && ViewModel.RepositoryFolders.Count > 0)
        {
            var move = new MenuItem { Header = "移到文件夹" };
            foreach (var folder in ViewModel.RepositoryFolders)
            {
                var destination = new MenuItem { Header = folder.Name, IsEnabled = folder != bookmark.SidebarFolder };
                destination.Click += (_, _) => SaveRepositoryOrganization(() => ViewModel.MoveRepositoryToFolder(bookmark, folder));
                move.Items.Add(destination);
            }
            if (bookmark.SidebarFolder is not null)
            {
                move.Items.Add(new Separator());
                var root = new MenuItem { Header = "移出文件夹" };
                root.Click += (_, _) => SaveRepositoryOrganization(() => ViewModel.MoveRepositoryToFolder(bookmark, null));
                move.Items.Add(root);
            }
            menu.Items.Add(move);
        }
        if (!bookmark.IsRemote)
        {
            var directoryName = new MenuItem { Header = "使用本地目录名", IsCheckable = true, IsChecked = bookmark.UsesDirectoryName };
            directoryName.Click += (_, _) => SaveRepositoryOrganization(() => ViewModel.SetRepositoryDirectoryName(bookmark, directoryName.IsChecked));
            menu.Items.Add(directoryName);
        }
        var threeInOne = new MenuItem { Header = "标记为三合一仓库", IsCheckable = true, IsChecked = bookmark.IsThreeInOne };
        threeInOne.Click += (_, _) => SaveRepositoryOrganization(() => ViewModel.SetRepositoryThreeInOne(bookmark, threeInOne.IsChecked));
        menu.Items.Add(threeInOne);
        menu.Items.Add(new Separator());
    }

    private void SaveRepositoryOrganization(Action save)
    {
        try
        {
            save();
            if (ViewModel.HasRepositorySearch) _repositoriesView?.Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLog.Write("保存仓库侧栏设置失败", ex);
            MessageBox.Show(this, AppLog.Clean(ex.Message), "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
