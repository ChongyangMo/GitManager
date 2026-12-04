using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using GitManager.Models;
using GitManager.Services;
using GitManager.Services.Repositories;
using GitManager.ViewModels;

namespace GitManager.Views.Repositories;

public sealed class RepositoryDeletionDialog : FormWindow
{
    private readonly GitHubRepositoryDeletionTarget? _remote;
    private readonly Stopwatch _elapsed = new();
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private CancellationTokenSource? _request;
    private bool _deleting;

    public Func<GitHubRepositoryDeletionTarget?, RepositoryRemovalFeedback, Task<bool>>? DeleteAsync { get; set; }

    public RepositoryDeletionDialog(RepositoryBookmark bookmark, IReadOnlyList<string> risks, GitHubRepositoryDeletionTarget? remote)
        : base("删除仓库")
    {
        _remote = remote;
        var lines = new List<string> { bookmark.Path, "本地目录及其中的文件会移到回收站。" };
        lines.AddRange(risks);
        if (remote is null && bookmark.RemoteGroup == RepositoryRemoteGroup.ServiceCloud)
            lines.Add("远程仓库删除请在服务云发起审批。");
        ShowNote($"删除 {bookmark.Name}？", string.Join("\n\n", lines));
        if (remote is not null)
            ShowOption($"同时删除远程仓库（GitHub · {remote.Address.FullName}）", false);
        SetDestructiveSubmit("删除");
        _progressTimer.Tick += (_, _) => UpdateElapsed();
        Closing += (_, e) =>
        {
            e.Cancel = _deleting;
            if (!_deleting) _request?.Cancel();
        };
    }

    protected override async Task<bool> SubmitAsync()
    {
        if (DeleteAsync is null || _request is not null) return false;
        using var request = new CancellationTokenSource();
        _request = request;
        SubmitButton.IsEnabled = OptionBox.IsEnabled = false;
        ErrorText.Text = "";
        _elapsed.Restart();
        try
        {
            return await DeleteAsync(OptionValue ? _remote : null,
                new(ReportProgress, message => ErrorText.Text = message, request.Token));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            AppLog.Write("删除仓库未完成", ex);
            ErrorText.Text = AppLog.Clean(ex.Message);
            return false;
        }
        finally
        {
            _deleting = false;
            _request = null;
            _progressTimer.Stop();
            _elapsed.Stop();
            ProgressPanel.Visibility = Visibility.Collapsed;
            SubmissionProgressBar.IsIndeterminate = false;
            SubmitButton.IsEnabled = OptionBox.IsEnabled = CancelButton.IsEnabled = true;
        }
    }

    private void ReportProgress(string message, bool canCancel)
    {
        ProgressText.Text = message;
        UpdateElapsed();
        ProgressPanel.Visibility = Visibility.Visible;
        SubmissionProgressBar.IsIndeterminate = true;
        _progressTimer.Start();
        _deleting = !canCancel;
        CancelButton.IsEnabled = canCancel;
    }

    private void UpdateElapsed() => ProgressTime.Text = $"已用 {(int)_elapsed.Elapsed.TotalSeconds} 秒";
}
