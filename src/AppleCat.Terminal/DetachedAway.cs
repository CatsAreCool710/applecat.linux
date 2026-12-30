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
using AppleCat.Irc.Net;
using AppleCat.Irc.Session;

namespace AppleCat.Terminal;

/// <summary>
/// Marks the user away while GNU Screen or tmux is detached, and back when someone attaches it again. Only
/// what it did itself is taken back, and where the user was away already, they stay so.
/// </summary>
internal sealed class DetachedAway(ChatApp app)
{
    /// <summary>How long a server may take to answer, and the core to mark the user away again after a lost connection.</summary>
    private static readonly TimeSpan _again = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _settling = TimeSpan.FromSeconds(5);

    private readonly Dictionary<ChatNetwork, Mark> _marks = [];

    /// <summary>Those that know of this absence, or needn't, as the user was away already.</summary>
    private readonly HashSet<ChatNetwork> _told = [];

    /// <summary>Since when others are connected, while nobody is attached.</summary>
    private readonly Dictionary<ChatNetwork, long> _connected = [];
    private bool _wasAttached = true;
    private bool _wanted;

    private sealed class Mark
    {
        /// <summary>The server said that we are away.</summary>
        public bool IsConfirmed { get; set; }

        public bool IsPreparing { get; set; }

        /// <summary>The connection was lost after that, so it will be said once more.</summary>
        public bool WasLost { get; set; }

        /// <summary>Since when the connection is there again while someone is attached.</summary>
        public long? ConnectedAt { get; set; }

        /// <summary>When the server was told that we are back, which it may not have answered yet.</summary>
        public long? ReturnedAt { get; set; }

        public bool IsReturning => ReturnedAt is not null;
    }

    /// <summary>To be called every second or so.</summary>
    public void Tick(bool isAttached, bool isWanted)
    {
        Look();
        var wasAttached = _wasAttached;
        _wasAttached = isAttached;
        _wanted = isWanted;
        if (isAttached)
        {
            _told.Clear();
            _connected.Clear();
            Return();
        }
        else if (isWanted)
        {
            GoAway(isNow: wasAttached);
        }
    }

    /// <summary>Others who use the same bouncer from elsewhere aren't away, whether the settings name it or it showed itself.</summary>
    internal static bool IsShared(ChatNetwork network) => network.Config.Bouncer != BouncerKind.None || network.FoundBouncer != BouncerKind.None;

    /// <param name="isNow">Whoever was attached has just left. Otherwise it is for networks that connected since.</param>
    private void GoAway(bool isNow)
    {
        foreach (var network in app.Networks.ToList())
        {
            if (!network.IsConnected)
            {
                _connected.Remove(network);
                continue;
            }

            if (_told.Contains(network) || (!isNow && !HasSettled(network)) || (IsShared(network) && !app.Preferences.AutoAwayOnBouncers))
            {
                continue;
            }

            _told.Add(network);
            if (!network.IsAway || _marks.GetValueOrDefault(network) is { IsReturning: true })
            {
                var mark = _marks[network] = new() { IsPreparing = true };
                _ = PrepareAsync(network, mark, network.IsAway);
            }
        }
    }

    private async Task PrepareAsync(ChatNetwork network, Mark mark, bool wasAway)
    {
        var message = await network.AutoAwayMessageAsync();
        if (_marks.GetValueOrDefault(network) != mark)
        {
            return;
        }

        if (message is null || _wasAttached || !_wanted || (network.IsAway && !wasAway)
            || (IsShared(network) && !app.Preferences.AutoAwayOnBouncers))
        {
            _marks.Remove(network);
            _told.Remove(network);
            return;
        }

        mark.IsPreparing = false;
        if (!await network.GoAwayAsync(message) && _marks.GetValueOrDefault(network) == mark)
        {
            _marks.Remove(network);
        }
    }

    /// <summary>It is connected for long enough that a bouncer would have shown itself, and that the core said again what was so before.</summary>
    private bool HasSettled(ChatNetwork network)
    {
        if (_connected.TryGetValue(network, out var at))
        {
            return app.Clock.GetElapsedTime(at) >= _settling;
        }

        _connected[network] = app.Clock.GetTimestamp();
        return false;
    }

    /// <summary>Sees what became of each.</summary>
    private void Look()
    {
        foreach (var (network, mark) in _marks.ToList())
        {
            if (!app.Networks.Contains(network) || network.State == ConnectionState.Disconnected || (!network.IsConnected && !mark.IsConfirmed)
                || (mark.ReturnedAt is { } at && (!network.IsAway || app.Clock.GetElapsedTime(at) > _again)))
            {
                // What the server never confirmed isn't said again by itself on a new connection.
                _marks.Remove(network);
                if (!network.IsConnected)
                {
                    _told.Remove(network);
                }
            }
            else if (!network.IsConnected)
            {
                (mark.WasLost, mark.ConnectedAt) = (true, null);
            }
            else if (network.IsAway)
            {
                (mark.IsConfirmed, mark.WasLost) = (true, false);
            }
        }
    }

    private void Return()
    {
        foreach (var (network, mark) in _marks.Where(m => m.Key.IsConnected && !m.Value.IsReturning).ToList())
        {
            if (mark.IsPreparing)
            {
                _marks.Remove(network);
                continue;
            }

            if (network.IsAway || (!mark.IsConfirmed && !mark.WasLost))
            {
                // Also when the server hasn't answered yet: it does one after the other, so this one counts.
                mark.ReturnedAt = app.Clock.GetTimestamp();
                _ = network.ComeBackAsync();
            }
            else if (!mark.WasLost || app.Clock.GetElapsedTime(mark.ConnectedAt ??= app.Clock.GetTimestamp()) > _again)
            {
                // Back already, by something else.
                _marks.Remove(network);
            }
        }
    }
}
