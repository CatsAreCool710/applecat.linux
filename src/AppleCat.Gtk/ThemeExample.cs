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
/// A small AppleCat in the colors of a <see cref="ThemeField"/>. Nothing in it does anything, and a text
/// beside it says the same.
/// </summary>
internal static class ThemeExample
{
    /// <summary>Several windows can show one, each in other colors.</summary>
    private static int _made;

    public static Gtk.Widget Make(ThemeField field)
    {
        var place = "theme-example-" + ++_made;
        MessageLook? look = null;
        var names = ThemeField.Conversations.Select((c, i) =>
        {
            var name = Widgets.Text(c.Text, wraps: false).Styled("example-row");
            name.Mark("example-open", i == ThemeField.Open);
            name.MarginStart = i == 0 ? 0 : 12;
            return name;
        }).ToArray();
        MessageRow[] messages = [.. SampleLines.ForColors(field.Look).Select(_ => new MessageRow(() => look!, isExample: true))];
        var list = Widgets.Column(0, names).Styled("example-list");
        var middle = Widgets.Column(0, [.. messages.Select(m => m.Widget)]).Styled("example-messages");
        middle.Hexpand = middle.Vexpand = true;
        var typed = Widgets.Text("Message #cats", wraps: false).Styled("example-box");
        typed.Hexpand = true;
        var send = Widgets.Text("Send", wraps: false).Styled("example-button");
        var right = Widgets.Column(0, middle, Widgets.Row(6, typed, send).Margin(6));
        right.Hexpand = true;
        var all = Widgets.Row(0, list, right).Styled(place);
        all.WidthRequest = 480;

        // A click would only find links that lead nowhere.
        all.CanTarget = false;
        Widgets.HideFromScreenReaders(all);
        var style = Gtk.CssProvider.New();
        void Show()
        {
            var preferences = Theme.Shown(field.Look);
            var colors = WindowColors.Of(preferences, Theme.Now!.IsSystemDark);
            style.LoadFromString(Theme.ExampleCss(preferences, colors, "." + place));
            look = new(preferences, colors, static _ => null, static (_, _) => true);
            var rows = new RowColors(preferences, colors);
            foreach (var (name, (text, activity)) in names.Zip(ThemeField.Conversations))
            {
                name.SetMarkup(Markup.Of([new(text, new(rows.Of(activity), IsBold: activity != ActivityKind.None))]));
            }

            foreach (var (row, line) in messages.Zip(SampleLines.ForColors(preferences)))
            {
                row.Show(line);
            }
        }

        // The style is there for as long as the example is. GTK overlooks one that comes while it makes the example.
        all.OnRealize += (_, _) => Widgets.Later(() =>
        {
            if (all.GetRealized())
            {
                Gtk.StyleContext.AddProviderForDisplay(all.GetDisplay(), style, Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION + 2);
            }
        });
        all.OnUnrealize += (_, _) => Gtk.StyleContext.RemoveProviderForDisplay(all.GetDisplay(), style);
        field.Changed += Show;
        Show();
        return all;
    }
}
