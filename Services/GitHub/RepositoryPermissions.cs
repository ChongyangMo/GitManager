using GitManager.Services.GitHub;

namespace GitManager.Services;

public sealed record GitHubPermissionCheck(GitHubRepositoryPermissions Permissions, string CredentialSource);

public sealed partial class GitRepositoryService
{
    private const string ManagementCredentialMissing = "未找到 GitHub 凭据。请在设置的 GitHub 栏保存通用管理令牌。";
    private const string ManagementCredentialSource = "通用管理令牌";

    public async Task<GitHubPermissionCheck> CheckGitHubPermissionsAsync(string? root, GitHubRepositoryAddress? address, string enteredToken = "",
        CancellationToken token = default)
    {
        string? candidate = string.IsNullOrWhiteSpace(enteredToken) ? null : ValidateManagementToken(enteredToken);
        string? saved = candidate is null ? GitHubManagementCredentials.Read() : null;
        using var client = await CreateGitHubClientAsync(root, address?.HttpsUrl ?? "https://github.com/", ManagementCredentialMissing, token, candidate ?? saved);
        var permissions = await client.CheckPermissionsAsync(address, token);
        return new(permissions, candidate is not null ? "待保存令牌" : saved is not null ? ManagementCredentialSource : "Git 凭据管理器");
    }

    internal async Task<GitHubPermissionCheck> SaveGitHubManagementTokenAsync(string? root, string enteredToken, CancellationToken token)
    {
        string secret = ValidateManagementToken(enteredToken);
        var verified = await CheckGitHubPermissionsAsync(root, null, secret, token);
        if (verified.Permissions.HasDeleteScope == false)
            throw new InvalidOperationException("此 GitHub 令牌缺少 delete_repo 权限，请使用有删库权限的令牌。");
        token.ThrowIfCancellationRequested();
        GitHubManagementCredentials.Save(verified.Permissions.Login, secret);
        AppLog.Write("已保存 GitHub 通用管理令牌");
        return verified with { CredentialSource = ManagementCredentialSource };
    }

    private Task<GitHubRepositoryClient> CreateGitHubManagementClientAsync(string? root, GitHubRepositoryAddress address, CancellationToken token)
        => CreateGitHubClientAsync(root, address.HttpsUrl, ManagementCredentialMissing, token, GitHubManagementCredentials.Read());

    private static string ValidateManagementToken(string value)
    {
        string secret = value.Trim();
        if (secret.Length == 0 || secret.Length > 1200 || secret.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new InvalidOperationException("请填写有效的 GitHub 令牌。");
        return secret;
    }
}
