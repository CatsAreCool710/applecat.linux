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

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>
/// Speaks through Fenrir, the screen reader of the console, over its socket. Fenrir reads what is on
/// the console in front by itself, so this is for what isn't there.
/// </summary>
public sealed class Fenrir : IDisposable
{
    /// <summary>Fenrir takes 8129 bytes at once, with the command. Cut text can be lost as a whole.</summary>
    private const int MostBytes = 4000;

    /// <summary>
    /// How long speaking takes about. Some versions stop what they speak for each new text, and none
    /// says when it is done. So the next one waits this long, and what comes meanwhile is put together.
    /// </summary>
    private static readonly TimeSpan _perLetter = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan _before = TimeSpan.FromMilliseconds(300);

    /// <summary>It is spelled in both ways, depending on the version.</summary>
    private static readonly string[] _usual = ["/tmp/fenrirscreenreader-daemon.sock", "/tmp/fenrirscreenreader-deamon.sock"];

    private readonly TimeProvider _clock;
    private readonly IReadOnlyList<string> _places;
    private readonly Lock _lock = new();
    private readonly Queue<string> _waiting = [];
    private readonly ITimer _timer;
    private long _spokeAt;
    private TimeSpan _busyFor;
    private bool _isEnded;

    /// <param name="places">Where its socket can be, for tests.</param>
    public Fenrir(IReadOnlyList<string>? places = null, TimeProvider? clock = null)
    {
        (_places, _clock) = (places ?? _usual, clock ?? TimeProvider.System);
        _timer = _clock.CreateTimer(_ => Next(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Where the user has its socket, or nothing for the usual place.</summary>
    public string Place { get; set; } = "";

    /// <summary>It runs, as far as can be seen without asking it.</summary>
    public bool IsThere => Places.Any(File.Exists);

    private IEnumerable<string> Places => Place.Length > 0 ? [Place] : _places;

    /// <summary>Speaks, after what is spoken already or instead of it. Returns false when Fenrir doesn't take it.</summary>
    public bool Say(string text, bool interrupts)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_lock)
        {
            if (_isEnded)
            {
                return false;
            }

            var isBusy = _clock.GetElapsedTime(_spokeAt) < _busyFor;
            if (interrupts)
            {
                _waiting.Clear();
                if (isBusy && !Send("interrupt"))
                {
                    return false;
                }

                isBusy = false;
            }

            foreach (var part in Parts(text))
            {
                if (isBusy)
                {
                    _waiting.Enqueue(part);
                }
                else if (!Speak(part))
                {
                    return false;
                }

                isBusy = true;
            }

            return true;
        }
    }

    public void Silence()
    {
        lock (_lock)
        {
            _waiting.Clear();
            if (_busyFor > TimeSpan.Zero)
            {
                _busyFor = TimeSpan.Zero;
                Send("interrupt");
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isEnded = true;
            _waiting.Clear();
            _timer.Dispose();
        }
    }

    /// <summary>The text in one line, as a new line ends a command, and in parts that Fenrir takes whole.</summary>
    internal static IEnumerable<string> Parts(string text)
    {
        var line = new StringBuilder(text.Length);
        foreach (var letter in text.ReplaceLineEndings("\n").Trim())
        {
            if (letter == '\n')
            {
                line.Append(line.Length > 0 && char.IsPunctuation(line[^1]) ? " " : ". ");
            }
            else if (!char.IsControl(letter))
            {
                line.Append(letter);
            }
        }

        var rest = line.ToString().Trim();
        while (Encoding.UTF8.GetByteCount(rest) > MostBytes)
        {
            // A letter has three bytes at most in UTF-8, or four for two of them.
            var end = rest.LastIndexOf(' ', MostBytes / 3);
            end = end > 0 ? end : char.IsHighSurrogate(rest[(MostBytes / 3) - 1]) ? (MostBytes / 3) - 1 : MostBytes / 3;
            yield return rest[..end];
            rest = rest[end..].TrimStart();
        }

        if (rest.Length > 0)
        {
            yield return rest;
        }
    }

    private void Next()
    {
        lock (_lock)
        {
            if (_isEnded || _waiting.Count == 0)
            {
                return;
            }

            // Those that came meanwhile, as many as fit.
            var text = new StringBuilder(_waiting.Dequeue());
            while (_waiting.TryPeek(out var next) && Encoding.UTF8.GetByteCount(text + ". " + next) <= MostBytes)
            {
                text.Append(char.IsPunctuation(text[^1]) ? " " : ". ").Append(_waiting.Dequeue());
            }

            if (!Speak(text.ToString()))
            {
                _waiting.Clear();
            }
        }
    }

    private bool Speak(string text)
    {
        if (!Send("say " + text))
        {
            return false;
        }

        (_spokeAt, _busyFor) = (_clock.GetTimestamp(), _before + (_perLetter * text.Length));
        _timer.Change(_busyFor, Timeout.InfiniteTimeSpan);
        return true;
    }

    /// <summary>One command for each connection, in one piece, as it only reads once.</summary>
    private bool Send(string command)
    {
        foreach (var place in Places.Where(File.Exists))
        {
            try
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { SendTimeout = 500 };
                socket.Connect(new UnixDomainSocketEndPoint(place));

                // Anyone can put a socket there, and what others write to the user is private.
                if (OwnerOf(socket) is not { } owner || (owner != 0 && owner != geteuid()))
                {
                    ErrorLog.Write($"{place} belongs to another user, so nothing is spoken through it");
                    continue;
                }

                socket.Send(Encoding.UTF8.GetBytes($"command {command}\n"));
                return true;
            }
            catch (Exception e) when (e is SocketException or IOException or ArgumentException)
            {
                // It was left there by one that has ended.
            }
        }

        return false;
    }

    /// <summary>The user that the program at the other end runs as.</summary>
    private static uint? OwnerOf(Socket socket)
    {
        const int Level = 1;
        const int PeerCredentials = 17;
        Span<byte> found = stackalloc byte[12];
        return socket.GetRawSocketOption(Level, PeerCredentials, found) == found.Length ? MemoryMarshal.Read<uint>(found[4..]) : null;
    }

    [DllImport("libc")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint geteuid();
}
