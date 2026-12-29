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

namespace AppleCat.Linux;

/// <summary>What there is to play sounds on, where no sound server runs, such as on a console.</summary>
public static partial class Alsa
{
    private const string Library = "libasound.so.2";

    static unsafe Alsa()
    {
        try
        {
            // It writes problems on the terminal by itself, in the middle of what is there. They are told from here.
            _ = snd_lib_error_set_handler(&Ignore);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // There is no ALSA.
        }
    }

    /// <summary>Keeps it from writing on the terminal, for whoever plays something through it.</summary>
    public static void BeQuiet()
    {
        // It was done before this.
    }

    /// <summary>What there is to play sounds on: what each is called, and what ALSA knows it as. Empty when it can't say.</summary>
    public static (string Name, string Id)[] ReadDevices()
    {
        var found = new List<(string, string)>();
        try
        {
            if (snd_device_name_hint(-1, "pcm", out var hints) < 0)
            {
                return [];
            }

            for (var at = 0; Marshal.ReadIntPtr(hints, at * nint.Size) is var hint && hint != 0; at++)
            {
                // Those that only record say so. The others say nothing, or that they play.
                if (Take(hint, "IOID") is not "Input" && Take(hint, "NAME") is { Length: > 0 } id && id != "null")
                {
                    // A description has two lines: the card, and what of it.
                    found.Add((Take(hint, "DESC") is { Length: > 0 } about ? about.ReplaceLineEndings(", ") : id, id));
                }
            }

            _ = snd_device_name_free_hint(hints);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // There is no ALSA.
        }

        return [.. found];
    }

    /// <summary>What it says can have more arguments, which are left alone.</summary>
    [UnmanagedCallersOnly]
    private static void Ignore(nint file, int line, nint function, int error, nint format)
    {
    }

    private static string? Take(nint hint, string what)
    {
        var text = snd_device_name_get_hint(hint, what);
        try
        {
            return Marshal.PtrToStringUTF8(text);
        }
        finally
        {
            free(text);
        }
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int snd_device_name_hint(int card, string what, out nint hints);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint snd_device_name_get_hint(nint hint, string what);

    [LibraryImport(Library)]
    private static partial int snd_device_name_free_hint(nint hints);

    [LibraryImport(Library)]
    private static unsafe partial int snd_lib_error_set_handler(delegate* unmanaged<nint, int, nint, int, nint, void> handler);

    [LibraryImport("libc")]
    private static partial void free(nint pointer);
}
