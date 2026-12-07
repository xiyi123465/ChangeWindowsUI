using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Services;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChangeWindowsUI;

internal sealed partial class SettingsWindow : Window
{
    private readonly DockViewModel _viewModel;
    private readonly StartupTaskService _startupTaskService;
    private DispatcherQueueTimer? _saveTimer;
    private bool _loading;

    internal SettingsWindow(
        DockViewModel viewModel,
        StartupTaskService startupTaskService)
    {
        _viewModel = viewModel;
        _startupTaskService = startupTaskService;
        InitializeComponent();

        _saveTimer = DispatcherQueue.CreateTimer();
        _saveTimer.Interval = TimeSpan.FromMilliseconds(300);
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick += async (_, _) => await SaveSettingsAsync();

        Activated += OnActivated;
        SettingsRoot.Loaded += OnContentLoaded;
    }

    private async void OnActivated(object sender, WindowActivatedEventArgs eventArgs)
    {
        if (eventArgs.WindowActivationState == WindowActivationState.Deactivated)
        {
            return;
        }

        _loading = true;
        var settings = _viewModel.Settings;
        DockAutoHideToggle.IsOn = settings.DockAutoHide;
        TaskbarAutoHideToggle.IsOn = _viewModel.Settings.TaskbarAutoHide;
        ReduceMotionToggle.IsOn = settings.ReduceMotion;
        IconSizeSlider.Value = settings.IconSize;
        SpacingSlider.Value = settings.ItemSpacing;
        AnimationIntensityComboBox.SelectedIndex = settings.AnimationIntensity switch
        {
            AnimationIntensity.Subtle => 0,
            AnimationIntensity.Dramatic => 2,
            _ => 1,
        };
        StartupToggle.IsOn = await _startupTaskService.IsEnabledAsync();
        _loading = false;
    }

    private void OnContentLoaded(object sender, RoutedEventArgs eventArgs)
    {
        var scale = SettingsRoot.XamlRoot.RasterizationScale;
        var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;
        var width = Math.Min((int)(620 * scale), displayArea.WorkArea.Width - 32);
        var height = Math.Min((int)(720 * scale), displayArea.WorkArea.Height - 32);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
        PositionNearPrimaryCenter(width, height);
    }

    private void PositionNearPrimaryCenter(int width, int height)
    {
        var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;
        var left = displayArea.WorkArea.X + (displayArea.WorkArea.Width - width) / 2;
        var top = displayArea.WorkArea.Y + Math.Max(0, (displayArea.WorkArea.Height - height) / 2);
        AppWindow.Move(new Windows.Graphics.PointInt32(left, top));
    }

    private void OnSettingToggled(object sender, RoutedEventArgs eventArgs)
    {
        QueueSave();
    }

    private void OnSettingValueChanged(object sender, RangeBaseValueChangedEventArgs eventArgs)
    {
        QueueSave();
    }

    private void OnAnimationIntensityChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        QueueSave();
    }

    private async void OnStartupToggled(object sender, RoutedEventArgs eventArgs)
    {
        if (_loading || _saveTimer is null)
        {
            return;
        }

        var success = await _startupTaskService.SetEnabledAsync(StartupToggle.IsOn);

        if (!success)
        {
            _loading = true;
            StartupToggle.IsOn = await _startupTaskService.IsEnabledAsync();
            _loading = false;
            StatusText.Text = "无法修改开机启动设置，请确认应用以 MSIX 安装。";
            return;
        }

        var settings = _viewModel.Settings with
        {
            StartWithWindows = StartupToggle.IsOn,
        };
        await _viewModel.UpdateSettingsAsync(settings);
        StatusText.Text = "设置已保存。";
    }

    private void QueueSave()
    {
        var saveTimer = _saveTimer;

        if (_loading || saveTimer is null)
        {
            return;
        }

        saveTimer.Stop();
        saveTimer.Start();
    }

    private async Task SaveSettingsAsync()
    {
        var intensity = (AnimationIntensityComboBox.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "Subtle" => AnimationIntensity.Subtle,
            "Dramatic" => AnimationIntensity.Dramatic,
            _ => AnimationIntensity.Balanced,
        };
        var settings = _viewModel.Settings with
        {
            DockAutoHide = DockAutoHideToggle.IsOn,
            TaskbarAutoHide = TaskbarAutoHideToggle.IsOn,
            ReduceMotion = ReduceMotionToggle.IsOn,
            IconSize = IconSizeSlider.Value,
            ItemSpacing = SpacingSlider.Value,
            AnimationIntensity = intensity,
        };

        await _viewModel.UpdateSettingsAsync(settings);
        StatusText.Text = "设置已保存。";
    }
}
