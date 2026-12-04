using GitManager.Services.GitHub;

namespace GitManager.Services;

public sealed record GitHubPermissionCheck(GitHubRepositoryPermissions Permissions, string CredentialSource);

public sealed partial class GitRepositoryService
{
    private const string ManagementCredentialMissing = "未找到 GitHub 登录凭据。请登录 Git 凭据管理器，或为此仓库填写管理令牌。";

    public async Task<GitHubPermissionCheck> CheckGitHubPermissionsAsync(string? root, GitHubRepositoryAddress address, string enteredToken = "",
        CancellationToken token = default)
    {
        string? candidate = string.IsNullOrWhiteSpace(enteredToken) ? null : ValidateManagementToken(enteredToken);
        var credential = candidate is null ? ReadGitHubManagementCredential(address) : (candidate, "待保存令牌");
        using var client = await CreateGitHubClientAsync(root, address.HttpsUrl, ManagementCredentialMissing, token, credential.Item1);
        var permissions = await client.CheckPermissionsAsync(address, token);
        return new(permissions, credential.Item2);
    }

    internal async Task<GitHubPermissionCheck> SaveGitHubManagementTokenAsync(string? root, GitHubRepositoryAddress address, string enteredToken,
        bool shareForOwner, CancellationToken token)
    {
        string secret = ValidateManagementToken(enteredToken);
        var verified = await CheckGitHubPermissionsAsync(root, address, secret, token);
        if (!verified.Permissions.HasAdmin)
            throw new InvalidOperationException("此令牌未获得目标仓库的管理员权限。");
        if (verified.Permissions.HasAdministrationRead == false)
            throw new InvalidOperationException("GitHub 未允许此令牌读取目标仓库的管理权限，请检查授权范围。");
        token.ThrowIfCancellationRequested();
        GitHubManagementCredentials.Save(address, verified.Permissions.Login, secret, shareForOwner);
        AppLog.Write(shareForOwner ? "已保存 GitHub 所有者共用令牌：" + address.Owner : "已保存 GitHub 仓库管理令牌：" + address.FullName);
        return verified with { CredentialSource = shareForOwner ? "同所有者共用令牌" : "本仓库令牌" };
    }

    internal Task<GitHubPermissionCheck> ReuseGitHubManagementTokenAsync(string? root, GitHubRepositoryAddress address,
        GitHubRepositoryAddress source, bool shareForOwner, CancellationToken token)
    {
        if (!string.Equals(address.Owner, source.Owner, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("请选择同一所有者下已保存令牌的仓库。");
        string secret = GitHubManagementCredentials.Read(source)
            ?? throw new InvalidOperationException("此仓库没有单独保存过令牌。");
        return SaveGitHubManagementTokenAsync(root, address, secret, shareForOwner, token);
    }

    private Task<GitHubRepositoryClient> CreateGitHubManagementClientAsync(string? root, GitHubRepositoryAddress address, CancellationToken token)
        => CreateGitHubClientAsync(root, address.HttpsUrl, ManagementCredentialMissing, token, ReadGitHubManagementCredential(address).Token);

    private static (string? Token, string Source) ReadGitHubManagementCredential(GitHubRepositoryAddress address)
    {
        if (GitHubManagementCredentials.Read(address) is { } repositoryToken) return (repositoryToken, "本仓库令牌");
        if (GitHubManagementCredentials.Read(address, shareForOwner: true) is { } ownerToken) return (ownerToken, "同所有者共用令牌");
        return (null, "Git 凭据管理器");
    }

    private static string ValidateManagementToken(string value)
    {
        string secret = value.Trim();
        if (secret.Length == 0 || secret.Length > 1200 || secret.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new InvalidOperationException("请填写有效的 GitHub 令牌。");
        return secret;
    }
}
