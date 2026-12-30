using System.ComponentModel;
using Ack05Enhanced.Core;
using System.Drawing.Drawing2D;
using PaletteEntry = Ack05Enhanced.Core.Ack05PaletteEntry;
using Usage = Ack05Enhanced.Core.Ack05ActionUsage;

namespace Ack05Enhanced.App;

/// <summary>
/// Searchable action library with compact categories and drag-ready cards.
/// Keyboard cards can be combined; exclusive actions replace the current draft.
/// </summary>
internal sealed class Ack05ActionPalette : UserControl
{
    private static readonly string[] CategoryOrder = [.. Ack05ActionCatalog.Categories];

    private readonly TextBox _search = new();
    private readonly ListBox _categories = new();
    private readonly BufferedFlowLayoutPanel _cards = new();
    private readonly Label _dragHint = new();
    private readonly HashSet<Ack05KeyboardKey> _selectedKeys = new();
    private readonly List<PaletteCard> _visibleCards = new();
    private Ack05ActionKind? _exclusiveKind;
    private bool _pulseOnly;
    private bool _macLabels;
    private Usage _usage;
    private bool _loading;

    internal Ack05ActionPalette()
    {
        Dock = DockStyle.Fill;
        BackColor = InstrumentTheme.Surface;
        Padding = new Padding(10);

        var layout = new BufferedTableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = InstrumentTheme.Surface,
            Margin = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        Controls.Add(layout);

        var categoriesPanel = new BufferedTableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            BackColor = InstrumentTheme.Surface,
            Padding = new Padding(0, 0, 12, 0),
        };
        categoriesPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        categoriesPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _search.Dock = DockStyle.Fill;
        _search.PlaceholderText = "Search actions...";
        _search.BorderStyle = BorderStyle.FixedSingle;
        _search.BackColor = InstrumentTheme.Raised;
        _search.ForeColor = InstrumentTheme.Ink;
        _search.TextChanged += (_, _) => RebuildCards();
        categoriesPanel.Controls.Add(_search, 0, 0);

