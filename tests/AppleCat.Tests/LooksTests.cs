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
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What is known about terminals, and what each of them is sent.</summary>
public sealed class LooksTests
{
    [Fact]
    public void Viewing_a_message_explains_which_words_are_marked() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.Preferences.SpokenFormatting = SpeechFormatting.None;
        ChatLine Line(string text) => new(t.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Sender = "ann", Text = text };
        var first = Line("when?");
        var answer = Line("at \u001efive\u001e \u0002six");
        Assert.Equal(Wording.Viewed(first).Text, TerminalApp.ForReading(first));
        answer.RepliesTo = first;
        var text = TerminalApp.ForReading(answer);
        Assert.StartsWith(Wording.Viewed(answer).Text, text, StringComparison.Ordinal);
        Assert.EndsWith("at five struck out six bold", text, StringComparison.Ordinal);
        answer.RepliesTo = Line("\u001dwhen?");
        Assert.EndsWith("Reply to ann: when? italic", TerminalApp.ForReading(answer), StringComparison.Ordinal);
        answer.RepliesTo.Delete();
        Assert.DoesNotContain("when?", TerminalApp.ForReading(answer), StringComparison.Ordinal);
        answer.Delete();
        Assert.DoesNotContain("five", TerminalApp.ForReading(answer), StringComparison.Ordinal);
    });

    private static Abilities Of(string term, params (string Name, string Value)[] others)
    {
        string? Variable(string name) => name == "TERM" ? term : others.FirstOrDefault(o => o.Name == name).Value;
        return Abilities.Of(Variable, Terminfo.Read(term));
    }

    [Theory]
    [InlineData((int)ColorDepth.Many, "xterm-256color")]
    [InlineData((int)ColorDepth.All, "xterm-256color", "COLORTERM", "truecolor")]
    [InlineData((int)ColorDepth.All, "xterm", "COLORTERM", "24bit")]
    [InlineData((int)ColorDepth.Sixteen, "xterm")]
    [InlineData((int)ColorDepth.Eight, "screen")]
    [InlineData((int)ColorDepth.Eight, "screen", "COLORTERM", "truecolor")]
    [InlineData((int)ColorDepth.Many, "screen-256color", "COLORTERM", "truecolor")]
    [InlineData((int)ColorDepth.Many, "tmux-256color", "COLORTERM", "truecolor")]
    [InlineData((int)ColorDepth.Many, "xterm-256color", "COLORTERM", "truecolor", "STY", "1.x")]
    [InlineData((int)ColorDepth.Eight, "linux")]
    [InlineData((int)ColorDepth.None, "vt100")]
    [InlineData((int)ColorDepth.None, "xterm-256color", "NO_COLOR", "1")]
    [InlineData((int)ColorDepth.Many, "xterm-256color", "NO_COLOR", "")]
    [InlineData((int)ColorDepth.Sixteen, "a-terminal-of-tomorrow")]
    [InlineData((int)ColorDepth.Many, "tomorrow-256color")]
    public void A_terminal_has_as_many_colors_as_it_says(int depth, string term, params string[] others) =>
        Assert.Equal((ColorDepth)depth, Of(term, [.. others.Chunk(2).Select(o => (o[0], o[1]))]).Depth);

    [Theory]
    [InlineData("vte", true)]
    [InlineData("vte-256color", true)]
    [InlineData("vt100", false)]
    [InlineData("vt220", false)]
    public void A_vte_terminal_is_not_an_old_vt(string term, bool modern)
    {
        var terminal = Of(term);
        Assert.Equal(modern, terminal.MarksPastes);
        Assert.Equal(modern, terminal.HasTitle);
        Assert.Equal(modern, terminal.HasLinks);
        Assert.Equal(modern, terminal.HasMouse);
        Assert.Equal(modern ? "UTF-8" : "ASCII", Charset.Of(_ => null, term, false, _ => null).Name);
    }

    [Theory]
    [InlineData("TERM_PROGRAM", "iTerm.app", true)]
    [InlineData("TERM_PROGRAM", "Apple_Terminal", false)]
    [InlineData("STY", "1.x", false)]
    public void Terminal_of_macOS_is_not_asked_what_it_writes_on_the_screen(string name, string value, bool asks)
    {
        var begin = Of("xterm-256color", (name, value)).Begin;
        Assert.Contains("\e[?2004h", begin, StringComparison.Ordinal);
        Assert.Equal(asks, begin.Contains("\e[?2004$p", StringComparison.Ordinal));

        // Over SSH, the letter that such a terminal writes is taken away again.
        var screen = new SmallTerminal(20, 2);
        screen.Write("#cats> ");
        screen.Write(begin.Replace("\e[?2004h", "", StringComparison.Ordinal).Replace("\e[?2004$p", "p", StringComparison.Ordinal).Replace("\e[?1004h", "", StringComparison.Ordinal));
        Assert.Equal("#cats>", screen.Rows[0]);
    }

    [Fact]
    public void Old_terminals_get_nothing_that_they_would_write()
    {
        foreach (var term in new[] { "linux", "vt100", "vt220" })
        {
            var old = Of(term);
            Assert.Equal("", old.Begin + old.End + old.KeepTitle + old.TitleBack + old.AskColors + old.Title("x") + old.Copy("x"));
            Assert.False(old.HasLinks || old.HasStrike || old.HasItalic || old.TakesColors);
        }

        Assert.True(Of("linux") is { InsertsRows: true, HasEmoji: false, UnderlinesByColor: true });
        Assert.True(Of("vt100") is { InsertsRows: false, InsertsLetters: false, HasUnderline: true });
    }

    [Fact]
    public void Screen_and_tmux_get_what_they_understand()
    {
        var screen = Of("screen-256color", ("STY", "1.x"), ("COLORTERM", "truecolor"));
        Assert.True(screen is { HasLinks: false, HasItalic: false, HasStrike: false, MarksPastes: true, TakesColors: false });
        Assert.Equal("\eP\e]11;?\a\e\\", screen.AskColors);
        Assert.Equal("", Of("screen", ("STY", "1.x")).AskColors);

        // One that is long goes in parts, as Screen takes only so much at once.
        Assert.Equal(3, screen.Copy(new string('x', 400)).Split("\eP").Length - 1);

        var tmux = Of("tmux-256color", ("TMUX", "/tmp/x"));
        Assert.True(tmux is { HasLinks: true, HasItalic: true, HasStrike: true, TellsFocus: true, Inside: Multiplexer.Tmux });
        Assert.Equal("\e]11;?\a", tmux.AskColors);
        Assert.Equal(Multiplexer.Tmux, Of("screen-256color", ("TMUX", "/tmp/x")).Inside);
    }

    /// <summary>Everything that people can write in is readable in what the terminal really shows.</summary>
    [Theory]
    [InlineData((int)ColorDepth.Eight, 0x000000, false)]
    [InlineData((int)ColorDepth.Eight, 0x000000, true)]
    [InlineData((int)ColorDepth.Eight, 0xFFFFFF, false)]
    [InlineData((int)ColorDepth.Sixteen, 0x000000, false)]
    [InlineData((int)ColorDepth.Sixteen, 0xFFFFFF, false)]
    [InlineData((int)ColorDepth.Sixteen, 0x002B36, false)]
    [InlineData((int)ColorDepth.EightyEight, 0x000000, false)]
    [InlineData((int)ColorDepth.Many, 0xFDF6E3, false)]
    [InlineData((int)ColorDepth.Many, 0x1E1E1E, false)]
    public void Colors_stay_readable_with_as_few_as_there_are(int depth, int background, bool isConsole)
    {
        var behind = Rgb.From(background);
        foreach (var enough in new[] { ReadableColors.Enough, ReadableColors.Strong })
        {
            foreach (var isBold in new[] { false, true })
            {
                var palette = new Palette((ColorDepth)depth, boldIsBright: isConsole);
                for (var i = 0; i < 99; i++)
                {
                    var code = palette.Front(ReadableColors.From(Irc.Text.TextColor.Numbered(i)), behind, enough, isBold);

                    // None is the usual color of the terminal, which goes with its background.
                    Assert.All(Shown(code, isBold, isConsole), c => Assert.True(ReadableColors.Contrast(c, behind) >= enough, $"{i} is {code} on {ChatColors.Write(behind)}"));
                }
            }
        }
    }

    /// <summary>What a code can look like. Bold makes the first eight bright on some, and on others not.</summary>
    private static Rgb[] Shown(string code, bool isBold, bool isConsole)
    {
        var first = isConsole ? Palette.OfConsole : Palette.Usual;
        int[] numbers = [.. code.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(n => int.Parse(n, CultureInfo.InvariantCulture))];
        static byte Level(int step) => (byte)(step == 0 ? 0 : 55 + (40 * step));
        return numbers switch
        {
            [] => [],
            [1, >= 30 and <= 37 and var bright] => [first[bright - 22]],
            [>= 30 and <= 37 and var one] when isBold => isConsole ? [first[one - 22]] : [first[one - 30], first[one - 22]],
            [>= 30 and <= 37 and var one] => [first[one - 30]],
            [>= 90 and <= 97 and var one] => [first[one - 82]],
            [38, 5, >= 232 and var gray] => [new((byte)(8 + ((gray - 232) * 10)), (byte)(8 + ((gray - 232) * 10)), (byte)(8 + ((gray - 232) * 10)))],
            [38, 5, >= 16 and var cube] when numbers[2] > 0 => cube is >= 16 and < 80 ? [] : [new(Level((cube - 16) / 36), Level((cube - 16) / 6 % 6), Level((cube - 16) % 6))],
            _ => throw new InvalidOperationException("Not a color: " + code),
        };
    }

    [Fact]
    public void Bright_colors_are_bold_where_there_are_eight()
    {
        var rows = new Paint(Of("linux")).Rows([new("x", new(new(255, 85, 85))), new("y", new(new(255, 85, 85), IsBold: true)), new("z", new(Back: new(255, 255, 0)))], 9);
        Assert.Equal("\e[0;1;31mxy", Assert.Single(rows).Replace("\e[0;1;31my", "y", StringComparison.Ordinal)[..11]);
        Assert.DoesNotMatch("[;m](9|10)[0-7][;m]", rows[0]);
    }

    [Fact]
    public void Hidden_text_stays_hidden_and_text_on_a_color_can_be_read()
    {
        foreach (var depth in new[] { ColorDepth.Eight, ColorDepth.Sixteen, ColorDepth.Many })
        {
            for (var i = 0; i < 99; i++)
            {
                var color = ReadableColors.From(Irc.Text.TextColor.Numbered(i));
                var code = new Paint(depth, hasLinks: false).Code(new Look(color, color))[4..^1];
                Assert.Matches("^(3([0-7]);4\\2|9([0-7]);10\\3|38;5;([0-9]+);48;5;\\4)$", code);
            }
        }
    }

    [Fact]
    public void What_a_terminal_lacks_is_shown_another_way_or_left_out()
    {
        static string Code(string term, Look look) => new Paint(Of(term)).Code(look);
        Assert.Equal("\e[0;3;9m", Code("xterm-256color", new(IsItalic: true, IsStruck: true)));
        Assert.Equal("\e[0;4m", Code("screen", new(IsItalic: true, IsStruck: true)));
        Assert.Equal("\e[0;1;4;7m", Code("vt100", new(Rgb.White, IsBold: true, IsUnderlined: true, IsReversed: true)));

        // Underlined text has a color of its own there, and would lose the other.
        Assert.Equal("\e[0;1;37m", Code("linux", new(Rgb.White, IsUnderlined: true)));
        Assert.Equal("\e[0;4m", Code("linux", new(IsUnderlined: true)));
    }

    [Fact]
    public void A_terminal_can_say_which_colors_it_has()
    {
        var paint = new Paint(ColorDepth.Sixteen, hasLinks: false);
        Assert.Equal("\e[0;91m", paint.Code(new(new Rgb(255, 0, 0))));
        Assert.True(paint.Learn("4;9;rgb:3000/0000/0000"));
        Assert.True(paint.Learn("4;1;rgb:ffff/4000/4000"));
        Assert.Equal("\e[0;31m", paint.Code(new(new Rgb(255, 0, 0))));
        Assert.False(paint.Learn("4;99;rgb:ffff/4000/4000") || paint.Learn("11;rgb:ffff/4000/4000") || paint.Learn("4;1;x"));
        Assert.Equal(new Rgb(255, 0x88, 0), Paint.ReadColor("rgb:f/88/0000"));
        Assert.Null(Paint.ReadColor("rgb:1/2"));
    }

    [Fact]
    public void The_status_bar_can_name_a_sound() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var preferences = app.App.Preferences;
        preferences.ShowsSounds = true;
        Assert.Contains("sound", TerminalOptions.PartsOf(preferences));
        Assert.Null(TerminalOptions.StatusParts.Write(preferences, "sound nick"));
        Assert.Equal(["sound", "nick"], TerminalOptions.PartsOf(preferences));
        Assert.Null(TerminalOptions.TopicParts.Write(preferences, "sound"));
        Assert.Equal(["sound"], TerminalOptions.TopPartsOf(preferences));
    });

    [Fact]
    public void A_sound_name_stays_for_five_seconds() => OneThread.Run(async () =>
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        await using var app = new TestApp(clock: clock);
        var caption = new TerminalApp.SoundCaption(app.App);
        app.App.Preferences.ShowsSounds = false;
        app.App.Hear(SoundEvent.Copied);
        app.App.Preferences.ShowsSounds = true;
        Assert.Empty(caption.Text);
        app.App.Hear(SoundEvent.Copied);
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Contains(Sounds.Of(SoundEvent.Copied).Name, caption.Text, StringComparison.Ordinal);
        app.App.Hear(SoundEvent.BufferClosed, new Dictionary<SoundEvent, string>());
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Contains(Sounds.Of(SoundEvent.BufferClosed).Name, caption.Text, StringComparison.Ordinal);
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Empty(caption.Text);
        app.App.Hear(SoundEvent.Copied);
        app.App.Preferences.ShowsSounds = false;
        Assert.Empty(caption.Text);
    });

    [Fact]
    public void The_status_bar_shows_what_matters_with_and_without_colors()
    {
        var preferences = new Preferences();
        var plain = new Paint(ColorDepth.None, hasLinks: false);
        Assert.Equal(["\e[0;7m", "\e[0;7m", "\e[0;1;7m", "\e[0;1;4;7m"], Enum.GetValues<BarPart>().Select(p => BarColors.Code(plain, preferences, p)));
        foreach (var theme in ColorThemes.Own.Select(t => (ColorTheme?)t).Append(null))
        {
            ColorThemes.Use(preferences, theme);
            var paint = new Paint(ColorDepth.All, hasLinks: false);
            Assert.All(Enum.GetValues<BarPart>(), p =>
            {
                var look = BarColors.Look(paint, preferences, p);
                Assert.True(ReadableColors.Contrast(look.Front!.Value, look.Back!.Value) >= ReadableColors.Enough);
            });
        }
    }

    [Fact]
    public void Rows_go_in_by_scrolling_where_no_room_can_be_made() =>
        Assert.Equal("\e7\e[1;22r\e[22;1H\r\none\r\ntwo\e[r\e8", Abilities.InsertByScrolling(["one", "two"], 24, 2));

    // ---- Letters.

    [Fact]
    public void Text_of_others_changes_nothing_around_it()
    {
        // Marks go onto something, directions don't go on past the end, and what isn't seen isn't there.
        Assert.Equal("\u25CC\u0301a", Letters.Plain("\u0301a"));
        Assert.Equal("ab", Letters.Plain("\u2067a\u202Eb"));
        Assert.Equal("a b", Letters.Plain("a\u2028b\uFEFF\u00AD\u200B"));
        Assert.Equal("a\u200Bb", Letters.Plain("a\u200Bb", keepsBreaks: true));
        Assert.Equal("\uFFFDb", Letters.Plain("\uD83Db"));

        // .NET refuses to put a mark together with these, which would take the whole screen along.
        Assert.Throws<ArgumentException>(() => "\uFFFE\u0301".Normalize());
        Assert.Equal("\uFFFD\u0301", Letters.Plain("\uFFFE\u0301"));
        Assert.Equal("a\uFFFD\uFFFD", Letters.Plain("a\uFFFE\uFFFF"));
        Assert.Equal("\u0600\uFFFD", Letters.Plain("\u0600\uD800"));
        Assert.All(["\uFFFE", "\uFFFE\u0301", "\u0600\uD800", "\uFFFF"], text => Assert.Equal("?", Charset.Ascii.Fit(text)));
        Assert.Equal("é", Letters.Plain("e\u0301"));
        Assert.True(Letters.Plain("a" + new string('\u0301', 50)).Length < 12);

        // But these mean something.
        foreach (var text in new[] { "👩‍🚀", "🏴󠁧󠁢󠁳󠁣󠁴󠁿", "می‌خواهم", "शक्ति", "❤️", "👨‍👩‍👧‍👦", "é" })
        {
            Assert.Equal(text, Letters.Plain(text));
        }
    }

    [Fact]
    public void Rows_end_where_people_who_read_it_expect_it()
    {
        Native.UseUtf8();
        var paint = new Paint(ColorDepth.None, hasLinks: false);
        Assert.Equal(["日本語で、", "書く"], paint.Rows([new("日本語で、書く")], 11));
        Assert.Equal(["これは", "「本」です"], paint.Rows([new("これは「本」です")], 10));
        Assert.Equal(["see 日本", "語"], paint.Rows([new("see 日本語")], 9));
        Assert.Equal(["한국어", "낱말은"], paint.Rows([new("한국어 낱말은")], 11));
        Assert.Equal(["ภาษา", "ไทย"], paint.Rows([new("ภาษา\u200Bไทย")], 5));

        // Some draw the two parts of it side by side, and even then the row isn't too long.
        Assert.Equal(["ab", "👩‍🚀"], paint.Rows([new("ab 👩‍🚀")], 6));
        Assert.Equal(["ab 👩‍🚀"], paint.Rows([new("ab 👩‍🚀")], 7));
    }

    [Theory]
    [InlineData("UTF-8", "xterm", false)]
    [InlineData("UTF-8", "xterm", false, "LANG", "C")]
    [InlineData("UTF-8", "xterm", false, "LANG", "POSIX")]
    [InlineData("ASCII", "xterm", true, "LC_ALL", "C")]
    [InlineData("ASCII", "xterm", true, "LC_ALL", "C", "LANG", "en_US.UTF-8")]
    [InlineData("UTF-8", "xterm", false, "LANG", "de_DE.UTF-8")]
    [InlineData("UTF-8", "xterm", false, "LANG", "xx_XX")]
    [InlineData("ISO-8859-1", "xterm", false, "LANG", "de_DE")]
    [InlineData("ISO-8859-15", "xterm", false, "LANG", "fr_FR.ISO-8859-15@euro")]
    [InlineData("ASCII", "vt100", false)]
    [InlineData("UTF-8", "vt100", true)]
    [InlineData("UTF-8", "vt100", false, "LANG", "de_DE.UTF-8")]
    public void The_encoding_is_what_someone_chose(string expected, string term, bool saysUtf8, params string[] variables)
    {
        var all = variables.Chunk(2).ToDictionary(v => v[0], v => v[1]);

        // Only one that is installed here, as systems of old had it.
        Assert.Equal(expected, Charset.Of(n => all.GetValueOrDefault(n), term, saysUtf8, l => l == "de_DE" ? "ISO-8859-1" : null).Name);
    }

    [Fact]
    public void Other_encodings_get_the_closest_letters()
    {
        Assert.Equal("cafe \"x\" - ... ss -> :thumbs up: ??", Encoding.ASCII.GetString(Charset.Ascii.Bytes("café “x” – … ß → 👍🏽 日本")));
        var latin = Charset.Find("ISO-8859-1")!;
        Assert.Equal([0x63, 0xE9, 0xDF, (byte)'l'], latin.Bytes("ce\u0301ßł"));
        Assert.Equal("\e[0m", Encoding.ASCII.GetString(latin.Bytes("\e[0m")));
        Assert.NotNull(Charset.Find("EUC-JP"));

        // Chosen against what the terminal says, no letter may start a command in it.
        var windows = Charset.Find("windows-1252")!;
        Assert.Equal((byte)0x9B, Assert.Single(windows.Bytes("›")));
        Assert.Same(windows, windows.For(Charset.Find("windows-1252")!));
        Assert.Equal(">é"u8.Length, windows.For(Charset.Utf8).Bytes("›é").Length + 1);
        Assert.Equal((byte)'>', windows.For(Charset.Utf8).Bytes("›é")[0]);
        Assert.Null(Charset.Find("nothing"));
        Assert.Null(Charset.Find("utf-16"));
        Assert.All(Emoji.All.Where(e => !e.Text.StartsWith('⁉')), e => Assert.DoesNotContain('?', latin.Fit(e.Text).Replace(":red question mark:", "", StringComparison.Ordinal)));
    }

    // ---- Lines.

    [Theory]
    [InlineData(ThemeChoice.System, false)]
    [InlineData(ThemeChoice.Light, true)]
    [InlineData(ThemeChoice.Dark, true)]
    public void Without_a_background_the_terminal_keeps_its_own_text_color(ThemeChoice theme, bool colored) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        (p.Theme, p.ShownTime, p.ShowsColors) = (theme, TimePlace.Before, true);
        var paint = new Paint(ColorDepth.All, hasLinks: false);
        var layout = new LineLayout(p, paint, null);
        var line = new ChatLine(app.App.Wording) { Kind = LineKind.Info, Text = "An event", Time = DateTimeOffset.UtcNow };
        var chat = new ChatLine(app.App.Wording) { Time = line.Time, Kind = LineKind.Message, Level = Levels.Public, Sender = "Ann", Text = "see https://example.org" };
        static bool Colored(string row) => System.Text.RegularExpressions.Regex.IsMatch(row, @"\x1b\[[0-9;]*;(?:[349][0-9]|10[0-7])(?:;|m)");
        Assert.Equal(colored, Colored(Assert.Single(layout.Rows("An answer", 100))));
        Assert.Equal(colored, Colored(Assert.Single(layout.Rows(line, ServerRules.Default, 100))));
        if (!colored)
        {
            Assert.False(Colored(Assert.Single(layout.Rows(chat, ServerRules.Default, 100))));
        }
        else
        {
            var behind = theme == ThemeChoice.Light ? Rgb.White : Rgb.Black;
            Assert.Equal(behind, paint.Background);
            Assert.True(ReadableColors.Contrast(layout.Color("event")!.Value, behind) >= ReadableColors.Enough);
        }
        var typed = new ChatLine(app.App.Wording) { Time = line.Time, Kind = LineKind.Message, Level = Levels.Public, Sender = "Ann", Text = "\u000304Red" };
        Assert.True(Colored(Assert.Single(layout.Rows(typed, ServerRules.Default, 100))));
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_long_list_of_away_nicks_says_how_to_find_them(bool colors, bool shapes) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        var nicks = Enumerable.Range(1, 25).Select(i => "cat" + i).ToArray();
        await server.Send(":me!m@host JOIN #cats", ":server 353 me = #cats :me @" + string.Join(' ', nicks.Reverse()), ":server 366 me #cats :End");
        await server.Send([.. nicks.Select(n => $":{n}!a@host AWAY :lunch")]);
        await app.Until(() => app.Network.Find("#cats")?.People.Count(p => p.IsAway) == 25, "25 away");
        var cats = app.Conversation("#cats");
        var p = app.App.Preferences;
        (p.ShowsNickShapes, p.DimsAway, p.ShownTime) = (shapes, true, TimePlace.None);
        app.App.Current = cats;
        await Commands.TypedAsync(app.App, cats, "/names");
        var layout = new LineLayout(p, new Paint(colors ? ColorDepth.All : ColorDepth.None, hasLinks: false), Rgb.Black);
        var rows = cats.Lines.SelectMany(l => layout.Rows(l, cats.Network.Rules, 120, network: cats.Network))
            .Select(row => System.Text.RegularExpressions.Regex.Replace(row, @"\x1b\[[0-9;]*m", "")).ToList();
        Assert.Contains(rows, r => r.Contains("/awaylist", StringComparison.Ordinal));
        const string Full = "[@cat25] [ cat2 ] [ me   ]";
        var one = new ChatLine(app.App.Wording) { Kind = LineKind.Info, Text = Full, LaidText = Full, Time = DateTimeOffset.UtcNow };
        var plain = System.Text.RegularExpressions.Regex.Replace(
            Assert.Single(layout.Rows(one, cats.Network.Rules, Full.Length, network: cats.Network)), @"\x1b\[[0-9;]*m", "");
        Assert.Contains("@cat25", plain, StringComparison.Ordinal);
        Assert.Equal(Full.IndexOf("me", StringComparison.Ordinal), plain.IndexOf("me", StringComparison.Ordinal));
        if (!colors || shapes)
        {
            Assert.All(nicks, nick => Assert.Contains(rows, row => row.Contains(nick + "*", StringComparison.Ordinal)));
            Assert.DoesNotContain(rows, row => row.Contains("me*", StringComparison.Ordinal));
        }
    });

    [Fact]
    public void The_nick_list_says_who_is_away() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Send(":me!m@host JOIN #cats", ":server 353 me = #cats :me @ann bob", ":server 366 me #cats :End", ":bob!b@host AWAY :lunch");
        await app.Until(() => app.Network.Find("#cats")?.FindPerson("bob")?.IsAway == true, "bob is away");
        var cats = app.Conversation("#cats");
        var p = app.App.Preferences;
        app.App.Current = cats;
        await Commands.TypedAsync(app.App, cats, "/names");
        List<string> Rows(ColorDepth depth) => [.. cats.Lines.Where(l => l.PlainText.Contains("bob", StringComparison.Ordinal) || l.PlainText.Contains("Total", StringComparison.Ordinal))
            .SelectMany(l => new LineLayout(p, new Paint(depth, hasLinks: false), Rgb.Black).Rows(l, cats.Network.Rules, 90, network: cats.Network))];
        p.ShownTime = TimePlace.None;
        Assert.Contains(Rows(ColorDepth.None), r => r.EndsWith(". Away: bob", StringComparison.Ordinal));
        Assert.Contains(Rows(ColorDepth.All), r => r.Contains("\e[0mann", StringComparison.Ordinal) && r.Contains("202m ] [ bob ] [ \e[0mme\e[0;", StringComparison.Ordinal) || r.Contains("202m] [ bob] [ \e[0mme", StringComparison.Ordinal));
        p.DimsAway = false;
        Assert.DoesNotContain(Rows(ColorDepth.None), r => r.Contains("Away", StringComparison.Ordinal));
    });

    [Fact]
    public void The_topic_has_its_colors_on_the_bar() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Send(":me!m@host JOIN #cats", ":server 332 me #cats :\u0002Cats\u0002 \u000302navy \u000301,08sun\u0003 \u0016back", ":server 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats")?.Topic.Length > 0, "the topic");
        string Row(ColorDepth depth, out Look bar)
        {
            var paint = new Paint(depth, hasLinks: false);
            bar = BarColors.Look(paint, app.App.Preferences, BarPart.Plain);
            var pieces = new LineLayout(app.App.Preferences, paint, Rgb.Black).Topic(app.Conversation("#cats"), bar);
            Assert.All(pieces.Where(p => p.Look is { Front: not null, Back: not null }), p => Assert.True(ReadableColors.Contrast(p.Look.Front!.Value, p.Look.Back!.Value) >= ReadableColors.Enough));
            return paint.Row(pieces, 20);
        }

        var row = Row(ColorDepth.All, out var look);
        Assert.Equal("Cats navy sun back  ", Frame.Bare(row));

        // The rest of the row is as the bar is, whatever the topic ends with.
        Assert.EndsWith(new Paint(ColorDepth.All, hasLinks: false).Code(look) + "  \e[0m", row, StringComparison.Ordinal);
        Assert.Equal("\e[0;1;7mCats\e[0;7m navy sun \e[0mback\e[0;7m  \e[0m", Row(ColorDepth.None, out _));
    });

    [Fact]
    public void Rows_beside_each_other_stay_apart()
    {
        Native.UseUtf8();

        // A mark that isn't seen ends the text from right to left, and what is next goes to its own column.
        Assert.Equal("שלום \u200E \e[7G│b", Frame.Beside([("שלום", 6), ("│", 1), ("b", 5)]).Replace("\e[8G", "", StringComparison.Ordinal));

        // One letter that turns out wider than it should be changes no other row.
        var frame = new Frame();
        Assert.Contains("\e[?7l", frame.Draw(["日本", "a"], []), StringComparison.Ordinal);
        Assert.EndsWith("\e[?7h\e8", frame.Draw(["é", "a"], []), StringComparison.Ordinal);
        Assert.DoesNotContain("\e[?7", frame.Draw(["é", "b"], []), StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_of_colors_shows_them() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.ShownTime = TimePlace.None;
        await Commands.TypedAsync(app.App, app.Network.Server, "/colors");
        var red = app.Network.Server.Lines.First(l => l.PlainText == "4: Red");
        string Row(ColorDepth depth) => Assert.Single(new LineLayout(app.App.Preferences, new Paint(depth, hasLinks: false), Rgb.Black).Rows(red, ServerRules.Default, 40));
        Assert.Contains("\e[0;48;2;255;0;0m    \e[0", Row(ColorDepth.All), StringComparison.Ordinal);
        Assert.Contains("\e[0;101m    \e[0", Row(ColorDepth.Sixteen), StringComparison.Ordinal);
        Assert.Equal("4: Red", Row(ColorDepth.None).Replace("\e[0m", "", StringComparison.Ordinal));
    });
}

