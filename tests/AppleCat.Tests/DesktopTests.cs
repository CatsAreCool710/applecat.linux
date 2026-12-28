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

using System.Xml.Linq;
using AppleCat.Core;
using AppleCat.Desktop;
using AppleCat.Forms;
using AppleCat.Linux;

namespace AppleCat.Tests;

/// <summary>What the graphical app does by itself, without the toolkit.</summary>
public sealed class DesktopTests
{
    [Theory]
    [InlineData("a", "Ctrl+A", KeyModifiers.Ctrl)]
    [InlineData("A", "Ctrl+Shift+A", KeyModifiers.Ctrl | KeyModifiers.Shift)]
    [InlineData("ISO_Left_Tab", "Ctrl+Shift+Tab", KeyModifiers.Ctrl | KeyModifiers.Shift)]
    [InlineData("plus", "Ctrl+Plus", KeyModifiers.Ctrl | KeyModifiers.Shift)]
    [InlineData("F6", "Shift+F6", KeyModifiers.Shift)]
    [InlineData("Page_Up", "Page up", KeyModifiers.None)]
    [InlineData("Shift_L", null, KeyModifiers.Shift)]
    [InlineData("Fancy", null, KeyModifiers.None)]
    [InlineData("eacute", null, KeyModifiers.None)]
    public void Keys_have_the_names_that_shortcuts_use(string name, string? expected, KeyModifiers modifiers) =>
        Assert.Equal(expected, KeyNames.From(name, modifiers)?.ToString());

    [Theory]
    [InlineData("exclam", "Ctrl+Shift+1", 10, "1")]
    [InlineData("less", "Ctrl+Shift+Comma", 59, "comma")]
    [InlineData("Cyrillic_ES", "Ctrl+Shift+C", 54, "Cyrillic_es", "c")]
    [InlineData("Cyrillic_ES", "Ctrl+Shift+C", 54, "Cyrillic_es")]
    [InlineData("Greek_alpha", "Ctrl+Shift+A", 38)]
    [InlineData("eacute", null, 999, "eacute")]
    public void Shift_and_other_alphabets_dont_hide_a_shortcut(string name, string? expected, uint place, params string[] alone)
    {
        Assert.Equal(expected, KeyNames.From(name, () => alone, place, KeyModifiers.Ctrl | KeyModifiers.Shift)?.ToString());

        // Without Ctrl or Alt, it is for typing.
        Assert.Null(KeyNames.From(name, () => alone, place, KeyModifiers.Shift));
    }

