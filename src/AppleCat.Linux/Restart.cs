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

/// <summary>Starts the program over, such as after a backup was restored.</summary>
public static unsafe partial class Restart
{
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int execv(string program, byte** arguments);

    internal static string ProgramPath(string? process)
    {
        const string Gone = " (deleted)";
        if (process is not null && process.EndsWith(Gone, StringComparison.Ordinal) && !File.Exists(process))
        {
            process = process[..^Gone.Length];
        }

        return File.Exists(process) ? process : "/proc/self/exe";
    }

    /// <summary>Starts this program over in the same process, with other arguments. Only comes back when that failed.</summary>
    public static void Again(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (OperatingSystem.IsMacOS())
        {
            var program = Environment.ProcessPath!;
            Become(program, [program, .. Path.GetFileName(program) == "dotnet" ? [Environment.GetCommandLineArgs()[0]] : Array.Empty<string>(), .. arguments]);
            return;
        }

        // How it was started: by itself, or by the dotnet program with the name of a file.
        var own = File.ReadAllText("/proc/self/cmdline").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var all = own.Take(own.Length > 1 && own[1].EndsWith(".dll", StringComparison.Ordinal) ? 2 : 1).ToList();
        Become(ProgramPath(Environment.ProcessPath), [.. all, .. arguments]);
    }

    /// <summary>Goes on as another program in the same process. Only comes back when that failed.</summary>
    /// <param name="program">Its whole path.</param>
    /// <param name="all">Its arguments, with its own name first.</param>
    public static void Become(string program, IReadOnlyList<string> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        var pointers = stackalloc byte*[all.Count + 1];
        for (var i = 0; i < all.Count; i++)
        {
            pointers[i] = (byte*)Marshal.StringToCoTaskMemUTF8(all[i]);
        }

        pointers[all.Count] = null;
        _ = execv(program, pointers);
    }
}