/// <summary>The row that is typed in.</summary>
public sealed class InputLineTests
{
    private static readonly Abilities _all = new();
    private static readonly Abilities _few = new() { InsertsLetters = false, RemovesLetters = false, GoesToColumns = false };

    [Fact]
    public void Only_what_changed_is_sent()
    {
        Native.UseUtf8();
        var line = new InputLine();
        Assert.Equal("[#a] ", line.Show("[#a] ", "", 0, 40, _all));
        Assert.Equal("h", line.Show("[#a] ", "h", 1, 40, _all));
        Assert.Equal("i", line.Show("[#a] ", "hi", 2, 40, _all));
        Assert.Equal("", line.Show("[#a] ", "hi", 2, 40, _all));
        Assert.Equal("\b", line.Show("[#a] ", "hi", 1, 40, _all));
        Assert.Equal("\e[1@a", line.Show("[#a] ", "hai", 2, 40, _all));
        Assert.Equal("\b\e[1P", line.Show("[#a] ", "hi", 1, 40, _all));
        Assert.Equal("\e[K", line.Show("[#a] ", "h", 1, 40, _all));
        Assert.Equal("\r\e[K", line.Clear());
        Assert.Equal("", line.Clear());
    }

    [Fact]
    public void Codes_are_letters_in_reverse()
    {
        Native.UseUtf8();
        Assert.Equal("\e[7mB\e[0mx\e[7mBC\e[0m04y", new InputLine().Show("", "\u0002x\u0002\u000304y", 7, 40, _all));
        Assert.Equal("\e[7m^B\e[0mx", new InputLine { HasLongCodes = true }.Show("", "\u0002x", 2, 40, _all));
        Assert.Equal("BCHOMVISUJ", string.Concat("\u0002\u0003\u0004\u000F\u0011\u0016\u001D\u001E\u001F\n".Select(InputLine.NameOf)));
    }

