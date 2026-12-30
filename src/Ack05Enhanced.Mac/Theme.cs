using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac;

/// <summary>
/// The "instrument" palette shared with the Windows editor, plus a dark variant.
/// Colors are dynamic, so they follow the window's effective appearance.
/// </summary>
internal static class Theme
{
    internal static readonly NSColor Canvas = Dynamic("Canvas", 0xE2E3E1, 0x1B1C1B);
    internal static readonly NSColor Surface = Dynamic("Surface", 0xF2F2F0, 0x242524);
    internal static readonly NSColor Raised = Dynamic("Raised", 0xF9F9F7, 0x2D2E2C);
    internal static readonly NSColor Ink = Dynamic("Ink", 0x111211, 0xECECE8);
    internal static readonly NSColor OnInk = Dynamic("OnInk", 0xFFFFFF, 0x111211);
    internal static readonly NSColor OnInkMuted = Dynamic("OnInkMuted", 0xDCDCD9, 0x3B3C39);
    internal static readonly NSColor Muted = Dynamic("Muted", 0x5B5C59, 0xA4A5A0);
    internal static readonly NSColor Border = Dynamic("Border", 0xBEBFBB, 0x4B4C49);
    internal static readonly NSColor SoftBorder = Dynamic("SoftBorder", 0xCFD0CC, 0x3A3B39);
    internal static readonly NSColor Disabled = Dynamic("Disabled", 0x9D9E9A, 0x6A6B67);
    internal static readonly NSColor Hint = Dynamic("Hint", 0xECEDEA, 0x2A2B29);
    internal static readonly NSColor KeyHover = Dynamic("KeyHover", 0xFFFFFF, 0x383936);
    internal static readonly NSColor LiveOn = Dynamic("LiveOn", 0x2F8F4E, 0x4CC173);
    internal static readonly NSColor LiveWarn = Dynamic("LiveWarn", 0xB7791F, 0xE0A44A);
    internal static readonly NSColor LiveError = Dynamic("LiveError", 0xC2412D, 0xF06A55);

    internal const float PanelRadius = 18;

    internal static NSFont Mono(nfloat size, bool bold = false) =>
        NSFont.MonospacedSystemFont(size, bold ? NSFontWeight.Semibold : NSFontWeight.Regular)!;

    internal static NSFont Body => Mono(12);

    internal static NSFont Caption => Mono(10, bold: true);

    internal static bool IsDark(NSAppearance? appearance)
    {
        var name = appearance?.FindBestMatch([NSAppearance.NameAqua, NSAppearance.NameDarkAqua]);
        return name == NSAppearance.NameDarkAqua;
    }

    internal static NSBezierPath Rounded(CGRect rect, nfloat radius)
    {
        var r = (nfloat)Math.Max(0, Math.Min((double)radius, Math.Min(rect.Width, rect.Height) / 2));
        return NSBezierPath.FromRoundedRect(rect, r, r);
    }

    internal static void FillStroke(CGRect rect, nfloat radius, NSColor fill, NSColor? stroke, nfloat lineWidth)
    {
        var path = Rounded(rect, radius);
        fill.SetFill();
        path.Fill();
        if (stroke is not null && lineWidth > 0)
        {
            stroke.SetStroke();
            path.LineWidth = lineWidth;
            path.Stroke();
        }
    }

    /// <summary>
    /// Draws single-line text centered vertically in <paramref name="rect"/>, truncating the tail.
    /// </summary>
    /// <summary>
    /// Like <c>CGRect.Inset</c>, but collapses to an empty rect instead of returning
    /// <c>CGRect.Null</c> (infinite origin) when the inset exceeds the size, e.g. while a
    /// hidden workspace is 0×0. A Null frame becomes an out-of-range layout constraint.
    /// </summary>
    internal static CGRect ClampedInset(CGRect rect, nfloat inset) => new(
        rect.X + Math.Min(inset, rect.Width / 2),
        rect.Y + Math.Min(inset, rect.Height / 2),
        Math.Max(0, rect.Width - (2 * inset)),
        Math.Max(0, rect.Height - (2 * inset)));

