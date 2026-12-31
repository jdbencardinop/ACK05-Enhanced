using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac.Views;

/// <summary>
/// Right-hand "Key settings" panel: selected control, current action, and the fields the
/// selected action kind needs (target layer, hold threshold, wheel steps).
/// </summary>
internal sealed class InspectorView : FlippedView
{
    private const double RowHeight = 30;
    private const double LabelWidth = 128;

    private readonly NSTextField _heading = Theme.Label("KEY SETTINGS", Theme.Caption, Theme.Muted);
    private readonly NSTextField _caption = Theme.Label("No key selected", Theme.Mono(11), Theme.Muted);
    private readonly NSTextField _title = Theme.Label("Select a key", Theme.Mono(20), Theme.Ink);
    private readonly NSTextField _summaryHeading = Theme.Label("CURRENT ACTION", Theme.Caption, Theme.Muted);
    private readonly SummaryBox _summary = new();
    private readonly NSTextField _hint = Theme.WrappingLabel(string.Empty, Theme.Mono(11));
    private readonly NSPopUpButton _targetLayer = new();
    private readonly NumberField _threshold;
    private readonly NumberField _wheel;
    private readonly NSView _targetRow;
    private readonly NSView _thresholdRow;
    private readonly NSView _wheelRow;
    private readonly NSButton _capture;
    private readonly NSButton _editTarget;
    private bool _loading;

    internal InspectorView()
    {
        _threshold = new NumberField(
            Ack05LayerSwitchSettings.MinimumTapHoldThresholdMs,
            Ack05LayerSwitchSettings.MaximumTapHoldThresholdMs,
            25,
            "ms",
            OnParameterChanged);
        _wheel = new NumberField(-10, 10, 1, "steps", OnParameterChanged);
        _targetLayer.Font = Theme.Body;
        _targetLayer.Activated += (_, _) => OnParameterChanged();
        Theme.SetAccessibilityLabel(_targetLayer, "Target layer");

        _targetRow = Row("Target layer", _targetLayer);
        _thresholdRow = Row("Hold threshold", _threshold);
        _threshold.SetAccessibilityLabel("Hold threshold in milliseconds");
        _wheel.SetAccessibilityLabel("Wheel steps");
        _wheelRow = Row("Wheel steps", _wheel);
        _capture = Theme.Button("Capture Shortcut…", () => CaptureRequested?.Invoke());
        _capture.ToolTip = "Press a key combination to select it in the library.";
        _editTarget = Theme.Button("Change Target…", () => EditTargetRequested?.Invoke());

        foreach (var view in new NSView[]
                 {
                     _heading, _caption, _title, _summaryHeading, _summary, _targetRow, _thresholdRow,
                     _wheelRow, _hint, _capture, _editTarget,
                 })
        {
            AddSubview(view);
        }

        ShowFields(null);
    }

    internal event Action? ParametersChanged;

    internal event Action? CaptureRequested;

    internal event Action? EditTargetRequested;

    internal int TargetLayer
    {
        get => (int)Math.Max(0, _targetLayer.IndexOfSelectedItem);
        set => _targetLayer.SelectItem(Math.Clamp(value, 0, Math.Max(0, (int)_targetLayer.ItemCount - 1)));
    }

    internal int ThresholdMs
    {
        get => _threshold.Value;
        set => _threshold.Value = value;
    }

    internal int WheelSteps
    {
        get => _wheel.Value;
        set => _wheel.Value = value;
    }

    /// <summary>Updates fields without raising <see cref="ParametersChanged"/>.</summary>
    internal void Load(string caption, string title, int layerCount, Action<InspectorView> setValues)
    {
        _loading = true;
        try
        {
            _caption.StringValue = caption;
            _title.StringValue = title;
            _targetLayer.RemoveAllItems();
            _targetLayer.AddItems(Enumerable.Range(0, Math.Max(1, layerCount)).Select(index => $"Layer {index}").ToArray());
            setValues(this);
        }
        finally
        {
            _loading = false;
        }
    }

    internal void ShowFields(Ack05ActionKind? kind, bool canCapture = false)
    {
        var isLayer = kind is Ack05ActionKind.MomentaryLayer or Ack05ActionKind.ToggleLayer or
            Ack05ActionKind.TapToggleHoldLayer;
        _targetRow.Hidden = !isLayer;
        _thresholdRow.Hidden = kind != Ack05ActionKind.TapToggleHoldLayer;
        _wheelRow.Hidden = kind != Ack05ActionKind.MouseWheel;
        _editTarget.Hidden = kind != Ack05ActionKind.OpenTarget;
        _capture.Enabled = canCapture;
        NeedsLayout = true;
    }

    internal void SetSummary(string summary, string hint)
    {
        _summary.Text = summary;
        _hint.StringValue = hint;
        NeedsLayout = true;
    }

