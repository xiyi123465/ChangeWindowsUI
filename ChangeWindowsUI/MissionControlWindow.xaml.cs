using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Core.Shell;
using ChangeWindowsUI.Core.Workspaces;
using ChangeWindowsUI.Interop;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace ChangeWindowsUI;

internal sealed partial class MissionControlWindow : Window
{
    private readonly IWindowService _windowService;
    private readonly Dictionary<long, DwmThumbnailWindow> _thumbnailWindows = [];
    private readonly DispatcherQueueTimer _layoutTimer;
    private bool _visible;

    internal MissionControlWindow(
        WorkspaceShellViewModel viewModel,
        IWindowService windowService,
        IShellBrokerClient? brokerClient)
    {
        ViewModel = viewModel;
        _windowService = windowService;
        InitializeComponent();
        ConfigureWindow();

        _layoutTimer = DispatcherQueue.CreateTimer();
        _layoutTimer.Interval = TimeSpan.FromMilliseconds(250);
        _layoutTimer.IsRepeating = true;
        _layoutTimer.Tick += (_, _) => PositionThumbnails();
        RootGrid.Loaded += OnRootLoaded;
        RootGrid.KeyDown += OnKeyDown;
        Closed += OnClosed;
    }

    internal WorkspaceShellViewModel ViewModel { get; }

    internal event EventHandler? ClosedByUser;

