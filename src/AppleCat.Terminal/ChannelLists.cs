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

internal enum ChannelListState
{
    /// <summary>All of them are here now.</summary>
    Here,

    /// <summary>The same list was asked for already, and comes as the answer to that.</summary>
    AskedBefore,
    NotConnected,

    /// <summary>The connection was lost before the end of the list.</summary>
    Lost,
}

/// <summary>Waits for the lists of channels that were asked for. Several networks can be at it, and end in any order.</summary>
internal sealed class ChannelLists
{
    private readonly Dictionary<ChatNetwork, (TaskCompletionSource End, string Words)> _awaited = [];

    // The core says so too when the connection is lost.
    public ChannelLists(ChatApp app) => app.ChannelsListed += network =>
    {
        if (_awaited.TryGetValue(network, out var awaited))
        {
            awaited.End.TrySetResult();
        }
    };

    /// <param name="words">What the user looks for in it. When they ask twice, what they said last counts.</param>
    public async Task<(ChannelListState State, string Words)> AskAsync(ChatNetwork network, string words)
    {
        if (_awaited.TryGetValue(network, out var known))
        {
            _awaited[network] = known with { Words = words };

            // The core asks the server once more when that was long ago.
            _ = await network.ListChannelsAsync();
            return (ChannelListState.AskedBefore, words);
        }

        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _awaited[network] = (end, words);
        try
        {
            if (!await network.ListChannelsAsync())
            {
                return (ChannelListState.NotConnected, words);
            }

            await end.Task;
            return (network.IsConnected ? ChannelListState.Here : ChannelListState.Lost, _awaited[network].Words);
        }
        finally
        {
            _awaited.Remove(network);
        }
    }
}
