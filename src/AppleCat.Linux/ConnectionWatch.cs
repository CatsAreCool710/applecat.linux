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

using System.Net.NetworkInformation;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>
/// After sleep, or on another network, connections can be dead without anything saying so. This has
/// them checked then.
/// </summary>
public sealed class ConnectionWatch : IDisposable
{
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Moment = TimeSpan.FromSeconds(3);
    private readonly ChatApp _app;
    private DateTimeOffset _lastTick;
    private long _lastStamp;
    private volatile bool _hasChanged;
    private long? _changedAt;

    public ConnectionWatch(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        _app = app;
        _lastTick = app.Clock.GetUtcNow();
        _lastStamp = app.Clock.GetTimestamp();
        NetworkChange.NetworkAddressChanged += OnChanged;
    }

    /// <summary>Call once a second or so. A long time between two calls means that the computer slept.</summary>
    public void Tick()
    {
        var now = _app.Clock.GetUtcNow();
        var stamp = _app.Clock.GetTimestamp();
        // On Linux the clock for elapsed time can stop during sleep. Use both to notice a long pause,
        // but only elapsed time for the wait afterwards.
        var hasSlept = _app.Clock.GetElapsedTime(_lastStamp, stamp) > Gap || now - _lastTick > Gap;
        (_lastTick, _lastStamp) = (now, stamp);
        if (hasSlept || _hasChanged)
        {
            // Several changes come in a row, and the network needs a moment, so it is once for all of them.
            (_hasChanged, _changedAt) = (false, stamp);
        }

        if (_changedAt is not { } at || _app.Clock.GetElapsedTime(at, stamp) < Moment)
        {
            return;
        }

        _changedAt = null;
        foreach (var network in _app.Networks)
        {
            network.CheckNow();
        }
    }

    public void Dispose() => NetworkChange.NetworkAddressChanged -= OnChanged;

    private void OnChanged(object? sender, EventArgs e) => _hasChanged = true;
}
