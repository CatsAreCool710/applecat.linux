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

namespace AppleCat.Desktop;

/// <summary>A widget that gives what is in it a place by its own rules. GirCore has no way to make one.</summary>
internal abstract partial class OwnLayout
{
    private const string Gtk4 = "libgtk-4.so.1";

    /// <summary>By their widgets, which is all that GTK gives when it asks.</summary>
    private static readonly Dictionary<nint, OwnLayout> All = [];
    private bool _isLayWaiting;

    protected OwnLayout()
    {
        All[Handle] = this;
        unsafe
        {
            gtk_widget_set_layout_manager(Handle, gtk_custom_layout_new(&OnRequest, &OnMeasure, &OnAllocate));
        }

        // A part that got less than it needs doesn't lie over the next one.
        Widget.Overflow = Gtk.Overflow.Hidden;
        Widget.Hexpand = true;
        Widget.Vexpand = true;
    }

    public Gtk.Box Widget { get; } = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);

    private nint Handle => Widget.Handle.DangerousGetHandle();

    /// <summary>The window goes.</summary>
    public void Forget() => All.Remove(Handle);

    /// <summary>Looks again at what there is room for.</summary>
    public abstract void Lay();

    /// <param name="room">What there is the other way, or -1.</param>
    protected abstract (int Least, int Natural) Measure(Gtk.Orientation way, int room);

    protected abstract void Allocate(int width, int height);

    /// <summary>What is shown can't change while GTK gives everything its place.</summary>
    protected void LaySoon()
    {
        if (_isLayWaiting)
        {
            return;
        }

        _isLayWaiting = true;
        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH, () =>
        {
            _isLayWaiting = false;
            Lay();
            return false;
        });
    }

    protected static int LeastOf(Gtk.Widget part, Gtk.Orientation way)
    {
        part.Measure(way, -1, out var least, out _, out _, out _);
        return least;
    }

    protected static unsafe void Place(Gtk.Widget part, int x, int y, int width, int height)
    {
        // GTK complains about less than a part needs, which can come for a moment before others make room.
        var room = new Room(x, y, Math.Max(width, LeastOf(part, Gtk.Orientation.Horizontal)), height);
        gtk_widget_size_allocate(part.Handle.DangerousGetHandle(), &room, -1);
    }

    /// <summary>A place within the widget, as GTK has it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Room(int X, int Y, int Width, int Height);

    [UnmanagedCallersOnly]
    private static int OnRequest(nint widget) => (int)Gtk.SizeRequestMode.HeightForWidth;

    [UnmanagedCallersOnly]
    private static unsafe void OnMeasure(nint widget, int way, int room, int* least, int* natural, int* leastLine, int* line)
    {
        (*least, *natural) = All.TryGetValue(widget, out var its) ? its.Measure((Gtk.Orientation)way, room) : (0, 0);
        (*leastLine, *line) = (-1, -1);
    }

    [UnmanagedCallersOnly]
    private static void OnAllocate(nint widget, int width, int height, int line)
    {
        if (All.TryGetValue(widget, out var its))
        {
            its.Allocate(width, height);
        }
    }

    [LibraryImport(Gtk4)]
    private static unsafe partial nint gtk_custom_layout_new(delegate* unmanaged<nint, int> mode, delegate* unmanaged<nint, int, int, int*, int*, int*, int*, void> measure, delegate* unmanaged<nint, int, int, int, void> allocate);

    [LibraryImport(Gtk4)]
    private static unsafe partial void gtk_widget_size_allocate(nint widget, Room* room, int line);

    [LibraryImport(Gtk4)]
    private static partial void gtk_widget_set_layout_manager(nint widget, nint manager);
}
