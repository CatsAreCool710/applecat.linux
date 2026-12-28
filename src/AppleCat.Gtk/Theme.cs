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

using System.Globalization;
using System.Text;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// Colors and sizes. The controls look as the system has them, and only the messages have
/// colors of their own, so that what is written on them can be read for certain.
/// </summary>
internal sealed class Theme
{
    public static readonly Rgb Light = Rgb.White;
    public static readonly Rgb Dark = new(0x1E, 0x1E, 0x1E);

    private readonly Gtk.CssProvider _style = Gtk.CssProvider.New();
    private readonly bool _wasDark;

    public Theme(Gdk.Display display)
    {
        Gtk.StyleContext.AddProviderForDisplay(display, _style, Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _wasDark = Gtk.Settings.GetDefault()?.GtkApplicationPreferDarkTheme == true;
        if (Gtk.Settings.GetDefault() is { } settings)
        {
            // Text to read is gone through from its start, and isn't all selected when it gets the keyboard.
            settings.GtkLabelSelectOnFocus = false;
        }
    }

    /// <summary>The system says that the user wants a dark theme. Null when it doesn't say.</summary>
    public bool? SystemIsDark { get; set; }

    public bool IsDark { get; private set; }

    public void Use(Preferences p)
    {
        IsDark = p.Theme switch
        {
            ThemeChoice.Light => false,
            ThemeChoice.Dark => true,
            _ => SystemIsDark ?? _wasDark,
        };
        if (Gtk.Settings.GetDefault() is { } settings)
        {
            // GTK 4.20 has a new setting for it, and doesn't like the old one.
            if (Gtk.Functions.GetMinorVersion() >= 20)
            {
                settings.GtkInterfaceColorScheme = IsDark ? Gtk.InterfaceColorScheme.Dark : Gtk.InterfaceColorScheme.Light;
            }
            else
            {
                settings.GtkApplicationPreferDarkTheme = IsDark;
            }
        }

        _style.LoadFromString(Css(p, IsDark));
    }

    /// <summary>What messages are written on.</summary>
    public static Rgb Background(Preferences p, bool isDark) => !isDark ? Light : p.HasHighContrast ? Rgb.Black : Dark;

    internal static string Css(Preferences p, bool isDark)
    {
        var css = new StringBuilder();
        void Rule(string about, string what) => css.Append(about).Append(" { ").Append(what).Append(" }\n");
        static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        static string SizeOf(int percent) => $"font-size: {Number(percent / 100d)}em;";
        static string Hex(Rgb c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:x2}{c.G:x2}{c.B:x2}");
        var (back, text) = (Background(p, isDark), isDark ? Rgb.White : Rgb.Black);
        Rule("window", $"font-size: {Number(p.TextScale)}em;");

        // A window that belongs to another isn't inside it, so nothing gets larger twice.
        Rule(".messages, .messages listview", $"background-color: {Hex(back)}; color: {Hex(text)};");
        Rule("listview row:selected", $"background-color: {(isDark ? "#264f78" : "#cce4f7")}; color: {Hex(text)};");
        Rule(".messages", FontOf(p.Font) + SizeOf(p.MessageSize));
        Rule(".message", $"padding: {p.Spacing switch { MessageSpacing.Tight => 0, MessageSpacing.Relaxed => 6, _ => 2 }}px 6px;");
        Rule(".shaded", $"background-color: {(isDark ? "#2a2a2a" : "#f3f3f3")};");
        Rule("listview row:selected .shaded", "background-color: transparent;");
        Rule(".time, .dim", $"color: {(p.HasFullContrast || p.HasHighContrast ? "inherit" : isDark ? "#a8a8a8" : "#5c5c5c")};");
        Rule(".unread", $"font-weight: bold; border-top: 2px solid {(isDark ? "#ff9d5c" : "#b34700")}; margin-top: 4px;");
        Rule(".unread-count", "font-weight: bold;");
        Rule(".nicks", SizeOf(p.NickListSize));
        Rule(".box", SizeOf(p.BoxSize));
        Rule(".conversations", SizeOf(p.TreeSize));
        Rule("stackswitcher > button", "min-width: 0; padding-left: 10px; padding-right: 10px;");
        Rule(".topic, .status", p.IsCompact ? "padding: 0 6px;" : "padding: 3px 6px;");
        if (p.IsCompact)
        {
            Rule("listview row", "padding-top: 0; padding-bottom: 0; min-height: 0;");
        }

        Rule(".heading", "font-weight: bold; margin-top: 6px;");
        Rule(".mentioned", $"outline: 6px solid {(isDark ? "#ff9d5c" : "#b34700")}; outline-offset: -6px;");
        if (p.HasHighContrast)
        {
            Rule("window, popover, list, listview, textview, entry, button", $"background-color: {Hex(back)}; background-image: none; color: {Hex(text)};");
            Rule("entry, button, textview, checkbutton check, popover contents", $"border: 1px solid {Hex(text)};");
            Rule("row:selected, button:checked", $"background-color: {Hex(text)}; color: {Hex(back)};");
        }

        if (p.HasLargeTargets)
        {
            Rule("button, entry, checkbutton, dropdown, list row, listview row", "min-height: 44px;");
        }

        if (p.HasThickFocus)
        {
            Rule(":focus-visible, row:focus, textview:focus", "outline: 3px solid currentColor; outline-offset: -3px;");
        }

        return css.ToString();
    }

    /// <summary>A name comes from a list, but can have been typed too, so nothing in it ends the text.</summary>
    private static string FontOf(string name) => name.Length == 0 ? "" : $"font-family: \"{string.Concat(name.Where(c => c is not ('"' or '\\') && !char.IsControl(c)))}\";";
}
