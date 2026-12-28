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

using System.Runtime.InteropServices;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// The panes of a window, beside each other or below each other, with something between them to move
/// with the mouse or the arrow keys. Where the window is too narrow for them, as with large text, they
/// are below each other after all, and where it is too low too, only the one that the user is at is seen.
/// </summary>
internal sealed partial class SplitArea
{
    private const string Gtk4 = "libgtk-4.so.1";

    /// <summary>With large buttons, a pane needs this much more room.</summary>
    private const double Larger = 1.25;

    /// <summary>By their widgets, which is all that GTK gives when it asks.</summary>
    private static readonly Dictionary<nint, SplitArea> Areas = [];

    private readonly ChatApp _app;
    private readonly Action<string> _say;
    private readonly List<SplitSizer> _sizers = [];
    private IReadOnlyList<ChatPane> _panes = [];
    private ChatPane? _here;
    private (int Width, int Height) _room;
    private bool _isBelow;
    private bool _isAlone;
    private bool _isLayWaiting;

    /// <summary>What each has while the mouse moves what is between them.</summary>
    private double[]? _dragged;

    public SplitArea(ChatApp app, Action<string> say)
    {
        (_app, _say) = (app, say);
        Areas[Handle] = this;
        unsafe
        {
            gtk_widget_set_layout_manager(Handle, gtk_custom_layout_new(&OnRequest, &OnMeasure, &OnAllocate));
        }

        // A pane that got less than it needs doesn't lie over the next one.
        Widget.Overflow = Gtk.Overflow.Hidden;
        Widget.Hexpand = true;
        Widget.Vexpand = true;
        Widget.WidthRequest = 200;
    }