    protected override void LayoutChildren()
    {
        var width = Bounds.Width;
        _heading.Frame = new CGRect(0, 0, width, 16);
        _caption.Frame = new CGRect(0, 22, width, 18);
        _title.Frame = new CGRect(0, 42, width, 30);
        _summaryHeading.Frame = new CGRect(0, 84, width, 16);
        _summary.Frame = new CGRect(0, 104, width, 46);

        var y = 162.0;
        foreach (var row in new[] { _targetRow, _thresholdRow, _wheelRow })
        {
            if (!row.Hidden)
            {
                row.Frame = new CGRect(0, y, width, RowHeight);
                y += RowHeight + 8;
            }
        }

        var hintHeight = _hint.Cell.CellSizeForBounds(new CGRect(0, 0, width, 1000)).Height;
        _hint.Frame = new CGRect(0, y + 4, width, hintHeight);

        var buttonY = Math.Max(y + hintHeight + 16, Bounds.Height - 32);
        var buttonWidth = (width - 8) / 2;
        _capture.Frame = new CGRect(0, buttonY, _editTarget.Hidden ? width : buttonWidth, 28);
        _editTarget.Frame = new CGRect(buttonWidth + 8, buttonY, buttonWidth, 28);
    }

    private void OnParameterChanged()
    {
        if (!_loading)
        {
            ParametersChanged?.Invoke();
        }
    }

    private static NSView Row(string label, NSView control)
    {
        var row = new FieldRow(Theme.Label(label, Theme.Mono(11), Theme.Muted), control);
        return row;
    }

    private sealed class FieldRow : FlippedView
    {
        private readonly NSTextField _label;
        private readonly NSView _control;

        internal FieldRow(NSTextField label, NSView control)
        {
            _label = label;
            _control = control;
            AddSubview(label);
            AddSubview(control);
        }

        protected override void LayoutChildren()
        {
            _label.Frame = new CGRect(0, (Bounds.Height - 18) / 2, LabelWidth, 18);
            _control.Frame = new CGRect(LabelWidth, 0, Math.Max(0, Bounds.Width - LabelWidth), Bounds.Height);
        }
    }

    private sealed class SummaryBox : NSView
    {
        private string _text = "Select an action";

        public override bool IsFlipped => true;

        internal string Text
        {
            get => _text;
            set
            {
                _text = value;
                AccessibilityValue = new NSString(value);
                NeedsDisplay = true;
            }
        }

        public override void DrawRect(CGRect dirtyRect)
        {
            Theme.FillStroke(Bounds.Inset(0.5f, 0.5f), 10, Theme.Hint, Theme.SoftBorder, 1);
            Theme.DrawText(_text, Bounds.Inset(12, 0), Theme.Mono(13, bold: true), Theme.Ink, NSTextAlignment.Left);
        }
    }
}

/// <summary>Integer text field with a stepper and a unit label.</summary>
internal sealed class NumberField : FlippedView
{
    private readonly NSTextField _field = new();
    private readonly NSStepper _stepper = new();
    private readonly NSTextField _unit;
    private readonly int _minimum;
    private readonly int _maximum;
    private readonly Action _changed;
    private int _value;

    internal NumberField(int minimum, int maximum, int increment, string unit, Action changed)
    {
        _minimum = minimum;
        _maximum = maximum;
        _changed = changed;
        _field.Font = Theme.Body;
        _field.Alignment = NSTextAlignment.Right;
        _field.Formatter = new NSNumberFormatter
        {
            NumberStyle = NSNumberFormatterStyle.None,
            AllowsFloats = false,
            Minimum = NSNumber.FromInt32(minimum),
            Maximum = NSNumber.FromInt32(maximum),
        };
        _field.Activated += (_, _) => Commit(_field.IntValue);
        _field.EditingEnded += (_, _) => Commit(_field.IntValue);
        _stepper.MinValue = minimum;
        _stepper.MaxValue = maximum;
        _stepper.Increment = increment;
        _stepper.ValueWraps = false;
        _stepper.Activated += (_, _) => Commit(_stepper.IntValue);
        _unit = Theme.Label(unit, Theme.Mono(11), Theme.Muted);
        AddSubview(_field);
        AddSubview(_stepper);
        AddSubview(_unit);
        Value = minimum;
    }

    internal int Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(value, _minimum, _maximum);
            _stepper.IntValue = _value;
            _field.IntValue = _value;
        }
    }

    internal void SetAccessibilityLabel(string label)
    {
        Theme.SetAccessibilityLabel(_field, label);
        Theme.SetAccessibilityLabel(_stepper, label);
    }

    protected override void LayoutChildren()
    {
        var y = (Bounds.Height - 22) / 2;
        _field.Frame = new CGRect(0, y, 64, 22);
        _stepper.Frame = new CGRect(68, y - 1, 19, 24);
        _unit.Frame = new CGRect(94, y + 3, Math.Max(0, Bounds.Width - 94), 16);
    }

    private void Commit(int value)
    {
        var previous = Value;
        Value = value;
        if (Value != previous)
        {
            _changed();
        }
    }
}