    internal static void DrawText(
        string text,
        CGRect rect,
        NSFont font,
        NSColor color,
        NSTextAlignment alignment = NSTextAlignment.Center)
    {
        if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var paragraph = new NSMutableParagraphStyle
        {
            Alignment = alignment,
            LineBreakMode = NSLineBreakMode.TruncatingTail,
        };
        using var attributed = new NSAttributedString(text, new NSStringAttributes
        {
            Font = font,
            ForegroundColor = color,
            ParagraphStyle = paragraph,
        });
        var height = Math.Min((double)rect.Height, Math.Ceiling((double)(font.Ascender - font.Descender + font.Leading)));
        var y = rect.Y + ((rect.Height - (nfloat)height) / 2);
        attributed.DrawInRect(new CGRect(rect.X, y, rect.Width, (nfloat)height));
    }

    internal static NSTextField Label(string text, NSFont? font = null, NSColor? color = null)
    {
        var label = NSTextField.CreateLabel(text);
        label.Font = font ?? Body;
        label.TextColor = color ?? Ink;
        label.LineBreakMode = NSLineBreakMode.TruncatingTail;
        label.UsesSingleLineMode = true;
        return label;
    }

    internal static NSTextField WrappingLabel(string text, NSFont? font = null, NSColor? color = null)
    {
        var label = NSTextField.CreateWrappingLabel(text);
        label.Font = font ?? Body;
        label.TextColor = color ?? Muted;
        label.Selectable = false;
        return label;
    }

    internal static NSButton Button(string title, Action action)
    {
        var button = NSButton.CreateButton(title, action);
        button.BezelStyle = NSBezelStyle.Rounded;
        return button;
    }

    /// <summary>
    /// Sets an accessibility label on controls whose binding exposes the property read-only.
    /// </summary>
    internal static void SetAccessibilityLabel(NSObject view, string label) =>
        view.PerformSelector(new ObjCRuntime.Selector("setAccessibilityLabel:"), new NSString(label));

    internal static void ActivateApp()
    {
        if (OperatingSystem.IsMacOSVersionAtLeast(14))
        {
            NSApplication.SharedApplication.Activate();
        }
        else
        {
            NSApplication.SharedApplication.ActivateIgnoringOtherApps(true);
        }
    }

    private static NSColor Dynamic(string name, int light, int dark)
    {
        var lightColor = FromHex(light);
        var darkColor = FromHex(dark);
        return NSColor.GetColor($"ack05.{name}", appearance => IsDark(appearance) ? darkColor : lightColor);
    }

    private static NSColor FromHex(int rgb) => NSColor.FromSrgb(
        ((rgb >> 16) & 0xFF) / 255f,
        ((rgb >> 8) & 0xFF) / 255f,
        (rgb & 0xFF) / 255f,
        1f);
}

/// <summary>
/// Top-left origin view that lays out its children in code when its size changes.
/// </summary>
internal class FlippedView : NSView
{
    internal FlippedView()
    {
    }

    public override bool IsFlipped => true;

    public override void SetFrameSize(CGSize newSize)
    {
        base.SetFrameSize(newSize);
        NeedsLayout = true;
    }

    public override void Layout()
    {
        base.Layout();
        LayoutChildren();
    }

    protected virtual void LayoutChildren()
    {
    }
}

/// <summary>
/// Rounded instrument panel (18 px radius, soft border) that hosts one content view.
/// </summary>
internal class PanelView : FlippedView
{
    internal NSColor Fill { get; set; } = Theme.Surface;

    internal nfloat Inset { get; set; } = 14;

    internal NSView? Content { get; private set; }

    internal void SetContent(NSView content)
    {
        Content?.RemoveFromSuperview();
        Content = content;
        AddSubview(content);
        NeedsLayout = true;
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        var rect = Bounds.Inset(0.5f, 0.5f);
        Theme.FillStroke(rect, Theme.PanelRadius, Fill, Theme.SoftBorder, 1);
    }

    protected override void LayoutChildren()
    {
        if (Content is not null)
        {
            Content.Frame = Theme.ClampedInset(Bounds, Inset);
        }
    }
}
