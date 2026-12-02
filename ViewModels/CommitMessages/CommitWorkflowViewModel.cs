using GitManager.Services;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    public Task CommitAsync(bool pushAfter = false)
    {
        if (!CanWriteRepository || _disposed) return Task.CompletedTask;
        string actionTitle = pushAfter ? "正在提交并推送" : "正在提交到本地";
        return ExecuteAsync(actionTitle, async () =>
        {
            if (IsMerging)
            {
                await Git.FinishMergeAsync(Root, CommitMessage, _versions?.RemoteName);
            }
            else
            {
                var checkedPaths = CheckedChangePaths();
                var latestFiles = (await Git.ReadChangesAsync(Root)).ToArray();
                Replace(Changes, latestFiles);
                foreach (var file in Changes) file.Selected = checkedPaths.Contains(file.Path);
                SelectedChange = Changes.FirstOrDefault(file => file.Path == SelectedChange?.Path) ?? Changes.FirstOrDefault();
                Notify(nameof(ChangesTitle));
                Repository?.UpdateUncommittedCount(Changes.Count);

                if (latestFiles.Length == 0)
                {
                    Status = "没有未提交改动";
                    return;
                }

                var selected = Changes.Where(file => file.Selected).ToArray();
                if (selected.Length == 0)
                    throw new InvalidOperationException("请至少勾选一个要提交的文件。");

                string message = CommitMessage.Trim();
                if (message.Length == 0)
                    message = GitRepositoryService.DefaultCommitMessage(selected.Length);

                Status = "正在提交到本地";
                await Git.CommitAsync(Root, selected, message, _versions?.RemoteName);
            }

            CommitMessage = "";
            if (pushAfter && _versions?.HasRemote == true)
            {
                Status = "正在推送到远程";
                await FetchRemoteCoreAsync(tolerateFailure: false, createMissing: true);
                var outcome = await Git.SynchronizeVersionsAsync(Root, SelectedRemoteBranch, "sync", fetch: false);
                if (outcome.HasConflicts) ActiveTab = ChangesTab;
                await RefreshCoreAsync();
                Status = outcome.Message;
                return;
            }

            await RefreshCoreAsync();
            Status = "已提交到本地";
        });
    }
}
