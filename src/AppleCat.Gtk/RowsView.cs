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

namespace AppleCat.Desktop;

/// <summary>What a row shows. Rows are used again for other things as the list scrolls.</summary>
internal interface IRow<in T>
{
    Gtk.Widget Widget { get; }

    void Show(T item);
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
internal sealed class RowsView<T>
    where T : class
{
    private readonly List<T> _items = [];
    private readonly Gtk.StringList _model = Gtk.StringList.New([]);
    private readonly Gtk.SingleSelection _selection;
    private readonly Func<T, string> _spoken;
    private readonly Dictionary<nint, Bound> _bound = [];
    private bool _isChanging;

    /// <param name="name">What the list is called.</param>
    /// <param name="spoken">What a screen reader says for a row.</param>
    /// <param name="opensOnClick">One click does what Enter does.</param>
    /// <param name="isAcross">They are beside each other instead of under each other.</param>
    public RowsView(string name, Func<T, string> spoken, Func<IRow<T>> make, bool opensOnClick = false, bool isAcross = false)
    {
        _spoken = spoken;
        _selection = Gtk.SingleSelection.New(_model);
        _selection.Autoselect = false;
        _selection.CanUnselect = true;
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, e) =>
        {
            var item = (Gtk.ListItem)e.Object;
            var row = make();
            var bound = new Bound(this, item, row);
            _bound[item.Handle.DangerousGetHandle()] = bound;
            item.SetChild(row.Widget);

            // The row itself has a name that says all of it, so its parts aren't read once more.
            Widgets.HideFromScreenReaders(row.Widget);
            Listen(bound, opensOnClick);
        };
        factory.OnBind += (_, e) => BoundOf(e.Object)?.Bind();
        factory.OnUnbind += (_, e) => BoundOf(e.Object)?.Unbind();
        factory.OnTeardown += (_, e) => _bound.Remove(e.Object.Handle.DangerousGetHandle());
        View = Gtk.ListView.New(_selection, factory).Named(name);
        View.TabBehavior = Gtk.ListTabBehavior.Item;
        View.OnActivate += (_, e) =>
        {
            if (e.Position < _items.Count)
            {
                Chosen?.Invoke(_items[(int)e.Position]);
            }
        };
        _selection.OnNew("selected", () =>
        {
            if (!_isChanging)
            {
                SelectionChanged?.Invoke();
            }
        });
        var focus = Gtk.EventControllerFocus.New();
        focus.OnEnter += (_, _) => Widgets.Later(() =>
        {
            // The row that Tab went to can be far away, when the mouse has scrolled since.
            if (_bound.Values.FirstOrDefault(b => b.Row.Widget.GetParent()?.HasFocusWithin() == true)?.Item is { } item && !IsInView(item))
            {
                ScrollTo(_items.IndexOf(item));
            }
        });
        View.AddController(focus);
        Widget = Widgets.Scrolled(View);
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
            else if (keys.ToString() == "Space" && Selected is { } item)
            {
                Chosen?.Invoke(item);
            }
            else
            {
                return by != 0;
            }

            return true;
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
        Widget.AddController(wheel);
    }

    public Gtk.ListView View { get; }

    public Gtk.ScrolledWindow Widget { get; }

    public IReadOnlyList<T> Items => _items;

    /// <summary>Enter, or a click where that opens.</summary>
    public event Action<T>? Chosen;

    public event Action? SelectionChanged;

    /// <summary>The right button of the mouse, on a row that is selected by then. The place is within the list.</summary>
    public event Action<double, double>? MenuWanted;

    /// <summary>The middle button of the mouse, on a row.</summary>
    public event Action<T>? MiddleClicked;

    /// <summary>The selected row, or -1.</summary>
    public int Index => _selection.Selected == Gtk.Constants.INVALID_LIST_POSITION ? -1 : (int)_selection.Selected;

    public T? Selected => Index is >= 0 and var at && at < _items.Count ? _items[at] : null;

    public bool HasFocus => View.HasFocusWithin();

    /// <summary>Takes out some rows and puts others in their place.</summary>
    public void Replace(int at, int count, IReadOnlyList<T> added)
    {
        _isChanging = true;
        _items.RemoveRange(at, count);
        _items.InsertRange(at, added);
        _model.Splice((uint)at, (uint)count, [.. added.Select(_ => "")]);
        _isChanging = false;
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
    }

    public void Select(int at, bool focuses = false, bool scrolls = true)
    {
        if (at < 0 || at >= _items.Count)
        {
            _selection.Selected = Gtk.Constants.INVALID_LIST_POSITION;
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
            _selection.Selected = (uint)at;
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
                Select(_items.IndexOf(item));
                bound.Row.Widget.TranslateCoordinates(View, e.X, e.Y, out var x, out var y);
                MenuWanted?.Invoke(x, y);
            }
        };
        bound.Row.Widget.AddController(right);
        var middle = Gtk.GestureClick.New();
        middle.SetButton(2);
        middle.OnReleased += (_, _) =>
        {
            if (bound.Item is { } item)
            {
                MiddleClicked?.Invoke(item);
            }
        };
        bound.Row.Widget.AddController(middle);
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
            bound.Row.Widget.AddController(left);
        }
    }

    /// <summary>A row on the screen, and what it shows now.</summary>
    private sealed class Bound(RowsView<T> list, Gtk.ListItem item, IRow<T> row)
    {
        public IRow<T> Row { get; } = row;

        public T? Item { get; private set; }

        public void Bind()
        {
            Unbind();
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
            }
        }

        private void OnChanged(object? sender, PropertyChangedEventArgs e) => Show();
    }
}
