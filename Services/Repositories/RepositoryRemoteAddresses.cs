using GitManager.Models;
using GitManager.Services.Repositories;

namespace GitManager.Services;

public sealed partial class GitRepositoryService
{
    internal async Task RemoveRemoteAddressAsync(string root, RemoteAddress address)
    {
        var addresses = await ReadRemoteAddressesAsync(root);
        var matching = addresses.Where(item => item.Name == address.Name && AppLog.Clean(item.Url) == address.Url).Distinct().ToArray();
        if (matching.Length != 1)
            throw new InvalidOperationException("无法确认要移除的远程地址，请刷新后重试。");

        var target = matching[0];
        var remaining = addresses.Where(item => item != target).ToArray();
        string cloudUrl = await ReadConfigAsync(root, "gitmanager.serviceCloudUrl");
        var cloudHost = RepositoryRemoteGroup.Host(cloudUrl);
        bool IsCloudAddress(RemoteAddress item) => cloudUrl.Length > 0 && (item.Url == cloudUrl
            || (cloudHost is not null && cloudHost.Equals(RepositoryRemoteGroup.Host(item.Url), StringComparison.OrdinalIgnoreCase)));

        if (remaining.Any(item => item.Name == target.Name))
            await Run(root, "config", "--local", "--fixed-value", "--unset-all", "--", $"remote.{target.Name}.url", target.Url);
        else
            await Run(root, "remote", "remove", "--", target.Name);

        if (IsCloudAddress(target) && !remaining.Any(IsCloudAddress))
        {
            var cleared = await Runner.RunAsync(root, ["config", "--local", "--unset-all", "gitmanager.serviceCloudUrl"], true);
            if (cleared.ExitCode is not (0 or 5)) throw new InvalidOperationException("清除服务云地址记录失败：" + cleared.Error);
        }
        AppLog.Write("已移除仓库远程地址：" + target.Name);
    }

    private async Task<List<RemoteAddress>> ReadRemoteAddressesAsync(string root)
    {
        var addresses = await Runner.RunAsync(root, ["config", "--get-regexp", @"^remote\..*\.url$"], true);
        if (addresses.ExitCode is not (0 or 1)) throw new InvalidOperationException("读取远程地址失败：" + addresses.Error);
        List<RemoteAddress> result = [];
        foreach (string line in addresses.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int space = line.IndexOf(' ');
            if (space < "remote..url".Length) continue;
            result.Add(new(line["remote.".Length..(space - ".url".Length)], line[(space + 1)..].Trim()));
        }
        return result;
    }
}
