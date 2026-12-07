using System.Text.Json;
using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Broker.System;

public sealed record SystemSurfaceSnapshot(
    bool TaskbarAutoHide,
    bool DesktopIconsHidden);

public interface ISystemSurfaceAdapter
{
    SystemSurfaceSnapshot Capture();

    bool SetTaskbarAutoHide(bool enabled);

    bool SetDesktopIconsHidden(bool hidden);

    bool Restore(SystemSurfaceSnapshot snapshot);
}

public sealed class SystemSurfaceController
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
        };
    private readonly ISystemSurfaceAdapter _adapter;
    private readonly string _journalPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SystemSurfaceController(ISystemSurfaceAdapter adapter, string journalPath)
    {
        _adapter = adapter;
        _journalPath = journalPath;
    }

    public string JournalPath => _journalPath;

    public async Task<SystemSurfaceOperationResult> SetEnabledAsync(
        bool enabled,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (!enabled)
            {
                var restoreResult = await RestoreCoreAsync(cancellationToken);
                BrokerLog.Write(
                    "system-surfaces-disabled",
                    restoreResult.Succeeded.ToString());
                return restoreResult;
            }

            if (File.Exists(_journalPath))
            {
                await RestoreCoreAsync(cancellationToken);
            }

            var snapshot = _adapter.Capture();
            await SaveJournalAsync(snapshot, cancellationToken);

            if (!_adapter.SetTaskbarAutoHide(true)
                || !_adapter.SetDesktopIconsHidden(true))
            {
                _adapter.Restore(snapshot);
                TryDeleteJournal();
                BrokerLog.Write("system-surfaces-enable-failed");
                return new SystemSurfaceOperationResult(
                    false,
                    null,
                    "Windows rejected one or more shell surface changes.");
            }

            BrokerLog.Write("system-surfaces-enabled", _journalPath);
            return new SystemSurfaceOperationResult(
                true,
                new ChangeWindowsUI.Core.Shell.SystemStateMessage(
                    true,
                    true,
                    _journalPath),
                null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<SystemSurfaceOperationResult> RestoreAsync(
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            return await RestoreCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RecoverInterruptedStateAsync(
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (!File.Exists(_journalPath))
            {
                return false;
            }

            return (await RestoreCoreAsync(cancellationToken)).Succeeded;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SystemSurfaceOperationResult> RestoreCoreAsync(
        CancellationToken cancellationToken)
    {
        if (!File.Exists(_journalPath))
        {
            return new SystemSurfaceOperationResult(
                true,
                new ChangeWindowsUI.Core.Shell.SystemStateMessage(
                    false,
                    false,
                    _journalPath),
                null);
        }

        try
        {
            SystemSurfaceSnapshot? snapshot;

            await using (var stream = File.OpenRead(_journalPath))
            {
                snapshot = await JsonSerializer.DeserializeAsync<SystemSurfaceSnapshot>(
                    stream,
                    SerializerOptions,
                    cancellationToken);
            }

            if (snapshot is null || !_adapter.Restore(snapshot))
            {
                BrokerLog.Write("system-surfaces-restore-failed", _journalPath);
                return new SystemSurfaceOperationResult(
                    false,
                    null,
                    "The original Windows shell state could not be restored.");
            }

            TryDeleteJournal();
            BrokerLog.Write("system-surfaces-restored", _journalPath);
            return new SystemSurfaceOperationResult(
                true,
                new ChangeWindowsUI.Core.Shell.SystemStateMessage(
                    snapshot.TaskbarAutoHide,
                    snapshot.DesktopIconsHidden,
                    _journalPath),
                null);
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            return new SystemSurfaceOperationResult(false, null, exception.Message);
        }
    }

    private async Task SaveJournalAsync(
        SystemSurfaceSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_journalPath);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = $"{_journalPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    snapshot,
                    SerializerOptions,
                    cancellationToken);
            }

            File.Move(temporaryPath, _journalPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private void TryDeleteJournal()
    {
        if (File.Exists(_journalPath))
        {
            File.Delete(_journalPath);
        }
    }
}
