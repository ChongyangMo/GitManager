using GitManager.ViewModels;
using GitManager.Services.Remote;
using GitManager.Services.Repositories;

namespace GitManager.Models;

public sealed class RepositoryBookmark(string path) : ObservableObject
{
    private string? _displayName;
    private RepositorySidebarFolder? _sidebarFolder;
    private bool _usesDirectoryName;
    private bool _detectedThreeInOne;
    private bool? _threeInOneOverride;
    private string _hostLabel = "";
    private bool _hasNameConflict;
    private string _conflictHint = "";
    // null 表示配置尚未读取，空字符串表示已确认没有目标地址。
    private string? _repositoryTarget;
    private int? _pendingPushCount;
    private int _uncommittedCount;
    public int? PendingPushCount => _pendingPushCount;
    public bool HasPendingPush => _pendingPushCount is > 0;
    public string PendingPushHint => HasPendingPush ? $"有 {_pendingPushCount} 个本地提交待推送" : "";
    public int UncommittedCount => _uncommittedCount;
    public bool HasUncommittedChanges => _uncommittedCount > 0;
    public string UncommittedLabel => _uncommittedCount > 99 ? "99+" : _uncommittedCount > 0 ? _uncommittedCount.ToString() : "";
    public string UncommittedHint => HasUncommittedChanges ? $"有 {_uncommittedCount} 个未提交改动" : "";
    public void UpdatePendingPushCount(int? count)
    {
        if (!Set(ref _pendingPushCount, count, nameof(PendingPushCount))) return;
        Notify(nameof(HasPendingPush));
        Notify(nameof(PendingPushHint));
    }
    public void UpdateUncommittedCount(int count)
    {
        int normalized = Math.Max(0, count);
        if (!Set(ref _uncommittedCount, normalized, nameof(UncommittedCount))) return;
        Notify(nameof(HasUncommittedChanges));
        Notify(nameof(UncommittedLabel));
        Notify(nameof(UncommittedHint));
    }
    private string _path = Services.Repositories.RepositoryPaths.Actual(path);
    public string Path => _path;
    public bool IsRemote => RemoteRepositoryPath.IsRemote(_path);
    public string HostBadge => IsRemote ? (_hostLabel.Length > 0 ? _hostLabel : RemoteRepositoryPath.TryParse(_path, out string alias, out _) ? alias : "远端") : "";
    public string DisplayPath => IsRemote ? RemoteRepositoryPath.DisplayLocation(_path, _ => _hostLabel.Length > 0 ? _hostLabel : null) : _path;
    public void UpdateHostLabel(string? label)
    {
        if (!Set(ref _hostLabel, label?.Trim() ?? "", nameof(HostBadge))) return;
        Notify(nameof(DisplayPath));
    }
    public bool RefreshPath()
    {
        string actual = Services.Repositories.RepositoryPaths.Actual(Path);
        if (!Set(ref _path, actual, nameof(Path))) return false;
        Notify(nameof(Name));
        Notify(nameof(DefaultName));
        Notify(nameof(IsRemote));
        Notify(nameof(HostBadge));
        Notify(nameof(DisplayPath));
        return true;
    }
    public string Name => UsesDirectoryName ? RemoteRepositoryPath.FileName(Path) : DefaultName;
    internal string DefaultName => _displayName ?? RemoteRepositoryPath.FileName(Path);
    public bool UsesDirectoryName => _usesDirectoryName;
    public RepositorySidebarFolder? SidebarFolder => _sidebarFolder;
    public object SidebarGroup => (object?)SidebarFolder ?? RemoteGroup;
    public bool DetectedThreeInOne => _detectedThreeInOne;
    public bool IsThreeInOne => _threeInOneOverride ?? _detectedThreeInOne;
    public string ThreeInOneLabel => IsThreeInOne ? RepositoryMultiPlatform.ThreeInOneLabel : "";
    public string ThreeInOneHint => IsThreeInOne ? RepositoryMultiPlatform.ThreeInOneHint : "";

    internal void UpdateDetectedThreeInOne(bool detected)
    {
        bool previous = IsThreeInOne;
        if (!Set(ref _detectedThreeInOne, detected, nameof(DetectedThreeInOne))) return;
        if (previous != IsThreeInOne) NotifyThreeInOne();
    }

    internal void UpdateSidebarPreferences(RepositorySidebarFolder? folder, bool usesDirectoryName, bool? threeInOneOverride = null)
    {
        if (Set(ref _sidebarFolder, folder, nameof(SidebarFolder))) Notify(nameof(SidebarGroup));
        if (Set(ref _usesDirectoryName, usesDirectoryName, nameof(UsesDirectoryName))) Notify(nameof(Name));
        bool previous = IsThreeInOne;
        _threeInOneOverride = threeInOneOverride;
        if (previous != IsThreeInOne) NotifyThreeInOne();
    }

