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

using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// The panes of a window, beside each other or below each other, with something between them to move
/// with the mouse or the arrow keys. Where the window is too narrow for them, as with large text, they
/// are below each other after all, and where it is too low too, only the one that the user is at is seen.
/// Three or four can be in two rows, with one thing to move between the columns and one between the rows.
/// </summary>
internal sealed class SplitArea : OwnLayout
{
    /// <summary>With large buttons, a pane needs this much more room.</summary>
    private const double Larger = 1.25;

    private readonly ChatApp _app;
    private readonly Action<string> _say;
    private readonly List<SplitSizer> _sizers = [];
    private IReadOnlyList<ChatPane> _panes = [];
    private ChatPane? _here;
    private (int Width, int Height) _room;
    private bool _isBelow;
    private bool _isAlone;
    private bool _isGrid;

    /// <summary>What each has while the mouse moves what is between them.</summary>
    private double[]? _dragged;

    /// <summary>The same in two rows: what the columns on the left have, and the first row, in percent.</summary>
    private double[]? _draggedGrid;

    public SplitArea(ChatApp app, Action<string> say)
    {
        (_app, _say) = (app, say);
        Widget.WidthRequest = 200;
    }

    /// <summary>The panes that there is room for, in their order.</summary>
    public IEnumerable<ChatPane> Seen => _panes.Where(p => p.Widget.Visible);

    /// <summary>Shows these panes, in this order. Those that stay keep the keyboard.</summary>
    public void Show(IReadOnlyList<ChatPane> panes, ChatPane here)
    {
        foreach (var gone in _panes.Except(panes))
        {
            Widget.Remove(gone.Widget);
        }

        foreach (var added in panes.Except(_panes))
        {
            Widget.Append(added.Widget);
        }

        while (_sizers.Count > panes.Count - 1)
        {
            Widget.Remove(_sizers[^1].Widget);
            _sizers.RemoveAt(_sizers.Count - 1);
        }

        while (_sizers.Count < panes.Count - 1)
        {
            var at = _sizers.Count;
            var sizer = new SplitSizer();
            sizer.Stepped += by =>
            {
                _say(SplitLook.Step(_app.Splits, at, by, _isGrid));
                Widget.QueueResize();
            };
            sizer.DragBegan += () => (_dragged, _draggedGrid) = (_isGrid ? null : [.. _app.Splits.All.Select(s => s.Share)], _isGrid ? GridNow() : null);
            sizer.Dragged += by => Drag(at, by);
            sizer.DragEnded += () => Keep(at);
            sizer.Left += NameSizers;
            _sizers.Add(sizer);
            Widget.Append(sizer.Widget);
        }

        // Tab and screen readers go through them as they are on the screen, also once they were swapped.
        Gtk.Widget? before = null;
        foreach (var (index, pane) in panes.Index())
        {
            if (index > 0)
            {
                Widget.ReorderChildAfter(_sizers[index - 1].Widget, before);
                before = _sizers[index - 1].Widget;
            }

            Widget.ReorderChildAfter(pane.Widget, before);
            before = pane.Widget;
        }

        (_panes, _here) = (panes, here);
        Lay();
        NameSizers();
    }

    /// <summary>Looks again whether they fit, as after the zoom changed.</summary>
    public override void Lay()
    {
        (_isBelow, _isAlone, _isGrid) = Fit();
        foreach (var pane in _panes)
        {
            pane.Widget.Visible = !_isAlone || pane == _here;
        }

        foreach (var (index, sizer) in _sizers.Index())
        {
            sizer.Widget.Visible = !_isAlone && !(_isGrid && index > 1);
            sizer.Turn(_isGrid ? index == 1 : _isBelow);
        }

        NameSizers();
        Widget.QueueResize();
    }

    private (bool IsBelow, bool IsAlone, bool IsGrid) Fit() => SplitLook.Fit(_panes.Count, _app.Splits.IsBelow, _room.Width, _room.Height, Scale, _app.Splits.IsGrid && _panes.Count > 2);

    private double Scale => ScaleOf(_app.Preferences);

    public static double ScaleOf(Preferences preferences) => preferences.TextScale * (preferences.HasLargeTargets ? Larger : 1);

    /// <summary>Their size is in the name for whoever comes to them. While one has the keyboard, only what changes is said.</summary>
    private void NameSizers()
    {
        foreach (var (index, sizer) in _sizers.Index())
        {
            if (!sizer.Widget.HasFocus)
            {
                Widgets.SetName(sizer.Widget, SplitLook.SizeOf(_app.Splits, index, _isGrid));
            }
        }
    }

