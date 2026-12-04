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
        string? saved = candidate is null ? GitHubManagementCredentials.Read(address) : null;
        using var client = await CreateGitHubClientAsync(root, address.HttpsUrl, ManagementCredentialMissing, token, candidate ?? saved);
        var permissions = await client.CheckPermissionsAsync(address, token);
        return new(permissions, candidate is not null ? "待保存令牌" : saved is not null ? "本仓库令牌" : "Git 凭据管理器");
    }

    internal async Task<GitHubPermissionCheck> SaveGitHubManagementTokenAsync(string? root, GitHubRepositoryAddress address, string enteredToken,
        CancellationToken token)
    {
        string secret = ValidateManagementToken(enteredToken);
        var verified = await CheckGitHubPermissionsAsync(root, address, secret, token);
        if (!verified.Permissions.HasAdmin)
            throw new InvalidOperationException("此令牌未获得目标仓库的管理员权限。");
        token.ThrowIfCancellationRequested();
        GitHubManagementCredentials.Save(address, verified.Permissions.Login, secret);
        AppLog.Write("已保存 GitHub 仓库管理令牌：" + address.FullName);
        return verified with { CredentialSource = "本仓库令牌" };
    }

    private Task<GitHubRepositoryClient> CreateGitHubManagementClientAsync(string? root, GitHubRepositoryAddress address, CancellationToken token)
        => CreateGitHubClientAsync(root, address.HttpsUrl, ManagementCredentialMissing, token, GitHubManagementCredentials.Read(address));

    private static string ValidateManagementToken(string value)
    {
        string secret = value.Trim();
        if (secret.Length == 0 || secret.Length > 1200 || secret.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new InvalidOperationException("请填写有效的 GitHub 令牌。");
        return secret;
    }
}
