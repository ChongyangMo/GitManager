using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using GitManager.Models;
using GitManager.Services;
using GitManager.ViewModels;

namespace GitManager.Views.Repositories;

public partial class RepositoryDetailsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Func<Task> _openFolder;
    private readonly Func<Task> _editRemote;
    private readonly Func<Task> _toggleVisibility;
    private readonly Func<Task> _deleteRepository;
    private readonly Action? _openSyncSettings;

    public RepositoryDetailsWindow(
        MainViewModel viewModel,
        Func<Task> openFolder,
        Func<Task> editRemote,
        Func<Task> toggleVisibility,
        Func<Task> deleteRepository,
        Action? openSyncSettings = null)
    {
        _viewModel = viewModel;
        _openFolder = openFolder;
        _editRemote = editRemote;
        _toggleVisibility = toggleVisibility;
        _deleteRepository = deleteRepository;
        _openSyncSettings = openSyncSettings;
        InitializeComponent();
        DataContext = viewModel;
        ThemeService.Attach(this, "PageBrush");
    }

    private void OpenSyncSettingsClicked(object sender, RoutedEventArgs e) => _openSyncSettings?.Invoke();

    private async void OpenFolderClicked(object sender, RoutedEventArgs e) => await _openFolder();

    private async void EditRemoteClicked(object sender, RoutedEventArgs e) => await _editRemote();

    private async void RemoveRemoteClicked(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanWriteRepository || sender is not Button { DataContext: RemoteAddress address }) return;
        string root = _viewModel.Root;
        string prompt = $"移除 {address.Name} 的这个地址？\n{address.Url}\n\n本地文件和服务器上的仓库会保留。";
        if (MessageBox.Show(this, prompt, "移除远程地址", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await _viewModel.RemoveRemoteAddressAsync(root, address,
                message => MessageBox.Show(this, message, "移除远程地址", MessageBoxButton.OK, MessageBoxImage.Warning));
    }

    private void ShowReadmeClicked(object sender, RoutedEventArgs e)
    {
        _viewModel.IsShowingReadme = true;
        Close();
    }

    private async void GitHubVisibilityClicked(object sender, RoutedEventArgs e) => await _toggleVisibility();

    private async void DeleteRepositoryClicked(object sender, RoutedEventArgs e)
    {
        await _deleteRepository();
        if (!_viewModel.HasRepository) Close();
    }

    private void RemoteNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri is { IsAbsoluteUri: true, Scheme: "http" or "https" } uri)
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