    private void NotifyThreeInOne()
    {
        Notify(nameof(IsThreeInOne));
        Notify(nameof(ThreeInOneLabel));
        Notify(nameof(ThreeInOneHint));
    }
    public string? RepositoryTarget => _repositoryTarget;
    internal int SidebarRefreshVersion { get; set; }
    public bool HasNameConflict { get => _hasNameConflict; private set => Set(ref _hasNameConflict, value); }
    public string ConflictHint { get => _conflictHint; private set => Set(ref _conflictHint, value); }
    public void UpdateNameConflict(IReadOnlyList<RepositoryBookmark> copies)
    {
        HasNameConflict = copies.Count > 1;
        ConflictHint = HasNameConflict ? "同名仓库，点击比较\n" + string.Join("\n", copies.Select(item => item.Path)) : Path;
    }
    public void UpdateDisplayName(string? name)
    {
        if (!Set(ref _displayName, string.IsNullOrWhiteSpace(name) ? null : name)) return;
        Notify(nameof(DefaultName));
        Notify(nameof(Name));
    }
    public void UpdateRepositoryIdentity(string remote)
        => UpdateRepositoryIdentity(remote, RepositoryDisplayName.FromRemote(remote));

    internal void UpdateRepositoryIdentity(string remote, string? name)
    {
        string target = RepositoryTargetIdentity.FromRemote(remote);
        bool nameChanged = _displayName != name;
        bool targetChanged = _repositoryTarget != target;
        _displayName = name;
        _repositoryTarget = target;
        if (nameChanged)
        {
            Notify(nameof(DefaultName));
            Notify(nameof(Name));
        }
        if (targetChanged) Notify(nameof(RepositoryTarget));
    }
    public string RemoteGroup => _remoteGroup;
    public void UpdateRemoteGroup(string group)
    {
        if (Set(ref _remoteGroup, group, nameof(RemoteGroup)) && SidebarFolder is null) Notify(nameof(SidebarGroup));
    }
    private string _remoteGroup = "";
    // 导航栏组内排序值：同一套系统的仓库相邻。
    public int ListOrder { get => _listOrder; private set => Set(ref _listOrder, value); }
    public void UpdateListOrder(int order) => ListOrder = order;
    private int _listOrder;
}

public sealed class ChangedFile(string path, string? originalPath, char indexState, char worktreeState) : ObservableObject
{
    private bool _selected;
    public string Path { get; } = path;
    public string? OriginalPath { get; } = originalPath;
    public char IndexState { get; } = indexState;
    public char WorktreeState { get; } = worktreeState;
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
    public bool IsUntracked => IndexState == '?' && WorktreeState == '?';
    public bool IsConflict => IndexState == 'U' || WorktreeState == 'U' || (IndexState, WorktreeState) is ('A', 'A') or ('D', 'D');
    public string State => IsConflict ? "冲突" : IndexState == '?' ? "新增" : IndexState == 'R' || WorktreeState == 'R' ? "重命名" : IndexState == 'D' || WorktreeState == 'D' ? "删除" : IndexState == 'A' ? "新增" : "修改";
    public string StateCode => IsConflict ? "冲" : IndexState == '?' || IndexState == 'A' ? "增" : IndexState == 'D' || WorktreeState == 'D' ? "删" : IndexState == 'R' || WorktreeState == 'R' ? "名" : "改";
    public IEnumerable<string> Paths => OriginalPath is null ? [Path] : [OriginalPath, Path];
}

public sealed record CommitInfo(string Hash, string ShortHash, string Author, string Date, string Subject, string Parents, string Message = "")
{
    public string FullMessage => string.IsNullOrEmpty(Message) ? Subject : Message.TrimEnd('\r', '\n');
    public string DisplayDate => DateTimeOffset.TryParse(Date, out var time) ? time.ToLocalTime().ToString("MM-dd HH:mm") : Date;
    public string FirstParent => Parents.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
}

public sealed record HistoryFile(string Path, string State);
public sealed record RecoveryPoint(string Hash, string Reference, string Message);
public sealed record GitResult(int ExitCode, string Output, string Error);
public sealed record RepositorySnapshot(string Branch, List<string> Branches, List<ChangedFile> Changes, List<CommitInfo> History, string Remote, string UserName, string UserEmail, bool HasHead);
public sealed record FileComparison(string Before, string After, string Patch, string BeforeLabel, string AfterLabel, string? Notice = null);
public sealed record HistoryPreview(FileComparison Comparison, List<DiffRow> Rows);