    /// <summary>Whatever is typed and wherever the cursor goes, the row shows it.</summary>
    [Theory]
    [InlineData(true, 60)]
    [InlineData(true, 20)]
    [InlineData(false, 60)]
    [InlineData(false, 20)]
    public void The_row_is_always_right(bool hasAll, int width)
    {
        Native.UseUtf8();
        var random = new Random(7);
        string[] letters = ["a", "b", " ", "é", "日", "語", "\u0002", "👍", "x\u0301", "ß"];
        var line = new InputLine();
        var (row, at) = (new string[width], 0);
        Array.Fill(row, " ");
        var text = new List<string>();
        var caret = 0;
        for (var i = 0; i < 4000; i++)
        {
            switch (random.Next(8))
            {
                case 0 when caret > 0:
                    caret--;
                    break;
                case 1 when caret < text.Count:
                    caret++;
                    break;
                case 2 when caret > 0:
                    text.RemoveAt(--caret);
                    break;
                case 3 when i % 50 == 0:
                    text.Clear();
                    caret = 0;
                    break;
                case 4:
                    caret = random.Next(text.Count + 1);
                    break;
                default:
                    if (text.Count < 60)
                    {
                        text.Insert(caret++, letters[random.Next(letters.Length)]);
                    }

                    break;
            }

            var before = string.Concat(text.Take(caret));
            Apply(row, ref at, line.Show("[#a] ", string.Concat(text), before.Length, width, hasAll ? _all : _few));
            var shown = string.Concat(row).TrimEnd();
            var expected = "[#a] " + string.Concat(text).Replace('\u0002', 'B');
            if (Letters.WidthOf(expected) < width)
            {
                Assert.Equal(expected.TrimEnd(), shown);
                Assert.Equal(Letters.WidthOf("[#a] " + before.Replace('\u0002', 'B')), at);
            }
            else
            {
                // What is on both sides of the cursor is what is there in the text.
                Assert.InRange(at, 1, width - 1);
                var left = string.Concat(row.Take(at)).TrimStart('<').TrimStart();
                var right = string.Concat(row.Skip(at)).TrimEnd().TrimEnd('>').TrimEnd();
                Assert.EndsWith(left, "[#a] " + before.Replace('\u0002', 'B'), StringComparison.Ordinal);
                Assert.StartsWith(right, string.Concat(text.Skip(caret)).Replace('\u0002', 'B'), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>What a terminal does with it. The second cell of a wide letter is empty.</summary>
    private static void Apply(string[] row, ref int at, string code)
    {
        for (var i = 0; i < code.Length;)
        {
            if (code[i] == '\e')
            {
                var end = i + 2;
                while (code[end] is < '@' or > '~')
                {
                    end++;
                }

                var number = int.TryParse(code.AsSpan(i + 2, end - i - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var read) ? read : 1;
                var column = at;
                switch (code[end])
                {
                    case 'C':
                        at += number;
                        break;
                    case 'D':
                        at -= number;
                        break;
                    case 'G':
                        at = number - 1;
                        break;
                    case 'K':
                        Array.Fill(row, " ", at, row.Length - at);
                        break;
                    case '@':
                        Array.Copy(row, column, row, column + number, row.Length - column - number);
                        break;
                    case 'P':
                        Array.Copy(row, column + number, row, column, row.Length - column - number);
                        Array.Fill(row, " ", row.Length - number, number);
                        break;
                    case 'm':
                        break;
                    default:
                        throw new InvalidOperationException("Not in here: " + code[end]);
                }

                i = end + 1;
                continue;
            }

            var letter = StringInfo.GetNextTextElement(code, i);
            i += letter.Length;
            if (letter is "\r" or "\b")
            {
                at = letter == "\r" ? 0 : at - 1;
                continue;
            }

            row[at++] = letter;
            if (Letters.Width(letter) == 2)
            {
                row[at++] = "";
            }
        }
    }
}
