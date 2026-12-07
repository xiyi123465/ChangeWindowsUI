namespace ChangeWindowsUI.Core.Layout;

public static class DockMagnification
{
    public static double CalculateScale(
        double distance,
        double influenceRadius,
        double maximumAdditionalScale)
    {
        if (influenceRadius <= 0 || maximumAdditionalScale <= 0)
        {
            return 1;
        }

        var normalizedDistance = Math.Clamp(distance / influenceRadius, 0, 1);
        var wave = 0.5 * (1 + Math.Cos(Math.PI * normalizedDistance));
        return 1 + maximumAdditionalScale * wave;
    }
}
