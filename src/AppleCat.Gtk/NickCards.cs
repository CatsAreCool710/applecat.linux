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

namespace AppleCat.Desktop;

/// <summary>
/// What is known about someone, while the mouse points at their nick. For the keyboard, Details in
/// the menu of the nick has the same.
/// </summary>
internal static class NickCards
{
    /// <param name="who">Who is at a place in the widget.</param>
    public static void AddTo(Gtk.Widget widget, Func<int, int, (Conversation Where, string Nick)?> who)
    {
        // It is asked for again with each move of the mouse, and a new one each time would flicker.
        Gtk.Widget? card = null;
        var shown = "";
        widget.HasTooltip = true;
        widget.OnQueryTooltip += (_, e) =>
        {
            if (who(e.X, e.Y) is not ({ } where, { Length: > 0 } nick) || !where.Network.App.Preferences.ShowsNickCards)
            {
                return false;
            }

            var lines = NickCard.Of(where, nick);
            var picture = where.Network.App.Avatars.Of(where.Network, nick);
            var color = ColorOf(where.Network, nick);
            var now = $"{picture.Length} {color}\n{string.Join('\n', lines)}";
            if (card is null || now != shown)
            {
                (card, shown) = (Make(lines, picture, color), now);
            }

            e.Tooltip.SetCustom(card);
            return true;
        };
    }

    /// <summary>The color that the user gave the nick, as it can be read here.</summary>
    private static Rgb? ColorOf(ChatNetwork network, string nick)
    {
        // GTK's own is black that lets a little through, so white behind it makes the lightest there is.
        var p = network.App.Preferences;
        var back = Theme.Follows(p) ? Theme.ColorsOf(p).Back : Rgb.From(0x333333);
        return network.ColorOf(nick) is { } color ? ReadableColors.On(back, color, p.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough) : null;
    }

    private static Gtk.Box Make(IReadOnlyList<string> lines, ReadOnlyMemory<byte> picture, Rgb? color)
    {
        var avatar = new Avatar();
        avatar.Show(picture);
        var name = Text(lines[0]).Styled("card-name");
        name.SetColored(lines[0], color);
        var card = Widgets.Column(2, Widgets.Row(8, avatar.Widget, name)).Styled("card");
        foreach (var line in lines.Skip(1))
        {
            card.Append(Text(line));
        }

        return card;
    }

    private static Gtk.Label Text(string text)
    {
        var label = Widgets.Text(text);
        label.MaxWidthChars = 50;
        return label;
    }
}
