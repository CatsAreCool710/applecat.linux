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
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>
/// Speaks through Fenrir, the screen reader of the console, over its socket. Fenrir reads what is on
/// the console in front by itself, so this is for what isn't there. It is for the version of Fenrir
/// that is written in Go, which speaks one text after the other and answers when it refuses one.
/// </summary>
public sealed partial class Fenrir : IDisposable
{
    /// <summary>Fenrir takes 8129 bytes at once, with the command, and nothing of what is longer.</summary>
    private const int MostBytes = 8000;

    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(2);

    /// <summary>It refuses while the console in front belongs to someone else, and that passes.</summary>
    private static readonly TimeSpan _afterRefusal = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _clock;
    private readonly string _folder;
    private readonly string _window;
    private readonly bool _isInScreen;
    private readonly Lock _lock = new();
    private readonly Queue<string> _waiting = [];
    private readonly CancellationTokenSource _end = new();
    private volatile string? _socket;
    private string _seen = "";
    private long? _refusedAt;
    private bool _isLooking;
    private bool _isSending;

    /// <param name="folder">Where its sockets are, for tests.</param>
    /// <param name="window">The window of the desktop that this runs in, as the terminal there says it.</param>
    /// <param name="isInScreen">This runs in GNU Screen, which can be attached in another window by now.</param>
    public Fenrir(string folder = "/tmp", string? window = null, TimeProvider? clock = null, bool? isInScreen = null) =>
        (_folder, _window, _clock, _isInScreen) = (folder, window ?? Environment.GetEnvironmentVariable("WINDOWID") ?? "", clock ?? TimeProvider.System,
            isInScreen ?? Environment.GetEnvironmentVariable("STY") is { Length: > 0 });

    /// <summary>Where the user has its socket, or nothing to look for it.</summary>
    public string Place { get; set; } = "";

    /// <summary>All that run: their process, whether they read a terminal of the desktop, its window, and their socket.</summary>
    private volatile Reader[] _readers = [];
    private volatile Reader? _aimed;

    /// <summary>One of them reads the terminal that AppleCat is in, or was started in it.</summary>
    public bool IsHere { get; private set; }

    /// <summary>What it said when it last refused something, or nothing.</summary>
    public string Trouble { get; private set; } = "";

    /// <summary>Finds the one that reads the terminal that AppleCat is in.</summary>
    /// <param name="programs">What AppleCat's terminal runs in, among them its Fenrir if it has one.</param>
    public void Find(uint window, IReadOnlySet<int> programs)
    {
        ArgumentNullException.ThrowIfNull(programs);
        _here = Array.Find(_readers, r => !r.IsOfConsole && (programs.Contains(r.Process) || (window != 0 && r.Window == window)));
        IsHere = _here is not null;
    }

    /// <summary>Chooses the one that the user hears: that of a console, or else that of the terminal that AppleCat is in.</summary>
    public void Aim(bool isOnText) => _aimed = Place.Length > 0 ? null : isOnText ? Array.Find(_readers, r => r.IsOfConsole) : _here;

    private Reader? _here;

    private sealed record Reader(int Process, bool IsOfConsole, uint Window, string Socket);

    /// <summary>It runs, and takes what is spoken.</summary>
    public bool IsThere => _socket is not null && !(_refusedAt is { } at && _clock.GetElapsedTime(at) < _afterRefusal);

