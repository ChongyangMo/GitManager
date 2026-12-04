using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories;

namespace GitManager.Views.Repositories;

public sealed class RepositoryDeletionDialog : FormWindow
{
    public RepositoryDeletionDialog(RepositoryBookmark bookmark, IReadOnlyList<string> risks, GitHubRepositoryDeletionTarget? remote)
        : base("删除仓库")
    {
        var lines = new List<string> { bookmark.Path, "本地目录及其中的文件会移到回收站。" };
        lines.AddRange(risks);
        if (remote is null && bookmark.RemoteGroup == RepositoryRemoteGroup.ServiceCloud)
            lines.Add("远程仓库删除请在服务云发起审批。");
        ShowNote($"删除 {bookmark.Name}？", string.Join("\n\n", lines));
        if (remote is not null)
            ShowOption($"同时删除远程仓库（GitHub · {remote.Address.FullName}）", false);
        SetDestructiveSubmit("删除");
    }
}
