namespace GitManager.Services.Repositories;

public sealed class AutoMergeOptions
{
    // 全局开关：自动拉取并合并远程更新。
    public bool Enabled { get; set; } = true;
    // 默认合并远程更新，手动关闭后按仓库保存。
    public List<string> DisabledRepositories { get; set; } = [];
}