    /// <summary>Looks for it. Call this now and then, as it can come and go.</summary>
    public async Task TickAsync()
    {
        if (_isLooking)
        {
            return;
        }

        _isLooking = true;
        try
        {
            var sockets = Place.Length > 0 ? (File.Exists(Place) ? [Place] : []) : Sockets();
            var seen = string.Join('\n', sockets.Select(s => $"{s} {File.GetLastWriteTimeUtc(s).Ticks}"));
            if (seen != _seen || (_socket is null && sockets.Length > 0))
            {
                _socket = await FindAsync(sockets);
                _seen = seen;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _socket = null;
        }
        finally
        {
            _isLooking = false;
        }
    }

    /// <summary>Speaks, after what is spoken already or instead of it. Returns false when it isn't there.</summary>
    /// <param name="keeps">Fenrir also remembers it, in its list of notifications.</param>
    public bool Say(string text, bool interrupts, bool keeps = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsThere)
        {
            return false;
        }

        Send([.. interrupts ? ["interrupt"] : Array.Empty<string>(), .. Parts(text).Select(p => (keeps ? "notify " : "say ") + p)], isInstead: interrupts);
        return true;
    }

    public void Silence()
    {
        if (IsThere)
        {
            Send(["interrupt"], isInstead: true);
        }
    }

    /// <summary>
    /// Puts text on the clipboard that Fenrir has of its own. Returns whether it is there. Fenrir
    /// takes all that comes with a connection for one command, so the lines stay as they are.
    /// </summary>
    public async Task<bool> CopyAsync(string text)
    {
        var command = "command clipboard " + WithoutSigns(text);
        return IsThere && Encoding.UTF8.GetByteCount(command) <= MostBytes && await AskReaderAsync(command) is "";
    }

    /// <summary>A text without the characters that aren't text, except for line ends and tabs.</summary>
    internal static string WithoutSigns(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Concat(text.ReplaceLineEndings("\n").Trim('\n').Where(c => c is '\n' or '\t' || !char.IsControl(c)));
    }

    public void Dispose()
    {
        _end.Cancel();
        _end.Dispose();
    }

    /// <summary>The text in one line, as a new line ends a command, and in parts that Fenrir takes.</summary>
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

        const int Most = MostBytes / 3;
        var rest = line.ToString().Trim();
        while (Encoding.UTF8.GetByteCount(rest) > MostBytes)
        {
            // Each char has three bytes at most in UTF-8.
            var end = rest.LastIndexOf(' ', Most);
            end = end > 0 ? end : char.IsHighSurrogate(rest[Most - 1]) ? Most - 1 : Most;
            yield return rest[..end];
            rest = rest[end..].TrimStart();
        }

