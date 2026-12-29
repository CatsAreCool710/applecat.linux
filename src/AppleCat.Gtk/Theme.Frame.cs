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

/// <summary>What is around the parts of a window: its title bar, its font, and what divides those that are beside each other.</summary>
internal sealed partial class Theme
{
    /// <summary>The buttons of the title bar are only their pictures, and not like those within the window.</summary>
    private const string Bare = "background-color: transparent; background-image: none; border-color: transparent; box-shadow: none; text-shadow: none;";

    /// <summary>GTK draws the title bar of a window itself, and it isn't the frame of the desktop.</summary>
    public static bool HasTitleBar(Gtk.Window window) => window.HasCssClass("csd") || window.HasCssClass("solid-csd");

    /// <summary>How solid a window is, from 0 to 1. Where nothing puts windows together, all are solid.</summary>
    public static double OpacityOf(Preferences p, Gdk.Display display) => display.IsComposited() ? WindowOpacity.Of(p, p.HasHighContrast) / 100d : 1;

    private static void AddFrame(Action<string, string> rule, Preferences p, WindowColors colors)
    {
        var dim = Follows(p) ? Hex(colors.Dim) : "alpha(currentColor, 0.75)";
        var line = Follows(p) ? Hex(colors.Line) : "alpha(currentColor, 0.3)";

        // Its bar would make a topic of one line as high as two, and with several panes there is no room to spare.
        rule(".topic-part scrollbar.vertical slider", "min-height: 12px;");
        rule(".pane-title", $"padding: 2px 4px 2px 6px; border-left: 4px solid transparent; border-bottom: 1px solid {line};");
        rule(".pane-title > label", $"color: {dim};");
        rule(".pane-title > button", "min-width: 22px; min-height: 22px; padding: 0 4px;");

        // The bar at the side and the bold title tell which one the user is in, and not only a color.
        rule(".pane-title.here", $"border-left-color: {Hex(colors.Accent)}; background-color: {(Follows(p) ? Hex(colors.Shade) : "alpha(currentColor, 0.08)")};");
        rule(".pane-title.here > label", "color: inherit; font-weight: bold;");

        // Beside others, all buttons for formatting have to fit into the least that a pane gets.
        rule(".split .format-bar button", "min-width: 14px; padding-left: 8px; padding-right: 8px;");
        rule(".role-heading, .people-count", $"color: {dim}; font-weight: bold;");
        rule(".split-sizer", $"background-color: {line};");
        rule(".split-sizer:focus", $"background-color: {(Follows(p) ? Hex(colors.Text) : "currentColor")};");
        foreach (var (list, before, after) in new[] { ("listview", "0 3px", "0 -3px"), (".tabs listview", "3px 0", "-3px 0") })
        {
            rule($"{list} row.lands-before", $"box-shadow: inset {before} currentColor;");
            rule($"{list} row.lands-after", $"box-shadow: inset {after} currentColor;");
        }

        if (p.WindowFont.Length > 0)
        {
            rule("window, tooltip", FontOf(p.WindowFont));
            if (p.Font.Length == 0)
            {
                // Messages without a font of their own keep that of the system.
                rule($".messages, .{PreviewClass}", "font-family: initial;");
            }
        }

        if (!Follows(p))
        {
            // The whole window has the colors of the desktop, and so has its title bar.
            return;
        }

        // Only there where the desktop leaves the title bar to GTK. Elsewhere it is told to be light or dark.
        if (TitleBarColors.Of(p, colors, isContrast: false) is var (_, back, text, border))
        {
            rule("headerbar", $"background-color: {Hex(back)}; background-image: none; color: {Hex(text)}; border-bottom: 1px solid {Hex(border)}; box-shadow: none;");
            rule("headerbar:backdrop > *", "filter: none;");
            rule("headerbar button", $"color: {Hex(text)}; {Bare}");
            rule("headerbar button:hover", $"background-color: {Hex(ReadableColors.Mix(back, colors.Selected, 0.6))};");
        }
        else
        {
            // The rest of the window has its own colors, and the title would take that of its text.
            rule("headerbar, headerbar button", "color: @theme_fg_color;");
            rule("headerbar button", Bare);
            rule("headerbar button:hover", "background-color: alpha(currentColor, 0.15);");
        }
    }
}
