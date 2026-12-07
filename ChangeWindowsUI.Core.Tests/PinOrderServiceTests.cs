using ChangeWindowsUI.Core.Docking;

namespace ChangeWindowsUI.Core.Tests;

public sealed class PinOrderServiceTests
{
    private readonly PinOrderService _service = new();

    [Fact]
    public void Move_inserts_an_app_at_the_requested_position()
    {
        var result = _service.Move(["files", "edge", "notes"], "notes", 0);

        Assert.Equal(["notes", "files", "edge"], result);
    }

    [Fact]
    public void Move_clamps_the_target_position_and_preserves_unique_ids()
    {
        var result = _service.Move(["files", "edge", "notes"], "files", 99);

        Assert.Equal(["edge", "notes", "files"], result);
        Assert.Equal(result.Count, result.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}
