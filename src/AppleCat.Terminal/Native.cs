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
using Microsoft.Win32.SafeHandles;

namespace AppleCat.Terminal;

/// <summary>What the terminal needs from the C library.</summary>
internal static unsafe partial class Native
{
    private const string C = "libc";

    /// <summary>Its numbers for the same things are others.</summary>
    private static readonly bool _isMac = OperatingSystem.IsMacOS();
    public static readonly int SignalStop = _isMac ? 17 : 19;
    public const int SignalEnd = 15;
    private const int Interrupted = 4;
    private static readonly int Again = _isMac ? 35 : 11;

    [StructLayout(LayoutKind.Sequential)]
    public struct Watched
    {
        public int File;
        public short Wanted;
        public short Got;
    }

    public const short CanRead = 1;
    public const short CanWrite = 4;

    public static TerminalOutput? Output { get; set; }

    [LibraryImport(C, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int open(string name, int flags);

    /// <summary>Use a separate handle. Making the shell's own output nonblocking would affect its other programs.</summary>
    public static SafeFileHandle OpenOutput(int file)
    {
        const int WriteOnly = 1;
        var (NoControllingTerminal, Nonblocking, CloseOnExec) = _isMac ? (0x20000, 0x4, 0x1000000) : (0x100, 0x800, 0x80000);
        var name = Marshal.PtrToStringUTF8(ttyname(file));
        var handle = name is not null && Path.IsPathFullyQualified(name)
            ? open(name, WriteOnly | NoControllingTerminal | Nonblocking | CloseOnExec)
            : -1;
        if (handle < 0)
        {
            // After su it still belongs to whoever logged in. This name opens the same one, for anyone in it.
            handle = open("/dev/tty", WriteOnly | NoControllingTerminal | Nonblocking | CloseOnExec);
        }

        if (handle < 0)
        {
            throw new IOException("The terminal can't be opened for writing");
        }

        return new(handle, ownsHandle: true);
    }

    private static bool IsForNow(int error) => error == Interrupted || error == Again;

    /// <summary>1 for ready, 0 to wait, -1 for gone.</summary>
    public static int Writable(int file, int wait)
    {
        var next = new Watched { File = file, Wanted = CanWrite };
        var result = poll(&next, 1, wait);
        return result == 0 || (result < 0 && Marshal.GetLastPInvokeError() == Interrupted) ? 0 : (next.Got & CanWrite) != 0 ? 1 : -1;
    }

    public static int SendPart(int file, ReadOnlySpan<byte> bytes)
    {
        fixed (byte* data = bytes)
        {
            var count = write(file, data, (nuint)Math.Min(4096, bytes.Length));
            return count >= 0 ? (int)count : IsForNow(Marshal.GetLastPInvokeError()) ? 0 : -1;
        }
    }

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

    [LibraryImport(C)]
    private static partial int tcsetattr(int file, int when, uint* settings);

    /// <summary>How the system treats what is typed, such as that it shows it. Null when this is no terminal.</summary>
    public static uint[]? KeepSettings()
    {
        // More than any system needs.
        var settings = new uint[64];
        fixed (uint* at = settings)
        {
            return tcgetattr(0, at) == 0 ? settings : null;
        }
    }

    public static void UseSettings(uint[]? settings)
    {
        fixed (uint* at = settings)
        {
            _ = at is null ? 0 : tcsetattr(0, 0, at);
        }
    }

    private static readonly int Letters = _isMac ? 2 : 0;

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
        var Encoding = _isMac ? 0 : 14;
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

    /// <summary>Another program has the terminal, and nothing of ours goes there.</summary>
    public static bool IsLent { get; set; }

    /// <summary>Writes all of a text, however often the terminal takes only a part.</summary>
    public static void Write(int file, string text)
    {
        if (text.Length > 0 && !(IsLent && file == 1))
        {
            var bytes = Charset.Now.Bytes(text);
            if (file == 1 && Output is { } output)
            {
                output.Send(bytes);
            }
            else
            {
                Write(file, bytes);
            }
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

            if (count == 0 || !IsForNow(Marshal.GetLastPInvokeError()))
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
