using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using Foundation;
using ObjCRuntime;

namespace Ack05Enhanced.Mac.Views;

/// <summary>
/// Action library: search, category list, and a grid of selectable cards. Keyboard cards
/// toggle into a chord; other cards replace the selection.
/// </summary>
internal sealed class ActionPaletteView : FlippedView
{
    private const double CategoryWidth = 200;
    private const double HintHeight = 26;

    private readonly NSSearchField _search = new();
    private readonly NSTableView _categories = new();
    private readonly NSScrollView _categoryScroll = new();
    private readonly NSScrollView _cardScroll = new();
    private readonly CardGridView _grid = new();
    private readonly NSTextField _hint = Theme.Label(string.Empty, Theme.Mono(11), Theme.Muted);
    private readonly HashSet<Ack05KeyboardKey> _selectedKeys = new();
    private readonly CategorySource _categorySource;
    private Ack05ActionKind? _exclusiveKind;
    private Ack05ActionUsage _usage;
    private bool _pulseOnly;
    private bool _enabled = true;
    private bool _loading;

    internal ActionPaletteView()
    {
        _search.PlaceholderString = "Search actions…";
        _search.Font = Theme.Body;
        _search.SendsSearchStringImmediately = true;
        _search.Changed += (_, _) => RebuildCards();
        Theme.SetAccessibilityLabel(_search, "Search actions");
        AddSubview(_search);

        _categorySource = new CategorySource(this);
        var column = new NSTableColumn("category") { Editable = false };
        _categories.AddColumn(column);
        _categories.HeaderView = null;
        _categories.RowHeight = 20;
        _categories.Style = NSTableViewStyle.Plain;
        _categories.IntercellSpacing = new CGSize(0, 1);
        _categories.BackgroundColor = NSColor.Clear;
        _categories.AllowsEmptySelection = false;
        _categories.Source = _categorySource;
        Theme.SetAccessibilityLabel(_categories, "Action categories");
        _categoryScroll.DocumentView = _categories;
        _categoryScroll.HasVerticalScroller = true;
        _categoryScroll.DrawsBackground = false;
        _categoryScroll.BorderType = NSBorderType.NoBorder;
        _categoryScroll.AutohidesScrollers = true;
        _categoryScroll.AutomaticallyAdjustsContentInsets = false;
        _categoryScroll.ContentInsets = default;
        AddSubview(_categoryScroll);

        _grid.CardClicked += SelectEntry;
        _cardScroll.DocumentView = _grid;
        _cardScroll.HasVerticalScroller = true;
        _cardScroll.AutohidesScrollers = true;
        _cardScroll.DrawsBackground = false;
        _cardScroll.BorderType = NSBorderType.NoBorder;
        _cardScroll.AutomaticallyAdjustsContentInsets = false;
        _cardScroll.ContentInsets = default;
        AddSubview(_cardScroll);

        _hint.Alignment = NSTextAlignment.Center;
        AddSubview(_hint);

        _loading = true;
        _categories.ReloadData();
        _categories.SelectRow(0, byExtendingSelection: false);
        _loading = false;
        UpdateHint();
        RebuildCards();
    }

    internal event Action? SelectionChanged;

    internal Ack05ActionKind? SelectedKind => _exclusiveKind ??
        (_selectedKeys.Count > 0 ? Ack05ActionKind.KeyboardChord : null);

    internal IReadOnlyList<Ack05KeyboardKey> SelectedKeys =>
        Enum.GetValues<Ack05KeyboardKey>().Where(_selectedKeys.Contains).ToArray();

    internal bool HasExclusiveSelection => _exclusiveKind is not null;

    internal bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
            {
                return;
            }

