using GitManager.Models;

namespace GitManager.ViewModels;

public sealed partial class MainViewModel
{
    private readonly RepositorySidebarFolder _archiveFolder = new() { Name = "归档", IsArchive = true, IsExpanded = false };

    public IReadOnlyList<RepositorySidebarFolder> RepositoryFolders => Settings.Value.RepositoryFolders;

    private void ApplyRepositorySidebarPreferences(RepositoryBookmark bookmark)
    {
        var folder = Settings.Value.ArchivedRepositories.Contains(bookmark.Path, StringComparer.OrdinalIgnoreCase)
            ? _archiveFolder
            : RepositoryFolders.FirstOrDefault(item => item.Repositories.Contains(bookmark.Path, StringComparer.OrdinalIgnoreCase));
        bool useDirectoryName = Settings.Value.RepositoryDirectoryNames.Contains(bookmark.Path, StringComparer.OrdinalIgnoreCase);
        bool? threeInOneOverride = Settings.Value.RepositoryThreeInOneOverrides.TryGetValue(bookmark.Path, out bool enabled) ? enabled : null;
        bookmark.UpdateSidebarPreferences(folder, useDirectoryName, threeInOneOverride);
    }

    public void SetRepositoryArchived(RepositoryBookmark bookmark, bool archived)
    {
        if ((bookmark.SidebarFolder == _archiveFolder) == archived || !Repositories.Contains(bookmark)) return;

        var previous = Settings.Value.ArchivedRepositories;
        Settings.Value.ArchivedRepositories = archived
            ? [.. previous, bookmark.Path]
            : previous.Where(path => !string.Equals(path, bookmark.Path, StringComparison.OrdinalIgnoreCase)).ToList();
        SaveRepositoryOrganization(() => Settings.Value.ArchivedRepositories = previous);
        ApplyRepositorySidebarPreferences(bookmark);
    }

    public string? ValidateRepositoryFolderName(string name, RepositorySidebarFolder? current = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return "请输入文件夹名称。";
        return RepositoryFolders.Any(folder => folder != current && string.Equals(folder.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? "已有同名文件夹。" : null;
    }

    public RepositorySidebarFolder CreateRepositoryFolder(string name)
    {
        if (ValidateRepositoryFolderName(name) is { } error) throw new InvalidOperationException(error);
        var folder = new RepositorySidebarFolder { Name = name.Trim() };
        Settings.Value.RepositoryFolders.Add(folder);
        SaveRepositoryOrganization(() => Settings.Value.RepositoryFolders.Remove(folder));
        Notify(nameof(RepositoryFolders));
        return folder;
    }

    public void RenameRepositoryFolder(RepositorySidebarFolder folder, string name)
    {
        if (ValidateRepositoryFolderName(name, folder) is { } error) throw new InvalidOperationException(error);
        string previous = folder.Name;
        folder.Name = name.Trim();
        SaveRepositoryOrganization(() => folder.Name = previous);
    }

    public void RemoveRepositoryFolder(RepositorySidebarFolder folder)
    {
        int index = Settings.Value.RepositoryFolders.IndexOf(folder);
        if (index < 0) return;
        Settings.Value.RepositoryFolders.RemoveAt(index);
        SaveRepositoryOrganization(() => Settings.Value.RepositoryFolders.Insert(index, folder));
        foreach (var bookmark in Repositories.Where(item => item.SidebarFolder == folder)) ApplyRepositorySidebarPreferences(bookmark);
        Notify(nameof(RepositoryFolders));
    }

    public void SetRepositoryFolderExpanded(RepositorySidebarFolder folder, bool expanded)
    {
        bool previous = folder.IsExpanded;
        folder.IsExpanded = expanded;
        if (!folder.IsArchive) SaveRepositoryOrganization(() => folder.IsExpanded = previous);
    }

    public void MoveRepositoryToFolder(RepositoryBookmark bookmark, RepositorySidebarFolder? folder)
    {
        var previousFolder = bookmark.SidebarFolder;
        if (previousFolder == folder || previousFolder == _archiveFolder) return;
        if (folder is not null && !RepositoryFolders.Contains(folder)) throw new InvalidOperationException("文件夹已移除。");
        var previousMembers = previousFolder?.Repositories;
        var destinationMembers = folder?.Repositories;
        if (previousFolder is not null)
            previousFolder.Repositories = previousFolder.Repositories.Where(path => !string.Equals(path, bookmark.Path, StringComparison.OrdinalIgnoreCase)).ToList();
        if (folder is not null) folder.Repositories = [.. folder.Repositories, bookmark.Path];
        SaveRepositoryOrganization(() =>
        {
            if (previousFolder is not null) previousFolder.Repositories = previousMembers!;
            if (folder is not null) folder.Repositories = destinationMembers!;
        });
        ApplyRepositorySidebarPreferences(bookmark);
    }

    public void SetRepositoryDirectoryName(RepositoryBookmark bookmark, bool enabled)
    {
        var previous = Settings.Value.RepositoryDirectoryNames;
        var names = previous.Where(path => !string.Equals(path, bookmark.Path, StringComparison.OrdinalIgnoreCase)).ToList();
        if (enabled) names.Add(bookmark.Path);
        Settings.Value.RepositoryDirectoryNames = names;
        SaveRepositoryOrganization(() => Settings.Value.RepositoryDirectoryNames = previous);
        ApplyRepositorySidebarPreferences(bookmark);
    }

    public void SetRepositoryThreeInOne(RepositoryBookmark bookmark, bool enabled)
    {
        var previous = new Dictionary<string, bool>(Settings.Value.RepositoryThreeInOneOverrides, StringComparer.OrdinalIgnoreCase);
        var updated = new Dictionary<string, bool>(previous, StringComparer.OrdinalIgnoreCase);
        if (enabled == bookmark.DetectedThreeInOne) updated.Remove(bookmark.Path);
        else updated[bookmark.Path] = enabled;
        Settings.Value.RepositoryThreeInOneOverrides = updated;
        SaveRepositoryOrganization(() => Settings.Value.RepositoryThreeInOneOverrides = previous);
        ApplyRepositorySidebarPreferences(bookmark);
    }

    private void SaveRepositoryOrganization(Action rollback)
    {
        try { Settings.Save(); }
        catch
        {
            rollback();
            throw;
        }
    }
}
