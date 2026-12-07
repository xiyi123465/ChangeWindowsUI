using System.ComponentModel;
using System.Runtime.CompilerServices;
using ChangeWindowsUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ChangeWindowsUI.ViewModels;

public sealed class DockItemViewModel : INotifyPropertyChanged
{
    private BitmapImage? _icon;
    private bool _isRunning;
    private bool _isPinned;
    private double _iconSize;
    private IReadOnlyList<WindowDescriptor> _windows = [];

    internal DockItemViewModel(AppDescriptor app, double iconSize)
    {
        App = app;
        _isPinned = app.IsPinned;
        _iconSize = iconSize;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppDescriptor App { get; private set; }

    public string Id => App.Id;

    public string DisplayName => App.DisplayName;

    public string Initial => string.IsNullOrWhiteSpace(DisplayName)
        ? "?"
        : DisplayName[..1].ToUpperInvariant();

    public BitmapImage? Icon
    {
        get => _icon;
        internal set
        {
            if (SetField(ref _icon, value))
            {
                OnPropertyChanged(nameof(IconVisibility));
                OnPropertyChanged(nameof(FallbackVisibility));
            }
        }
    }

    public Visibility IconVisibility => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility FallbackVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;

    public bool IsRunning
    {
        get => _isRunning;
        internal set
        {
            if (SetField(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(RunningVisibility));
            }
        }
    }

    public Visibility RunningVisibility => IsRunning ? Visibility.Visible : Visibility.Collapsed;

    public bool IsPinned
    {
        get => _isPinned;
        internal set => SetField(ref _isPinned, value);
    }

    public double IconSize
    {
        get => _iconSize;
        internal set
        {
            if (SetField(ref _iconSize, value))
            {
                OnPropertyChanged(nameof(ContainerSize));
            }
        }
    }

    public double ContainerSize => IconSize + 18;

    public IReadOnlyList<WindowDescriptor> Windows
    {
        get => _windows;
        internal set
        {
            if (SetField(ref _windows, value))
            {
                IsRunning = value.Count > 0;
            }
        }
    }

    internal void Update(AppDescriptor app, IReadOnlyList<WindowDescriptor> windows)
    {
        App = app;
        Windows = windows;
        OnPropertyChanged(nameof(App));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Initial));
    }

    private bool SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