            _enabled = value;
            UpdateHint();
            RefreshCardStates();
        }
    }

    private bool _editingWindows;

    internal void LoadAction(Ack05Action action, Ack05Scope scope, Ack05ActionUsage usage = Ack05ActionUsage.Binding)
    {
        _usage = usage;
        UpdateHint();
        var changed = _editingWindows != (scope == Ack05Scope.Windows);
        _editingWindows = scope == Ack05Scope.Windows;
        _selectedKeys.Clear();
        _exclusiveKind = null;
        if (action.Kind == Ack05ActionKind.KeyboardChord)
        {
            _selectedKeys.UnionWith(action.Keys ?? []);
        }
        else
        {
            _exclusiveKind = action.Kind;
        }

        ShowCategory(Ack05ActionCatalog.CategoryFor(action));
        if (changed)
        {
            RebuildCards();
        }
    }

    internal void SetKeyboardKeys(IEnumerable<Ack05KeyboardKey> keys)
    {
        _exclusiveKind = null;
        _selectedKeys.Clear();
        _selectedKeys.UnionWith(keys);
        ShowCategory(Ack05ActionCatalog.CategoryOf(_selectedKeys.FirstOrDefault()));
        SelectionChanged?.Invoke();
    }

    internal void SetPulseOnly(bool pulseOnly)
    {
        if (_pulseOnly != pulseOnly)
        {
            _pulseOnly = pulseOnly;
            RefreshCardStates();
        }
    }

    protected override void LayoutChildren()
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        var listHeight = Math.Max(0, height - HintHeight);
        _search.Frame = new CGRect(0, 0, CategoryWidth - 12, 24);
        _categoryScroll.Frame = new CGRect(0, 32, CategoryWidth - 12, Math.Max(0, height - 32));
        _categories.TableColumns()[0].Width = _categoryScroll.ContentSize.Width;
        if (_categories.SelectedRow >= 0)
        {
            _categories.ScrollRowToVisible(_categories.SelectedRow);
        }

        _cardScroll.Frame = new CGRect(CategoryWidth, 0, Math.Max(0, width - CategoryWidth), listHeight);
        _hint.Frame = new CGRect(CategoryWidth, height - HintHeight + 6, Math.Max(0, width - CategoryWidth), 18);
        _grid.LayoutCards(_cardScroll.ContentSize.Width);
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        Theme.SoftBorder.SetFill();
        NSGraphics.RectFill(new CGRect(CategoryWidth - 6, 0, 1, Bounds.Height));
    }

    private string CurrentCategory
    {
        get
        {
            var row = (int)_categories.SelectedRow;
            return row >= 0 && row < Ack05ActionCatalog.Categories.Count
                ? Ack05ActionCatalog.Categories[row]
                : Ack05ActionCatalog.CommonCategory;
        }
    }

    private void ShowCategory(string category)
    {
        var index = Math.Max(0, Ack05ActionCatalog.Categories.ToList().IndexOf(category));
        if (_categories.SelectedRow != index)
        {
            _loading = true;
            _categories.SelectRow(index, byExtendingSelection: false);
            _categories.ScrollRowToVisible(index);
            _loading = false;
            if (_search.StringValue.Trim().Length == 0)
            {
                RebuildCards();
                return;
            }
        }

        RefreshCardStates();
    }

    private void OnCategoryChanged()
    {
        _categorySource.RefreshSelectionColors(_categories);
        if (!_loading && _search.StringValue.Trim().Length == 0)
        {
            RebuildCards();
        }
    }

    private void RebuildCards()
    {
        var query = _search.StringValue.Trim();
        var entries = query.Length == 0 ? Ack05ActionCatalog.EntriesFor(CurrentCategory)
            : Ack05ActionCatalog.Search(query, includeMacNames: !_editingWindows);
        _grid.SetEntries(entries, _editingWindows);
        RefreshCardStates();
        _grid.LayoutCards(_cardScroll.ContentSize.Width);
        _grid.ScrollPoint(CGPoint.Empty);
    }

    private void RefreshCardStates()
    {
        foreach (var card in _grid.Cards)
        {
            card.IsSelected = _enabled && IsSelected(card.Entry);
            card.IsBlocked = !_enabled || IsBlocked(card.Entry);
            card.CanDrag = _usage == Ack05ActionUsage.Binding;
        }
    }

    private void SelectEntry(Ack05PaletteEntry entry)
    {
        if (!_enabled || (IsBlocked(entry) && !IsSelected(entry)))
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
        else
        {
            return;
        }

        RefreshCardStates();
        SelectionChanged?.Invoke();
    }

    private bool IsSelected(Ack05PaletteEntry entry) =>
        entry.Key is { } key ? _selectedKeys.Contains(key) : _exclusiveKind == entry.Kind;

    private bool IsBlocked(Ack05PaletteEntry entry) =>
        Ack05ActionCatalog.IsBlocked(entry.Kind, _usage, _pulseOnly) ||
        (!_editingWindows && entry.Key is { } key && !Ack05Enhanced.MacOS.MacKeyCodeMap.IsSupported(key) && !_selectedKeys.Contains(key));

    private void UpdateHint() =>
        _hint.StringValue = _usage switch
        {
            Ack05ActionUsage.Radial => _enabled
                ? "Click to set the selected segment on both platforms"
                : "Create a menu to choose segment actions",
            Ack05ActionUsage.Combo => _enabled
                ? "Click to set the combo output on both platforms"
                : "Create a combo to choose its output",
            Ack05ActionUsage.Tap or Ack05ActionUsage.Hold => _enabled
                ? $"Click to edit {_usage} for every key using this definition"
                : "Create a definition to choose actions",
            _ => _enabled ? "Click to assign • drag a selected card onto another key" : "Select a key to choose its action",
        };

    private sealed class CategorySource : NSTableViewSource
    {
        private readonly WeakReference<ActionPaletteView> _owner;

        internal CategorySource(ActionPaletteView owner) => _owner = new WeakReference<ActionPaletteView>(owner);

        public override nint GetRowCount(NSTableView tableView) => Ack05ActionCatalog.Categories.Count;

        public override NSView GetViewForItem(NSTableView tableView, NSTableColumn tableColumn, nint row)
        {
            var label = tableView.MakeView("category", this) as NSTextField ?? new NSTextField
            {
                Identifier = "category",
                Bordered = false,
                DrawsBackground = false,
                Editable = false,
                Selectable = false,
                Font = Theme.Body,
                LineBreakMode = NSLineBreakMode.TruncatingTail,
            };
            label.StringValue = $" {Ack05ActionCatalog.Categories[(int)row]}";
            label.TextColor = tableView.IsRowSelected(row) ? Theme.OnInk : Theme.Ink;
            return label;
        }

        public override NSTableRowView GetRowView(NSTableView tableView, nint row) => new CategoryRowView();

        internal void RefreshSelectionColors(NSTableView tableView)
        {
            for (nint row = 0; row < tableView.RowCount; row++)
            {
                if (tableView.GetView(0, row, makeIfNecessary: false) is NSTextField label)
                {
                    label.TextColor = tableView.IsRowSelected(row) ? Theme.OnInk : Theme.Ink;
                }
            }
        }

        public override void SelectionDidChange(NSNotification notification)
        {
            if (_owner.TryGetTarget(out var owner))
            {
                owner.OnCategoryChanged();
            }
        }
    }
}

