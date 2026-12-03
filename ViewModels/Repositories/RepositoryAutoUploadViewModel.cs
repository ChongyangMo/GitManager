using System.IO;
using System.Windows.Threading;
using GitManager.Services;
using GitManager.Services.CommitMessages;
using GitManager.Services.Repositories;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    private DispatcherTimer? _autoUploadTimer;
    private Task? _autoUploadScan;
    private readonly Dictionary<string, string> _autoUploadStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _autoUploadRetryAt = new(StringComparer.OrdinalIgnoreCase);

    private AutoUploadOptions AutoUpload => Settings.Value.AutoUpload;
    public string AutoUploadDescription => $"改动停止 {RepositoryAutoUpload.DescribeQuiet(AutoUpload.QuietSeconds)}后自动提交到本地";
    public string AutoPushDescription => "自动推送本地提交到远程（GitHub / 远程仓库）";
    public string AutoMergeDescription => "自动拉取并合并远程更新";
    public string AutoUploadStatus => HasRepository && (IsAutoCommitEnabled || IsAutoPushEnabled || IsAutoMergeEnabled) ? _autoUploadStates.GetValueOrDefault(Root, "") : "";
    public string GetAutoSyncStateFor(string root) =>
        (IsAutoCommitEnabledFor(root) || IsAutoPushEnabledFor(root) || IsAutoMergeEnabledFor(root))
            ? _autoUploadStates.GetValueOrDefault(root, "")
            : "已关闭";
    public string AutoSyncSummaryText
    {
        get
        {
            if (!HasRepository) return "";
            string c = IsAutoCommitEnabled ? "开" : "关";
            string p = IsAutoPushEnabled ? "开" : "关";
            string m = IsAutoMergeEnabled ? "开" : "关";
            return $"自动提交(本地)：{c} · 自动推送(远程)：{p} · 自动拉取：{m}";
        }
    }
    public string AutoSyncCompactBadge
    {
        get
        {
            int on = (AutoUpload.AutoCommitEnabled ? 1 : 0) + (AutoUpload.AutoPushEnabled ? 1 : 0) + (Settings.Value.AutoMerge.Enabled ? 1 : 0);
            if (on == 0) return "自动同步已关";
            if (on == 3) return "全自动同步";
            List<string> parts = [];
            if (AutoUpload.AutoCommitEnabled) parts.Add("提交");
            if (AutoUpload.AutoPushEnabled) parts.Add("推送");
            if (Settings.Value.AutoMerge.Enabled) parts.Add("拉取");
            return "自动:" + string.Join("·", parts);
        }
    }

    // 兼容既有接口与检查：同时控制当前仓库的自动提交与自动推送。
    public bool IsAutoUploadEnabled
    {
        get => HasRepository && IsAutoCommitEnabledFor(Root);
        set
        {
            if (!HasRepository || value == IsAutoUploadEnabled) return;
            string root = Root;
            if (value) AutoUpload.AutoCommitEnabled = true;
            ApplyRepositoryAutoSync(root, commit: value, push: value, merge: GetRepoAutoMergePreference(root));
            AppLog.Write((value ? "已开启自动上传：" : "已关闭自动上传：") + root);
            NotifyAutoUpload();
            if (value) _ = RunAutoUploadAsync();
        }
    }

    public bool IsAutoCommitEnabled
    {
        get => HasRepository && IsAutoCommitEnabledFor(Root);
        set
        {
            if (!HasRepository || value == IsAutoCommitEnabled) return;
            string root = Root;
            if (value) AutoUpload.AutoCommitEnabled = true;
            ApplyRepositoryAutoSync(root, commit: value, push: GetRepoAutoPushPreference(root), merge: GetRepoAutoMergePreference(root));
            AppLog.Write((value ? "已开启自动提交到本地：" : "已关闭自动提交到本地：") + root);
            NotifyAutoUpload();
            if (value) _ = RunAutoUploadAsync();
        }
    }

    public bool IsAutoPushEnabled
    {
        get => HasRepository && IsAutoPushEnabledFor(Root);
        set
        {
            if (!HasRepository || value == IsAutoPushEnabled) return;
            string root = Root;
            if (value) AutoUpload.AutoPushEnabled = true;
            ApplyRepositoryAutoSync(root, commit: GetRepoAutoCommitPreference(root), push: value, merge: GetRepoAutoMergePreference(root));
            AppLog.Write((value ? "已开启自动推送到远程：" : "已关闭自动推送到远程：") + root);
            NotifyAutoUpload();
            if (value) _ = RunAutoUploadAsync();
        }
    }

    public void RefreshAutoSyncSchedule()
    {
        if (_autoUploadTimer is not null)
            _autoUploadTimer.Interval = TimeSpan.FromSeconds(Math.Max(5, AutoUpload.CheckIntervalSeconds));
        _autoUploadRetryAt.Clear();
        NotifyAutoUpload();
        if (!_disposed && (AutoUpload.AutoCommitEnabled || AutoUpload.AutoPushEnabled || Settings.Value.AutoMerge.Enabled))
            _ = RunAutoUploadAsync();
    }

    private void NotifyAutoUpload()
    {
        Notify(nameof(AutoUploadDescription));
        Notify(nameof(IsAutoUploadEnabled));
        Notify(nameof(IsAutoCommitEnabled));
        Notify(nameof(IsAutoPushEnabled));
        Notify(nameof(IsAutoMergeEnabled));
        Notify(nameof(AutoUploadStatus));
        Notify(nameof(AutoSyncSummaryText));
        Notify(nameof(AutoSyncCompactBadge));
        Notify(nameof(SyncBadgeDetail));
    }

    private void StartAutoUploadMonitoring()
    {
        if (_disposed || _autoUploadTimer is not null) return;
        _autoUploadTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(Math.Max(5, AutoUpload.CheckIntervalSeconds)) };
        _autoUploadTimer.Tick += (_, _) => _ = RunAutoUploadAsync();
        _autoUploadTimer.Start();
        _ = RunAutoUploadAsync();
    }

    public Task RunAutoUploadAsync()
    {
        if (_disposed) return Task.CompletedTask;
        if (_autoUploadScan is { IsCompleted: false }) return _autoUploadScan;
        return _autoUploadScan = ScanAutoUploadAsync();
    }

    private async Task ScanAutoUploadAsync()
    {
        var roots = Settings.Value.Repositories.Concat(AutoUpload.Repositories)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(root => (IsAutoCommitEnabledFor(root) || IsAutoPushEnabledFor(root) || IsAutoMergeEnabledFor(root))
                && !Settings.Value.IgnoredRepositories.Contains(root, StringComparer.OrdinalIgnoreCase))
            .OrderBy(root => IsCurrentRepository(root) ? 0 : 1).ToArray();
        foreach (string root in roots)
        {
            if (_disposed) return;
            if ((!Services.Remote.RemoteRepositoryPath.IsRemote(root) && !Directory.Exists(root)) || _autoUploadRetryAt.TryGetValue(root, out var retry) && DateTime.UtcNow < retry) continue;
            try { await UploadRepositoryAsync(root, _lifetimeCancellation.Token); }
            catch (OperationCanceledException) when (_disposed) { return; }
            catch (Exception ex)
            {
                if (_disposed) return;
                _autoUploadRetryAt[root] = DateTime.UtcNow.AddMinutes(Math.Max(1, AutoUpload.RetryMinutes));
                string message = AppLog.Clean(ex.Message);
                SetAutoUploadState(root, $"{DateTime.Now:MM-dd HH:mm} 未完成：{message}");
                if (IsCurrentRepository(root) && !IsBusy) Status = "自动同步未完成：" + message;
                AppLog.Write("自动同步失败：" + root, ex);
            }
        }
    }

    private bool IsCurrentRepository(string root) => string.Equals(Repository?.Path, root, StringComparison.OrdinalIgnoreCase);

    private async Task UploadRepositoryAsync(string root, CancellationToken token)
    {
        // 当前仓库正在执行操作、生成说明或处理合并时，留到下一轮。
        if (IsBusy || IsCurrentRepository(root) && (IsGeneratingCommitMessage || IsMerging)) return;
        var quiet = TimeSpan.FromSeconds(Math.Max(0, AutoUpload.QuietSeconds));
        var files = await Task.Run(() => RepositoryAutoUpload.ReadSettledChangesAsync(Git, root, quiet, token), token);
        if (files is null) return;
        bool commit = IsAutoCommitEnabledFor(root), push = IsAutoPushEnabledFor(root), merge = IsAutoMergeEnabledFor(root);
        if (!commit && !push && !merge) return;
        bool hasRemote = await RepositoryAutoUpload.HasRemoteAsync(Git, root, token);
        GeneratedCommitMessage? summary = null;
        if (commit && files.Count > 0)
        {
            await Git.EnsureNoOperationAsync(root);
            summary = await Task.Run(() => new CommitMessageGenerator(Git, Settings).GenerateForCommitAsync(root, files, token), token);
        }
        else
        {
            if (files.Count > 0 && merge)
            {
                SetAutoUploadState(root, "等待提交或处理本地修改后自动合并");
                if (!push) return;
            }
            if (!hasRemote) return;
            if (!push && !merge) return;
            if (files.Count > 0 && !push) return;
            bool canMergeNow = merge && files.Count == 0;
            if (!canMergeNow && await RepositoryPushStatus.ReadAsync(Git, root) == 0) return;
        }
        if (_disposed || IsBusy || (!IsAutoCommitEnabledFor(root) && !IsAutoPushEnabledFor(root) && !IsAutoMergeEnabledFor(root))
            || Settings.Value.IgnoredRepositories.Contains(root, StringComparer.OrdinalIgnoreCase)
            || IsCurrentRepository(root) && IsGeneratingCommitMessage) return;

        // 生成说明期间可能关闭自动提交，不再提交已读取的工作区改动。
        if (summary is not null && !IsAutoCommitEnabledFor(root)) return;
        await WriteAutoUploadAsync(root, files, summary, hasRemote, token);
    }

    private void SetAutoUploadState(string root, string text)
    {
        _autoUploadStates[root] = text;
        if (IsCurrentRepository(root)) Notify(nameof(AutoUploadStatus));
    }
}
