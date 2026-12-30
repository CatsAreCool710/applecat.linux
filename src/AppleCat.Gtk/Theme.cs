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
/// Colors and sizes. The controls look as the system has them until the user has a color theme,
/// colors of their own or high contrast, and then all of the window follows those. The messages
/// always have colors of their own, so that what is written on them can be read for certain.
/// </summary>
internal sealed partial class Theme
{
    /// <summary>What shows the messages of a preview, in the colors that it is about.</summary>
    public const string PreviewClass = "preview";

    private readonly Gtk.CssProvider _style = Gtk.CssProvider.New();
    private readonly Gtk.CssProvider _preview = Gtk.CssProvider.New();
    private readonly bool _wasDark;

    /// <summary>Kept until the preferences are used again, since each row asks for them.</summary>
    private (Preferences Of, Preferences Shown, RowColors Rows)? _rows;

    public Theme(Gdk.Display display)
    {
        Gtk.StyleContext.AddProviderForDisplay(display, _style, Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        Gtk.StyleContext.AddProviderForDisplay(display, _preview, Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION + 1);
        _wasDark = Gtk.Settings.GetDefault()?.GtkApplicationPreferDarkTheme == true;
        if (Gtk.Settings.GetDefault() is { } settings)
        {
            // Text to read is gone through from its start, and isn't all selected when it gets the keyboard.
            settings.GtkLabelSelectOnFocus = false;
        }

        Now = this;
    }

    /// <summary>The one that the windows have, for previews in others.</summary>
    public static Theme? Now { get; private set; }

    /// <summary>What web pages go by, which the style sheet says nothing to.</summary>
    public PageLook Page { get; private set; } = new(WindowColors.Light, "", 1);

    /// <summary><see cref="Page"/> is new.</summary>
    public event Action? PageChanged;

    /// <summary>The colors of the windows, for what isn't told by the style sheet.</summary>
    public static WindowColors ColorsOf(Preferences p) => WindowColors.Of(Shown(p), Now?.IsSystemDark == true);

    /// <summary>One of the colors of chat, for what is on the usual background of a window.</summary>
    public static Rgb Chat(Preferences p, string name) => ChatColors.Of(Shown(p), ChatColors.All.First(c => c.Name == name), ColorsOf(p));

    /// <summary>What is new, nicks and networks, in the colors that they have in lists.</summary>
    public static RowColors RowsOf(Preferences p) => Now is { _rows: { } rows } && rows.Of == p ? rows.Rows : NewRows(Shown(p), ColorsOf(p));

    /// <summary>The system says that the user wants a dark theme. Null when it doesn't say.</summary>
    public bool? SystemIsDark { get; set; }

    /// <summary>What to go by where the user goes by the system.</summary>
    public bool IsSystemDark => SystemIsDark ?? _wasDark;

    public bool SystemHighContrast { get; set; }

    /// <summary>The colors in use can differ from those saved. Keep the copy for the many rows that use it.</summary>
    public static Preferences Shown(Preferences p) => Now is { _rows: { } rows } && rows.Of == p ? rows.Shown : Shown(p, Now?.SystemHighContrast == true);

    internal static Preferences Shown(Preferences p, bool highContrast)
    {
        if (!highContrast || p.HasHighContrast)
        {
            return p;
        }

        var shown = new Settings { Preferences = p }.Copy().Preferences;
        shown.HasHighContrast = true;
        return shown;
    }

    public void Use(Preferences p)
    {
        var saved = p;
        p = Shown(saved, SystemHighContrast);
        var colors = WindowColors.Of(p, IsSystemDark);
        if (Gtk.Settings.GetDefault() is { } settings)
        {
            // GTK 4.20 has a new setting for it, and doesn't like the old one.
            if (Gtk.Functions.GetMinorVersion() >= 20)
            {
                settings.GtkInterfaceColorScheme = colors.IsDark ? Gtk.InterfaceColorScheme.Dark : Gtk.InterfaceColorScheme.Light;
            }
            else
            {
                settings.GtkApplicationPreferDarkTheme = colors.IsDark;
            }
        }

        _rows = (saved, p, NewRows(p, colors));
        _style.LoadFromString(Css(p, colors));
        var page = new PageLook(colors, p.WindowFont, p.TextScale);
        if (page != Page)
        {
            Page = page;
            PageChanged?.Invoke();
        }
    }

    /// <summary>A small AppleCat in some colors, which needn't be in use.</summary>
    internal static string ExampleCss(Preferences p, WindowColors c, string where)
    {
        var css = new StringBuilder();
        void Rule(string about, string what) => css.Append(where).Append(about).Append(" { ").Append(what).Append(" }\n");
        Rule("", $"background-color: {Hex(c.Back)}; color: {Hex(c.Text)}; border: 1px solid {Hex(c.Line)};");
        Rule(" .example-list", $"border-right: 1px solid {Hex(c.Line)}; padding: 4px 0;");
        Rule(" .example-row", "padding: 2px 10px;");
        Rule(" .example-open", $"background-color: {Hex(c.Selected)};");
        Rule(" .example-box", $"color: {Hex(c.Dim)}; border: 1px solid {Hex(c.Line)}; padding: 4px 6px;");
        Rule(" .example-button", $"background-color: {Hex(c.Accent)}; color: {Hex(c.AccentText)}; padding: 4px 12px;");
        return css.Append(MessageCss(p, c, where + " .example-messages")).ToString();
    }

    /// <summary>With the colors of the system, a row is a little darker or lighter under the mouse.</summary>
    private static RowColors NewRows(Preferences p, WindowColors colors) => new(p, colors, ReadableColors.Mix(colors.Back, colors.Text, 0.1));

    /// <summary>Gives previews of messages the colors of some preferences, which needn't be in use.</summary>
    public void Preview(Preferences p) => _preview.LoadFromString(MessageCss(p, WindowColors.Of(p, IsSystemDark), "." + PreviewClass));

    /// <summary>The user has colors for more than the messages, or wants high contrast.</summary>
    internal static bool Follows(Preferences p) => p.HasHighContrast || p.ColorTheme is not null || ChatColors.Window.Any(c => ChatColors.OwnOf(p, c.Name) is not null);

    internal static string Css(Preferences p, WindowColors colors)
    {
        var css = new StringBuilder();
        void Rule(string about, string what) => css.Append(about).Append(" { ").Append(what).Append(" }\n");
        Rule("window", $"font-size: {Number(p.TextScale)}em;");

        // A window that belongs to another isn't inside it, so nothing gets larger twice.
        if (Follows(p))
        {
            AddControls(Rule, colors, p.HasHighContrast);
        }

        css.Append(MessageCss(p, colors, ".messages"));
        MessagePane.AddStyle(Rule, colors, Hex);
        Rule("listview row:selected", $"box-shadow: inset 3px 0 0 {Hex(colors.Accent)};");
        Rule("listview row:selected:dir(rtl)", $"box-shadow: inset -3px 0 0 {Hex(colors.Accent)};");
        AddFrame(Rule, p, colors);
        var attention = Follows(p) ? Hex(colors.Accent) : colors.IsDark ? "#ff9d5c" : "#b34700";
        Rule("listview row:selected", $"background-color: {Hex(colors.Selected)}; color: {Hex(colors.Text)};");
        Rule("listview row:selected .shaded, listview row:selected .mention", $"background-color: transparent; color: {Hex(colors.Text)};");

        // The colors of conversations and nicks are made to be read on this, whatever the system has.
        Rule(".conversations, .conversations listview, .nicks, .nicks listview", $"background-color: {Hex(colors.Back)}; color: {Hex(colors.Text)};");
        Rule(".dim", $"color: {Hex(colors.Dim)};");
        Rule(".unread", $"font-weight: bold; border-top: 2px solid {attention}; margin-top: 4px;");
        Rule(".unread-count", "font-weight: bold;");
        Rule(".nicks", SizeOf(p.NickListSize));
        Rule(".box", SizeOf(p.BoxSize));
        Rule(".conversations", SizeOf(p.TreeSize));
        Rule("stackswitcher > button", "min-width: 0; padding-left: 10px; padding-right: 10px;");
        Rule(".topic, .status", p.IsCompact ? "padding: 0 6px;" : "padding: 3px 6px;");
        Rule(".tabs row", "padding: 0;");
        Rule(".tab", "padding: 2px 4px; border-bottom: 3px solid transparent;");
        Rule(".tab.open", $"border-bottom-color: {Hex(colors.Accent)};");
        Rule(".icon", "-gtk-icon-size: 1em; margin-top: 0.15em;");
        Rule(".avatar", "-gtk-icon-size: 1.4em; border-radius: 9999px;");
        Rule(".card", "padding: 4px;");
        Rule(".card-title", "font-weight: bold;");
        Rule(".card-name", "font-weight: bold; font-size: 1.15em;");
        Rule(".row-sign", "font-size: 1.4em;");
        Rule(".format-bar button", "min-width: 28px; padding: 2px 6px;");
        Rule(".format-bar image", "-gtk-icon-size: 1.1em;");
        Rule(".format-bold", "font-weight: bold;");
        Rule(".format-italic", "font-style: italic;");
        Rule(".format-underline", "text-decoration: underline;");
        Rule(".format-strikethrough", "text-decoration: line-through;");
        Rule(".format-color", $"border-bottom: 3px solid {Hex(colors.Accent)};");
        Rule(".swatch", $"-gtk-icon-size: 1.1em; border: 1px solid {Hex(colors.Line)};");
        Rule(".sample", $"padding: 4px 6px; border: 1px solid {Hex(colors.Line)};");
        if (p.IsCompact)
        {
            Rule("listview row", "padding-top: 0; padding-bottom: 0; min-height: 0;");
        }

        Rule(".heading", "font-weight: bold; margin-top: 6px;");
        Rule(".mentioned", $"outline: 6px solid {attention}; outline-offset: -6px;");
        if (p.HasLargeTargets)
        {
            Rule("button, entry, checkbutton, dropdown, list row, listview row", "min-height: 44px;");
        }

        if (p.HasThickFocus)
        {
            // What the one with the keyboard is in is focus-visible as well.
            Rule("*:focus:focus-visible, entry:focus-within, row:focus, textview:focus", "outline: 3px solid currentColor; outline-offset: -3px;");
        }

        // The frame of a text field has the outline, and what is inside needs none.
        Rule("entry > text", "outline: none;");
        return css.ToString();
    }

    /// <summary>The messages in some part of a window.</summary>
    private static string MessageCss(Preferences p, WindowColors colors, string where)
    {
        var css = new StringBuilder();
        void Rule(string about, string what) => css.Append(about).Append(" { ").Append(what).Append(" }\n");
        Rgb Chat(string name) => ChatColors.Of(p, ChatColors.All.First(c => c.Name == name), colors);
        var time = p.HasFullContrast && ChatColors.OwnOf(p, "time") is null ? "text" : "time";
        Rule($"{where}, {where} listview", $"background-color: {Hex(colors.Back)}; color: {Hex(Chat("text"))};");
        Rule(where, FontOf(p.Font) + SizeOf(p.MessageSize));
        Rule($"{where} .message", $"padding: {p.Spacing switch { MessageSpacing.Tight => 0, MessageSpacing.Relaxed => 6, _ => 2 }}px 6px;");
        Rule($"{where} .shaded", $"background-color: {Hex(colors.Shade)};");
        Rule($"{where} .mention", $"background-color: {Hex(colors.Mention)}; color: {Hex(colors.Text)};");
        Rule($"{where} .time", $"color: {Hex(Chat(time))};");
        return css.ToString();
    }

    /// <summary>GTK's own style has no names for its colors, so each part of it is told.</summary>
    private static void AddControls(Action<string, string> rule, WindowColors c, bool isStrong)
    {
        string On(Rgb back, Rgb text) => $"background-color: {Hex(back)}; background-image: none; color: {Hex(text)};";
        var line = $"1px solid {Hex(c.Line)}";
        var hover = Hex(ReadableColors.Mix(c.Back, c.Selected, 0.6));
        rule("window, menubar, popover > contents, popover > arrow, list, listview, textview, textview text, entry, tooltip, tooltip.background, scrolledwindow, stackswitcher", On(c.Back, c.Text));
        rule("button, dropdown > button", $"{On(c.Back, c.Text)} border: {line}; box-shadow: none; text-shadow: none;");
        rule("button:hover, menubar > item:hover, listview row:hover", $"background-color: {hover};");
        rule("button:checked, button:active, button.suggested-action", $"{On(c.Accent, c.AccentText)} border-color: {Hex(c.Accent)};");
        rule("button:checked label, button.suggested-action label", $"color: {Hex(c.AccentText)};");
        rule("entry, textview, popover > contents, scrolledwindow.frame, frame, tooltip", $"border-color: {Hex(c.Line)};");
        rule("entry, popover > contents", $"border: {line}; box-shadow: none;");
        rule("checkbutton check, checkbutton radio", $"{On(c.Back, c.Text)} border: {line}; box-shadow: none;");
        rule("checkbutton check:checked, checkbutton radio:checked", $"{On(c.Accent, c.AccentText)} border-color: {Hex(c.Accent)};");
        rule("menubar", $"box-shadow: inset 0 -1px {Hex(c.Line)};");
        rule("menubar > item:selected", $"box-shadow: inset 0 -3px {Hex(c.Accent)};");
        rule("menubar > item:selected, modelbutton:hover, modelbutton:selected, modelbutton:focus, row:selected, dropdown popover listview row:hover", On(c.Selected, c.Text));
        rule("selection, entry selection, label selection, textview text selection", $"background-color: {Hex(c.Selected)}; color: {Hex(c.Text)};");
        rule("separator", $"background-color: {Hex(c.Line)}; background-image: none;");

        // The part to take hold of is wider than the line that is seen, and lies over what is beside it.
        rule("paned > separator", $"background-color: transparent; background-image: image({Hex(c.Line)});");
        rule("scrollbar", $"background-color: {Hex(c.Back)}; border-color: {Hex(c.Line)};");
        rule("scrollbar slider", $"background-color: {Hex(c.Line)};");
        rule("link, label link, button.link", $"color: {Hex(c.Accent)};");
        rule("placeholder, accelerator, modelbutton accelerator, button:disabled, entry:disabled, label:disabled, checkbutton:disabled, modelbutton:disabled, *:disabled label", $"color: {Hex(c.Dim)}; opacity: 1;");

        // With the strongest contrast, there is no dimmer color for it.
        rule("button:disabled, entry:disabled", "border-style: dashed;");
        rule("entry, textview", $"caret-color: {Hex(c.Text)};");
        rule("*:focus:focus-visible, entry:focus-within, textview:focus", $"outline: {(isStrong ? 3 : 2)}px solid {Hex(c.Accent)}; outline-offset: -2px;");

        // On the accent color itself, the outline would not be seen.
        rule("button:checked:focus:focus-visible, button.suggested-action:focus:focus-visible", $"outline-color: {Hex(c.AccentText)}; outline-offset: -4px;");
    }

    /// <summary>The colors and formatting of messages in a text field.</summary>
    internal static (LineComposer Composer, WindowColors Colors) ForReading()
    {
        var p = Now?._rows?.Shown ?? new Preferences();
        var colors = ColorsOf(p);
        return (new(p, hasColors: true, colors.Back), colors);
    }

    internal static string Hex(Rgb c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:x2}{c.G:x2}{c.B:x2}");

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string SizeOf(int percent) => $"font-size: {Number(percent / 100d)}em;";

    /// <summary>A name comes from a list, but can have been typed too, so nothing in it ends the text.</summary>
    private static string FontOf(string name) => name.Length == 0 ? "" : $"font-family: \"{string.Concat(name.Where(c => c is not ('"' or '\\') && !char.IsControl(c)))}\";";
}
