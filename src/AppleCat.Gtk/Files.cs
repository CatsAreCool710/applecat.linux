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

/// <summary>Files and pictures from other programs, by dragging and by copying.</summary>
internal static partial class Files
{
    private const string Gtk4 = "libgtk-4.so.1";
    private const string GLib2 = "libglib-2.0.so.0";
    private const string GObject2 = "libgobject-2.0.so.0";
    private const string Gio2 = "libgio-2.0.so.0";

    /// <summary>Something for a widget that takes files dropped on it.</summary>
    /// <param name="over">Told the place first, where it matters what they are dropped on.</param>
    public static Gtk.DropTarget WhenDropped(Action<IReadOnlyList<string>> run, Action<double, double>? over = null)
    {
        var target = Gtk.DropTarget.New(Gdk.FileList.GetGType(), Gdk.DragAction.Copy);
        target.OnDrop += (_, e) =>
        {
            if (PathsOf(e.Value.GetBoxed()) is not { Count: > 0 } paths)
            {
                return false;
            }

            over?.Invoke(e.X, e.Y);

            // The program that they come from waits until this is over.
            Widgets.Later(() => run(paths));
            return true;
        };
        return target;
    }

    /// <summary>Whether what was copied is files or a picture, and not text.</summary>
    public static bool AreIn(Gdk.Clipboard clipboard)
    {
        var formats = clipboard.GetFormats();
        return formats.ContainGtype(Gdk.FileList.GetGType()) || (formats.ContainGtype(Gdk.Texture.GetGType()) && !formats.ContainGtype(GObject.Type.String));
    }

    /// <summary>The files that were copied, or the picture as a PNG file. Neither when the other program doesn't give them.</summary>
    public static async Task<(IReadOnlyList<string> Paths, byte[]? Picture)> ReadAsync(Gdk.Clipboard clipboard)
    {
        var areFiles = clipboard.GetFormats().ContainGtype(Gdk.FileList.GetGType());
        IReadOnlyList<string> paths = [];
        byte[]? picture = null;
        var done = new TaskCompletionSource();

        // What was read is only there until this returns.
        Start(clipboard, areFiles, (from, result) =>
        {
            try
            {
                if (areFiles)
                {
                    var value = gdk_clipboard_read_value_finish(from, result, 0);
                    paths = value == 0 ? [] : PathsOf(g_value_get_boxed(value));
                }
                else if (gdk_clipboard_read_texture_finish(from, result, 0) is var texture and not 0)
                {
                    picture = PngOf(texture);
                    g_object_unref(texture);
                }
            }
            finally
            {
                done.SetResult();
            }
        });
        await done.Task;
        return (paths, picture);
    }

    private static unsafe void Start(Gdk.Clipboard clipboard, bool areFiles, Action<nint, nint> finish)
    {
        var from = clipboard.Handle.DangerousGetHandle();
        var data = GCHandle.ToIntPtr(GCHandle.Alloc(finish));
        if (areFiles)
        {
            gdk_clipboard_read_value_async(from, gdk_file_list_get_type(), 0, 0, &OnRead, data);
        }
        else
        {
            gdk_clipboard_read_texture_async(from, 0, &OnRead, data);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnRead(nint from, nint result, nint data)
    {
        var handle = GCHandle.FromIntPtr(data);
        var finish = (Action<nint, nint>)handle.Target!;
        handle.Free();
        finish(from, result);
    }

    private static byte[] PngOf(nint texture)
    {
        var bytes = gdk_texture_save_to_png_bytes(texture);
        var start = g_bytes_get_data(bytes, out var size);
        var png = new byte[size];
        Marshal.Copy(start, png, 0, png.Length);
        g_bytes_unref(bytes);
        return png;
    }

    private static List<string> PathsOf(nint list)
    {
        var paths = new List<string>();
        if (list == 0)
        {
            return paths;
        }

        var first = gdk_file_list_get_files(list);
        for (var at = first; at != 0; at = Marshal.ReadIntPtr(at, nint.Size))
        {
            // Something on a server that isn't reachable as a file has no path.
            var path = g_file_get_path(Marshal.ReadIntPtr(at));
            if (path != 0)
            {
                paths.Add(Marshal.PtrToStringUTF8(path)!);
                g_free(path);
            }
        }

        g_slist_free(first);
        return paths;
    }

    [LibraryImport(Gtk4)]
    private static partial nint gdk_file_list_get_files(nint list);

    [LibraryImport(Gtk4)]
    private static partial nuint gdk_file_list_get_type();

    [LibraryImport(Gtk4)]
    private static unsafe partial void gdk_clipboard_read_value_async(nint clipboard, nuint type, int priority, nint cancellable, delegate* unmanaged<nint, nint, nint, void> callback, nint data);

    [LibraryImport(Gtk4)]
    private static partial nint gdk_clipboard_read_value_finish(nint clipboard, nint result, nint error);

    [LibraryImport(Gtk4)]
    private static unsafe partial void gdk_clipboard_read_texture_async(nint clipboard, nint cancellable, delegate* unmanaged<nint, nint, nint, void> callback, nint data);

    [LibraryImport(Gtk4)]
    private static partial nint gdk_clipboard_read_texture_finish(nint clipboard, nint result, nint error);

    [LibraryImport(Gtk4)]
    private static partial nint gdk_texture_save_to_png_bytes(nint texture);

    [LibraryImport(GObject2)]
    private static partial nint g_value_get_boxed(nint value);

    [LibraryImport(GObject2)]
    private static partial void g_object_unref(nint what);

    [LibraryImport(GLib2)]
    private static partial nint g_bytes_get_data(nint bytes, out nuint size);

    [LibraryImport(GLib2)]
    private static partial void g_bytes_unref(nint bytes);

    [LibraryImport(Gio2)]
    private static partial nint g_file_get_path(nint file);

    [LibraryImport(GLib2)]
    private static partial void g_slist_free(nint list);

    [LibraryImport(GLib2)]
    private static partial void g_free(nint memory);
}
