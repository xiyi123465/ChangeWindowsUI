using System.ComponentModel;
using System.Runtime.CompilerServices;
using ChangeWindowsUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ChangeWindowsUI.ViewModels;

public sealed class AppPickerItemViewModel : INotifyPropertyChanged
{
    private ImageSource? _icon;

    internal AppPickerItemViewModel(AppDescriptor app)
    {
        App = app;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppDescriptor App { get; }

    public string DisplayName => App.DisplayName;

    public string Initial => string.IsNullOrWhiteSpace(DisplayName)
        ? "?"
        : DisplayName[..1].ToUpperInvariant();

    public string Detail => App.IsPinned
        ? "已在 Dock 中"
        : App.Aumid is not null
            ? "Windows 应用"
            : "桌面应用";

    public bool IsPinned => App.IsPinned;

    public Visibility PinnedBadgeVisibility =>
        App.IsPinned ? Visibility.Visible : Visibility.Collapsed;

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
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconVisibility));
            OnPropertyChanged(nameof(FallbackVisibility));
        }
    }

    public Visibility IconVisibility =>
        Icon is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility FallbackVisibility =>
        Icon is null ? Visibility.Visible : Visibility.Collapsed;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
