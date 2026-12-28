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

    private readonly Dictionary<ChatNetwork, Mark> _marks = [];
    private bool _wasAttached = true;

    private sealed class Mark
    {
        /// <summary>The server said that we are away.</summary>
        public bool IsConfirmed { get; set; }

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
        if (isAttached != _wasAttached)
        {
            _wasAttached = isAttached;
            if (!isAttached && isWanted)
            {
                GoAway();
            }
        }

        if (isAttached)
        {
            Return();
        }
    }

    /// <summary>Others who use the same bouncer from elsewhere aren't away, whether the settings name it or it showed itself.</summary>
    internal static bool IsShared(ChatNetwork network) => network.Config.Bouncer != BouncerKind.None || network.FoundBouncer != BouncerKind.None;

    private void GoAway()
    {
        foreach (var network in app.Networks.Where(n => n.IsConnected && (!n.IsAway || _marks.GetValueOrDefault(n) is { IsReturning: true })
            && (app.Preferences.AutoAwayOnBouncers || !IsShared(n))).ToList())
        {
            _marks[network] = new();
            _ = network.GoAwayAsync(app.Preferences.AutoAwayMessage);
        }
    }

    /// <summary>Sees what became of each.</summary>
    private void Look()
    {
        foreach (var (network, mark) in _marks.ToList())
        {
            if (!app.Networks.Contains(network) || network.State == ConnectionState.Disconnected || (!network.IsConnected && !mark.IsConfirmed)
                || (mark.ReturnedAt is { } at && (!network.IsAway || app.Clock.GetElapsedTime(at) > _again)))
            {
                // What the server never confirmed isn't said again on a new connection.
                _marks.Remove(network);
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
