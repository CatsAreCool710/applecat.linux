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
    [InlineData("Insert", "Shift+Insert", KeyModifiers.Shift)]
    [InlineData("KP_Insert", "Shift+Insert", KeyModifiers.Shift)]
    [InlineData("KP_Up", "Up", KeyModifiers.None)]
    [InlineData("KP_Down", "Down", KeyModifiers.None)]
    [InlineData("KP_Left", "Left", KeyModifiers.None)]
    [InlineData("KP_Right", "Right", KeyModifiers.None)]
    [InlineData("KP_Home", "Home", KeyModifiers.None)]
    [InlineData("KP_End", "End", KeyModifiers.None)]
    [InlineData("KP_Delete", "Delete", KeyModifiers.None)]
    [InlineData("KP_Page_Up", "Page up", KeyModifiers.None)]
    [InlineData("KP_Page_Down", "Ctrl+Page down", KeyModifiers.Ctrl)]
    [InlineData("KP_Prior", "Page up", KeyModifiers.None)]
    [InlineData("KP_Next", "Ctrl+Page down", KeyModifiers.Ctrl)]
    [InlineData("KP_1", "Ctrl+1", KeyModifiers.Ctrl)]
    [InlineData("KP_0", "0", KeyModifiers.None)]
    [InlineData("colon", "Ctrl+Shift+Semicolon", KeyModifiers.Ctrl | KeyModifiers.Shift)]
    public void More_keys_on_the_keyboard_reach_their_shortcuts(string name, string expected, KeyModifiers modifiers) =>
        Assert.Equal(expected, KeyNames.From(name, modifiers)?.ToString());

    [Theory]
    [InlineData("Pause", true)]
    [InlineData("eacute", true)]
    [InlineData("Shift_L", false)]
    [InlineData("Control_R", false)]
    [InlineData("Alt_L", false)]
    [InlineData("Super_R", false)]
    [InlineData("a", true, Gdk.ModifierType.SuperMask)]
    public void Keys_the_shortcut_window_cannot_use_get_an_answer(string name, bool tells, Gdk.ModifierType state = 0)
    {
        var replies = 0;
        Assert.Null(KeyNames.From(name, 0, state, () => replies++));
        Assert.Equal(tells ? 1 : 0, replies);
    }

    [Fact]
    public void Insert_is_for_the_reader_and_shift_plus_is_plus()
    {
        Assert.False(new KeyChord("Insert", KeyModifiers.None).IsUsable);
        Assert.False(new KeyChord("Insert", KeyModifiers.Ctrl).IsUsable);
        Assert.Equal(KeyChord.Parse("Ctrl+Plus"), KeyChord.Parse("Ctrl+Shift+Plus"));
        Assert.Equal("Ctrl+Plus", KeyChord.Sequence("Ctrl+Shift+Plus"));
    }

    [Theory]
    [InlineData("question", "Ctrl+Shift+Slash", 20, "ssharp")]
    [InlineData("question", "Ctrl+Shift+Slash", 58, "comma")]
    [InlineData("question", "Ctrl+Shift+1", 10, "1")]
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

    [Theory]
    [InlineData("slash", 16, "7")]
    [InlineData("ampersand", 10, "1")]
    [InlineData("minus", 15, "6")]
    [InlineData("equal", 19, "0")]
    public void The_numbers_keep_their_places_on_german_and_french_keyboards(string name, uint place, string digit)
    {
        Assert.Equal("Alt+Shift+" + digit, KeyNames.From(name, () => [name], place, KeyModifiers.Alt | KeyModifiers.Shift)?.ToString());
        Assert.Equal("Ctrl+" + digit, KeyNames.From(name, () => [name], place, KeyModifiers.Ctrl)?.ToString());
        Assert.Equal(KeyNames.From(name, KeyModifiers.Shift), KeyNames.From(name, () => [name], place, KeyModifiers.Shift));
    }

    [Theory]
    [InlineData("slash", 16, "7")]
    [InlineData("minus", 15, "6")]
    public void A_shortcut_with_the_number_wins_over_the_sign_it_types(string name, uint place, string digit)
    {
        var number = new AppAction("bold", "Bold", "", () => { });
        var sign = new AppAction("repeat", "Repeat", "", () => { });
        var map = new KeyMap([number, sign], new Dictionary<string, string>
        {
            [number.Id] = "Alt+Shift+" + digit,
            [sign.Id] = name == "slash" ? "Alt+Shift+Slash" : "Alt+Shift+Minus",
        });
        var keys = KeyNames.From(name, () => [name], place, KeyModifiers.Alt | KeyModifiers.Shift);
        Assert.Same(number, map.Find(keys!.Value));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_desktop_can_ask_for_high_contrast_and_give_it_back(bool dark)
    {
        var saved = new Preferences { Theme = ThemeChoice.System };
        using var desktop = new DesktopLook();
        Preferences Shown() => Theme.Shown(saved, desktop.HasHighContrast);
        Assert.Same(saved, Shown());
        Assert.True(desktop.Take("contrast", 1u));
        Assert.False(desktop.Take("contrast", 1u));
        var shown = Shown();
        var colors = WindowColors.Of(shown, dark);
        Assert.True(shown.HasHighContrast);
        Assert.False(saved.HasHighContrast);
        Assert.Equal(dark ? Rgb.Black : Rgb.White, colors.Back);
        Assert.Contains("menubar", Theme.Css(shown, colors), StringComparison.Ordinal);
        Assert.False(desktop.Take("contrast", "unknown"));
        Assert.True(desktop.Take("contrast", 0u));
        Assert.Same(saved, Shown());
        saved.HasHighContrast = true;
        Assert.Same(saved, Shown());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_selection_has_a_mark_where_the_row_begins(bool dark)
    {
        foreach (var p in ColorThemes.Own.Select(t => new Preferences { ColorTheme = t }).Prepend(new Preferences()))
        {
            var colors = WindowColors.Of(p, dark);
            var css = Theme.Css(p, colors);
            var mark = colors.Accent;
            var color = $"#{mark.R:x2}{mark.G:x2}{mark.B:x2}";
            Assert.True(ReadableColors.Contrast(mark, colors.Back) >= ReadableColors.Mark);
            Assert.True(ReadableColors.Contrast(mark, colors.Selected) >= ReadableColors.Mark);
            Assert.Contains($"listview row:selected {{ box-shadow: inset 3px 0 0 {color};", css, StringComparison.Ordinal);
            Assert.Contains($"listview row:selected:dir(rtl) {{ box-shadow: inset -3px 0 0 {color};", css, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Messages_and_frames_stand_out_on_each_row(bool dark, bool strong)
    {
        foreach (var p in ColorThemes.Own.Select(t => new Preferences { ColorTheme = t }).Prepend(new Preferences()))
        {
            p.HasHighContrast = strong;
            var c = WindowColors.Of(p, dark);
            var css = Theme.Css(p, c);
            var enough = strong ? ReadableColors.Strong : ReadableColors.Enough;
            var look = new MessageLook(p, c, static _ => null, static (_, _) => false);
            static string Hex(Rgb color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";
            Assert.Contains($".messages .time {{ color: {Hex(look.Composer.Chat("time") ?? c.Text)};", css, StringComparison.Ordinal);
            if (Theme.Follows(p))
            {
                Assert.Contains($"border: 1px solid {Hex(c.Line)};", css, StringComparison.Ordinal);
                Assert.Contains($"outline: {(strong ? 3 : 2)}px solid {Hex(c.Accent)};", css, StringComparison.Ordinal);
            }

            Assert.True(ReadableColors.Contrast(c.FoundText, c.Found) >= enough);
            foreach (var back in new[] { c.Back, c.Selected, c.Mention, c.Shade })
            {
                Assert.True(ReadableColors.Contrast(c.Line, back) >= ReadableColors.Mark);
                Assert.True(ReadableColors.Contrast(c.Accent, back) >= ReadableColors.Mark);
                Assert.True(ReadableColors.Contrast(c.Dim, back) >= enough);
                Assert.True(ReadableColors.Contrast(look.Text, back) >= enough);
                foreach (var color in ChatColors.All)
                {
                    var front = look.Composer.Chat(color.Name) ?? c.Text;
                    Assert.True(ReadableColors.Contrast(front, back) >= enough, $"{p.ColorTheme?.Name} {color.Name}, {front} on {back}");
                }
            }
        }
    }

    [Fact]
    public void White_text_that_shows_on_gray_is_still_readable_on_white()
    {
        var p = new Preferences { Colors = new() { ["background"] = "#FFFFFF", ["window_text"] = "#000000", ["selected"] = "#757575", ["link"] = "#FFFFFF" } };
        var colors = WindowColors.Of(p, false);
        var look = new MessageLook(p, colors, static _ => null, static (_, _) => false);
        var composer = look.Composer;
        var white = AppleCat.Irc.Text.TextColor.Exact(0xFFFFFF);
        var front = composer.ForReading(new(Foreground: white)).Front;
        Assert.True(ReadableColors.Contrast(front!.Value, colors.Back) >= ReadableColors.Enough);
        Assert.True(ReadableColors.Contrast(composer.Chat("link")!.Value, colors.Back) >= ReadableColors.Enough);
        var hidden = composer.ForReading(new(Foreground: white, Background: white));
        Assert.Equal(hidden.Front, hidden.Back);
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

            // The same text has to show on mentions, shaded and selected rows.
            var on = ReadableColors.On(colors.Hardest, colors.Text, ReadableColors.Enough);
            Assert.All([colors.Back, colors.Selected, colors.Mention, colors.Shade], b => Assert.True(ReadableColors.Contrast(b, on) >= ReadableColors.Enough, $"{theme.Name}: {b} {on}"));
        }
    }

    [Theory]
    [InlineData("Hidden=true")]
    [InlineData("X-GNOME-Autostart-enabled=false")]
    public void A_desktop_can_turn_off_starting_at_login(string setting)
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var file = Path.Combine(folder.FullName, "start.desktop");
            File.WriteAllText(file, Registration.AutostartEntry(null));
            Assert.True(Registration.StartsAt(file));
            File.AppendAllText(file, setting + "\n");
            Assert.False(Registration.StartsAt(file));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_download_in_a_new_place_renews_both_desktop_entries(bool old)
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var program = Path.Combine(folder.FullName, "New folder", "applecat");
            var before = Path.Combine(folder.FullName, "Old folder", "applecat");
            var login = Path.Combine(folder.FullName, "login.desktop");
            var links = Path.Combine(folder.FullName, "open.desktop");
            string Entry(string arguments)
            {
                var text = Registration.Entry(arguments, before);
                return old ? string.Join('\n', text.Split('\n').Where(l => !l.StartsWith("TryExec=", StringComparison.Ordinal)
                    && !l.StartsWith("X-AppleCat-", StringComparison.Ordinal))) : text;
            }

            File.WriteAllText(login, Entry(" --quiet"));
            File.WriteAllText(links, Entry(" %u"));
            Registration.Renew(null, login, links, false, program);
            Assert.Equal(Registration.Entry(" --quiet", program), File.ReadAllText(login));
            Assert.Equal(Registration.Entry(" %u", program), File.ReadAllText(links));
            Assert.Contains("TryExec=" + program, File.ReadAllText(login), StringComparison.Ordinal);
            Assert.Contains("TryExec=" + program, File.ReadAllText(links), StringComparison.Ordinal);

            Registration.Renew(null, login, links, true, program);
            Assert.False(File.Exists(links));
            Assert.True(File.Exists(login));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Another_copy_and_a_changed_entry_keep_their_settings()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var program = Path.Combine(folder.FullName, "new", "applecat");
            var before = Path.Combine(folder.FullName, "old", "applecat");
            var login = Path.Combine(folder.FullName, "login.desktop");
            var links = Path.Combine(folder.FullName, "open.desktop");
            var changed = Registration.Entry(" --quiet", before) + "X-User=keep\n";
            var own = Registration.Entry(" --data \"/home/other\" %u", before) + "NoDisplay=true\n";
            File.WriteAllText(login, changed);
            File.WriteAllText(links, own);
            Registration.Renew(null, login, links, true, program);
            Assert.Equal(changed, File.ReadAllText(login));
            Assert.Equal(own, File.ReadAllText(links));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Forgetting_AppleCat_for_links_leaves_the_other_programs()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var file = Path.Combine(folder.FullName, "open.desktop");
            var mime = Path.Combine(folder.FullName, "mimeapps.list");
            var ours = Registration.Id + ".desktop;";
            const string other = "[Default Applications]\nx-scheme-handler/irc=other.desktop;\n# keep this\n[Added Associations]\nx-scheme-handler/ircs=here.desktop;there.desktop;\n";
            File.WriteAllText(file, Registration.Entry(" %u"));
            File.WriteAllText(mime, other.Replace("=other", "=" + ours + "other", StringComparison.Ordinal)
                .Replace(";there", ";" + ours + "there", StringComparison.Ordinal) + "x-scheme-handler/irc=" + ours + "\n");
            Assert.Null(Registration.CloseLinks(null, file, mime));
            Assert.False(File.Exists(file));
            Assert.Equal(other, File.ReadAllText(mime));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_link_in_the_program_folder_can_start_this_copy()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var link = Path.Combine(folder.CreateSubdirectory("bin").FullName, "applecat");
            var file = Path.Combine(folder.CreateSubdirectory("lib/applecat").FullName, "applecat");
            File.WriteAllText(file, "");
            File.CreateSymbolicLink(link, "../lib/applecat/applecat");
            Assert.Equal("applecat", Registration.ProgramOf(file, link));
            var other = Path.Combine(folder.FullName, "other");
            Assert.Equal(other, Registration.ProgramOf(other, link));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_previous_download_can_be_kept_while_the_new_one_runs()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var old = Path.Combine(folder.CreateSubdirectory("applecat-0.1-linux-x64/usr/lib/applecat").FullName, "applecat");
            File.WriteAllText(old, "");
            var newer = Path.Combine(folder.FullName, "applecat-0.2-linux-x64/usr/lib/applecat/applecat");
            var login = Path.Combine(folder.FullName, "login.desktop");
            var links = Path.Combine(folder.FullName, "links.desktop");
            File.WriteAllText(login, Registration.Entry(" --quiet", old));
            Registration.Renew(null, login, links, false, newer);
            Assert.Equal(Registration.Entry(" --quiet", newer), File.ReadAllText(login));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Starting_a_second_copy_keeps_a_working_program_on_the_path()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var onPath = Path.Combine(folder.FullName, "applecat");
            File.WriteAllText(onPath, "");
            var other = Path.Combine(folder.FullName, "other", "applecat");
            var login = Path.Combine(folder.FullName, "login.desktop");
            var links = Path.Combine(folder.FullName, "open.desktop");
            var entry = Registration.Entry(" --quiet", "applecat");
            File.WriteAllText(login, entry);
            Registration.Renew(null, login, links, true, other, onPath);
            Assert.Equal(entry, File.ReadAllText(login));
            File.Delete(onPath);
            Registration.Renew(null, login, links, false, other);
            Assert.Equal(Registration.Entry(" --quiet", other), File.ReadAllText(login));
        }
        finally
        {
            folder.Delete(recursive: true);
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
