using GitManager.Models;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    public Task DiscardChangeAsync(ChangedFile file)
    {
        if (!CanWriteRepository || _disposed) return Task.CompletedTask;
        return ExecuteAsync("正在撤销改动", async () =>
        {
            await Git.DiscardFileAsync(Root, file);
            await RefreshCoreAsync();
            Status = file.IsUntracked ? "已移到回收站：" + file.Path : "已撤销改动：" + file.Path;
        });
    }

    public Task IgnoreChangeAsync(ChangedFile file)
    {
        if (!CanWriteRepository || _disposed) return Task.CompletedTask;
        return ExecuteAsync("正在加入忽略列表", async () =>
        {
            await Git.AddToGitIgnoreAsync(Root, file.Path);
            await RefreshCoreAsync();
            Status = "已加入 .gitignore：" + file.Path;
        });
    }
}
