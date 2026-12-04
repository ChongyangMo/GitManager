using GitManager.ViewModels;

namespace GitManager.Models;

public sealed class RepositorySidebarFolder : ObservableObject
{
    private string _name = "";
    private bool _isExpanded = true;

    public string Name { get => _name; set => Set(ref _name, value); }
    public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }
    public List<string> Repositories { get; set; } = [];
    internal bool IsArchive { get; init; }
}