    internal async Task ShowMissionControlAsync()
    {
        if (!_visible)
        {
            _visible = true;
            AppWindow.Show(false);
            WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));
            PositionWindow();
            WorkspaceComboBox.ItemsSource = ViewModel.Workspaces;
            SelectCurrentWorkspace();
            await RefreshAsync();
            Activate();
            _layoutTimer.Start();
        }
        else
        {
            Activate();
            await RefreshAsync();
        }
    }

    internal void HideMissionControl()
    {
        DisposeThumbnails();
        _layoutTimer.Stop();
        _visible = false;
        AppWindow.Hide();
    }

    private void ConfigureWindow()
    {
        AppWindow.IsShownInSwitchers = false;
        WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
    }

    private void OnRootLoaded(object sender, RoutedEventArgs eventArgs)
    {
        PositionWindow();
    }

    private void OnClosed(object sender, WindowEventArgs eventArgs)
    {
        DisposeThumbnails();
        _layoutTimer.Stop();
        ClosedByUser?.Invoke(this, EventArgs.Empty);
    }

    private void PositionWindow()
    {
        var area = DisplayArea.Primary.WorkArea;
        AppWindow.MoveAndResize(new RectInt32(
            area.X,
            area.Y,
            area.Width,
            area.Height));
    }

    private async Task RefreshAsync()
    {
        await ViewModel.RefreshWindowsAsync();
        UpdateSubtitle();
        PositionThumbnails();
    }

    private void UpdateSubtitle()
    {
        var count = ViewModel.GetWorkspaceWindows(ViewModel.CurrentWorkspaceId).Count;
        SubtitleText.Text = $"{ViewModel.CurrentWorkspace.Name} · {count} 个窗口";
    }

    private void PositionThumbnails()
    {
        if (!_visible || RootGrid.XamlRoot is null)
        {
            return;
        }

        var scale = RootGrid.XamlRoot.RasterizationScale;
        var parentWindow = WindowNative.GetWindowHandle(this);
        var activeHandles = new HashSet<long>();

        foreach (var card in ViewModel.GetWorkspaceWindows(ViewModel.CurrentWorkspaceId))
        {
            if (card.IsMinimizedByUser || card.IsMinimizedByShell)
            {
                continue;
            }

            var container = WindowGrid.ContainerFromItem(card) as FrameworkElement;
            var host = container is null
                ? null
                : FindDescendant<Border>(container, "ThumbnailHost");

            if (host is null || host.ActualWidth < 2 || host.ActualHeight < 2)
            {
                continue;
            }

            var transform = host.TransformToVisual(RootGrid);
            var bounds = transform.TransformBounds(
                new Windows.Foundation.Rect(0, 0, host.ActualWidth, host.ActualHeight));
            activeHandles.Add(card.Handle);

            if (!_thumbnailWindows.TryGetValue(card.Handle, out var thumbnail))
            {
                thumbnail = new DwmThumbnailWindow(parentWindow, card.Handle);
                _thumbnailWindows[card.Handle] = thumbnail;
            }

            thumbnail.Place(
                Math.Max(1, (int)Math.Round(bounds.X * scale)),
                Math.Max(1, (int)Math.Round(bounds.Y * scale)),
                Math.Max(1, (int)Math.Round(bounds.Width * scale)),
                Math.Max(1, (int)Math.Round(bounds.Height * scale)));
        }

        foreach (var staleHandle in _thumbnailWindows.Keys
                     .Where(handle => !activeHandles.Contains(handle))
                     .ToArray())
        {
            _thumbnailWindows[staleHandle].Dispose();
            _thumbnailWindows.Remove(staleHandle);
        }
    }

    private static T? FindDescendant<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        var count = VisualTreeHelper.GetChildrenCount(root);

        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);

            if (child is T match && match.Name == name)
            {
                return match;
            }

            var descendant = FindDescendant<T>(child, name);

            if (descendant is not null)
            {
                return descendant;
            }
        }

        return null;
    }

    private void DisposeThumbnails()
    {
        foreach (var thumbnail in _thumbnailWindows.Values)
        {
            thumbnail.Dispose();
        }

        _thumbnailWindows.Clear();
    }

    private async void OnWorkspaceSelectionChanged(
        object sender,
        SelectionChangedEventArgs eventArgs)
    {
        if (WorkspaceComboBox.SelectedItem is not WorkspaceDefinition workspace
            || workspace.Id == ViewModel.CurrentWorkspaceId)
        {
            return;
        }

        StatusText.Text = "正在切换工作区…";
        var result = await ViewModel.SwitchToAsync(workspace.Id);
        StatusText.Text = result.Succeeded
            ? $"已切换到 {workspace.Name}。"
            : result.Error ?? "工作区切换失败。";
        await RefreshAsync();
    }

    private async void OnAddWorkspaceClick(object sender, RoutedEventArgs eventArgs)
    {
        var name = await PromptAsync("新建工作区", "名称", $"工作区 {ViewModel.Workspaces.Count + 1}");

        if (name is not null)
        {
            var workspace = await ViewModel.CreateWorkspaceAsync(name);
            WorkspaceComboBox.ItemsSource = ViewModel.Workspaces;
            WorkspaceComboBox.SelectedItem = workspace;
        }
    }

    private async void OnRenameWorkspaceClick(object sender, RoutedEventArgs eventArgs)
    {
        var current = ViewModel.CurrentWorkspace;
        var name = await PromptAsync("重命名工作区", "名称", current.Name);

        if (name is not null && await ViewModel.RenameWorkspaceAsync(current.Id, name))
        {
            WorkspaceComboBox.ItemsSource = ViewModel.Workspaces;
            SelectCurrentWorkspace();
        }
    }

    private async void OnDeleteWorkspaceClick(object sender, RoutedEventArgs eventArgs)
    {
        var current = ViewModel.CurrentWorkspace;

        if (ViewModel.Workspaces.Count <= 1 || current.Id == "workspace-1")
        {
            StatusText.Text = "默认工作区不能删除。";
            return;
        }

        if (await ViewModel.DeleteWorkspaceAsync(current.Id))
        {
            WorkspaceComboBox.ItemsSource = ViewModel.Workspaces;
            SelectCurrentWorkspace();
            await RefreshAsync();
        }
    }

    private async void OnWindowItemClick(object sender, ItemClickEventArgs eventArgs)
    {
        if (eventArgs.ClickedItem is WindowCardViewModel card)
        {
            var window = _windowService.GetWindows()
                .FirstOrDefault(item => item.Handle.ToInt64() == card.Handle);

            if (window is not null)
            {
                _windowService.Restore(window);
                HideMissionControl();
            }
        }
    }

    private void OnWindowRightTapped(object sender, RightTappedRoutedEventArgs eventArgs)
    {
        if (sender is not FrameworkElement { Tag: long handle })
        {
            return;
        }

        var flyout = new MenuFlyout();

        foreach (var workspace in ViewModel.Workspaces)
        {
            var item = new MenuFlyoutItem
            {
                Text = $"移动到 {workspace.Name}",
                IsEnabled = workspace.Id != ViewModel.CurrentWorkspaceId,
            };
            item.Click += async (_, _) =>
            {
                ViewModel.MoveWindow(handle, workspace.Id);
                await RefreshAsync();
            };
            flyout.Items.Add(item);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());
        var closeItem = new MenuFlyoutItem
        {
            Text = "关闭窗口",
        };
        closeItem.Click += async (_, _) =>
        {
            var window = _windowService.GetWindows()
                .FirstOrDefault(item => item.Handle.ToInt64() == handle);

            if (window is not null)
            {
                _windowService.Close(window);
                await Task.Delay(250);
                await RefreshAsync();
            }
        };
        flyout.Items.Add(closeItem);

        eventArgs.Handled = true;
        flyout.ShowAt((FrameworkElement)sender, eventArgs.GetPosition((UIElement)sender));
    }

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs)
    {
        HideMissionControl();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs eventArgs)
    {
        if (eventArgs.Key == Windows.System.VirtualKey.Escape)
        {
            HideMissionControl();
            eventArgs.Handled = true;
        }
    }

    private async Task<string?> PromptAsync(string title, string header, string value)
    {
        var input = new TextBox
        {
            Text = value,
            SelectionStart = value.Length,
        };
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = title,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = header },
                    input,
                },
            },
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary
            ? input.Text
            : null;
    }

    private void SelectCurrentWorkspace()
    {
        WorkspaceComboBox.SelectedItem = ViewModel.CurrentWorkspace;
    }
}
