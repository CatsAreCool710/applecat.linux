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

using System.Globalization;
using System.Runtime.InteropServices;

namespace AppleCat.Linux;

/// <summary>The shell that a program runs in, if there is one that can bring it back after Ctrl+Z.</summary>
public static partial class ShellAbove
{
    /// <summary>What started a process, its group and its session. A shell has each of its jobs in a group of its own.</summary>
    internal readonly record struct Links(int Parent, int Group, int Session);

    /// <summary>
    /// Whether there is one, as the system itself sees it. There is none after ssh -t host applecat-cli, or in a window that a
    /// terminal opened only for AppleCat. Whoever stops there can't be started again.
    /// </summary>
    public static bool IsThere() => IsThere(Environment.ProcessId, Find);

    internal static bool IsThere(int process, Func<int, Links?> find)
    {
        if (find(process) is not { } own)
        {
            return false;
        }

        // What a shell started may have started this one in turn, such as a script.
        var next = own;
        while (find(next.Parent) is { } above && above.Session == own.Session)
        {
            if (above.Group != own.Group)
            {
                return true;
            }

            next = above;
        }

        return false;
    }

    internal static Links? Find(int process)
    {
        if (process <= 0 || getpgid(process) is not (> 0 and var group) || getsid(process) is not (> 0 and var session))
        {
            return null;
        }

        return new(OperatingSystem.IsMacOS() ? ParentOnMac(process) : OuterTerminal.ParentOf(process), group, session);
    }

    private static int ParentOnMac(int process)
    {
        var answer = SystemPrograms.AskAsync("/bin/ps", 2, "-o", "ppid=", "-p", process.ToString(CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
        return int.TryParse(answer?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parent) ? parent : 0;
    }

    [LibraryImport("libc")]
    private static partial int getpgid(int process);

    [LibraryImport("libc")]
    private static partial int getsid(int process);
}
