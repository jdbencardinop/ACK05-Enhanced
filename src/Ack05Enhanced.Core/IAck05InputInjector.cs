namespace Ack05Enhanced.Core;

/// <summary>
/// Host-OS boundary that injects one synthetic keyboard or wheel event.
/// </summary>
public interface IAck05InputInjector
{
    void KeyDown(Ack05KeyboardKey key);

    void KeyUp(Ack05KeyboardKey key);

    /// <summary>Scrolls by whole notches; positive values scroll up.</summary>
    void MouseWheel(int steps);
}