    public Gtk.Box Widget { get; } = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);

    private nint Handle => Widget.Handle.DangerousGetHandle();

    /// <summary>The panes that there is room for, in their order.</summary>
    public IEnumerable<ChatPane> Seen => _panes.Where(p => p.Widget.Visible);

    /// <summary>The window goes.</summary>
    public void Forget() => Areas.Remove(Handle);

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
                _say(SplitLook.Step(_app.Splits, at, by));
                Widget.QueueResize();
            };
            sizer.DragBegan += () => _dragged = [.. _app.Splits.All.Select(s => s.Share)];
            sizer.Dragged += by => Drag(at, by);
            sizer.DragEnded += Keep;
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
    public void Lay()
    {
        (_isBelow, _isAlone) = Fit();
        foreach (var pane in _panes)
        {
            pane.Widget.Visible = !_isAlone || pane == _here;
        }

        foreach (var sizer in _sizers)
        {
            sizer.Widget.Visible = !_isAlone;
            sizer.Turn(_isBelow);
        }

        Widget.QueueResize();
    }

    private (bool IsBelow, bool IsAlone) Fit() => SplitLook.Fit(_panes.Count, _app.Splits.IsBelow, _room.Width, _room.Height,
        _app.Preferences.TextScale * (_app.Preferences.HasLargeTargets ? Larger : 1));

    /// <summary>Their size is in the name for whoever comes to them. While one has the keyboard, only what changes is said.</summary>
    private void NameSizers()
    {
        foreach (var (index, sizer) in _sizers.Index())
        {
            if (!sizer.Widget.HasFocus)
            {
                Widgets.SetName(sizer.Widget, SplitLook.SizeOf(_app.Splits, index));
            }
        }
    }

    // ---- The mouse.

    /// <summary>The mouse is so far now from where it took hold, as seen from what it moves, which goes along.</summary>
    private void Drag(int at, (double X, double Y) by)
    {
        if (_dragged is null || _dragged.Length != _panes.Count)
        {
            return;
        }

        var sizes = _panes.Select(p => (double)(_isBelow ? p.Widget.GetHeight() : p.Widget.GetWidth())).ToArray();
        var (first, second) = (sizes[at], sizes[at + 1]);
        var half = (first + second) / 2;

        // No further than they can go, so that the size that is kept and told is the one that is seen.
        var (least, leastNext) = (Math.Min(NeededBy(_panes[at]), half), Math.Min(NeededBy(_panes[at + 1]), half));
        sizes[at] = Math.Clamp(first + (_isBelow ? by.Y : by.X), least, first + second - leastNext);
        sizes[at + 1] = first + second - sizes[at];
        _dragged = sizes;
        Widget.QueueResize();
    }

    private void Keep()
    {
        if (_dragged is { } shares && shares.Length == _app.Splits.All.Count)
        {
            _app.Splits.Resize(shares);
        }

        _dragged = null;
        Widget.QueueResize();
        NameSizers();
    }

    // ---- Where they go.

    private int[] SizesIn(int room)
    {
        var least = _panes.Select(NeededBy).ToArray();
        return [.. SplitLook.Divide(_dragged is { } now && now.Length == _panes.Count ? now : [.. _panes.Select(p => p.Split?.Share ?? 1)], Math.Max(0, room - (SplitLook.Between * _sizers.Count)), least)];
    }

    private int NeededBy(ChatPane pane) => Math.Max(60, LeastOf(pane.Widget));

    private int LeastOf(Gtk.Widget pane)
    {
        pane.Measure(_isBelow ? Gtk.Orientation.Vertical : Gtk.Orientation.Horizontal, -1, out var least, out _, out _, out _);
        return least;
    }

    private (int Least, int Natural) Measure(Gtk.Orientation way, int room)
    {
        var (least, natural) = (0, 0);
        var seen = Seen.ToList();
        var isAlong = way == Gtk.Orientation.Vertical == _isBelow;
        var sizes = seen.Count > 1 && room > 0 && !isAlong ? SizesIn(room) : null;
        foreach (var (index, pane) in seen.Index())
        {
            // GTK asks for less than a pane can be, to find out. It must not be passed on.
            var across = sizes is null ? room : Math.Max(sizes[index], LeastOf(pane.Widget));
            pane.Widget.Measure(way, across, out var its, out var usual, out _, out _);

            // In a smaller window there would be only one of them.
            least = Math.Max(least, its);
            natural = seen.Count > 1 && isAlong ? natural + usual + (index > 0 ? SplitLook.Between : 0) : Math.Max(natural, usual);
        }

        return (least, Math.Max(least, natural));
    }

    private void Allocate(int width, int height)
    {
        _room = (width, height);
        if (_panes.Count > 1 && Fit() != (_isBelow, _isAlone) && !_isLayWaiting)
        {
            // What is shown can't change while GTK gives everything its place.
            _isLayWaiting = true;
            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH, () =>
            {
                _isLayWaiting = false;
                Lay();
                return false;
            });
        }

        if (_isAlone || _panes.Count < 2)
        {
            if (Seen.FirstOrDefault() is { } only)
            {
                Place(only.Widget, new(0, 0, width, height));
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
            Place(part, _isBelow ? new(0, at, width, size) : new(at, 0, size, height));
            at += size;
        }
    }

    private static unsafe void Place(Gtk.Widget part, Room room) => gtk_widget_size_allocate(part.Handle.DangerousGetHandle(), &room, -1);

    // ---- What GTK calls. GirCore has no way to make a layout of one's own.

    /// <summary>A place within the area, as GTK has it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Room(int X, int Y, int Width, int Height);

    [UnmanagedCallersOnly]
    private static int OnRequest(nint widget) => (int)Gtk.SizeRequestMode.HeightForWidth;

    [UnmanagedCallersOnly]
    private static unsafe void OnMeasure(nint widget, int way, int room, int* least, int* natural, int* leastLine, int* line)
    {
        (*least, *natural) = Areas.TryGetValue(widget, out var area) ? area.Measure((Gtk.Orientation)way, room) : (0, 0);
        (*leastLine, *line) = (-1, -1);
    }

    [UnmanagedCallersOnly]
    private static void OnAllocate(nint widget, int width, int height, int line)
    {
        if (Areas.TryGetValue(widget, out var area))
        {
            area.Allocate(width, height);
        }
    }

    [LibraryImport(Gtk4)]
    private static unsafe partial nint gtk_custom_layout_new(delegate* unmanaged<nint, int> mode, delegate* unmanaged<nint, int, int, int*, int*, int*, int*, void> measure, delegate* unmanaged<nint, int, int, int, void> allocate);

    [LibraryImport(Gtk4)]
    private static unsafe partial void gtk_widget_size_allocate(nint widget, Room* room, int line);

    [LibraryImport(Gtk4)]
    private static partial void gtk_widget_set_layout_manager(nint widget, nint manager);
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
    }

    public Gtk.DrawingArea Widget { get; }

    /// <summary>The arrow keys want it so many steps on.</summary>
    public event Action<int>? Stepped;

    /// <summary>The keyboard went on.</summary>
    public event Action? Left;

    public event Action? DragBegan;

    /// <summary>The mouse is so far from where it took hold. It moves along, so that is how far it still has to go.</summary>
    public event Action<(double X, double Y)>? Dragged;

    public event Action? DragEnded;

    public void Turn(bool isBelow) => Widget.SetCursorFromName(isBelow ? "row-resize" : "col-resize");
}
