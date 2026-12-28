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

namespace AppleCat.Desktop;

/// <summary>GTK's window to pick a color with the mouse, for which Gir.Core has no function yet.</summary>
internal static partial class ColorPicker
{
    private const string Gtk4 = "libgtk-4.so.1";

    /// <summary>The color, or null when it was cancelled.</summary>
    public static async Task<Rgb?> AskAsync(Gtk.Window owner, string title, Rgb now)
    {
        using var dialog = Gtk.ColorDialog.New();
        dialog.Title = title;
        dialog.WithAlpha = false;
        var answer = new TaskCompletionSource<Rgb?>();
        Start(dialog, owner, now, (from, result) =>
        {
            var picked = gtk_color_dialog_choose_rgba_finish(from, result, 0);
            if (picked == 0)
            {
                answer.SetResult(null);
                return;
            }

            var its = Marshal.PtrToStructure<Color>(picked);
            gdk_rgba_free(picked);
            static byte Part(float value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
            answer.SetResult(new(Part(its.Red), Part(its.Green), Part(its.Blue)));
        });
        return await answer.Task;
    }

    private static unsafe void Start(Gtk.ColorDialog dialog, Gtk.Window owner, Rgb now, Action<nint, nint> finish)
    {
        var start = new Color(now.R / 255f, now.G / 255f, now.B / 255f, 1);
        gtk_color_dialog_choose_rgba(dialog.Handle.DangerousGetHandle(), owner.Handle.DangerousGetHandle(), &start, 0, &OnPicked, GCHandle.ToIntPtr(GCHandle.Alloc(finish)));
    }

    [UnmanagedCallersOnly]
    private static void OnPicked(nint from, nint result, nint data)
    {
        var handle = GCHandle.FromIntPtr(data);
        var finish = (Action<nint, nint>)handle.Target!;
        handle.Free();
        finish(from, result);
    }

    [LibraryImport(Gtk4)]
    private static unsafe partial void gtk_color_dialog_choose_rgba(
        nint dialog, nint parent, Color* start, nint cancellable, delegate* unmanaged<nint, nint, nint, void> callback, nint data);

    [LibraryImport(Gtk4)]
    private static partial nint gtk_color_dialog_choose_rgba_finish(nint dialog, nint result, nint error);

    [LibraryImport(Gtk4)]
    private static partial void gdk_rgba_free(nint color);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Color(float Red, float Green, float Blue, float Alpha);
}
