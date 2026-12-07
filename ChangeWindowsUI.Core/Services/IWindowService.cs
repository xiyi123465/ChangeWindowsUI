using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Services;

public interface IWindowService : IDisposable
{
    event EventHandler? WindowsChanged;

    nint ForegroundWindow { get; }

    IReadOnlyList<WindowDescriptor> GetWindows();

    bool IsForegroundWindowFullscreen();

    void Activate(WindowDescriptor window);

    void Restore(WindowDescriptor window);

    void Minimize(WindowDescriptor window);

    void Close(WindowDescriptor window);
}
