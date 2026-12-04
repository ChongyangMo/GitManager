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
    private bool _githubPermissionsBusy;

    private void InitializeGitHubPermissions()
    {
        try
        {
            if (GitHubManagementCredentials.Read() is not null)
                ShowGitHubPermissionStatus("已保存通用管理令牌");
        }
        catch (InvalidOperationException ex)
        {
            ShowGitHubPermissionStatus(ex.Message, error: true);
        }
    }

    private void CloseGitHubPermissions()
    {
        _githubPermissionsLifetime.Cancel();
        _githubPermissionsLifetime.Dispose();
        GitHubManagementTokenBox.Clear();
    }

    private void GitHubManagementTokenChanged(object sender, RoutedEventArgs e)
    {
        using var password = ((PasswordBox)sender).SecurePassword;
        if (SaveGitHubManagementTokenButton is not null)
            SaveGitHubManagementTokenButton.IsEnabled = password.Length > 0;
        if (GitHubPermissionStatus is not null) GitHubPermissionStatus.Visibility = Visibility.Collapsed;
    }

    private async void CheckGitHubPermissionsClicked(object sender, RoutedEventArgs e)
        => await WithGitHubPermissionsAsync(async token =>
        {
            var address = GitHubRepositoryAddress.Parse(_main.Remote);
            var check = await _main.Git.CheckGitHubPermissionsAsync(_main.Repository?.Path, address, GitHubManagementTokenBox.Password, token);
            if (!_closed) ShowGitHubPermissionResult(check);
        });

    private async void SaveGitHubManagementTokenClicked(object sender, RoutedEventArgs e)
        => await WithGitHubPermissionsAsync(async token =>
        {
            var check = await _main.Git.SaveGitHubManagementTokenAsync(_main.Repository?.Path, GitHubManagementTokenBox.Password, token);
            if (_closed) return;
            GitHubManagementTokenBox.Clear();
            ShowGitHubPermissionResult(check);
            _main.ReloadGitHubVisibility();
        });

    private async void RemoveGitHubManagementTokenClicked(object sender, RoutedEventArgs e)
        => await WithGitHubPermissionsAsync(_ =>
        {
            bool removed = GitHubManagementCredentials.Remove();
            GitHubManagementTokenBox.Clear();
            ShowGitHubPermissionStatus(removed ? "已移除通用管理令牌。" : "尚未保存通用管理令牌。");
            _main.ReloadGitHubVisibility();
            return Task.CompletedTask;
        });

    private async Task WithGitHubPermissionsAsync(Func<CancellationToken, Task> action)
    {
        if (_closed || _githubPermissionsBusy) return;
        var token = _githubPermissionsLifetime.Token;
        _githubPermissionsBusy = true;
        GitHubPermissionsPanel.IsEnabled = false;
        ShowGitHubPermissionStatus("正在处理…");
        try { await action(token); }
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

    private void ShowGitHubPermissionResult(GitHubPermissionCheck check)
    {
        string deletion = check.Permissions.HasDeleteScope switch
        {
            true => "已授予 delete_repo",
            false => "缺少 delete_repo",
            null => "按 GitHub 授权范围"
        };
        string repository = check.Permissions.HasAdmin switch
        {
            false => "\n当前仓库缺少管理员权限",
            true when check.Permissions.HasAdministrationRead == false => "\n当前仓库管理权限读取未通过",
            true when check.Permissions.HasAdministrationRead == true => "\n当前仓库管理权限可读",
            _ => ""
        };
        ShowGitHubPermissionStatus($"{check.Permissions.Login} · {check.CredentialSource}\n删除权限 {deletion}{repository}");
    }

    private void ShowGitHubPermissionStatus(string message, bool error = false)
    {
        GitHubPermissionStatus.Text = message;
        GitHubPermissionStatus.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerBrush" : "MutedBrush");
        GitHubPermissionStatus.Visibility = Visibility.Visible;
    }

    private void OpenGitHubTokenSettingsClicked(object sender, RoutedEventArgs e)
        => Process.Start(new ProcessStartInfo("https://github.com/settings/tokens/new?scopes=repo%2Cdelete_repo&description=GitManager")
            { UseShellExecute = true });
}