        _categories.Dock = DockStyle.Fill;
        _categories.BorderStyle = BorderStyle.None;
        _categories.BackColor = InstrumentTheme.Surface;
        _categories.ForeColor = InstrumentTheme.Ink;
        _categories.IntegralHeight = false;
        _categories.ItemHeight = 20;
        _categories.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && _search.TextLength == 0)
            {
                RebuildCards();
            }
        };
        categoriesPanel.Controls.Add(_categories, 0, 1);
        layout.Controls.Add(categoriesPanel, 0, 0);

        _cards.Dock = DockStyle.Fill;
        _cards.FlowDirection = FlowDirection.LeftToRight;
        _cards.WrapContents = true;
        _cards.AutoScroll = true;
        _cards.BackColor = InstrumentTheme.Surface;
        _cards.Padding = new Padding(12, 2, 4, 2);
        layout.Controls.Add(_cards, 1, 0);

        _dragHint.Text = "Select once to assign • drag the selected action onto another key";
        _dragHint.Dock = DockStyle.Fill;
        _dragHint.ForeColor = InstrumentTheme.Muted;
        _dragHint.TextAlign = ContentAlignment.MiddleCenter;
        layout.Controls.Add(_dragHint, 1, 1);

        _loading = true;
        _categories.Items.AddRange(CategoryOrder);
        _categories.SelectedIndex = 0;
        _loading = false;
        RebuildCards();
    }

    internal event EventHandler? SelectionChanged;

    internal Ack05ActionKind? SelectedKind => _exclusiveKind ??
        (_selectedKeys.Count > 0 ? Ack05ActionKind.KeyboardChord : null);

    internal IReadOnlyList<Ack05KeyboardKey> SelectedKeys =>
        Enum.GetValues<Ack05KeyboardKey>()
            .Where(_selectedKeys.Contains)
            .ToArray();

    internal bool HasExclusiveSelection => _exclusiveKind is not null;

    internal void SetScope(Ack05Scope scope)
    {
        if (_macLabels != (scope == Ack05Scope.MacOS))
        {
            _macLabels = scope == Ack05Scope.MacOS;
            RebuildCards();
        }
    }

    internal void LoadAction(Ack05Action action)
    {
        _selectedKeys.Clear();
        _exclusiveKind = null;
        if (action.Kind == Ack05ActionKind.KeyboardChord)
        {
            foreach (var key in action.Keys ?? [])
            {
                _selectedKeys.Add(key);
            }
        }
        else
        {
            _exclusiveKind = action.Kind;
        }

        var categoryChanged = SelectBestCategory(action);
        if (categoryChanged && _search.TextLength == 0)
        {
            RebuildCards();
        }
        else
        {
            RefreshVisibleCardStates();
        }
    }

    internal void SetKeyboardKeys(IEnumerable<Ack05KeyboardKey> keys)
    {
        _exclusiveKind = null;
        _selectedKeys.Clear();
        foreach (var key in keys)
        {
            _selectedKeys.Add(key);
        }

        var categoryChanged = SelectCategory(Ack05ActionCatalog.CategoryOf(_selectedKeys.FirstOrDefault()));
        if (categoryChanged && _search.TextLength == 0)
        {
            RebuildCards();
        }
        else
        {
            RefreshVisibleCardStates();
        }
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void SetPulseOnly(bool pulseOnly)
    {
        if (_pulseOnly == pulseOnly)
        {
            return;
        }

        _pulseOnly = pulseOnly;
        RefreshVisibleCardStates();
    }

    internal void SetUsage(Usage usage)
    {
        if (_usage == usage)
        {
            return;
        }

        _usage = usage;
        UpdateDragHint();
        RefreshVisibleCardStates();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        UpdateDragHint();
        RefreshVisibleCardStates();
    }

    private void UpdateDragHint()
    {
        _dragHint.Text = !Enabled
            ? _usage switch
            {
                Usage.Tap or Usage.Hold => "Create or select a Tap & Hold definition to choose an action",
                Usage.Combo => "Create or select a Combo to choose its output",
                Usage.Radial => "Create or select a Radial Menu segment to choose its output",
                _ => "Select a key to choose its action",
            }
            : _usage switch
        {
            Usage.Tap => "Choose the action emitted by a short tap",
            Usage.Hold => "Choose the action held until the physical key is released",
            Usage.Combo => "Choose the output emitted by the selected two-key Combo",
            Usage.Radial => "Choose the action executed when this segment is released",
            _ => "Select once to assign • drag the selected action onto another key",
        };
    }

    private void RebuildCards()
    {
        _cards.SuspendLayout();
        try
        {
            foreach (var card in _visibleCards)
            {
                card.Dispose();
            }

            _visibleCards.Clear();
            _cards.Controls.Clear();
            var query = _search.Text.Trim();
            var entries = query.Length > 0
                ? Ack05ActionCatalog.Search(query, _macLabels)
                : Ack05ActionCatalog.EntriesFor(_categories.SelectedItem as string ?? Ack05ActionCatalog.CommonCategory);

            foreach (var entry in entries)
            {
                var display = _macLabels && entry.Key is { } key
                    ? entry with { Title = Ack05ActionFormatting.MacKeyDisplayName(key) } : entry;
                var card = new PaletteCard(display)
                {
                    Selected = IsSelected(entry),
                    Blocked = !Enabled || IsBlocked(entry),
                };
                card.Click += (_, _) => SelectEntry(entry);
                card.DragStarted += (_, _) => StartSelectedDrag(card, entry);
                _visibleCards.Add(card);
                _cards.Controls.Add(card);
            }
        }
        finally
        {
            _cards.ResumeLayout();
        }
    }

    private void SelectEntry(PaletteEntry entry)
    {
        if (IsBlocked(entry) && !IsSelected(entry))
        {
            return;
        }

        if (entry.Key is { } key)
        {
            _exclusiveKind = null;
            if (!_selectedKeys.Remove(key))
            {
                _selectedKeys.Add(key);
            }
        }
        else if (entry.Kind is { } kind && _exclusiveKind != kind)
        {
            _selectedKeys.Clear();
            _exclusiveKind = kind;
        }

        RefreshVisibleCardStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void StartSelectedDrag(Control source, PaletteEntry entry)
    {
        if (!IsSelected(entry) || IsBlocked(entry))
        {
            return;
        }

        var data = new DataObject();
        data.SetData(Ack05DeviceMapControl.PaletteDragFormat, true);
        source.DoDragDrop(data, DragDropEffects.Copy);
    }

    private void RefreshVisibleCardStates()
    {
        foreach (var card in _visibleCards)
        {
            card.Selected = IsSelected(card.Entry);
            card.Blocked = !Enabled || IsBlocked(card.Entry);
        }
    }

    private bool IsSelected(PaletteEntry entry) =>
        entry.Key is { } key ? _selectedKeys.Contains(key) : _exclusiveKind == entry.Kind;

    private bool IsBlocked(PaletteEntry entry) =>
        Ack05ActionCatalog.IsBlocked(entry.Kind, _usage, _pulseOnly);

    private bool SelectBestCategory(Ack05Action action) =>
        SelectCategory(Ack05ActionCatalog.CategoryFor(action));

    private bool SelectCategory(string category)
    {
        var index = Array.IndexOf(CategoryOrder, category);
        var nextIndex = Math.Max(index, 0);
        if (_categories.SelectedIndex == nextIndex)
        {
            return false;
        }

        _loading = true;
        _categories.SelectedIndex = nextIndex;
        _categories.TopIndex = 0;
        _loading = false;
        return true;
    }

    private sealed class PaletteCard : Button
    {
        private bool _selected;
        private bool _blocked;
        private Point _mouseDown;

        internal PaletteCard(PaletteEntry entry)
        {
            Entry = entry;
            Text = entry.Title;
            AccessibleName = entry.Title;
            AccessibleDescription = entry.Subtitle;
            Width = 136;
            Height = 82;
            Margin = new Padding(6, 4, 6, 4);
            Cursor = Cursors.Hand;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }

        internal event EventHandler? DragStarted;
        internal PaletteEntry Entry { get; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value)
                {
                    return;
                }

                _selected = value;
                Invalidate();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool Blocked
        {
            get => _blocked;
            set
            {
                if (_blocked == value)
                {
                    return;
                }

                _blocked = value;
                Cursor = value ? Cursors.No : Cursors.Hand;
                TabStop = !value;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs eventArgs)
        {
            _mouseDown = eventArgs.Location;
            base.OnMouseDown(eventArgs);
        }

        protected override void OnMouseMove(MouseEventArgs eventArgs)
        {
            if (eventArgs.Button == MouseButtons.Left &&
                Math.Abs(eventArgs.X - _mouseDown.X) + Math.Abs(eventArgs.Y - _mouseDown.Y) >= 8)
            {
                DragStarted?.Invoke(this, EventArgs.Empty);
            }

            base.OnMouseMove(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            eventArgs.Graphics.Clear(InstrumentTheme.Surface);
            var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
            using var path = InstrumentTheme.RoundedRectangle(bounds, 11);
            using var fill = new SolidBrush(_selected ? InstrumentTheme.Ink : InstrumentTheme.Raised);
            using var border = new Pen(_selected ? InstrumentTheme.Ink : InstrumentTheme.Border, _selected ? 2F : 1F);
            eventArgs.Graphics.FillPath(fill, path);
            eventArgs.Graphics.DrawPath(border, path);

            var titleColor = _blocked
                ? InstrumentTheme.Disabled
                : _selected ? Color.White : InstrumentTheme.Ink;
            var subtitleColor = _blocked
                ? InstrumentTheme.Disabled
                : _selected ? Color.FromArgb(220, 220, 217) : InstrumentTheme.Muted;
            using var titleFont = new Font(Font.FontFamily, 10F, FontStyle.Regular);
            using var subtitleFont = new Font(Font.FontFamily, 8.2F, FontStyle.Regular);
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Entry.Title,
                titleFont,
                new Rectangle(8, 16, Width - 16, 26),
                titleColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Entry.Subtitle,
                subtitleFont,
                new Rectangle(8, 43, Width - 16, 22),
                subtitleColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (Focused && ShowFocusCues)
            {
                var focusBounds = Rectangle.Inflate(bounds, -4, -4);
                ControlPaint.DrawFocusRectangle(
                    eventArgs.Graphics,
                    focusBounds,
                    _selected ? Color.White : InstrumentTheme.Ink,
                    _selected ? InstrumentTheme.Ink : InstrumentTheme.Raised);
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }
    }
}