/// <summary>Category row whose selection matches the ink-filled selected palette card.</summary>
internal sealed class CategoryRowView : NSTableRowView
{
    public override void DrawSelection(CGRect dirtyRect)
    {
        Theme.Ink.SetFill();
        NSBezierPath.FromRoundedRect(Bounds.Inset(2, 0), 5, 5).Fill();
    }

    public override bool Emphasized
    {
        get => true;
        set { }
    }
}

/// <summary>Wrapping grid of palette cards inside the scroll view.</summary>
internal sealed class CardGridView : NSView
{
    private const double CardWidth = 136;
    private const double CardHeight = 76;
    private const double GapX = 12;
    private const double GapY = 10;
    private const double Margin = 8;

    private readonly List<PaletteCardView> _cards = [];

    internal event Action<Ack05PaletteEntry>? CardClicked;

    public override bool IsFlipped => true;

    internal IReadOnlyList<PaletteCardView> Cards => _cards;

    internal void SetEntries(IReadOnlyList<Ack05PaletteEntry> entries, bool windows)
    {
        foreach (var card in _cards)
        {
            card.RemoveFromSuperview();
        }

        _cards.Clear();
        foreach (var entry in entries)
        {
            var card = new PaletteCardView(entry, windows);
            card.Clicked += () => CardClicked?.Invoke(entry);
            _cards.Add(card);
            AddSubview(card);
        }
    }

    internal void LayoutCards(nfloat availableWidth)
    {
        var width = Math.Max((double)availableWidth, CardWidth + (2 * Margin));
        var columns = Math.Max(1, (int)((width - (2 * Margin) + GapX) / (CardWidth + GapX)));
        for (var index = 0; index < _cards.Count; index++)
        {
            var column = index % columns;
            var row = index / columns;
            _cards[index].Frame = new CGRect(
                Margin + (column * (CardWidth + GapX)),
                Margin + (row * (CardHeight + GapY)),
                CardWidth,
                CardHeight);
        }

        var rows = (_cards.Count + columns - 1) / columns;
        var height = rows == 0 ? 0 : (2 * Margin) + (rows * CardHeight) + ((rows - 1) * GapY);
        var visibleHeight = EnclosingScrollView?.ContentSize.Height ?? 0;
        SetFrameSize(new CGSize(width, Math.Max(height, (double)visibleHeight)));
    }
}

/// <summary>One action card. Selected, unblocked cards can be dragged onto device keys.</summary>
internal sealed class PaletteCardView : NSView, INSDraggingSource
{
    private CGPoint _mouseDown;
    private bool _dragging;
    private bool _selected;
    private bool _blocked;
    private bool _hovered;
    private NSTrackingArea? _tracking;

    internal PaletteCardView(Ack05PaletteEntry entry, bool windows)
    {
        Entry = windows ? entry : entry with
        {
            Title = MacNames.PaletteTitle(entry),
            Subtitle = MacNames.PaletteSubtitle(entry),
        };
        AccessibilityElement = true;
        AccessibilityRole = entry.Key is null ? NSAccessibilityRoles.RadioButtonRole : NSAccessibilityRoles.CheckBoxRole;
        AccessibilityLabel = Entry.Title;
        AccessibilityHelp = Entry.Subtitle;
        UpdateAccessibilityValue();
    }

