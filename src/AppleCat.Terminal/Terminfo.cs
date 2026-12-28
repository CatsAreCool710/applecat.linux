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

namespace AppleCat.Terminal;

/// <summary>
/// What the system knows about a kind of terminal (terminfo), read by the library that Readline uses
/// for the same, so that nothing more has to be installed.
/// </summary>
internal sealed unsafe class Terminfo
{
    private static readonly Lock _turn = new();
    private readonly Dictionary<string, int> _numbers = [];
    private readonly Dictionary<string, string> _texts = [];
    private readonly HashSet<string> _flags = [];

    /// <summary>All that AppleCat asks for. The library keeps only one terminal at a time, so it is read at once.</summary>
    private static readonly string[] _askedFlags = ["xenl", "XT", "RGB", "Tc"];

    private static readonly string[] _askedNumbers = ["colors", "ncv", "RGB"];

    private static readonly string[] _askedTexts = ["bold", "rev", "smul", "sitm", "smxx", "il1", "ich", "ich1", "dch", "hpa", "tsl", "BE", "fe"];

    private Terminfo()
    {
    }

    public bool Is(string flag) => _flags.Contains(flag);

    /// <summary>A number, or null where the terminal has none.</summary>
    public int? Number(string name) => _numbers.TryGetValue(name, out var number) ? number : null;

    public bool Has(string text) => _texts.ContainsKey(text);

    public string Text(string name) => _texts.GetValueOrDefault(name, "");

    /// <summary>What is known about a terminal, or null when the system doesn't know it.</summary>
    public static Terminfo? Read(string term)
    {
        if (term.Length == 0 || !NativeLibrary.TryLoad("libreadline.so.8", out var library))
        {
            return null;
        }

        // Looking in a library looks in those that it needs too. Which one it is differs between systems.
        if (!NativeLibrary.TryGetExport(library, "setupterm", out var start) || !NativeLibrary.TryGetExport(library, "tigetflag", out var flag)
            || !NativeLibrary.TryGetExport(library, "tigetnum", out var number) || !NativeLibrary.TryGetExport(library, "tigetstr", out var text))
        {
            return null;
        }

        lock (_turn)
        {
            var name = Marshal.StringToCoTaskMemUTF8(term);
            try
            {
                var error = 0;
                if (((delegate* unmanaged[Cdecl]<nint, int, int*, int>)start)(name, 1, &error) != 0)
                {
                    return null;
                }

                var found = new Terminfo();
                foreach (var one in _askedFlags)
                {
                    if (Ask(one, n => ((delegate* unmanaged[Cdecl]<nint, int>)flag)(n)) > 0)
                    {
                        found._flags.Add(one);
                    }
                }

                foreach (var one in _askedNumbers)
                {
                    if (Ask(one, n => ((delegate* unmanaged[Cdecl]<nint, int>)number)(n)) is >= 0 and var count)
                    {
                        found._numbers[one] = (int)count;
                    }
                }

                foreach (var one in _askedTexts)
                {
                    // Minus one says that it isn't a text at all.
                    if (Ask(one, n => ((delegate* unmanaged[Cdecl]<nint, nint>)text)(n)) is not (0 or -1) and var at)
                    {
                        found._texts[one] = Marshal.PtrToStringUTF8(at) ?? "";
                    }
                }

                return found;
            }
            finally
            {
                Marshal.FreeCoTaskMem(name);
            }
        }
    }

    private static nint Ask(string name, Func<nint, nint> ask)
    {
        var bytes = Marshal.StringToCoTaskMemUTF8(name);
        try
        {
            return ask(bytes);
        }
        finally
        {
            Marshal.FreeCoTaskMem(bytes);
        }
    }
}
