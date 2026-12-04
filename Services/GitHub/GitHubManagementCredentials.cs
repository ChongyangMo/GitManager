using System.ComponentModel;

namespace GitManager.Services.GitHub;

internal static class GitHubManagementCredentials
{
    private static string Target(GitHubRepositoryAddress address, bool shareForOwner) => shareForOwner
        ? "GitManager/GitHubOwner/" + address.Owner.ToLowerInvariant()
        : "GitManager/GitHub/" + address.FullName.ToLowerInvariant();

    public static string? Read(GitHubRepositoryAddress address, bool shareForOwner = false)
    {
        try { return WindowsCredentialStore.Read(Target(address, shareForOwner)); }
        catch (Win32Exception ex) { throw new InvalidOperationException("读取 GitHub 管理令牌失败，请检查 Windows 凭据管理器。", ex); }
    }

    public static void Save(GitHubRepositoryAddress address, string login, string token, bool shareForOwner)
    {
        try { WindowsCredentialStore.Save(Target(address, shareForOwner), login, token); }
        catch (Win32Exception ex) { throw new InvalidOperationException("保存 GitHub 管理令牌失败，请检查 Windows 凭据管理器。", ex); }
    }

    public static bool Remove(GitHubRepositoryAddress address, bool shareForOwner)
    {
        try { return WindowsCredentialStore.Remove(Target(address, shareForOwner)); }
        catch (Win32Exception ex) { throw new InvalidOperationException("移除 GitHub 管理令牌失败，请检查 Windows 凭据管理器。", ex); }
    }
}
