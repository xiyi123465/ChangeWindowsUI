using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Interop;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace ChangeWindowsUI;

internal sealed partial class DockPreviewWindow : Window
{
    private const int CardWidth = 220;
    private const int CardHeight = 132;
    private readonly IWindowService _windowService;
    private readonly List<ThumbnailEntry> _thumbnails = [];
    private readonly DispatcherQueueTimer _hideTimer;

    internal DockPreviewWindow(IWindowService windowService)
    {
        _windowService = windowService;
        InitializeComponent();
        AppWindow.IsShownInSwitchers = false;
        WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));
        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(240);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) =>
        {
            if (!PointerInside)
            {
                HidePreview();
            }
        };

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
    }

    internal bool PointerInside { get; private set; }

    internal bool IsVisible => AppWindow.IsVisible;

    internal void ShowFor(
        DockItemViewModel item,
        RectInt32 dockIconBounds,
        RectInt32 dockBounds,
        RectInt32 workArea,
        double rasterizationScale)
    {
        ClearThumbnails();
        ApplicationNameText.Text = item.DisplayName;
        var visibleWindows = item.Windows
            .OrderByDescending(window => !window.IsMinimized)
            .ThenByDescending(window => window.ActivationSequence)
            .Take(3)
            .ToArray();
        var width = Math.Max(244, visibleWindows.Length * (CardWidth + 8) + 16);
        var height = CardHeight + 70;
        var x = dockIconBounds.X + dockIconBounds.Width / 2 - width / 2;
        x = Math.Clamp(x, workArea.X + 8, workArea.X + workArea.Width - width - 8);
        var y = Math.Max(workArea.Y + 8, dockBounds.Y - height - 8);
        AppWindow.Show(false);
        WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        RootGrid.UpdateLayout();

        foreach (var window in visibleWindows)
        {
            var button = new Button
            {
                Width = CardWidth,
                Height = CardHeight,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(10),
                Tag = window,
            };
            var fallback = new Grid
            {
                Background = new SolidColorBrush(
                    Microsoft.UI.ColorHelper.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                Children =
                {
                    new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(window.Title)
                            ? item.DisplayName
                            : window.Title,
                        Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                        TextWrapping = TextWrapping.Wrap,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(12),
                    },
                },
            };
            button.Content = fallback;
            button.Click += (_, _) =>
            {
                _windowService.Restore(window);
                HidePreview();
            };
            PreviewCards.Children.Add(button);
            var thumbnail = new DwmThumbnailWindow(
                nint.Zero,
                window.Handle.ToInt64(),
                topLevel: true);
            _thumbnails.Add(new ThumbnailEntry(window, button, thumbnail));
        }

        RootGrid.UpdateLayout();
        PositionThumbnails(rasterizationScale);
    }

    internal void PositionThumbnails(double rasterizationScale)
    {
        if (!IsVisible)
        {
            return;
        }

        var windowPosition = AppWindow.Position;

        foreach (var entry in _thumbnails)
        {
            if (!entry.Thumbnail.IsAvailable
                || entry.Button.XamlRoot is null)
            {
                continue;
            }

            var transform = entry.Button.TransformToVisual(RootGrid);
            var bounds = transform.TransformBounds(
                new Windows.Foundation.Rect(
                    0,
                    0,
                    entry.Button.ActualWidth,
                    entry.Button.ActualHeight));
            entry.Thumbnail.Place(
                windowPosition.X + (int)Math.Round(bounds.X * rasterizationScale),
                windowPosition.Y + (int)Math.Round(bounds.Y * rasterizationScale),
                Math.Max(1, (int)Math.Round(bounds.Width * rasterizationScale)),
                Math.Max(1, (int)Math.Round(bounds.Height * rasterizationScale)));
        }
    }

    internal void HidePreview()
    {
        ClearThumbnails();
        AppWindow.Hide();
    }

    private void ClearThumbnails()
    {
        foreach (var entry in _thumbnails)
        {
            entry.Thumbnail.Dispose();
        }

        _thumbnails.Clear();
        PreviewCards.Children.Clear();
    }

    private void OnPointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs eventArgs)
    {
        PointerInside = true;
        _hideTimer.Stop();
    }

    private void OnPointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs eventArgs)
    {
        PointerInside = false;
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private sealed record ThumbnailEntry(
        WindowDescriptor Window,
        Button Button,
        DwmThumbnailWindow Thumbnail);
}
