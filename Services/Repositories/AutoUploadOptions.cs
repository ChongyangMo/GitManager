namespace GitManager.Services.Repositories;

public sealed class AutoUploadOptions
{
    // 全局开关：改动停止后自动提交到本地；与自动推送到远程独立控制。
    public bool AutoCommitEnabled { get; set; } = true;
    // 全局开关：将本地提交自动推送到远程仓库（如 GitHub、服务云）。
    public bool AutoPushEnabled { get; set; } = true;
    // 保留旧版显式开启的仓库记录；未手动关闭的仓库默认开启。
    public List<string> Repositories { get; set; } = [];
    // 关闭自动提交到本地的仓库列表（未单独开启推送时同时关闭自动推送，兼容旧配置）。
    public List<string> DisabledRepositories { get; set; } = [];
    // 关闭自动推送到远程的仓库列表（可仅自动提交到本地而不推送）。
    public List<string> PushDisabledRepositories { get; set; } = [];
    // 显式开启自动推送到远程的仓库列表（即使关闭自动提交，也可自动推送手动提交的本地版本）。
    public List<string> PushEnabledRepositories { get; set; } = [];
    // 改动文件停止修改达到此时长后才提交，避免把编辑中途的内容提交上去。
    public int QuietSeconds { get; set; } = 60;
    public int CheckIntervalSeconds { get; set; } = 30;
    // 提交或推送失败后，内容不变时等待此时长再重试，避免反复调用模型和网络。
    public int RetryMinutes { get; set; } = 10;
}
