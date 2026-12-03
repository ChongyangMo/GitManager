using GitManager.Services;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    public bool GetRepoAutoCommitPreference(string root) =>
        !AutoUpload.DisabledRepositories.Contains(root, StringComparer.OrdinalIgnoreCase);

    public bool GetRepoAutoPushPreference(string root) =>
        !AutoUpload.PushDisabledRepositories.Contains(root, StringComparer.OrdinalIgnoreCase)
        && (AutoUpload.PushEnabledRepositories.Contains(root, StringComparer.OrdinalIgnoreCase)
            || !AutoUpload.DisabledRepositories.Contains(root, StringComparer.OrdinalIgnoreCase));

    public bool GetRepoAutoMergePreference(string root) =>
        !Settings.Value.AutoMerge.DisabledRepositories.Contains(root, StringComparer.OrdinalIgnoreCase);

    public bool IsAutoCommitEnabledFor(string root) => AutoUpload.AutoCommitEnabled && GetRepoAutoCommitPreference(root);
    public bool IsAutoPushEnabledFor(string root) => AutoUpload.AutoPushEnabled && GetRepoAutoPushPreference(root);
    public bool IsAutoMergeEnabledFor(string root) => Settings.Value.AutoMerge.Enabled && GetRepoAutoMergePreference(root);

    public void ApplyRepositoryAutoSync(string root, bool commit, bool push, bool merge, bool save = true)
    {
        AutoUpload.DisabledRepositories.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
        AutoUpload.PushDisabledRepositories.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
        AutoUpload.PushEnabledRepositories.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
        if (!commit)
        {
            AutoUpload.DisabledRepositories.Add(root);
            AutoUpload.Repositories.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
            if (push) AutoUpload.PushEnabledRepositories.Add(root);
        }
        else if (!push)
        {
            AutoUpload.PushDisabledRepositories.Add(root);
        }

        var mergeDisabled = Settings.Value.AutoMerge.DisabledRepositories;
        mergeDisabled.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
        if (!merge) mergeDisabled.Add(root);

        _autoUploadStates.Remove(root);
        _autoUploadRetryAt.Remove(root);
        if (save) Settings.Save();
    }

    public bool IsAutoMergeEnabled
    {
        get => HasRepository && IsAutoMergeEnabledFor(Root);
        set
        {
            if (!HasRepository || value == IsAutoMergeEnabled) return;
            string root = Root;
            var disabled = Settings.Value.AutoMerge.DisabledRepositories;
            if (value)
            {
                Settings.Value.AutoMerge.Enabled = true;
                disabled.RemoveAll(path => string.Equals(path, root, StringComparison.OrdinalIgnoreCase));
            }
            else if (!disabled.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                disabled.Add(root);
            }
            _autoUploadStates.Remove(root);
            _autoUploadRetryAt.Remove(root);
            Settings.Save();
            AppLog.Write((value ? "已开启自动拉取合并：" : "已关闭自动拉取合并：") + root);
            NotifyAutoUpload();
            if (value) _ = RunAutoUploadAsync();
        }
    }
}
