using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitManager.Models;
using GitManager.Views;

namespace GitManager;

public partial class MainWindow
{
    private void ChangeContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: ChangedFile file, ContextMenu: { } menu }) return;
        menu.Items.Clear();
        bool local = ViewModel.Repository is { IsRemote: false };

        var discard = new MenuItem
        {
            Header = file.IsUntracked ? "移到回收站" : "撤销改动",
            IsEnabled = ViewModel.CanWriteRepository && !file.IsConflict && (local || !file.IsUntracked)
        };
        discard.SetResourceReference(ForegroundProperty, "DangerBrush");
        discard.Click += async (_, _) => await DiscardChangeWithConfirmAsync(file);
        menu.Items.Add(discard);

        menu.Items.Add(new Separator());

        if (local)
        {
            var openFile = new MenuItem { Header = "打开文件", IsEnabled = File.Exists(ResolveLocalPath(file.Path)) };
            openFile.Click += (_, _) => OpenLocalFile(file.Path);
            menu.Items.Add(openFile);

            var reveal = new MenuItem { Header = "打开所在文件夹" };
            reveal.Click += (_, _) => RevealInExplorer(file.Path);
            menu.Items.Add(reveal);
        }

        var copyPath = new MenuItem { Header = "复制路径" };
        copyPath.Click += (_, _) => Clipboard.SetText(file.Path);
        menu.Items.Add(copyPath);

        if (local)
        {
            var ignore = new MenuItem { Header = "加入 .gitignore", IsEnabled = ViewModel.CanWriteRepository };
            ignore.Click += async (_, _) => await ViewModel.IgnoreChangeAsync(file);
            menu.Items.Add(ignore);
        }
    }

    private async Task DiscardChangeWithConfirmAsync(ChangedFile file)
    {
        string prompt = file.IsUntracked
            ? $"将未跟踪文件移到回收站？\n{file.Path}"
            : $"撤销该文件的所有未提交改动？\n{file.Path}";
        if (MessageBox.Show(this, prompt, "撤销改动", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            await ViewModel.DiscardChangeAsync(file);
    }

    private string ResolveLocalPath(string relativePath)
        => Path.Combine(ViewModel.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private void OpenLocalFile(string relativePath)
    {
        string full = ResolveLocalPath(relativePath);
        if (File.Exists(full))
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
    }

    private void RevealInExplorer(string relativePath)
    {
        string full = ResolveLocalPath(relativePath);
        if (File.Exists(full) || Directory.Exists(full))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{full}\"") { UseShellExecute = true });
        else if (Path.GetDirectoryName(full) is { } dir && Directory.Exists(dir))
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
    }

    private void HistoryCommitContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: CommitInfo commit, ContextMenu: { } menu }) return;
        menu.Items.Clear();

        var copyHash = new MenuItem { Header = "复制提交哈希" };
        copyHash.Click += (_, _) => Clipboard.SetText(commit.Hash);
        menu.Items.Add(copyHash);

        var copyMessage = new MenuItem { Header = "复制提交说明" };
        copyMessage.Click += (_, _) => Clipboard.SetText(commit.FullMessage);
        menu.Items.Add(copyMessage);

        menu.Items.Add(new Separator());

        var restore = new MenuItem { Header = "恢复此版本", IsEnabled = ViewModel.CanWriteRepository };
        restore.Click += async (_, _) =>
        {
            ViewModel.SelectedCommit = commit;
            await RestoreAsync(fileOnly: false);
        };
        menu.Items.Add(restore);
    }

    private async void BranchChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || ViewModel.IsBusy || !ViewModel.HasRepository || BranchBox.SelectedItem is not string branch) return;
        if (branch == ViewModel.Branch) return;
        await SwitchBranchInteractiveAsync(branch, create: false);
    }

    private async void NewBranchClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new FormWindow("新建分支", new FormField("分支名称")) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            string name = dialog.Fields[0].Value.Trim();
            if (name.Length > 0) await SwitchBranchInteractiveAsync(name, create: true);
        }
    }

    private async Task SwitchBranchInteractiveAsync(string branch, bool create)
    {
        bool stash = false;
        if (ViewModel.Changes.Count > 0)
        {
            var answer = MessageBox.Show(this,
                $"当前有 {ViewModel.Changes.Count} 个未提交改动。\n是否先自动暂存到“恢复点”，再切换到分支 {branch}？",
                "切换分支", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes)
            {
                BranchBox.SelectedItem = ViewModel.Branch;
                return;
            }
            stash = true;
        }
        await ViewModel.SwitchBranchAsync(branch, create, stashChanges: stash);
    }
}
