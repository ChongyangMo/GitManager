using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using GitManager.Services;
using GitManager.Services.GitHub;

namespace GitManager.Views.Settings;

public partial class SettingsWindow
{
    private readonly CancellationTokenSource _githubPermissionsLifetime = new();
    private bool _githubPermissionsInitialized, _githubPermissionsBusy;
    private string? _githubRepositoryRoot;
    private GitHubRepositoryAddress? _githubCurrentRepository;

    private async Task InitializeGitHubPermissionsAsync()
    {
        if (_closed || !IsLoaded || !ViewModel.IsServicesSection || _githubPermissionsInitialized) return;
        _githubPermissionsInitialized = true;
        if (_main.Repository is not { } bookmark) return;
        _githubRepositoryRoot = bookmark.Path;
        var token = _githubPermissionsLifetime.Token;
        try
        {
            var target = await _main.Git.ReadGitHubDeletionTargetAsync(bookmark.Path, token);
            if (token.IsCancellationRequested) return;
            _githubCurrentRepository = target?.Address ?? GitHubRepositoryAddress.Parse(_main.Remote);
            if (_githubCurrentRepository is { } address && GitHubPermissionRepositoryBox.Text.Length == 0)
                GitHubPermissionRepositoryBox.Text = address.FullName;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
        { AppLog.Write("读取当前 GitHub 仓库地址失败", ex); }
    }

    private void CloseGitHubPermissions()
    {
        _githubPermissionsLifetime.Cancel();
        _githubPermissionsLifetime.Dispose();
        GitHubManagementTokenBox.Clear();
    }

    private void GitHubPermissionRepositoryChanged(object sender, TextChangedEventArgs e)
    {
        if (GitHubPermissionStatus is not null) GitHubPermissionStatus.Visibility = Visibility.Collapsed;
        GitHubManagementTokenBox?.Clear();
    }

    private void GitHubManagementTokenChanged(object sender, RoutedEventArgs e)
    {
        using var password = ((PasswordBox)sender).SecurePassword;
        if (SaveGitHubManagementTokenButton is not null)
            SaveGitHubManagementTokenButton.IsEnabled = password.Length > 0;
        if (GitHubPermissionStatus is not null) GitHubPermissionStatus.Visibility = Visibility.Collapsed;
    }

    private async void CheckGitHubPermissionsClicked(object sender, RoutedEventArgs e)
        => await WithGitHubRepositoryAsync(async (address, root, token) =>
        {
            var check = await _main.Git.CheckGitHubPermissionsAsync(root, address, GitHubManagementTokenBox.Password, token);
            if (!_closed) ShowGitHubPermissionResult(check);
        });

    private async void SaveGitHubManagementTokenClicked(object sender, RoutedEventArgs e)
        => await WithGitHubRepositoryAsync(async (address, root, token) =>
        {
            var check = await _main.Git.SaveGitHubManagementTokenAsync(root, address, GitHubManagementTokenBox.Password, token);
            if (_closed) return;
            GitHubManagementTokenBox.Clear();
            ShowGitHubPermissionResult(check, "已保存令牌\n");
            if (root is not null) _main.ReloadGitHubVisibility();
        });

    private async void RemoveGitHubManagementTokenClicked(object sender, RoutedEventArgs e)
        => await WithGitHubRepositoryAsync((address, root, _) =>
        {
            bool removed = GitHubManagementCredentials.Remove(address);
            GitHubManagementTokenBox.Clear();
            ShowGitHubPermissionStatus(removed ? "已移除令牌，现使用 Git 凭据管理器。" : "此仓库使用 Git 凭据管理器。");
            if (root is not null) _main.ReloadGitHubVisibility();
            return Task.CompletedTask;
        });

    private async Task WithGitHubRepositoryAsync(Func<GitHubRepositoryAddress, string?, CancellationToken, Task> action)
    {
        if (_closed || _githubPermissionsBusy) return;
        string input = GitHubPermissionRepositoryBox.Text.Trim();
        var address = GitHubRepositoryAddress.Parse(input) ?? GitHubRepositoryAddress.ParseName(input);
        if (address is null)
        {
            ShowGitHubPermissionStatus("请填写所有者/仓库。", error: true);
            return;
        }
        string? root = string.Equals(address.FullName, _githubCurrentRepository?.FullName, StringComparison.OrdinalIgnoreCase)
            ? _githubRepositoryRoot : null;
        var token = _githubPermissionsLifetime.Token;
        _githubPermissionsBusy = true;
        GitHubPermissionsPanel.IsEnabled = false;
        ShowGitHubPermissionStatus("正在处理…");
        try { await action(address, root, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException) { if (!_closed) ShowGitHubPermissionStatus("GitHub 请求超时，请检查网络或代理。", error: true); }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException or TimeoutException)
        {
            AppLog.Write("GitHub 权限设置失败", ex);
            if (!_closed) ShowGitHubPermissionStatus(AppLog.Clean(ex.Message), error: true);
        }
        finally
        {
            _githubPermissionsBusy = false;
            if (!_closed) GitHubPermissionsPanel.IsEnabled = true;
        }
    }

    private void ShowGitHubPermissionResult(GitHubPermissionCheck check, string prefix = "")
    {
        var permissions = check.Permissions;
        string admin = permissions.HasAdmin ? "是" : "否";
        string deletion = !permissions.HasAdmin ? "缺少仓库管理员权限" : permissions.HasDeleteScope switch
        {
            true => "已授予 delete_repo",
            false => "缺少 delete_repo",
            null => "请在 GitHub 核对 Administration 读写权限"
        };
        ShowGitHubPermissionStatus($"{prefix}{permissions.Login} · {check.CredentialSource}\n仓库读取 可用　仓库管理员 {admin}\n删除仓库 {deletion}");
    }

    private void ShowGitHubPermissionStatus(string message, bool error = false)
    {
        GitHubPermissionStatus.Text = message;
        GitHubPermissionStatus.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerBrush" : "MutedBrush");
        GitHubPermissionStatus.Visibility = Visibility.Visible;
    }

    private void OpenGitHubTokenSettingsClicked(object sender, RoutedEventArgs e)
    {
        string input = GitHubPermissionRepositoryBox.Text.Trim();
        var address = GitHubRepositoryAddress.Parse(input) ?? GitHubRepositoryAddress.ParseName(input);
        string url = "https://github.com/settings/personal-access-tokens/new?administration=write";
        if (address is not null)
            url += "&target_name=" + Uri.EscapeDataString(address.Owner) + "&name=" + Uri.EscapeDataString("GitManager " + address.Name);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
