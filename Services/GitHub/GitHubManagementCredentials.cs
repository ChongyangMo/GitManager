using System.ComponentModel;

namespace GitManager.Services.GitHub;

internal static class GitHubManagementCredentials
{
    private const string Target = "GitManager/GitHub/Management";

    public static string? Read()
    {
        try { return WindowsCredentialStore.Read(Target); }
        catch (Win32Exception ex) { throw new InvalidOperationException("读取 GitHub 管理令牌失败，请检查 Windows 凭据管理器。", ex); }
    }

    public static void Save(string login, string token)
    {
        try { WindowsCredentialStore.Save(Target, login, token); }
        catch (Win32Exception ex) { throw new InvalidOperationException("保存 GitHub 管理令牌失败，请检查 Windows 凭据管理器。", ex); }
    }

    public static bool Remove()
    {
        try { return WindowsCredentialStore.Remove(Target); }
        catch (Win32Exception ex) { throw new InvalidOperationException("移除 GitHub 管理令牌失败，请检查 Windows 凭据管理器。", ex); }
    }
}
