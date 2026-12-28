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

namespace AppleCat.Desktop;

/// <summary>
/// Rows that can be dragged to another place with the mouse. A line shows where one would land, which is
/// up to whoever owns the list. Nothing that is dragged can be dropped anywhere else.
/// </summary>
internal sealed partial class RowsView<T>
{
    /// <summary>Only a list of ours takes it, or a name would be dropped into the message box.</summary>
    private const string Kind = "application/x-applecat-row";

    /// <summary>So far beside all rows, none of them is meant.</summary>
    private const double Reach = 60;

    private Func<T, T, bool, (T Beside, bool IsAfter)?>? _place;
    private T? _dragged;
    private Gtk.DragSource? _source;

    /// <summary>What had the keyboard before the mouse button took it here.</summary>
    private Gtk.Widget? _beforeDrag;
    private Gtk.Widget? _line;

    /// <summary>How far a list scrolls at once while something is held near one of its ends.</summary>
    private const int Step = 12;

    /// <summary>So near an end, it scrolls.</summary>
    private const int Edge = 24;
    private int _scrolls;
    private bool _isScrolling;

    /// <summary>Has the rows dragged by the mouse.</summary>
    /// <param name="place">Where a row lands that is held over another, on its second half or not: beside which one the line goes. Null where it can't.</param>
    /// <param name="drop">The same, once the button is let go.</param>
    public void LetDrag(Func<T, T, bool, (T Beside, bool IsAfter)?> place, Action<T, T, bool> drop)
    {
        _place = place;
        var press = Gtk.GestureClick.New();
        press.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        press.OnPressed += (_, _) => _beforeDrag = (View.GetRoot() as Gtk.Window)?.GetFocus();
        View.AddController(press);

        var source = _source = Gtk.DragSource.New();
        source.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        source.SetActions(Gdk.DragAction.Move);
        source.OnPrepare += (_, e) =>
        {
            _dragged = At(e.X, e.Y, isNear: false)?.Item;
            if (_dragged is null)
            {
                return null!;
            }

            using var nothing = GLib.Bytes.New([0]);
            return Gdk.ContentProvider.NewForBytes(Kind, nothing);
        };
        source.OnDragBegin += (_, _) =>
        {
            if (_bound.Values.FirstOrDefault(b => b.Item == _dragged)?.Row.Widget is { } row)
            {
                source.SetIcon(Gtk.WidgetPaintable.New(row), 0, row.GetHeight() / 2);
            }
        };
        source.OnDragEnd += (_, _) =>
        {
            (_dragged, _scrolls, var before) = (null, 0, _beforeDrag);
            ShowLine(null);

            // Dragging isn't a reason to be somewhere else afterwards.
            if (HasFocus && before is not null && before.GetMapped() && before != View && !before.IsAncestor(View))
            {
                before.GrabFocus();
            }
        };
        View.AddController(source);

        var target = Gtk.DropTargetAsync.New(Gdk.ContentFormats.New([Kind]), Gdk.DragAction.Move);
        target.OnDragMotion += (_, e) =>
        {
            ShowLine(PlaceAt(e.X, e.Y)?.Place);
            ScrollNear(e.X, e.Y);
            return Gdk.DragAction.Move;
        };
        target.OnDragLeave += (_, _) =>
        {
            _scrolls = 0;
            ShowLine(null);
        };
        target.OnDrop += (_, e) =>
        {
            var (dragged, at) = (_dragged, PlaceAt(e.X, e.Y));
            ShowLine(null);
            e.Drop.Finish(at is null ? Gdk.DragAction.None : Gdk.DragAction.Move);
            if (dragged is not null && at is { } found)
            {
                // The rows change, and GTK isn't done with these.
                Widgets.Later(() => drop(dragged, found.Over, found.IsAfter));
            }

            return at is not null;
        };
        View.AddController(target);
    }

    /// <summary>Lets go of what is dragged, and leaves it where it was. False when nothing is. On X11, Escape doesn't do it by itself.</summary>
    public bool CancelDrag()
    {
        if (_dragged is null || _source?.GetDrag() is null)
        {
            return false;
        }

        _source.DragCancel();
        return true;
    }

    /// <summary>GTK doesn't scroll a list for what is dragged, and most of a long one would be out of reach.</summary>
    private void ScrollNear(double x, double y)
    {
        var isAcross = View.GetOrientation() == Gtk.Orientation.Horizontal;
        var (at, size) = isAcross ? (x, View.GetWidth()) : (y, View.GetHeight());
        _scrolls = at < Edge ? -Step : at > size - Edge ? Step : 0;
        if (_scrolls == 0 || _isScrolling || (isAcross ? View.GetHadjustment() : View.GetVadjustment()) is not { } place)
        {
            return;
        }

        _isScrolling = true;
        GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 30, () =>
        {
            _isScrolling = _scrolls != 0;
            place.Value += _scrolls;
            return _isScrolling;
        });
    }

    private ((T Beside, bool IsAfter) Place, T Over, bool IsAfter)? PlaceAt(double x, double y) =>
        _dragged is { } dragged && At(x, y, isNear: true) is var (over, isAfter) && _place!(dragged, over, isAfter) is { } place ? (place, over, isAfter) : null;

    /// <summary>The row at a place in the list, and whether that is in its second half.</summary>
    /// <param name="isNear">Below the last one or beside them, the nearest is meant.</param>
    private (T Item, bool IsAfter)? At(double x, double y, bool isNear)
    {
        var isAcross = View.GetOrientation() == Gtk.Orientation.Horizontal;
        var at = isAcross ? x : y;
        (T Item, bool IsAfter)? found = null;
        var least = isNear ? double.MaxValue : 1;
        if (x < -Reach || y < -Reach || x > View.GetWidth() + Reach || y > View.GetHeight() + Reach)
        {
            return null;
        }

        foreach (var bound in _bound.Values)
        {
            if (bound.Item is not { } item || bound.Row.Widget.GetParent() is not { } row || !row.GetMapped() || !row.TranslateCoordinates(View, 0, 0, out var left, out var top))
            {
                continue;
            }

            var (from, size) = isAcross ? (left, row.GetWidth()) : (top, row.GetHeight());
            var away = at < from ? from - at : Math.Max(0, at - from - size);
            if (away < least)
            {
                (least, found) = (away, (item, at > from + (size / 2)));
            }
        }

        return found;
    }

    /// <summary>The line before or after a row. It is only seen.</summary>
    private void ShowLine((T Beside, bool IsAfter)? at)
    {
        _line?.RemoveCssClass("lands-before");
        _line?.RemoveCssClass("lands-after");
        _line = at is var (beside, _) ? _bound.Values.FirstOrDefault(b => b.Item == beside)?.Row.Widget.GetParent() : null;
        _line?.AddCssClass(at!.Value.IsAfter ? "lands-after" : "lands-before");
    }
}
