using Ack05Enhanced.Core;

namespace Ack05Enhanced.MacOS;

/// <summary>Presentation only. All coordinates are screen points, including negative display origins.</summary>
public static class MacRadialOverlay
{
    public const int Size = 520;
    private const int Margin = 16;

    public static (double X, double Y, double Side) Place(
        Ack05RadialMenuPosition position, double pointerX, double pointerY,
        double left, double bottom, double width, double height)
    {
        var shortest = Math.Min(width, height);
        var margin = Math.Min(Margin, shortest / 4);
        var side = Math.Min(Size, shortest - 2 * margin);
        double Origin(double pointer, double start, double length)
        {
            var center = position == Ack05RadialMenuPosition.ActiveMonitorCenter
                ? start + length / 2 : pointer;
            return Math.Clamp(center - side / 2, start + margin,
                start + Math.Max(margin, length - margin - side));
        }

        return (Origin(pointerX, left, width), Origin(pointerY, bottom, height), side);
    }

    public static Ack05RadialMenuState Preview(Ack05RadialMenuDefinition menu, int selectedIndex)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(selectedIndex, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(selectedIndex, menu.Segments.Length);
        return new Ack05RadialMenuState(true, menu.Id, menu.Name, menu.Position,
            menu.Segments.Select(segment => segment.Label).ToArray(),
            menu.Segments.Select(segment => segment.Action.Kind).ToArray(), selectedIndex);
    }
}
