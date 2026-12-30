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

    [LibraryImport(C, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int setenv(string name, string value, int replaces);

    [LibraryImport(C, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int unsetenv(string name);

    [LibraryImport(C)]
    private static partial int tcgetattr(int file, uint* settings);

    private const int Letters = 0;

    /// <summary>
    /// Has the C library, and Readline with it, take text as UTF-8, whatever the terminal has. What is
    /// written and typed is turned into that of the terminal here (see <see cref="Charset"/>).
    /// </summary>
    public static void UseUtf8() => _ = NameOfUtf8();

    private static string NameOfUtf8()
    {
        foreach (var name in new[] { "", "C.UTF-8", "en_US.UTF-8" })
        {
            if (setlocale(Letters, name) != 0 && Codeset() == "UTF-8")
            {
                return name;
            }
        }

        return "";
    }

    /// <summary>Does something of a library that sets the locale by itself, from the environment.</summary>
    public static void InUtf8(Action action)
    {
        const string All = "LC_ALL";
        if (NameOfUtf8() is { Length: > 0 } name)
        {
            var usual = Environment.GetEnvironmentVariable(All);
            _ = setenv(All, name, 1);
            try
            {
                action();
            }
            finally
            {
                _ = usual is null ? unsetenv(All) : setenv(All, usual, 1);
            }
        }
        else
        {
            action();
        }
    }

    private static string? Codeset()
    {
        const int Encoding = 14;
        return Marshal.PtrToStringUTF8(nl_langinfo(Encoding));
    }

    /// <summary>The encoding that the system has for a locale, or null when it isn't installed.</summary>
    public static string? CodesetOf(string locale)
    {
        var name = setlocale(Letters, locale) == 0 ? null : Codeset();
        UseUtf8();
        return name;
    }

    /// <summary>The terminal told the system that what is typed in it is UTF-8. Those on a cable don't, and neither do old ones.</summary>
    public static bool TerminalSaysUtf8()
    {
        const uint IUtf8 = 0x4000;
        var settings = stackalloc uint[64];
        return tcgetattr(0, settings) == 0 && (settings[0] & IUtf8) != 0;
    }

    /// <summary>Writes all of a text, however often the terminal takes only a part.</summary>
    public static void Write(int file, string text)
    {
        if (text.Length > 0)
        {
            Write(file, Charset.Now.Bytes(text));
        }
    }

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
