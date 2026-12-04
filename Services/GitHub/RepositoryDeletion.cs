using GitManager.Services.GitHub;

namespace GitManager.Services;

public sealed record GitHubRepositoryDeletionTarget(string RemoteName, GitHubRepositoryAddress Address);

public sealed partial class GitRepositoryService
{
    public async Task<GitHubRepositoryDeletionTarget?> ReadGitHubDeletionTargetAsync(string root, CancellationToken token = default)
    {
        string[] remotes = (await Runner.RunAsync(root, ["remote"], cancellationToken: token)).Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? remote = remotes.Contains("origin", StringComparer.Ordinal) ? "origin" : remotes.Length == 1 ? remotes[0] : null;
        if (remote is null) return null;

        var fetch = await ReadSingleGitHubAddressAsync(root, remote, push: false, token);
        if (fetch is null) return null;
        var push = await ReadSingleGitHubAddressAsync(root, remote, push: true, token);
        return string.Equals(fetch.FullName, push?.FullName, StringComparison.OrdinalIgnoreCase) ? new(remote, fetch) : null;
    }

    internal async Task DeleteGitHubRepositoryAsync(string root, GitHubRepositoryDeletionTarget target, Action<string> reportProgress, CancellationToken token)
    {
        reportProgress("正在核对 GitHub 仓库地址");
        var current = await ReadGitHubDeletionTargetAsync(root, token);
        if (current is null || current.RemoteName != target.RemoteName
            || !string.Equals(current.Address.FullName, target.Address.FullName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("远程地址已变化，请重新打开删除窗口确认。");

        reportProgress("正在读取 GitHub 登录凭据");
        using var client = await CreateGitHubClientAsync(root, current.Address, "请先通过 Git 凭据管理器登录有权删除此仓库的 GitHub 账号。", token);
        await client.DeleteAsync(current.Address, reportProgress, token);
        GitHubOptions.AutoCreateExcludedRepositories = GitHubOptions.AutoCreateExcludedRepositories.Append(current.Address.FullName)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        AppLog.Write("已删除 GitHub 仓库：" + current.Address.FullName);
    }

    private async Task<GitHubRepositoryAddress?> ReadSingleGitHubAddressAsync(string root, string remote, bool push, CancellationToken token)
    {
        string[] arguments = push ? ["remote", "get-url", "--push", "--all", "--", remote] : ["remote", "get-url", "--all", "--", remote];
        string[] urls = (await Runner.RunAsync(root, arguments, cancellationToken: token)).Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return urls.Length == 1 ? GitHubRepositoryAddress.Parse(urls[0]) : null;
    }
}
