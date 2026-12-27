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

namespace AppleCat.Linux;

/// <summary>The system's own voice, through Speech Dispatcher. It speaks only when the user turned it on.</summary>
public sealed partial class SystemVoice : IDisposable
{
    private const string Library = "libspeechd.so.2";

    // How it treats what comes while it speaks: a message waits for those before it.
    private const int Message = 2;

    private readonly Lock _lock = new();
    private nint _connection;
    private bool _hasFailed;

    /// <summary>Speaks, or returns false when there is no voice.</summary>
    public bool Say(string text, bool interrupts)
    {
        lock (_lock)
        {
            try
            {
                if (_connection == 0 && !_hasFailed)
                {
                    // It starts the service when that isn't running.
                    _connection = spd_open("AppleCat", "main", null, 1);
                    _hasFailed = _connection == 0;
                }

                if (_connection == 0)
                {
                    return false;
                }

                if (interrupts)
                {
                    _ = spd_cancel(_connection);
                }

                if (spd_say(_connection, Message, text) >= 0)
                {
                    return true;
                }

                // The service was restarted. The next line connects anew.
                Close();
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                ErrorLog.Write(e);
                _hasFailed = true;
            }

            return false;
        }
    }

    public void Silence()
    {
        lock (_lock)
        {
            if (_connection != 0)
            {
                _ = spd_cancel(_connection);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            Close();
            _hasFailed = true;
        }
    }

    private void Close()
    {
        if (_connection != 0)
        {
            spd_close(_connection);
            _connection = 0;
        }
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint spd_open(string client, string connection, string? user, int mode);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int spd_say(nint connection, int priority, string text);

    [LibraryImport(Library)]
    private static partial int spd_cancel(nint connection);

    [LibraryImport(Library)]
    private static partial void spd_close(nint connection);
}
