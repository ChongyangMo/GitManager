using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GitManager.Models;

namespace GitManager.Views.Repositories;

public sealed class RepositorySidebarGroupStyleSelector : StyleSelector
{
    public Style? FolderStyle { get; set; }
    public Style? RemoteStyle { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container)
        => item is CollectionViewGroup { Name: RepositorySidebarFolder } ? FolderStyle : RemoteStyle;
}
