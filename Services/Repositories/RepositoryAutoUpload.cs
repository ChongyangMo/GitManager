using System.IO;
using GitManager.Models;

namespace GitManager.Services.Repositories;

public static class RepositoryAutoUpload
{
    // 返回已停止修改的全部改动；仍在编辑、存在冲突时返回 null，没有改动时返回空列表。
    public static async Task<IReadOnlyList<ChangedFile>?> ReadSettledChangesAsync(GitRepositoryService git, string root, TimeSpan quiet, CancellationToken token)
    {
        var files = await git.ReadChangesAsync(root, token);
        if (files.Count == 0) return [];
        if (files.Any(file => file.IsConflict)) return null;
        if (Remote.RemoteRepositoryPath.IsRemote(root))
        {
            TimeSpan elapsed = await git.RemoteFiles.ReadQuietDurationAsync(root, files.SelectMany(file => file.Paths), token);
            return elapsed >= quiet ? files : null;
        }
        DateTime latest = ReadLatestWriteUtc(root, files);
        return DateTime.UtcNow - latest >= quiet ? files : null;
    }

    public static DateTime ReadLatestWriteUtc(string root, IEnumerable<ChangedFile> files)
    {
        DateTime latest = DateTime.MinValue;
        foreach (var file in files)
            foreach (string relative in file.Paths)
            {
                DateTime written = LastWrite(Path.Combine(root, relative));
                if (written > latest) latest = written;
            }
        return latest;
    }

    public static TimeSpan? ComputeNextPushDelay(
        DateTime nowUtc,
        DateTime? nextScanTickUtc,
        TimeSpan scanInterval,
        TimeSpan quietDuration,
        DateTime? latestChangeWriteUtc,
        DateTime? retryAtUtc,
        bool hasUncommittedChanges,
        bool autoCommitEnabled,
        bool autoPushEnabled,
        int aheadCount)
    {
        if (!autoPushEnabled) return null;
        bool hasPendingWork = (hasUncommittedChanges && autoCommitEnabled) || aheadCount > 0;
        if (!hasPendingWork) return null;

        var interval = scanInterval < TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : scanInterval;
        var readyAt = nowUtc;
        if (retryAtUtc is { } retry && retry > readyAt) readyAt = retry;
        if (hasUncommittedChanges && latestChangeWriteUtc is { } latest && latest > DateTime.MinValue)
        {
            var settleAt = latest + (quietDuration < TimeSpan.Zero ? TimeSpan.Zero : quietDuration);
            if (settleAt > readyAt) readyAt = settleAt;
        }

        var nextTick = nextScanTickUtc ?? (nowUtc + interval);
        if (nextTick < nowUtc) nextTick = nowUtc;

        DateTime scheduled;
        if (readyAt <= nextTick) scheduled = nextTick;
        else
        {
            long steps = (long)Math.Ceiling((readyAt - nextTick).TotalSeconds / interval.TotalSeconds);
            scheduled = nextTick + TimeSpan.FromSeconds(steps * interval.TotalSeconds);
        }

        var delay = scheduled - nowUtc;
        return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
    }

    public static string FormatCountdown(TimeSpan remaining)
    {
        int totalSeconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
        if (totalSeconds < 60) return $"自动 {totalSeconds}秒";
        if (totalSeconds < 3600)
        {
            int minutes = totalSeconds / 60, seconds = totalSeconds % 60;
            return seconds == 0 ? $"自动 {minutes}分" : $"自动 {minutes}分{seconds}秒";
        }
        int hours = totalSeconds / 3600, remMinutes = (totalSeconds % 3600) / 60;
        return remMinutes == 0 ? $"自动 {hours}小时" : $"自动 {hours}小时{remMinutes}分";
    }

    public static string FormatCountdownDetail(TimeSpan remaining)
    {
        int totalSeconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
        if (totalSeconds < 60) return $"{totalSeconds} 秒后自动推送";
        if (totalSeconds < 3600)
        {
            int minutes = totalSeconds / 60, seconds = totalSeconds % 60;
            return seconds == 0 ? $"{minutes} 分钟后自动推送" : $"{minutes} 分 {seconds} 秒后自动推送";
        }
        int hours = totalSeconds / 3600, remMinutes = (totalSeconds % 3600) / 60;
        return remMinutes == 0 ? $"{hours} 小时后自动推送" : $"{hours} 小时 {remMinutes} 分后自动推送";
    }

    // 已删除的文件没有修改时间，改用所在目录的修改时间，删除文件会更新该时间。
    private static DateTime LastWrite(string path)
    {
        try
        {
            if (File.Exists(path)) return File.GetLastWriteTimeUtc(path);
            if (Directory.Exists(path)) return Directory.GetLastWriteTimeUtc(path);
            for (string? parent = Path.GetDirectoryName(path); parent is not null; parent = Path.GetDirectoryName(parent))
                if (Directory.Exists(parent)) return Directory.GetLastWriteTimeUtc(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.UtcNow; }
        return DateTime.MinValue;
    }

    public static async Task<bool> HasRemoteAsync(GitRepositoryService git, string root, CancellationToken token)
    {
        var remotes = await git.Runner.RunAsync(root, ["remote"], true, token);
        return remotes.ExitCode == 0 && remotes.Output.Trim().Length > 0;
    }

    public static string DescribeQuiet(int seconds) => seconds % 60 == 0 ? $"{seconds / 60} 分钟" : $"{seconds} 秒";
}