    // ---- The mouse.

    /// <summary>The mouse is so far now from where it took hold, as seen from what it moves, which goes along.</summary>
    private void Drag(int at, (double X, double Y) by)
    {
        if (_draggedGrid is { } grid && _panes.Count > 2)
        {
            // The last of three is as wide as both columns, so the first two tell how wide those are.
            var isRow = at == 1;
            var (one, next) = isRow ? (_panes[0].Widget.GetHeight(), _panes[2].Widget.GetHeight()) : (_panes[0].Widget.GetWidth(), _panes[1].Widget.GetWidth());
            var least = LeastInGrid(isRow ? Gtk.Orientation.Vertical : Gtk.Orientation.Horizontal);
            if (one + next > 0)
            {
                grid[at] = 100 * SplitLook.Dragged((one, next), one + (isRow ? by.Y : by.X), (least[0], least[1]), isRow, Scale) / (one + next);
                Widget.QueueResize();
            }

            return;
        }

        if (_dragged is null || _dragged.Length != _panes.Count)
        {
            return;
        }

        var sizes = _panes.Select(p => (double)(_isBelow ? p.Widget.GetHeight() : p.Widget.GetWidth())).ToArray();
        var (first, second) = (sizes[at], sizes[at + 1]);

        // No further than they can go, so that the size that is kept and told is the one that is seen.
        sizes[at] = SplitLook.Dragged((first, second), first + (_isBelow ? by.Y : by.X), (NeededBy(_panes[at]), NeededBy(_panes[at + 1])), _isBelow, Scale);
        sizes[at + 1] = first + second - sizes[at];
        _dragged = sizes;
        Widget.QueueResize();
    }

    private void Keep(int at)
    {
        if (_draggedGrid is { } grid && at < grid.Length)
        {
            SplitLook.ResizeGrid(_app.Splits, at, grid[at]);
        }
        else if (_dragged is { } shares && shares.Length == _app.Splits.All.Count)
        {
            _app.Splits.Resize(shares);
        }

        (_dragged, _draggedGrid) = (null, null);
        Widget.QueueResize();
        NameSizers();
    }

    // ---- Where they go.

    private int[] SizesIn(int room)
    {
        var least = _panes.Select(NeededBy).ToArray();
        return [.. SplitLook.Divide(_dragged is { } now && now.Length == _panes.Count ? now : [.. _panes.Select(p => p.Split?.Share ?? 1)], Math.Max(0, room - (SplitLook.Between * _sizers.Count)), least)];
    }

    private double[] GridNow() => _draggedGrid ?? [SplitLook.PercentAt(_app.Splits, 0, isGrid: true), _app.Splits.FirstRow];

    /// <summary>What each column needs at least, or each row.</summary>
    private int[] LeastInGrid(Gtk.Orientation way)
    {
        int Of(Func<int, bool> isIn) => _panes.Index().Where(p => isIn(p.Index)).Max(p => Math.Max(60, LeastOf(p.Item.Widget, way)));
        return way == Gtk.Orientation.Horizontal ? [Of(i => i == 0 || (i == 2 && _panes.Count > 3)), Of(i => i is 1 or 3)] : [Of(i => i < 2), Of(i => i > 1)];
    }

    private IReadOnlyList<(int X, int Y, int Width, int Height)> Grid(int width, int height)
    {
        var now = GridNow();
        return SplitLook.Grid(_panes.Count, now[0], now[1], width, height, (LeastInGrid(Gtk.Orientation.Horizontal), LeastInGrid(Gtk.Orientation.Vertical)));
    }

    private int NeededBy(ChatPane pane) => Math.Max(60, LeastOf(pane.Widget, _isBelow ? Gtk.Orientation.Vertical : Gtk.Orientation.Horizontal));

    protected override (int Least, int Natural) Measure(Gtk.Orientation way, int room)
    {
        var (least, natural) = (0, 0);
        var seen = Seen.ToList();
        if (_isGrid && seen.Count > 2)
        {
            return MeasureGrid(way, room);
        }

        var isAlong = way == Gtk.Orientation.Vertical == _isBelow;
        var sizes = seen.Count > 1 && room > 0 && !isAlong ? SizesIn(room) : null;
        foreach (var (index, pane) in seen.Index())
        {
            // GTK asks for less than a pane can be, to find out. It must not be passed on.
            var across = sizes is null ? room : Math.Max(sizes[index], NeededBy(pane));
            pane.Widget.Measure(way, across, out var its, out var usual, out _, out _);

            // In a smaller window there would be only one of them.
            least = Math.Max(least, its);
            natural = seen.Count > 1 && isAlong ? natural + usual + (index > 0 ? SplitLook.Between : 0) : Math.Max(natural, usual);
        }

        return (least, Math.Max(least, natural));
    }

