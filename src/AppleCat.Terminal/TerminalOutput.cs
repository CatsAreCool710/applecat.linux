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

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace AppleCat.Terminal;

/// <summary>Draw while the terminal takes output. Keep what it didn't take in order.</summary>
internal sealed class TerminalOutput(int file) : IDisposable
{
    private readonly SafeFileHandle _handle = Native.OpenOutput(file);
    private readonly Queue<ReadOnlyMemory<byte>> _waiting = [];
    private readonly Lock _lock = new();
    private ReadOnlyMemory<byte> _first;
    private bool _gone;

    private int File => (int)_handle.DangerousGetHandle();

    /// <summary>The file to poll when another drawing has to wait.</summary>
    public int Waiting { get; private set; } = -1;

    public void Send(ReadOnlyMemory<byte> bytes)
    {
        lock (_lock)
        {
            if (!_gone && !bytes.IsEmpty)
            {
                _waiting.Enqueue(bytes);
                WriteReady();
            }
        }
    }

    /// <summary>Whether the loop can draw what changed since last time.</summary>
    public bool Ready()
    {
        lock (_lock)
        {
            WriteReady();
            return Waiting < 0;
        }
    }

    private void WriteReady()
    {
        // Give input and posted work another turn after 64 KB, even on a fast terminal.
        for (var part = 0; !_gone && part < 16; part++)
        {
            Waiting = File;
            var ready = Native.Writable(File, 0);
            if (ready == 0)
            {
                return;
            }

            if (ready > 0 && _first.IsEmpty && !_waiting.TryDequeue(out _first))
            {
                Waiting = -1;
                return;
            }

            var count = ready < 0 ? -1 : Native.SendPart(File, _first.Span);
            if (count < 0)
            {
                _gone = true;
                Waiting = -1;
                _first = default;
                _waiting.Clear();
            }
            else if (count == 0)
            {
                return;
            }
            else
            {
                _first = _first[count..];
            }
        }
    }

    /// <summary>Don't keep the shell waiting if the terminal won't take the last part.</summary>
    public void Finish()
    {
        var start = Stopwatch.GetTimestamp();
        while (!Ready() && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(1))
        {
            _ = Native.Writable(File, 10);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _gone = true;
            _handle.Dispose();
        }
    }
}
