using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace ChangeWindowsUI.Services;

internal sealed class StartupTaskService
{
    private const string TaskId = "ChangeWindowsUIDock";

    internal async Task<bool> IsEnabledAsync()
    {
        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            return task.State is StartupTaskState.Enabled
                or StartupTaskState.EnabledByPolicy;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
            or UnauthorizedAccessException
            or COMException)
        {
            return false;
        }
    }

    internal async Task<bool> SetEnabledAsync(bool enabled)
    {
        try
        {
            var task = await StartupTask.GetAsync(TaskId);

            if (enabled)
            {
                var state = await task.RequestEnableAsync();
                return state is StartupTaskState.Enabled
                    or StartupTaskState.EnabledByPolicy;
            }

            task.Disable();
            return true;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
            or UnauthorizedAccessException
            or COMException)
        {
            return false;
        }
    }
}
