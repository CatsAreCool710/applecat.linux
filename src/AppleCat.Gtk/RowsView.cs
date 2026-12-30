// AppleCat, an accessible IRC client for Linux
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>What a row shows. Rows are used again for other things as the list scrolls.</summary>
internal interface IRow<in T>
{
    Gtk.Widget Widget { get; }

    void Show(T item);

    /// <summary>The list is through with the row and won't use it again.</summary>
    void End()
    {
    }

    /// <summary>The row is selected, or no longer.</summary>
    void Select(bool isSelected)
    {
    }
}

/// <summary>A row with a line of text.</summary>
internal sealed class TextRow<T>(Func<T, string> text) : IRow<T>
{
    private readonly Gtk.Label _label = Widgets.Text("").Margin(6, 3);

    public Gtk.Widget Widget => _label;

    public void Show(T item) => _label.SetText(text(item));
}

/// <summary>
/// A list in which each thing is one row, with one text for a screen reader. The keyboard stays
/// where it is when rows are added.
/// </summary>
internal sealed partial class RowsView<T>
    where T : class
{
    private readonly List<T> _items = [];
    private readonly Gtk.StringList _model = Gtk.StringList.New([]);

    /// <summary>One of the two has what is selected.</summary>
    private readonly Gtk.SingleSelection? _one;
    private readonly Gtk.MultiSelection? _several;

    /// <summary>With several selected, the row that the keyboard is at.</summary>
    private T? _lead;
    private readonly Func<T, string> _spoken;
    private readonly Dictionary<nint, Bound> _bound = [];
    private readonly LostRows<T> _lost = new();
    private readonly FirstLetters _letters = new();
    private bool _isChanging;
    private bool _isSettleWaiting;
    private readonly Numbers _numbers;
    private bool _isNumberWaiting;

    /// <param name="name">What the list is called.</param>
    /// <param name="spoken">What a screen reader says for a row.</param>
    /// <param name="opensOnClick">One click does what Enter does.</param>
    /// <param name="isAcross">They are beside each other instead of under each other.</param>
    /// <param name="takesSeveral">Several rows can be selected, with Shift and the arrows, Ctrl+A or the mouse.</param>
    public RowsView(string name, Func<T, string> spoken, Func<IRow<T>> make, bool opensOnClick = false, bool isAcross = false, bool takesSeveral = false)
    {
        _spoken = spoken;
        _numbers = new(() => [.. _items.Select(i => Divides(i) ? 0 : PlaceOf?.Invoke(i).Level ?? 1)]);
        if (takesSeveral)
        {
            _several = Gtk.MultiSelection.New(_model);
        }
        else
        {
            _one = Gtk.SingleSelection.New(_model);
            _one.Autoselect = false;
            _one.CanUnselect = true;
        }

        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, e) =>
        {
            var item = (Gtk.ListItem)e.Object;
            var row = make();
            var bound = new Bound(this, item, row);
            _bound[item.Handle.DangerousGetHandle()] = bound;
            item.SetChild(row.Widget);
            item.OnNotify += bound.Changed;

            // The row itself has a name that says all of it, so its parts aren't read once more.
            Widgets.HideFromScreenReaders(row.Widget);
            Listen(bound, opensOnClick);
        };
        factory.OnBind += (_, e) =>
        {
            if (BoundOf(e.Object) is { } bound)
            {
                bound.Bind();
                if (!_isNumberWaiting)
                {
                    bound.Number(_numbers.Current);
                }
            }
        };
        factory.OnUnbind += (_, e) => BoundOf(e.Object)?.Unbind();
        factory.OnTeardown += (_, e) =>
        {
            if (_bound.Remove(e.Object.Handle.DangerousGetHandle(), out var bound))
            {
                bound.End();
            }
        };
        View = Gtk.ListView.New((Gtk.SelectionModel?)_several ?? _one!, factory).Named(name);
        View.TabBehavior = Gtk.ListTabBehavior.Item;
        EmptyList.TakeTab(View);
        View.OnActivate += (_, e) =>
        {
            if (e.Position < _items.Count)
            {
                Chosen?.Invoke(_items[(int)e.Position]);
            }
        };
        void OnSelected()
        {
            if (!_isChanging)
            {
                SelectionChanged?.Invoke();
            }
        }

        _one?.OnNew("selected", OnSelected);
        if (_several is not null)
        {
            _several.OnSelectionChanged += (_, _) =>
            {
                if (!_isChanging)
                {
                    // GTK moves the keyboard before it selects, and has no other way to ask where that is.
                    _lead = Focused ?? _lead;
                    OnSelected();
                }
            };
            View.OnKey(keys =>
            {
                if (keys.Modifiers == Forms.KeyModifiers.Shift && AllSelected.Count == 1 && Index is >= 0 and var at)
                {
                    // More are selected from here on, and not from the row that was last clicked on.
                    View.ScrollTo((uint)at, Gtk.ListScrollFlags.Select, null);
                }

                return false;
            });
        }

        var focus = Gtk.EventControllerFocus.New();
        focus.OnEnter += (_, _) => Widgets.Later(() =>
        {
            // The row that Tab went to can be far away, when the mouse has scrolled since.
            if (Focused is { } item && !IsInView(item))
            {
                ScrollTo(_items.IndexOf(item));
            }
        });
        View.Watch(focus);
        Widget = Widgets.Scrolled(View);
        if (opensOnClick)
        {
            // Where a click opens, there is nothing else for Space to do.
            View.OnKey(keys =>
            {
                if (keys.ToString() == "Space" && Selected is { } item)
                {
                    Chosen?.Invoke(item);
                    return true;
                }

                return false;
            });
        }

        if (isAcross)
        {
            LieAcross();
        }
        else
        {
            Widget.Vexpand = true;
        }
    }

    /// <summary>As many as there are, each as wide as it needs, and those that don't fit are scrolled to.</summary>
    private void LieAcross()
    {
        View.SetOrientation(Gtk.Orientation.Horizontal);
        View.HscrollPolicy = Gtk.ScrollablePolicy.Natural;
        Widget.SetPolicy(Gtk.PolicyType.Automatic, Gtk.PolicyType.Never);
        Widget.OverlayScrolling = true;
        View.OnKey(keys =>
        {
            var by = keys.ToString() switch { "Up" => -1, "Down" => 1, _ => 0 };
            if (by != 0 && _items.Count > 0)
            {
                Select(Math.Clamp(Index + by, 0, _items.Count - 1), focuses: true);
            }

            return by != 0;
        });

        // The wheel goes up and down, and these go across.
        var wheel = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical);
        wheel.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        wheel.OnScroll += (_, e) =>
        {
            var bar = Widget.GetHadjustment()!;
            if (wheel.GetCurrentEventState().HasFlag(Gdk.ModifierType.ControlMask))
            {
                return false;
            }

            bar.SetValue(bar.GetValue() + (e.Dy * 60));
            return true;
        };
        Widget.Watch(wheel);
    }

    public Gtk.ListView View { get; }

    public Gtk.ScrolledWindow Widget { get; }

    public IReadOnlyList<T> Items => _items;

    /// <summary>Enter, or a click where that opens.</summary>
    public event Action<T>? Chosen;

    public event Action? SelectionChanged;

    /// <summary>The row of this was drawn again.</summary>
    public event Action<T>? Redrawn;

    /// <summary>What a row is found by when its first letters are typed. Without it, letters aren't taken.</summary>
    public Func<T, string>? NameOf
    {
        get;
        init
        {
            field = value;
            var keys = Gtk.EventControllerKey.New();
            keys.OnKeyPressed += (_, e) => Find(e.Keyval, e.State);
            View.Watch(keys);
        }
    }

    /// <summary>What only divides the others: it isn't counted in "2 of 5".</summary>
    public Func<T, bool> Divides { get; init; } = static _ => false;

    /// <summary>Where a row is in a tree. Null for a plain list.</summary>
    public Func<T, TreePlace>? PlaceOf
    {
        get;
        init
        {
            field = value;
            View.AccessibleRole = Gtk.AccessibleRole.Tree;
            View.OnKey(keys => keys.ToString() switch
            {
                "Left" => MoveOut(),
                "Right" => MoveIn(),
                _ => false,
            });
        }
    }

    /// <summary>What belongs to a row of a tree is to be shown, or put away.</summary>
    public event Action<T, bool>? OpenAsked;

    /// <summary>The right button of the mouse, on a row that is selected by then. The place is within the list.</summary>
    public event Action<double, double>? MenuWanted;

    /// <summary>The middle button of the mouse, on a row.</summary>
    public event Action<T>? MiddleClicked;

    /// <summary>The selected row, or -1. With several, the one that the keyboard is at.</summary>
    public int Index
    {
        get
        {
            if (_one is not null)
            {
                return _one.Selected == Gtk.Constants.INVALID_LIST_POSITION ? -1 : (int)_one.Selected;
            }

            using var all = _several!.GetSelection();
            return all.GetSize() switch
            {
                0 => -1,
                > 1 when _lead is not null && _items.IndexOf(_lead) is >= 0 and var at && all.Contains((uint)at) => at,
                _ => (int)all.GetMinimum(),
            };
        }
    }

    /// <summary>All that is selected, from the top.</summary>
    public IReadOnlyList<T> AllSelected
    {
        get
        {
            if (_several is null)
            {
                return Selected is { } one ? [one] : [];
            }

            using var all = _several.GetSelection();
            return [.. Enumerable.Range(0, (int)all.GetSize()).Select(i => (int)all.GetNth((uint)i)).Where(i => i < _items.Count).Select(i => _items[i])];
        }
    }

    /// <summary>The row that the keyboard is at.</summary>
    private T? Focused => _bound.Values.FirstOrDefault(b => b.Row.Widget.GetParent()?.HasFocusWithin() == true)?.Item;

    public T? Selected => Index is >= 0 and var at && at < _items.Count ? _items[at] : null;

    public bool HasFocus => View.HasFocusWithin();

    /// <summary>Takes out some rows and puts others in their place. What is selected stays so, also when it is put in again elsewhere.</summary>
    public void Replace(int at, int count, IReadOnlyList<T> added)
    {
        _isChanging = true;
        List<T> gone = [.. Enumerable.Range(at, count).Where(i => ((Gtk.SelectionModel?)_several ?? _one!).IsSelected((uint)i)).Select(i => _items[i])];
        if (gone.Count > 0)
        {
            _lost.Add(gone, at, Selected is { } lead && gone.Contains(lead) ? lead : null, HasFocus);
        }

        Splice(at, count, added);
        var (wanted, hadFocus) = (_lost.Lead, _lost.HadFocus);
        foreach (var item in _lost.Back(added))
        {
            var now = _items.IndexOf(item);
            if (_one is not null)
            {
                _one.Selected = (uint)now;
            }

            _several?.SelectItem((uint)now, false);
            if (item == wanted)
            {
                _lead = item;
                if (hadFocus)
                {
                    View.ScrollTo((uint)now, Gtk.ListScrollFlags.Focus, null);
                    View.GrabFocus();
                }
            }
        }

        _isChanging = false;
        if (_lost.IsAny)
        {
            Settle();
        }
    }

    /// <summary>Has other rows from now on, which have nothing to do with those before.</summary>
    public void Swap(IReadOnlyList<T> items)
    {
        _isChanging = true;
        _lost.Clear();
        _lead = null;
        Select(-1, scrolls: false);
        var shared = Math.Min(_items.Count, items.Count);
        var count = _items.Count;
        _items.Clear();
        _items.AddRange(items);
        Number();
        if (count != items.Count)
        {
            _model.Splice((uint)shared, (uint)(count - shared), [.. Enumerable.Repeat("", items.Count - shared)]);
        }

        // The model only has places. Keep the ones that fit, and give each row everything of its new item.
        foreach (var bound in _bound.Values)
        {
            if ((uint)bound.At < shared)
            {
                bound.Bind();
            }
        }

        _isChanging = false;
    }

    private void Splice(int at, int count, IReadOnlyList<T> added)
    {
        _items.RemoveRange(at, count);
        _items.InsertRange(at, added);
        Number();
        _model.Splice((uint)at, (uint)count, [.. added.Select(_ => "")]);
    }

    /// <summary>What was selected is gone for good, unless it comes back right away.</summary>
    private void Settle()
    {
        if (_isSettleWaiting)
        {
            return;
        }

        _isSettleWaiting = true;
        Widgets.Later(() =>
        {
            _isSettleWaiting = false;
            var hadFocus = _lost.HadFocus;
            if (_lost.End(_items.Count) is >= 0 and var at && Index < 0)
            {
                Select(at, hadFocus, scrolls: false);
            }
        });
    }

    /// <summary>
    /// Tells which one of how many each row is. GTK does it when it makes a row, but not when others
    /// come before that later, and it counts what only divides them.
    /// </summary>
    private void Number()
    {
        _numbers.Changed();
        if (_isNumberWaiting)
        {
            return;
        }

        _isNumberWaiting = true;
        Widgets.Later(() =>
        {
            _isNumberWaiting = false;
            var numbers = _numbers.Current;
            foreach (var bound in _bound.Values)
            {
                bound.Number(numbers);
            }
        });
    }

    /// <summary>Left in a tree: puts away what belongs to the row, or goes to what the row belongs to.</summary>
    private bool MoveOut()
    {
        if (Selected is { } item)
        {
            var (level, isOpen) = PlaceOf!(item);
            if (isOpen == true)
            {
                OpenAsked?.Invoke(item, false);
            }
            else if (_items.FindLastIndex(Index, i => PlaceOf(i).Level < level) is >= 0 and var above)
            {
                Select(above, focuses: true);
            }
        }

        return true;
    }

    /// <summary>Right in a tree: shows what belongs to the row, or goes to the first of it.</summary>
    private bool MoveIn()
    {
        if (Selected is { } item && PlaceOf!(item).IsOpen is { } isOpen)
        {
            if (isOpen)
            {
                Select(Index + 1, focuses: true);
            }
            else
            {
                OpenAsked?.Invoke(item, true);
            }
        }

        return true;
    }

    /// <summary>Goes to the row that begins with what is typed.</summary>
    private bool Find(uint value, Gdk.ModifierType state)
    {
        var letter = Gdk.Functions.KeyvalToUnicode(value);
        if (letter <= 0x20 || letter == 0x7F || (KeyNames.Modifiers(state) & (Forms.KeyModifiers.Ctrl | Forms.KeyModifiers.Alt)) != 0)
        {
            return false;
        }

        if (_letters.Find(char.ConvertFromUtf32((int)letter), [.. _items.Select(NameOf!)], Index, Environment.TickCount64) is >= 0 and var found)
        {
            Select(found, focuses: true);
        }

        return true;
    }

    /// <summary>Has these rows from now on. What stays the same keeps its row, and the selection its place.</summary>
    public void Fill(IReadOnlyList<T> items)
    {
        var start = 0;
        while (start < items.Count && start < _items.Count && Equals(items[start], _items[start]))
        {
            start++;
        }

        var end = 0;
        while (end < items.Count - start && end < _items.Count - start && Equals(items[^(end + 1)], _items[^(end + 1)]))
        {
            end++;
        }

        if (_items.Count - start - end > 0 || items.Count - start - end > 0)
        {
            Replace(start, _items.Count - start - end, [.. items.Skip(start).Take(items.Count - start - end)]);
        }
        else if (PlaceOf is not null)
        {
            // The same items can now be at a different depth.
            Number();
        }
    }

    public void Select(int at, bool focuses = false, bool scrolls = true)
    {
        if (at < 0 || at >= _items.Count)
        {
            if (_one is not null)
            {
                _one.Selected = Gtk.Constants.INVALID_LIST_POSITION;
            }

            _several?.UnselectAll();
        }
        else if (scrolls || focuses)
        {
            View.ScrollTo((uint)at, Gtk.ListScrollFlags.Select | Gtk.ListScrollFlags.Focus, null);
            if (focuses)
            {
                // That only says which row Tab goes to, and the list still has to get the keyboard.
                View.GrabFocus();
            }
        }
        else
        {
            if (_one is not null)
            {
                _one.Selected = (uint)at;
            }

            _several?.SelectItem((uint)at, true);
        }
    }

    public void Select(T? item, bool focuses = false) => Select(item is null ? -1 : _items.IndexOf(item), focuses);

    public void ScrollTo(int at)
    {
        if (at >= 0 && at < _items.Count)
        {
            View.ScrollTo((uint)at, Gtk.ListScrollFlags.None, null);
        }
    }

    /// <summary>Scrolls so far that the row of this is at a height on the screen.</summary>
    public void KeepAt(T item, double top)
    {
        ScrollTo(_items.IndexOf(item));

        // Only after the next picture is drawn, GTK knows where the row is.
        var pictures = 0;
        View.AddTickCallback((_, _) =>
        {
            if (++pictures < 2)
            {
                return true;
            }

            if (PlaceIn(_items.IndexOf(item)) is var (now, _))
            {
                var bar = Widget.GetVadjustment()!;
                bar.SetValue(bar.GetValue() + now - top);
            }

            return false;
        });
    }

    /// <summary>
    /// Shows a row, and makes it the one that Tab goes to. Otherwise that is one the list chose long
    /// ago, which can be far out of sight. For when the keyboard is elsewhere.
    /// </summary>
    public void StartAt(int at)
    {
        if (at >= 0 && at < _items.Count)
        {
            View.ScrollTo((uint)at, Gtk.ListScrollFlags.Focus, null);
        }
    }

    /// <summary>The user can see the row of this, or a part of it.</summary>
    public bool IsInView(T item) => _bound.Values.FirstOrDefault(b => ReferenceEquals(b.Item, item))?.Row.Widget is { } row && IsInView(row);

    /// <summary>The row at a height on the screen, with where it is.</summary>
    public (T Item, Gtk.Widget Row, double Top, double Height)? RowAt(double y) =>
        Drawn().Where(r => y >= r.Top && y < r.Top + r.Height && r.At < _items.Count)
            .Select(r => ((T, Gtk.Widget, double, double)?)(_items[r.At], Rows().First(b => b.At == r.At).Row, r.Top, r.Height)).FirstOrDefault();

    /// <summary>How much of the list is on the screen.</summary>
    public ScreenRows Seen => ScreenRows.Of(_items.Count, Drawn(), Widget.GetHeight());

    private IEnumerable<(int At, double Top, double Height)> Drawn()
    {
        foreach (var (at, row) in Rows())
        {
            if (row.GetMapped() && row.TranslateCoordinates(Widget, 0, 0, out _, out var top))
            {
                yield return (at, top, row.GetHeight());
            }
        }
    }

    /// <summary>The rows that GTK has made, with everything that belongs to them.</summary>
    private IEnumerable<(int At, Gtk.Widget Row)> Rows() =>
        _bound.Values.Where(b => b.Item is not null && b.Row.Widget.GetParent() is not null).Select(b => (b.At, b.Row.Widget.GetParent()!));

    /// <summary>
    /// How wide the list has to be for the longest name in it. GTK only makes the rows near those on the
    /// screen, so the others are taken to have as much around their names as these.
    /// </summary>
    public int WidestRow()
    {
        using var layout = View.CreatePangoLayout("");
        int WidthOf(T item)
        {
            layout.SetText(NameOf?.Invoke(item) ?? "", -1);
            layout.GetPixelSize(out var width, out _);
            return width;
        }

        var around = 0;
        foreach (var (at, row) in Rows().Where(r => r.At < _items.Count))
        {
            row.Measure(Gtk.Orientation.Horizontal, -1, out _, out var width, out _, out _);
            around = Math.Max(around, width - WidthOf(_items[at]));
        }

        // The last is for the scroll bar.
        return _items.OrderByDescending(i => NameOf?.Invoke(i).Length).Take(50).Select(WidthOf).DefaultIfEmpty().Max() + around + 18;
    }

    /// <summary>How many rows a distance from the bottom is.</summary>
    public double RowsIn(double distance)
    {
        // While rows change, GTK can say the same place for two of them.
        Dictionary<int, double> heights = [];
        foreach (var (at, row) in Rows())
        {
            heights[at] = row.GetHeight();
        }

        return ScreenRows.In(distance, Enumerable.Range(1, _items.Count).Select(i => heights.TryGetValue(_items.Count - i, out var height) ? height : (double?)null));
    }

    /// <summary>Where a row is on the screen, or null when GTK hasn't made it.</summary>
    public (double Top, double Height)? PlaceIn(int at) => Drawn().Where(r => r.At == at).Select(r => ((double, double)?)(r.Top, r.Height)).FirstOrDefault();

    /// <summary>How many rows the user can see.</summary>
    public int CountInView() => _bound.Values.Count(b => b.Item is not null && IsInView(b.Row.Widget));

    private bool IsInView(Gtk.Widget row) => row.GetMapped() && row.TranslateCoordinates(Widget, 0, 0, out _, out var y) && y + row.GetHeight() > 0 && y < Widget.GetHeight();

    /// <summary>Gives the list the keyboard, at the selected row or else the one that is given.</summary>
    public void Focus(int otherwise = 0)
    {
        if (_items.Count == 0 || !(Index >= 0 || otherwise >= 0))
        {
            View.GrabFocus();
        }
        else
        {
            Select(Index >= 0 ? Index : Math.Min(otherwise, _items.Count - 1), focuses: true);
        }
    }

    /// <summary>Shows every row again, when how it looks or what is said about it changed.</summary>
    public void Refresh()
    {
        foreach (var bound in _bound.Values)
        {
            bound.Show();
        }
    }

    private Bound? BoundOf(GObject.Object item) => _bound.GetValueOrDefault(item.Handle.DangerousGetHandle());

    private void Listen(Bound bound, bool opensOnClick)
    {
        var right = Gtk.GestureClick.New();
        right.SetButton(3);
        right.OnPressed += (_, e) =>
        {
            if (bound.Item is { } item)
            {
                if (!AllSelected.Contains(item))
                {
                    Select(_items.IndexOf(item));
                }

                bound.Row.Widget.TranslateCoordinates(View, e.X, e.Y, out var x, out var y);
                MenuWanted?.Invoke(x, y);
            }
        };
        bound.Listen(right);
        var middle = Gtk.GestureClick.New();
        middle.SetButton(2);
        middle.OnReleased += (_, _) =>
        {
            if (bound.Item is { } item)
            {
                MiddleClicked?.Invoke(item);
            }
        };
        bound.Listen(middle);
        if (opensOnClick)
        {
            var left = Gtk.GestureClick.New();
            left.SetButton(1);
            left.OnReleased += (_, _) =>
            {
                if (bound.Item is { } item)
                {
                    Chosen?.Invoke(item);
                }
            };
            bound.Listen(left);
        }
    }

    /// <summary>A row on the screen, and what it shows now.</summary>
    private sealed class Bound(RowsView<T> list, Gtk.ListItem item, IRow<T> row)
    {
        private readonly List<Gtk.EventController> _controllers = [];

        public IRow<T> Row { get; } = row;

        public void Listen(Gtk.EventController controller)
        {
            _controllers.Add(controller);
            Row.Widget.AddController(controller);
        }

        public void Changed(GObject.Object sender, GObject.Object.NotifySignalArgs e)
        {
            if (e.Pspec.GetName() == "selected")
            {
                Row.Select(item.Selected);
            }
        }

        public void End()
        {
            Unbind();
            item.OnNotify -= Changed;
            item.SetChild(null);
            _controllers.ForEach(Row.Widget.RemoveController);
            Row.End();
        }

        public T? Item { get; private set; }

        public int At => (int)item.GetPosition();

        public void Bind()
        {
            Unbind();
            if (list.PlaceOf is not null && Row.Widget.GetParent() is { } own)
            {
                own.AccessibleRole = Gtk.AccessibleRole.TreeItem;
            }

            Item = list._items.ElementAtOrDefault((int)item.GetPosition());
            if (Item is INotifyPropertyChanged about)
            {
                about.PropertyChanged += OnChanged;
            }

            Show();
        }

        public void Unbind()
        {
            if (Item is INotifyPropertyChanged about)
            {
                about.PropertyChanged -= OnChanged;
            }

            Item = null;
        }

        public void Show()
        {
            if (Item is not null)
            {
                Row.Show(Item);
                item.SetAccessibleLabel(list._spoken(Item));
                item.SetAccessibleDescription(list.Divides(Item) ? "separator" : "");
                list.Redrawn?.Invoke(Item);
            }
        }

        /// <summary>Tells which one of how many it is, and where in a tree.</summary>
        public void Number(IReadOnlyList<(int At, int Of)> all)
        {
            if (Item is null || Row.Widget.GetParent() is not { } own || item.GetPosition() >= all.Count)
            {
                return;
            }

            // Of what only divides the others, 0 is read as no number at all.
            var (at, of) = all[(int)item.GetPosition()];
            Widgets.SetPosition(own, at, of);
            if (list.PlaceOf?.Invoke(Item) is var (level, isOpen))
            {
                Widgets.SetTreePlace(own, level, isOpen);
            }
        }

        private void OnChanged(object? sender, PropertyChangedEventArgs e) => Show();
    }
}
