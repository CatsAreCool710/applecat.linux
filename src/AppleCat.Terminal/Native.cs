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
using System.Text;

namespace AppleCat.Terminal;

/// <summary>What the terminal needs from the C library.</summary>
internal static unsafe partial class Native
{
    private const string C = "libc";
    public const int SignalStop = 19;
    private const int Interrupted = 4;
    private const int Again = 11;

    [StructLayout(LayoutKind.Sequential)]
    public struct Watched
    {
        public int File;
        public short Wanted;
        public short Got;
    }

    public const short CanRead = 1;

    [LibraryImport(C, SetLastError = true)]
    public static partial int poll(Watched* files, nuint count, int milliseconds);

    [LibraryImport(C, SetLastError = true)]
    public static partial nint read(int file, byte* buffer, nuint count);

    [LibraryImport(C, SetLastError = true)]
    private static partial nint write(int file, byte* buffer, nuint count);

    [LibraryImport(C)]
    public static partial int isatty(int file);

    [LibraryImport(C)]
    private static partial nint ttyname(int file);

    /// <summary>The terminal this runs in, such as /dev/tty3 for a console or /dev/pts/0.</summary>
    public static string NameOfTerminal() => Marshal.PtrToStringUTF8(ttyname(0)) ?? "";

    [LibraryImport(C)]
    public static partial int pipe(int* files);

    [LibraryImport(C)]
    public static partial int kill(int process, int signal);

    [LibraryImport(C, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint setlocale(int category, string locale);

    [LibraryImport(C)]
    private static partial nint nl_langinfo(int item);

    [LibraryImport(C)]
    public static partial int wcwidth(int letter);

    /// <summary>Has the C library, and Readline with it, take text as UTF-8.</summary>
    public static void UseUtf8()
    {
        const int Letters = 0;
        const int Encoding = 14;
        if (setlocale(Letters, "") == 0 || Marshal.PtrToStringUTF8(nl_langinfo(Encoding)) != "UTF-8")
        {
            // Every terminal of today uses it, whatever the system was told.
            _ = setlocale(Letters, "C.UTF-8");
        }
    }

    /// <summary>Writes all of a text, however often the terminal takes only a part.</summary>
    public static void Write(int file, string text) => Write(file, Encoding.UTF8.GetBytes(text));

    public static void Write(int file, ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            nint done;
            fixed (byte* at = bytes)
            {
                done = write(file, at, (nuint)bytes.Length);
            }

            if (done >= 0)
            {
                bytes = bytes[(int)done..];
                continue;
            }

            var error = Marshal.GetLastPInvokeError();
            if (error == Again)
            {
                Thread.Sleep(5);
            }
            else if (error != Interrupted)
            {
                // The terminal is gone. Reading from it says so too, and that ends the program.
                return;
            }
        }
    }

    /// <summary>What there is to read, or null at the end.</summary>
    public static byte[]? Read(int file)
    {
        var buffer = stackalloc byte[4096];
        while (true)
        {
            var count = read(file, buffer, 4096);
            if (count > 0)
            {
                return new Span<byte>(buffer, (int)count).ToArray();
            }

            if (count == 0 || Marshal.GetLastPInvokeError() is not (Interrupted or Again))
            {
                return null;
            }

            if (Marshal.GetLastPInvokeError() == Again)
            {
                return [];
            }
        }
    }

    [LibraryImport(C)]
    public static partial int getpid();
}
