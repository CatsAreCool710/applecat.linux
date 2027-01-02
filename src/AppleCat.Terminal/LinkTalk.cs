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
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>Opens links, here or in another program, after what there is to ask about them.</summary>
/// <param name="agrees">Asks for the whole word yes.</param>
/// <param name="tell">Writes and speaks an answer.</param>
/// <param name="openHere">Opens a link to a chat server.</param>
internal sealed class LinkTalk(ChatApp app, Func<string, Task<bool>> agrees, Action<string> tell, Func<string, Task> openHere)
{
    /// <summary>Hands a link to the system, and gives what went wrong.</summary>
    internal Func<string, Task<string?>> OpenOutside { get; init; } = static link => SystemPrograms.BrowseAsync(link);

    /// <summary>Whether the user is at another computer now, or null when nobody knows.</summary>
    internal Func<bool?> IsOverSsh { get; init; } = static () => null;

    /// <summary>Whether another program could show itself, by what <see cref="IsOverSsh"/> says.</summary>
    internal Func<bool?, bool> HasPlace { get; init; } = static isOverSsh => SystemPrograms.HasPlaceForBrowser(isOverSsh: isOverSsh);

    public async Task OpenAsync(string address)
    {
        var opening = app.OpeningOf(address);
        if (opening.Problem is { } refused)
        {
            tell(refused);
            return;
        }

        if (opening.Question is { } question && !await agrees(question.Replace("\n\n", "\n", StringComparison.Ordinal)))
        {
            return;
        }

        if (opening.IsHere)
        {
            await openHere(opening.Target);
            return;
        }

        var isOverSsh = IsOverSsh();
        if (!HasPlace(isOverSsh))
        {
            tell("Not opened, because " + (isOverSsh ?? Environment.GetEnvironmentVariable("SSH_CONNECTION") is { Length: > 0 } ? "a browser would open on the computer that AppleCat runs on: " : "there is no desktop here for a browser: ") + opening.Target);
            return;
        }

        tell("Opening " + opening.Target);
        if (await OpenOutside(opening.Target) is { } problem)
        {
            tell($"{problem}: {opening.Target}");
        }
    }
}
