using ChangeWindowsUI.Broker.System;

namespace ChangeWindowsUI.Core.Tests;

public sealed class SystemSurfaceControllerTests
{
    [Fact]
    public async Task Disable_journals_state_and_restore_rolls_everything_back()
    {
        var adapter = new FakeSurfaceAdapter();
        var journalPath = CreateJournalPath();
        var controller = new SystemSurfaceController(adapter, journalPath);

        try
        {
            var applied = await controller.SetEnabledAsync(true, CancellationToken.None);

            Assert.True(applied.Succeeded, applied.Error);
            Assert.True(adapter.TaskbarAutoHide);
            Assert.True(adapter.DesktopIconsHidden);
            Assert.True(File.Exists(journalPath));

            var restored = await controller.RestoreAsync(CancellationToken.None);

            Assert.True(restored.Succeeded);
            Assert.False(adapter.TaskbarAutoHide);
            Assert.False(adapter.DesktopIconsHidden);
            Assert.False(File.Exists(journalPath));
        }
        finally
        {
            DeleteJournal(journalPath);
        }
    }

    [Fact]
    public async Task Failed_desktop_icon_change_restores_taskbar_and_removes_journal()
    {
        var adapter = new FakeSurfaceAdapter
        {
            FailDesktopIcons = true,
        };
        var journalPath = CreateJournalPath();
        var controller = new SystemSurfaceController(adapter, journalPath);

        try
        {
            var result = await controller.SetEnabledAsync(true, CancellationToken.None);

            Assert.False(result.Succeeded);
            Assert.Equal(1, adapter.RestoreCalls);
            Assert.False(adapter.TaskbarAutoHide);
            Assert.False(File.Exists(journalPath));
        }
        finally
        {
            DeleteJournal(journalPath);
        }
    }

    [Fact]
    public async Task Startup_recovers_a_journal_left_by_an_interrupted_process()
    {
        var adapter = new FakeSurfaceAdapter();
        var journalPath = CreateJournalPath();
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        await File.WriteAllTextAsync(
            journalPath,
            """
            {
              "taskbarAutoHide": false,
              "desktopIconsHidden": false
            }
            """);
        adapter.TaskbarAutoHide = true;
        adapter.DesktopIconsHidden = true;
        var controller = new SystemSurfaceController(adapter, journalPath);

        try
        {
            var recovered = await controller.RecoverInterruptedStateAsync(
                CancellationToken.None);

            Assert.True(recovered, "The interrupted journal was not recovered.");
            Assert.True(adapter.RestoreCalls > 0);
            Assert.False(File.Exists(journalPath));
        }
        finally
        {
            DeleteJournal(journalPath);
        }
    }

    private static string CreateJournalPath()
    {
        return Path.Combine(
            Path.GetTempPath(),
            "ChangeWindowsUI.Tests",
            Guid.NewGuid().ToString("N"),
            "system-recovery.json");
    }

    private static void DeleteJournal(string journalPath)
    {
        var directory = Path.GetDirectoryName(journalPath);

        if (directory is not null && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class FakeSurfaceAdapter : ISystemSurfaceAdapter
    {
        public bool TaskbarAutoHide { get; set; }

        public bool DesktopIconsHidden { get; set; }

        public bool FailDesktopIcons { get; init; }

        public int RestoreCalls { get; private set; }

        public SystemSurfaceSnapshot Capture()
        {
            return new SystemSurfaceSnapshot(TaskbarAutoHide, DesktopIconsHidden);
        }

        public bool SetTaskbarAutoHide(bool enabled)
        {
            TaskbarAutoHide = enabled;
            return true;
        }

        public bool SetDesktopIconsHidden(bool hidden)
        {
            if (FailDesktopIcons)
            {
                return false;
            }

            DesktopIconsHidden = hidden;
            return true;
        }

        public bool Restore(SystemSurfaceSnapshot snapshot)
        {
            RestoreCalls++;
            TaskbarAutoHide = snapshot.TaskbarAutoHide;
            DesktopIconsHidden = snapshot.DesktopIconsHidden;
            return true;
        }
    }
}
