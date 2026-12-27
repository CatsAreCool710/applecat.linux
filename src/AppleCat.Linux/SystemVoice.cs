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

    private const int UsualSpeed = 50;
    private const int UsualVolume = 100;
    private const int UsualPitch = 50;

    private readonly Lock _lock = new();
    private nint _connection;
    private bool _hasFailed;
    private (string Name, int Speed, int Volume, int Pitch) _wanted = ("", UsualSpeed, UsualVolume, UsualPitch);
    private (string Name, int Speed, int Volume, int Pitch) _set = ("", UsualSpeed, UsualVolume, UsualPitch);

    /// <summary>Speaks, or returns false when there is no voice.</summary>
    public bool Say(string text, bool interrupts)
    {
        lock (_lock)
        {
            try
            {
                if (!Open())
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

    /// <summary>Which voice speaks from now on, and how. Speed, volume and pitch go from 0 to 100. What is as usual is left to the user's settings for all programs.</summary>
    public void Use(string name, int speed, int volume, int pitch)
    {
        lock (_lock)
        {
            _wanted = (name, speed, volume, pitch);
            if (_wanted != _set && _connection != 0)
            {
                // A new connection has everything as usual, also what can't be set back.
                Close();
            }
        }
    }

    /// <summary>The voices there are, by name.</summary>
    public IReadOnlyList<string> Names()
    {
        lock (_lock)
        {
            var names = new List<string>();
            try
            {
                if (!Open() || spd_list_synthesis_voices(_connection) is var list && list == 0)
                {
                    return names;
                }

                for (var at = 0; Marshal.ReadIntPtr(list, at * nint.Size) is var voice && voice != 0; at++)
                {
                    if (Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(voice)) is { Length: > 0 } name)
                    {
                        names.Add(name);
                    }
                }

                free_spd_voices(list);
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                ErrorLog.Write(e);
            }

            return [.. names.Distinct(StringComparer.OrdinalIgnoreCase)];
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

    private bool Open()
    {
        if (_connection != 0 || _hasFailed)
        {
            return _connection != 0;
        }

        // It starts the service when that isn't running.
        _connection = spd_open("AppleCat", "main", null, 1);
        _hasFailed = _connection == 0;
        if (_hasFailed)
        {
            return false;
        }

        _set = _wanted;
        if (_set.Name.Length > 0)
        {
            _ = spd_set_synthesis_voice(_connection, _set.Name);
        }

        // It counts from -100 to 100.
        if (_set.Speed != UsualSpeed)
        {
            _ = spd_set_voice_rate(_connection, (_set.Speed * 2) - 100);
        }

        if (_set.Volume != UsualVolume)
        {
            _ = spd_set_volume(_connection, (_set.Volume * 2) - 100);
        }

        if (_set.Pitch != UsualPitch)
        {
            _ = spd_set_voice_pitch(_connection, (_set.Pitch * 2) - 100);
        }

        return true;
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

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int spd_set_synthesis_voice(nint connection, string name);

    [LibraryImport(Library)]
    private static partial int spd_set_voice_rate(nint connection, int rate);

    [LibraryImport(Library)]
    private static partial int spd_set_voice_pitch(nint connection, int pitch);

    [LibraryImport(Library)]
    private static partial int spd_set_volume(nint connection, int volume);

    [LibraryImport(Library)]
    private static partial nint spd_list_synthesis_voices(nint connection);

    [LibraryImport(Library)]
    private static partial void free_spd_voices(nint voices);

    [LibraryImport(Library)]
    private static partial int spd_cancel(nint connection);

    [LibraryImport(Library)]
    private static partial void spd_close(nint connection);
}
