namespace ChangeWindowsUI.Core.Services;

public interface ITaskbarService : IDisposable
{
    bool IsAutoHideEnabled { get; }

    bool TrySetAutoHide(bool enabled);

    void RestoreOriginalState();
}
