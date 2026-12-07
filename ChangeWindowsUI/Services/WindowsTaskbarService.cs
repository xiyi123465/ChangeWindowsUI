using System.Text.Json;
using System.Runtime.InteropServices;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Interop;

namespace ChangeWindowsUI.Services;

internal sealed class WindowsTaskbarService : ITaskbarService
{
    private readonly string _recoveryPath;
    private int? _originalState;
    private bool _disposed;

    internal WindowsTaskbarService(string recoveryPath)
    {
        _recoveryPath = recoveryPath;
        RecoverInterruptedChange();
        _originalState = GetState();
    }

    public bool IsAutoHideEnabled =>
        GetState() is int state
        && (state & NativeMethods.AbsAutoHide) != 0;

    public bool TrySetAutoHide(bool enabled)
    {
        var currentState = GetState();

        if (currentState is null)
        {
            return false;
        }

        if (enabled == ((currentState.Value & NativeMethods.AbsAutoHide) != 0))
        {
            return true;
        }

        if (_originalState is null)
        {
            _originalState = currentState;
        }

        if (!TrySaveRecoveryState(_originalState.Value))
        {
            return false;
        }

        var targetState = enabled
            ? (int)((currentState.Value & ~3) | NativeMethods.AbsAutoHide)
            : _originalState.Value;

        if (SetState(targetState))
        {
            if (!enabled)
            {
                TryDeleteRecoveryState();
            }

            return true;
        }

        return false;
    }

    public void RestoreOriginalState()
    {
        if (_originalState is null)
        {
            return;
        }

        SetState(_originalState.Value);
        TryDeleteRecoveryState();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        RestoreOriginalState();
        _disposed = true;
    }

    private void RecoverInterruptedChange()
    {
        try
        {
            if (!File.Exists(_recoveryPath))
            {
                return;
            }

            var snapshot = JsonSerializer.Deserialize<RecoverySnapshot>(
                File.ReadAllText(_recoveryPath));

            if (snapshot is not null && SetState(snapshot.OriginalState))
            {
                TryDeleteRecoveryState();
            }
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
        }
    }

    private bool TrySaveRecoveryState(int state)
    {
        try
        {
            var directory = Path.GetDirectoryName(_recoveryPath);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                _recoveryPath,
                JsonSerializer.Serialize(new RecoverySnapshot(state)));
            return true;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void TryDeleteRecoveryState()
    {
        try
        {
            if (File.Exists(_recoveryPath))
            {
                File.Delete(_recoveryPath);
            }
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException)
        {
        }
    }

    private static int? GetState()
    {
        var data = CreateData();
        var result = NativeMethods.SHAppBarMessage(NativeMethods.AbmGetState, ref data);
        return result == 0 ? null : data.Parameter.ToInt32();
    }

    private static bool SetState(int state)
    {
        var data = CreateData();
        data.Parameter = state;
        var changed = NativeMethods.SHAppBarMessage(NativeMethods.AbmSetState, ref data) != 0;
        AppLog.Write("taskbar-state-change", $"state={state},changed={changed}");
        return changed;
    }

    private static NativeMethods.AppBarData CreateData()
    {
        return new NativeMethods.AppBarData
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.AppBarData>(),
        };
    }

    private sealed record RecoverySnapshot(int OriginalState);
}
