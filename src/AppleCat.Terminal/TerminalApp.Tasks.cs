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

using AppleCat.Core;

namespace AppleCat.Terminal;

internal sealed partial class TerminalApp
{
    internal void Watch(Task task) => _ = WatchAsync(task, OnFailed);

    internal static async Task WatchAsync(Task task, Action<Exception> failed)
    {
        try
        {
            await task;
        }
#pragma warning disable CA1031 // One failed command shouldn't end every conversation.
        catch (Exception e)
#pragma warning restore CA1031
        {
            failed(e);
        }
    }

    internal static void Report(Exception e, Action<string> tell)
    {
        ErrorLog.Write(e);
        tell("Something went wrong: " + e.Message);
    }

    internal void Rescue() => Rescue(_app);

    internal static void Rescue(ChatApp app) => app.Rescue(TimeSpan.FromSeconds(3));
}
