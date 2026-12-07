using System.ComponentModel;
using ChangeWindowsUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ChangeWindowsUI.ViewModels;

internal sealed class LaunchpadTileViewModel : INotifyPropertyChanged
{
    private ImageSource? _icon;

    private LaunchpadTileViewModel(
        string id,
        string displayName,
        bool isFolder,
        AppDescriptor? app,
        IReadOnlyList<AppPickerItemViewModel> folderItems)
    {
        Id = id;
        DisplayName = displayName;
        IsFolder = isFolder;
        App = app;
        FolderItems = folderItems;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; }

    public string DisplayName { get; }

    public string Initial => string.IsNullOrWhiteSpace(DisplayName)
        ? "?"
        : DisplayName[..1].ToUpperInvariant();

    public bool IsFolder { get; }

    public bool IsPinned => App?.IsPinned == true;

    public AppDescriptor? App { get; }

    public IReadOnlyList<AppPickerItemViewModel> FolderItems { get; }

    public string FolderCount => $"{FolderItems.Count}";

    public ImageSource? Icon
    {
        get => _icon;
        internal set
        {
            if (ReferenceEquals(_icon, value))
            {
                return;
            }

            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FallbackVisibility)));
        }
    }

    public Visibility IconVisibility => !IsFolder && Icon is not null
        ? Visibility.Visible
        : Visibility.Collapsed;

    public Visibility FallbackVisibility => !IsFolder && Icon is null
        ? Visibility.Visible
        : Visibility.Collapsed;

    public Visibility FolderVisibility => IsFolder
        ? Visibility.Visible
        : Visibility.Collapsed;

    internal static LaunchpadTileViewModel AppTile(AppDescriptor app)
    {
        return new LaunchpadTileViewModel(
            app.Id,
            app.DisplayName,
            isFolder: false,
            app,
            []);
    }

    internal static LaunchpadTileViewModel FolderTile(
        LaunchpadFolderDefinition folder,
        IReadOnlyList<AppPickerItemViewModel> apps)
    {
        return new LaunchpadTileViewModel(
            folder.Id,
            folder.Name,
            isFolder: true,
            app: null,
            apps);
    }
}
