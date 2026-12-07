using System.Text.Json;
using System.Runtime.InteropServices;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Interop;

namespace ChangeWindowsUI.Services;

internal sealed class WindowsTaskbarService : ITaskbarService
{
    private readonly string _recoveryPath;
    private int _originalState;
    private bool _hasPendingChange;
    private bool _disposed;

    internal WindowsTaskbarService(string recoveryPath)
    {
        _recoveryPath = recoveryPath;
        RecoverInterruptedChange();
        _originalState = GetState();
        AppLog.Write("taskbar-state-read", _originalState.ToString());
    }

    public bool IsAutoHideEnabled =>
        (GetState() & NativeMethods.AbsAutoHide) != 0;

    public bool TrySetAutoHide(bool enabled)
    {
        var currentState = GetState();

        if (enabled == ((currentState & NativeMethods.AbsAutoHide) != 0))
        {
            return true;
        }

        if (!TrySaveRecoveryState(_originalState))
        {
            return false;
        }

        var targetState = enabled
            ? (int)((currentState & ~3) | NativeMethods.AbsAutoHide)
            : _originalState;

        if (SetState(targetState))
        {
            if (enabled)
            {
                _hasPendingChange = true;
            }
            else
            {
                TryDeleteRecoveryState();
                _hasPendingChange = false;
            }

            return true;
        }

        TryDeleteRecoveryState();
        return false;
    }

    public void RestoreOriginalState()
    {
        if (!_hasPendingChange)
        {
            return;
        }

        SetState(_originalState);
        TryDeleteRecoveryState();
        _hasPendingChange = false;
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

    private static int GetState()
    {
        var data = CreateData();
        var result = NativeMethods.SHAppBarMessage(NativeMethods.AbmGetState, ref data);
        return checked((int)result);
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
