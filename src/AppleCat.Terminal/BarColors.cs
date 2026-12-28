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
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>What a part of the status bar is about, the least important first.</summary>
internal enum BarPart
{
    /// <summary>Where the user is, the nick, the time and so on.</summary>
    Plain,

    /// <summary>A window where people came or went, or something else happened that nobody said.</summary>
    Activity,

    /// <summary>A window with new messages.</summary>
    Message,

    /// <summary>A window where someone wants the user.</summary>
    Mention,
}

/// <summary>
/// How the parts of the status bar look, by the user's color theme. Without colors the bar is in reverse,
/// and what matters more is bold and underlined. What a part means has to be in its text too.
/// </summary>
internal static class BarColors
{
    /// <summary>What to send before a part, whatever was before it. After the last one comes "\e[0m".</summary>
    public static string Code(Paint paint, Preferences preferences, BarPart part) => paint.Code(Look(paint, preferences, part));

    public static Look Look(Paint paint, Preferences preferences, BarPart part)
    {
        var look = new Look(IsBold: part >= BarPart.Message, IsUnderlined: part == BarPart.Mention);
        if (!paint.HasColors)
        {
            return look with { IsReversed = true };
        }

        var colors = WindowColors.Of(preferences, ReadableColors.IsDark(paint.Background));
        return look with
        {
            Back = colors.Selected,
            Front = part switch
            {
                BarPart.Activity => colors.Dim,
                BarPart.Mention => ReadableColors.On(colors.Selected, ChatColors.OwnOf(preferences, "mention") ?? colors.Accent, paint.Enough),
                _ => colors.Text,
            },
        };
    }
}