    private (int Least, int Natural) MeasureGrid(Gtk.Orientation way, int room)
    {
        var isAcross = way == Gtk.Orientation.Horizontal;
        var cells = !isAcross && room > 0 ? Grid(room, 0) : null;
        var (least, usual) = (0, new int[2]);
        foreach (var (index, pane) in _panes.Index())
        {
            pane.Widget.Measure(way, cells is null ? -1 : Math.Max(cells[index].Width, LeastOf(pane.Widget, Gtk.Orientation.Horizontal)), out var its, out var natural, out _, out _);

            // In a smaller window there would be only one of them.
            least = Math.Max(least, its);
            var line = isAcross ? index % 2 : index / 2;
            usual[line] = Math.Max(usual[line], natural);
        }

        return (least, Math.Max(least, usual.Sum() + SplitLook.Between));
    }

    protected override void Allocate(int width, int height)
    {
        _room = (width, height);
        if (_panes.Count > 1 && Fit() != (_isBelow, _isAlone, _isGrid))
        {
            LaySoon();
        }

        if (_isAlone || _panes.Count < 2)
        {
            if (Seen.FirstOrDefault() is { } only)
            {
                Place(only.Widget, 0, 0, width, height);
            }

            return;
        }

        if (_isGrid && _panes.Count > 2)
        {
            foreach (var (part, (x, y, wide, high)) in _panes.Select(p => p.Widget as Gtk.Widget).Concat(_sizers.Take(2).Select(s => s.Widget)).Zip(Grid(width, height)))
            {
                Place(part, x, y, wide, high);
            }

            return;
        }

        var at = 0;
        foreach (var (index, size) in SizesIn(_isBelow ? height : width).Index())
        {
            if (index > 0)
            {
                Put(_sizers[index - 1].Widget, SplitLook.Between);
            }

            Put(_panes[index].Widget, size);
        }

        void Put(Gtk.Widget part, int size)
        {
            if (_isBelow)
            {
                Place(part, 0, at, width, size);
            }
            else
            {
                Place(part, at, 0, size, height);
            }

            at += size;
        }
    }
}

/// <summary>What is between two panes. Up and Left make the first one smaller, and Down and Right make it larger.</summary>
internal sealed class SplitSizer
{
    public SplitSizer()
    {
        // What it is can only be said while it is made. A box would give the keyboard to what is in it.
        Widget = Gtk.DrawingArea.NewWithProperties([new("accessible-role", new GObject.Value(Gtk.AccessibleRole.Separator))]);
        Widget.Styled("split-sizer");
        Widget.Focusable = true;
        Widget.OnKey(keys =>
        {
            var by = keys.ToString() switch { "Left" or "Up" => -1, "Right" or "Down" => 1, _ => 0 };
            if (by != 0)
            {
                Stepped?.Invoke(by);
            }

            if (Entered is not null && keys.ToString() == "Enter")
            {
                Entered();
                return true;
            }

            return by != 0;
        });
        var focus = Gtk.EventControllerFocus.New();
        focus.OnLeave += (_, _) => Widgets.Later(() => Left?.Invoke());
        Widget.AddController(focus);
        var drag = Gtk.GestureDrag.New();
        drag.OnDragBegin += (_, _) => DragBegan?.Invoke();
        drag.OnDragUpdate += (_, e) => Dragged?.Invoke((e.OffsetX, e.OffsetY));
        drag.OnDragEnd += (_, _) => DragEnded?.Invoke();
        Widget.AddController(drag);
        var click = Gtk.GestureClick.New();
        click.OnPressed += (_, e) =>
        {
            if (e.NPress == 2 && Entered is not null)
            {
                // What it does moves this from under the mouse.
                Widgets.Later(Entered);
            }
        };
        Widget.AddController(click);
    }

    public Gtk.DrawingArea Widget { get; }

    /// <summary>The arrow keys want it so many steps on.</summary>
    public event Action<int>? Stepped;

    /// <summary>Enter, or a double click.</summary>
    public event Action? Entered;

    /// <summary>The keyboard went on.</summary>
    public event Action? Left;

    public event Action? DragBegan;

    /// <summary>The mouse is so far from where it took hold. It moves along, so that is how far it still has to go.</summary>
    public event Action<(double X, double Y)>? Dragged;

    public event Action? DragEnded;

    public void Turn(bool isBelow) => Widget.SetCursorFromName(isBelow ? "row-resize" : "col-resize");
}
