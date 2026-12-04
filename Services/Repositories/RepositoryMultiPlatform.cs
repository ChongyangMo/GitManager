using System.IO;
using GitManager.Services.Remote;

namespace GitManager.Services.Repositories;

// 识别同一仓库中同时包含 Windows、Mac、iPhone/iPad 三端源码的项目。
public static class RepositoryMultiPlatform
{
    public const string ThreeInOneLabel = "三合一";
    public const string ThreeInOneHint = "Windows / Mac / iPhone 三合一仓库";

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", ".vscode", ".pio", ".venv", ".claude", ".build", ".codex_artifacts",
        "bin", "obj", "build", "target", "dist", "out", "output", "outputs", "publish",
        "node_modules", "vendor", "packages", "packages-feed", "artifacts", "logs", "backups", "cache", "temp"
    };

    private static readonly HashSet<string> WindowsDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "windows", "win", "win32", "wpf"
    };

    private static readonly HashSet<string> MacDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "mac", "macos", "osx"
    };

    private static readonly HashSet<string> AppleMobileDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "ios", "iphone", "ipad", "ipados"
    };

    public static bool DetectThreeInOne(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || RemoteRepositoryPath.IsRemote(path) || !Directory.Exists(path))
            return false;

        bool hasWindows = false, hasMac = false, hasAppleMobile = false;
        try
        {
            foreach (string topLevel in EnumerateRelevantDirectories(path))
            {
                InspectDirectoryName(Path.GetFileName(topLevel), ref hasWindows, ref hasMac, ref hasAppleMobile);
                if (hasWindows && hasMac && hasAppleMobile) return true;

                foreach (string nested in EnumerateRelevantDirectories(topLevel))
                {
                    InspectDirectoryName(Path.GetFileName(nested), ref hasWindows, ref hasMac, ref hasAppleMobile);
                    if (hasWindows && hasMac && hasAppleMobile) return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Write("检测三合一仓库目录结构失败：" + path, ex);
        }

        return hasWindows && hasMac && hasAppleMobile;
    }

    private static IEnumerable<string> EnumerateRelevantDirectories(string directory)
    {
        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (string child in children)
        {
            string name = Path.GetFileName(child);
            if (string.IsNullOrEmpty(name) || name.StartsWith('.') || SkippedDirectories.Contains(name))
                continue;
            yield return child;
        }
    }

    private static void InspectDirectoryName(string name, ref bool hasWindows, ref bool hasMac, ref bool hasAppleMobile)
    {
        if (WindowsDirectories.Contains(name)) hasWindows = true;
        if (MacDirectories.Contains(name)) hasMac = true;
        if (AppleMobileDirectories.Contains(name)) hasAppleMobile = true;
    }
}