        if (rest.Length > 0)
        {
            yield return rest;
        }
    }

    /// <summary>
    /// The socket of the one that reads this window of the desktop, or else the console. The usual socket
    /// only takes programs that it can tell the console of, and not those in tmux or on the desktop.
    /// </summary>
    internal static string? Choose(string readers, string window)
    {
        var all = Listed().Matches(readers).ToList();
        var chosen = all.Find(r => window.Length > 0 && r.Groups["window"].Value == window) ?? all.Find(r => r.Groups["screen"].Value.StartsWith("vcsa", StringComparison.OrdinalIgnoreCase));
        return chosen is null ? null : SocketOf(chosen);
    }

    /// <summary>The one of its own, as the usual one passes on what it gets.</summary>
    private static string? SocketOf(Match reader)
    {
        var sockets = reader.Groups["sockets"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return Array.Find(sockets, s => !s.EndsWith(Main, StringComparison.Ordinal)) ?? sockets.FirstOrDefault();
    }

    private static Reader[] ReadersIn(string answer) => [.. Listed().Matches(answer).Where(m => SocketOf(m) is not null).Select(m => new Reader(
        int.TryParse(m.Groups["pid"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var process) ? process : 0,
        m.Groups["screen"].Value.StartsWith("vcsa", StringComparison.OrdinalIgnoreCase),
        uint.TryParse(m.Groups["window"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var window) ? window : 0,
        SocketOf(m)!))];

    private const string Main = "fenrirscreenreader-daemon.sock";

    [GeneratedRegex(@"^pid=(?<pid>\d+) .*?\bscreen=(?<screen>\S*) .*?\bx11_window_id=(?<window>\S*) sockets=(?<sockets>.*)$", RegexOptions.Multiline)]
    private static partial Regex Listed();

    [DllImport("libc")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint geteuid();

    /// <summary>The usual one first. Each of them knows all that run.</summary>
    private string[] Sockets() => [.. Directory.GetFiles(_folder, "fenrirscreenreader-*.sock").OrderBy(f => !f.EndsWith(Main, StringComparison.Ordinal)).ThenBy(f => f, StringComparer.Ordinal)];

    private async Task<string?> FindAsync(string[] sockets)
    {
        foreach (var socket in sockets)
        {
            if (await AskAsync(socket, "ls") is { } answer)
            {
                _readers = ReadersIn(answer);
                return Place.Length > 0 ? socket : Choose(answer, _window) ?? (_isInScreen && socket.EndsWith(Main, StringComparison.Ordinal) ? socket : null);
            }
        }

        _readers = [];
        return null;
    }

    private void Send(string[] commands, bool isInstead)
    {
        lock (_lock)
        {
            if (isInstead)
            {
                _waiting.Clear();
            }

            Array.ForEach(commands, _waiting.Enqueue);
            if (_isSending)
            {
                return;
            }

            _isSending = true;
        }

        _ = Task.Run(SendWaitingAsync);
    }

    /// <summary>One after the other, as they are to be spoken in this order.</summary>
    private async Task SendWaitingAsync()
    {
        while (true)
        {
            string command;
            lock (_lock)
            {
                if (_socket is null || _end.IsCancellationRequested || !_waiting.TryDequeue(out command!))
                {
                    _waiting.Clear();
                    _isSending = false;
                    return;
                }
            }

            var answer = await AskReaderAsync("command " + command);
            if (answer is null)
            {
                // It has ended, or was started again with another socket.
                _socket = null;
            }
            else if (answer.Length > 0)
            {
                _refusedAt = _clock.GetTimestamp();
                Trouble = answer;
                ErrorLog.Write("Fenrir doesn't speak what AppleCat says: " + answer);
            }
            else
            {
                (_refusedAt, Trouble) = (null, "");
            }
        }
    }

    /// <summary>
    /// Asks the reader that the user hears. Fenrir itself knows where GNU Screen is attached. When it is
    /// attached nowhere, or in several places, the one found before gets it.
    /// </summary>
    private async Task<string?> AskReaderAsync(string request)
    {
        if (_socket is not { } socket)
        {
            return null;
        }

        if (_aimed is { } aimed && await AskAsync(aimed.Socket, request) is { } its)
        {
            return its;
        }

        var main = Path.Combine(_folder, Main);
        return _isInScreen && Place.Length == 0 && socket != main && File.Exists(main)
            && await AskAsync(main, request) is { } answer && !answer.StartsWith("Remote routing failed", StringComparison.Ordinal)
            ? answer : await AskAsync(socket, request);
    }

    /// <summary>What it answers, which is nothing when all is well, or null when it isn't there.</summary>
    private async Task<string?> AskAsync(string place, string request)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            limit.CancelAfter(_patience);
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(place), limit.Token);

            // Anyone can put a socket there, and what others write to the user is private.
            if (OwnerOf(socket) is not { } owner || (owner != 0 && owner != geteuid()))
            {
                return null;
            }

            await socket.SendAsync(Encoding.UTF8.GetBytes(request + "\n"), limit.Token);
            using var reader = new StreamReader(new NetworkStream(socket));
            return (await reader.ReadToEndAsync(limit.Token)).Trim();
        }
        catch (Exception e) when (e is SocketException or IOException or ArgumentException or OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>The user that the program at the other end runs as.</summary>
    private static uint? OwnerOf(Socket socket)
    {
        const int Level = 1;
        const int PeerCredentials = 17;
        Span<byte> found = stackalloc byte[12];
        return socket.GetRawSocketOption(Level, PeerCredentials, found) == found.Length ? MemoryMarshal.Read<uint>(found[4..]) : null;
    }
}
