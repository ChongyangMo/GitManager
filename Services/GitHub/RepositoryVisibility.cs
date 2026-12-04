namespace GitManager.Services;

public sealed partial class GitRepositoryService
{
    public async Task<GitHub.GitHubRepositoryVisibility> ReadGitHubVisibilityAsync(string root, GitHub.GitHubRepositoryAddress address, CancellationToken token = default)
    {
        using var client = await CreateGitHubManagementClientAsync(root, address, token);
        return await client.GetVisibilityAsync(address, token);
    }

    public async Task<GitHub.GitHubRepositoryVisibility> SetGitHubVisibilityAsync(string root, GitHub.GitHubRepositoryAddress address, bool isPrivate, CancellationToken token = default)
    {
        using var client = await CreateGitHubManagementClientAsync(root, address, token);
        return await client.SetVisibilityAsync(address, isPrivate, token);
    }
}
