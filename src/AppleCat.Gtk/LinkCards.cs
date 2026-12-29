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

namespace AppleCat.Desktop;

/// <summary>
/// The title and the picture behind a link, while the mouse points at it. GTK shows by itself where a
/// link goes, and does so until there is more. For the keyboard, the menu of a message looks up its link.
/// </summary>
internal static class LinkCards
{
    private const int Width = 320;

    /// <param name="what">The message that has the link, and where that is.</param>
    public static void AddTo(Gtk.Label label, Func<(Conversation Where, ChatLine Line)?> what)
    {
        // A label is used for one message after the other.
        (ChatLine Line, string Target)? asked = null;
        Gtk.Widget? card = null;
        label.HasTooltip = true;
        label.OnQueryTooltip += (sender, e) =>
        {
            if (label.GetCurrentUri() is not { Length: > 0 } target || target == LineComposer.More || what() is not var (where, line)
                || !where.Network.App.Preferences.ShowsLinkCards)
            {
                return false;
            }

            if (asked != (line, target))
            {
                (asked, card) = ((line, target), null);
                _ = AskAsync(where, line, target);
            }

            if (card is null)
            {
                return false;
            }

            e.Tooltip.SetCustom(card);
            return true;
        };

        async Task AskAsync(Conversation where, ChatLine line, string target)
        {
            // The mouse may be somewhere else by the time that it is there.
            if (await where.Network.App.LinkPreviews.CardAsync(where, line, target) is { } found && asked == (line, target))
            {
                card = Make(found, target);
                label.TriggerTooltipQuery();
            }
        }
    }

    private static Gtk.Box Make(LinkPreview found, string target)
    {
        var card = Widgets.Column(4).Styled("card");
        if (!found.Image.IsEmpty && Pictures.Read(found.Image) is { } texture)
        {
            var share = Math.Min(1, Math.Min((double)Width / texture.GetWidth(), Width * 9 / 16d / texture.GetHeight()));
            var picture = Gtk.Picture.NewForPaintable(texture);
            (picture.CanShrink, picture.Halign) = (true, Gtk.Align.Start);
            picture.SetSizeRequest((int)(texture.GetWidth() * share), (int)(texture.GetHeight() * share));
            card.Append(picture);
        }

        foreach (var text in new[] { found.Title, found.Site, target }.Where(t => t.Length > 0))
        {
            var label = Widgets.Text(text);
            label.MaxWidthChars = 45;
            card.Append(text == found.Title ? label.Styled("card-title") : label);
        }

        return card;
    }
}