    internal event Action? Clicked;

    internal Ack05PaletteEntry Entry { get; }

    public override bool IsFlipped => true;

    public override bool AcceptsFirstResponder() => !_blocked;

    public override bool CanBecomeKeyView => !_blocked;

    internal bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                UpdateAccessibilityValue();
                NeedsDisplay = true;
            }
        }
    }

    internal bool IsBlocked
    {
        get => _blocked;
        set
        {
            if (_blocked != value)
            {
                _blocked = value;
                AccessibilityEnabled = !value;
                Window?.InvalidateCursorRectsForView(this);
                NeedsDisplay = true;
            }
        }
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        var bounds = Bounds.Inset(1, 1);
        var fill = _selected ? Theme.Ink : _hovered && !_blocked ? Theme.KeyHover : Theme.Raised;
        Theme.FillStroke(bounds, 11, fill, _selected ? Theme.Ink : Theme.Border, _selected ? 2 : 1);

        var titleColor = _blocked && !_selected ? Theme.Disabled : _selected ? Theme.OnInk : Theme.Ink;
        var subtitleColor = _blocked && !_selected ? Theme.Disabled : _selected ? Theme.OnInkMuted : Theme.Muted;
        Theme.DrawText(Entry.Title, new CGRect(8, 14, Bounds.Width - 16, 26), Theme.Mono(12), titleColor);
        Theme.DrawText(Entry.Subtitle, new CGRect(8, 42, Bounds.Width - 16, 20), Theme.Mono(10), subtitleColor);
    }

    public override void DrawFocusRingMask() => Theme.Rounded(Bounds.Inset(1, 1), 11).Fill();

    public override CGRect FocusRingMaskBounds => Bounds;

    public override void ResetCursorRects()
    {
        if (!_blocked)
        {
            AddCursorRect(Bounds, NSCursor.PointingHandCursor);
        }
    }

    public override void UpdateTrackingAreas()
    {
        base.UpdateTrackingAreas();
        if (_tracking is not null)
        {
            RemoveTrackingArea(_tracking);
        }

        _tracking = new NSTrackingArea(
            Bounds,
            NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveInKeyWindow | NSTrackingAreaOptions.InVisibleRect,
            this,
            null);
        AddTrackingArea(_tracking);
    }

    public override void MouseEntered(NSEvent theEvent)
    {
        _hovered = true;
        NeedsDisplay = true;
    }

    public override void MouseExited(NSEvent theEvent)
    {
        _hovered = false;
        NeedsDisplay = true;
    }

    public override void MouseDown(NSEvent theEvent)
    {
        _mouseDown = theEvent.LocationInWindow;
        _dragging = false;
    }

    internal bool CanDrag { get; set; }

    public override void MouseDragged(NSEvent theEvent)
    {
        if (!CanDrag || _dragging || !_selected || _blocked)
        {
            return;
        }

        var location = theEvent.LocationInWindow;
        if (Math.Abs(location.X - _mouseDown.X) + Math.Abs(location.Y - _mouseDown.Y) < 6)
        {
            return;
        }

        _dragging = true;
        var item = new NSPasteboardItem();
        item.SetStringForType("selection", DeviceMapView.PaletteDragType);
        var dragItem = new NSDraggingItem(item);
        dragItem.SetDraggingFrame(Bounds, Snapshot());
        BeginDraggingSession([dragItem], theEvent, this);
    }

    public override void MouseUp(NSEvent theEvent)
    {
        if (!_dragging && Bounds.Contains(ConvertPointFromView(theEvent.LocationInWindow, null)))
        {
            Clicked?.Invoke();
        }

        _dragging = false;
    }

    public override void KeyDown(NSEvent theEvent)
    {
        if (theEvent.KeyCode is 49 or 36 or 76)
        {
            Clicked?.Invoke();
            return;
        }

        base.KeyDown(theEvent);
    }

    public override bool AccessibilityPerformPress()
    {
        Clicked?.Invoke();
        return true;
    }

    [Export("draggingSession:sourceOperationMaskForDraggingContext:")]
    public NSDragOperation SourceOperationMask(NSDraggingSession session, nint context) => NSDragOperation.Copy;

    private NSImage Snapshot()
    {
        var rep = BitmapImageRepForCachingDisplayInRect(Bounds);
        var image = new NSImage(Bounds.Size);
        if (rep is not null)
        {
            CacheDisplay(Bounds, rep);
            image.AddRepresentation(rep);
        }

        return image;
    }

    private void UpdateAccessibilityValue() => AccessibilityValue = NSNumber.FromBoolean(_selected);
}