    [Fact]
    public void Every_usual_shortcut_can_be_pressed_and_shown() => Core.Tests.OneThread.Run(async () =>
    {
        await using var app = new Core.Tests.TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App));
        foreach (var keys in actions.All.Select(a => actions.KeysOf(a)).OfType<KeyChord>())
        {
            var shown = KeyNames.ToGtk(keys);
            Assert.Equal(keys, KeyNames.From(shown[(shown.LastIndexOf('>') + 1)..], keys.Modifiers));
        }
    });

    [Theory]
    [InlineData(null, true)]
    [InlineData("not in order", true)]
    [InlineData("{}", true)]
    [InlineData("""{"Preferences":{"UsesGraphicsCard":true}}""", true)]
    [InlineData("""{"Preferences":{"Zoom":1,"UsesGraphicsCard":false}}""", false)]
    public void The_settings_say_what_draws_the_windows(string? settings, bool usesCard)
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            if (settings is not null)
            {
                File.WriteAllText(Path.Combine(folder, "settings.json"), settings);
            }

            Assert.Equal(usesCard, Renderer.UsesCard(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void What_draws_the_windows_is_saved_where_the_start_looks_for_it()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var settings = new Settings();
            settings.Preferences.UsesGraphicsCard = false;
            new SettingsStore(folder).Save(settings);
            Assert.False(Renderer.UsesCard(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("<b>&amp;</b> \"it's\"")]
    [InlineData("a\0b\u0002c\u001Fd\uFFFE")]
    [InlineData("half \uD83D of an emoji")]
    [InlineData("👩‍🚀 é ש")]
    public void Whatever_others_write_is_only_text(string text)
    {
        var markup = Markup.Of([new(text), new(text, new(Rgb.Black, Rgb.White, IsBold: true, IsUnderlined: true, Link: "https://example.org/?a=1&b=\"'<"))]);

        // The toolkit's own reader is as strict as one for XML.
        var read = XElement.Parse($"<markup>{markup}</markup>", LoadOptions.PreserveWhitespace);
        Assert.Equal("https://example.org/?a=1&b=\"'<", read.Element("a")!.Attribute("href")!.Value);
        Assert.Equal("bold", read.Element("a")!.Element("span")!.Attribute("weight")!.Value);
        if (text.All(c => c >= ' ' && !char.IsSurrogate(c) && c != '\uFFFE'))
        {
            Assert.Equal(text + text, read.Value);
        }
    }

    [Fact]
    public void Reversed_colors_change_places()
    {
        Assert.Contains("foreground=\"#ffffff\" background=\"#ff8000\"", Markup.Of([new("x", new(new(255, 128, 0), Rgb.White, IsReversed: true))]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a👩b", 0, 0)]
    [InlineData("a👩b", 1, 1)]
    [InlineData("a👩b", 2, 3)]
    [InlineData("a👩b", 3, 4)]
    public void An_emoji_is_one_character_for_the_toolkit(string text, int runes, int letters)
    {
        Assert.Equal(letters, WriteBox.ToLetters(text, runes));
        Assert.Equal(runes, WriteBox.ToRunes(text, letters));
    }

    [Fact]
    public void A_font_name_cannot_end_its_rule()
    {
        var css = Theme.Css(new Preferences { Font = "Bad\"; } * { color: red" }, WindowColors.Dark);
        Assert.Contains("font-family: \"Bad; } * { color: red\"", css, StringComparison.Ordinal);
        Assert.Equal(0, css.Count(c => c == '"') % 2);
    }

    [Fact]
    public void The_controls_keep_the_look_of_the_system_until_there_are_colors_for_them()
    {
        Assert.DoesNotContain("menubar", Theme.Css(new(), WindowColors.Light), StringComparison.Ordinal);
        Assert.DoesNotContain("menubar", Theme.Css(new() { Colors = { ["link"] = "#112233" } }, WindowColors.Light), StringComparison.Ordinal);
        Assert.Contains("menubar", Theme.Css(new() { HasHighContrast = true }, WindowColors.StrongLight), StringComparison.Ordinal);
        foreach (var theme in ColorThemes.Own)
        {
            var preferences = new Preferences { ColorTheme = theme };
            var colors = WindowColors.Of(preferences, isSystemDark: false);
            Assert.Contains($"menubar, popover > contents", Theme.Css(preferences, colors), StringComparison.Ordinal);

            // What is measured there can be read on each of them.
            foreach (var isMention in new[] { false, true })
            {
                var hardest = Theme.Hardest(preferences, colors, isMention);
                var on = ReadableColors.On(hardest, colors.Text, ReadableColors.Enough);
                Assert.All([colors.Back, colors.Selected, hardest], b => Assert.True(ReadableColors.Contrast(b, on) >= ReadableColors.Enough, $"{theme.Name}: {b} {on}"));
            }
        }
    }

    [Fact]
    public void The_desktop_entry_starts_this_copy()
    {
        var entry = Registration.Entry(" --data " + Registration.Quote("/home/a b/$x%"));
        Assert.Contains("""--data "/home/a b/\\$x%%" """.TrimEnd(), entry, StringComparison.Ordinal);
        Assert.Contains("MimeType=x-scheme-handler/irc;x-scheme-handler/ircs;", entry, StringComparison.Ordinal);
        Assert.StartsWith("[Desktop Entry]\n", entry, StringComparison.Ordinal);
        var links = Registration.LinksEntry("/home/cats");
        Assert.Contains(" --data \"/home/cats\" %u\n", links, StringComparison.Ordinal);
        Assert.EndsWith("\nNoDisplay=true\n", links, StringComparison.Ordinal);
    }

    [Fact]
    public void An_accent_color_outside_of_its_range_is_none()
    {
        Assert.Equal(new Rgb(255, 128, 0), DesktopLook.ColorOf(1, 0.5, 0));
        Assert.Null(DesktopLook.ColorOf(-1, -1, -1));
        Assert.Null(DesktopLook.ColorOf(0.5, 0.5, 1.5));
        Assert.Null(DesktopLook.ColorOf(double.NaN, 0, 0));
    }

    [Fact]
    public void An_example_of_a_color_theme_has_its_colors_and_only_there()
    {
        var preferences = new Preferences { ColorTheme = ColorThemes.Own[0] };
        var css = Theme.ExampleCss(preferences, WindowColors.Of(preferences, isSystemDark: false), ".one");
        Assert.All(css.Split('\n', StringSplitOptions.RemoveEmptyEntries), rule => Assert.StartsWith(".one", rule, StringComparison.Ordinal));
        Assert.Contains("#faf4e8", css, StringComparison.Ordinal);
    }
}
