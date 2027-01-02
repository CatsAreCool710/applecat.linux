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

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What the terminal sends for keys, and what a key is called.</summary>
public sealed class TypingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_failed_upload_gives_the_text_back_or_leaves_it_for_Up(bool writing) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        using var web = new MorePagesTests.SlowPlace();
        await using var t = new TestApp(server.Config(), web: web) { Server = server };
        t.App.Preferences.UploadSite = "https://files.example.org/";
        _ = t.Network.ConnectAsync();
        await server.Accept();
        await t.Until(() => t.Network.IsConnected, "connected");
        var ann = t.Network.OpenChat("ann");
        var text = new WrittenText("one\ntwo\nthree\nfour", isPasted: true);
        var line = WrittenText.None;
        var refreshed = false;
        var sending = TerminalApp.SendLongAsync(ann, text.Text, PasteChoice.Upload,
            () => TerminalApp.PutBack(ann, ann, text, line.Text, value => line = value, (_, _) => Assert.Fail("Wrong draft")),
            () => refreshed = true);
        await t.Until(() => web.WasAsked, "the upload");
        if (writing)
        {
            line = new("more");
        }

        web.Answer.SetResult(new(System.Net.HttpStatusCode.BadRequest));
        await sending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(writing, refreshed);
        if (writing)
        {
            Assert.Equal("more", line.Text);
            Assert.Equal(text.Text, t.App.SentFrom(ann)[^1]);
        }
        else
        {
            Assert.Same(text, line);
            Assert.Empty(t.App.SentFrom(ann));
        }
    });

    [Fact]
    public void An_upload_waits_for_its_channel_in_a_shared_buffer() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        using var web = new MorePagesTests.SlowPlace();
        await using var t = new TestApp(server.Config(), web: web) { Server = server };
        t.App.Preferences.UploadSite = "https://files.example.org/";
        _ = t.Network.ConnectAsync();
        await server.Accept();
        await t.Until(() => t.Network.IsConnected, "connected");
        var cats = t.Network.Open("#cats", ConversationKind.Channel);
        var dogs = t.Network.Open("#dogs", ConversationKind.Channel);
        var own = t.App.AddWindow("pets", Levels.None)!;
        Assert.True(t.App.Hold(own, cats));
        Assert.True(t.App.Hold(own, dogs));
        t.App.Current = dogs;
        var message = "hello";
        void Read() => TerminalApp.TakeWaiting(t.App.Current, own, more => message = Writing.Appended(message, more));
        t.App.Uploads.Finished += (where, link) => TerminalApp.AddUpload(where, link, t.App.Current);
        t.App.TextWaiting += where =>
        {
            if (t.App.Current == where)
            {
                Read();
            }
        };
        var sending = TerminalApp.SendLongAsync(dogs, "one\ntwo\nthree\nfour", PasteChoice.Upload, () => false, () => Assert.Fail("Upload failed"));
        await t.Until(() => web.WasAsked, "the upload");
        t.App.Current = cats;
        web.Answer.SetResult(new() { Content = new StringContent("https://files.example.org/text") });
        await sending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Read();
        Assert.Equal("hello", message);
        t.App.Current = dogs;
        Read();
        Read();
        Assert.Equal("hello https://files.example.org/text ", message);
    });

    [Fact]
    public void Text_being_uploaded_from_the_terminal_is_there_after_a_restart() => WritingTests.Reopen(terminal: true);

    private static List<string> Read(bool isOver, params string[] parts)
    {
        var all = new List<string>();
        var input = new Input();
        input.Key += (key, kind) => all.Add($"{kind} {Encoding.UTF8.GetString(key).Replace("\e", "^", StringComparison.Ordinal)}");
        input.Pasted += text => all.Add("Pasted " + text);
        input.Focused += isActive => all.Add(isActive ? "In" : "Out");
        input.Answered += text => all.Add("Answer " + text);
        foreach (var part in parts)
        {
            input.Add(Encoding.Latin1.GetBytes(part));
        }

        if (isOver)
        {
            input.Finish();
        }

        return all;
    }

    // Readline has just one locale and key map per process, and reads its settings only at first.
    private static async Task WithReadline(Action check, string settings = "", string locale = "", [CallerMemberName] string test = "")
    {
        const string Running = "APPLECAT_TEST_READLINE";
        if (Environment.GetEnvironmentVariable(Running) == test)
        {
            Native.UseUtf8();
            Readline.Start("");
            try
            {
                check();
            }
            finally
            {
                Readline.End();
            }

            return;
        }

        Assert.SkipUnless(NativeLibrary.TryLoad("libreadline.so.8", out _), "GNU Readline isn't installed");
        var folder = Directory.CreateTempSubdirectory("applecat-typing-");
        try
        {
            var setup = Path.Combine(folder.FullName, "inputrc");
            File.WriteAllText(setup, settings + "\n");
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            if (Path.GetFileName(start.FileName) == "dotnet")
            {
                start.ArgumentList.Add(typeof(TypingTests).Assembly.Location);
            }

            start.ArgumentList.Add("-method");
            start.ArgumentList.Add($"{typeof(TypingTests).FullName}.{test}");
            start.ArgumentList.Add("-noColor");
            start.Environment[Running] = test;
            start.Environment["TERM"] = "xterm";
            start.Environment["HOME"] = folder.FullName;
            start.Environment["INPUTRC"] = setup;
            foreach (var name in new[] { "LANG", "LC_CTYPE", "LC_ALL" })
            {
                start.Environment.Remove(name);
            }

            start.Environment[locale.Length > 0 ? locale : "LC_ALL"] = locale.Length > 0 ? "C" : "C.UTF-8";
            using var process = Process.Start(start)!;
            process.StandardInput.Close();
            var shown = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }

            Assert.True(process.ExitCode == 0, (await errors + await shown).Replace("\e", "^", StringComparison.Ordinal));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public Task Letters_are_not_shortcuts_in_the_C_locale() => WithReadline(CheckLetters, locale: "LANG");

    [Fact]
    public Task The_C_locale_for_letters_does_not_change_what_is_typed() => WithReadline(CheckLetters, locale: "LC_CTYPE");

    [Fact]
    public Task Readline_always_gets_utf8_even_with_different_settings() =>
        WithReadline(CheckLetters, "set convert-meta on\nset input-meta off\nset output-meta off", "LC_ALL");

    private static void CheckLetters()
    {
        var pressed = 0;
        Readline.Bind("\e1", () => pressed++);
        Readline.Bind("\e2", () => pressed++);
        const string Text = "su però domani ñ é";
        for (var line = 0; line < 2; line++)
        {
            foreach (var letter in Text)
            {
                Readline.Take(Encoding.UTF8.GetBytes(letter.ToString()));
            }

            Assert.Equal(0, pressed);
            Assert.Equal(Text, Readline.Text);
            Readline.Take("\r"u8);
        }
    }

    [Fact]
    public Task Escape_ends_a_history_search() => WithReadline(() =>
    {
        Assert.False(Readline.UsesEscape);
        Readline.Take("\u0012"u8);
        Assert.True(Readline.UsesEscape);
        Readline.Take("\e"u8);
        Assert.False(Readline.UsesEscape);
    });

    [Fact]
    public Task What_is_put_in_the_line_ends_a_search() => WithReadline(() => CheckSearch(isVi: false));

    [Fact]
    public Task What_is_put_in_the_line_ends_a_search_in_vi() => WithReadline(() => CheckSearch(isVi: true), "set editing-mode vi");

    private static void CheckSearch(bool isVi)
    {
        Readline.SetHistory(["hello old message"]);
        Readline.Put("mine");
        void Search()
        {
            Readline.Take(isVi ? "\e"u8 : "\u0012"u8);
            Readline.Take(isVi ? "/"u8 : "h"u8);
            Readline.Take("e"u8);
            Assert.True(Readline.IsSearching);
        }

        Search();
        Assert.True(Readline.EndSearch());
        Assert.False(Readline.EndSearch());
        Assert.Equal("mine", Readline.Text);

        Search();
        Readline.Put("");
        Assert.False(Readline.IsSearching);
        Readline.Take(isVi ? "il"u8 : "l"u8);
        Assert.Equal("l", Readline.Text);
    }

    private const string F12IsEnter = "\"\\e[24~\": accept-line";

    [Fact]
    public Task No_key_throws_a_message_away() => WithReadline(() => CheckEnd(isVi: false), F12IsEnter);

    [Fact]
    public Task No_key_throws_a_message_away_in_vi() => WithReadline(() => CheckEnd(isVi: true), "set editing-mode vi\n" + F12IsEnter);

    private static void CheckEnd(bool isVi)
    {
        // These mean something only in a shell. Alt+# and Ctrl+D end the line there, and so does Ctrl+O.
        var sent = new List<string>();
        Readline.Bind("\r", () =>
        {
            sent.Add(Readline.Text);
            Readline.Put("");
        });
        Readline.Put("my long message");
        string[] keys = isVi ? ["\u0004", "\e", "#", "\u0004", "a"] : ["\u000f", "\e#"];
        foreach (var key in keys)
        {
            Readline.Take(Encoding.UTF8.GetBytes(key));
        }

        Assert.Equal("my long message", Readline.Text);
        Assert.Empty(sent);

        // One that the user gave this is another Enter.
        Readline.Take("\e[24~"u8);
        Assert.Equal(["my long message"], sent);
        Assert.Equal("", Readline.Text);
    }

    [Fact]
    public Task Escape_is_a_key_in_vi() => WithReadline(() => Assert.True(Readline.UsesEscape), "set editing-mode vi");

    [Fact]
    public Task An_arrow_given_another_use_still_does_that() => WithReadline(() =>
    {
        Readline.Put("xy", 0);
        Readline.Take("\e[D"u8);
        Assert.Equal(1, Readline.Caret);
    }, "\"\\e[D\": forward-char");

    [Fact]
    public Task One_key_moves_or_deletes_a_whole_letter() => WithReadline(CheckEditing);

    [Fact]
    public Task One_key_moves_or_deletes_a_whole_letter_in_vi() => WithReadline(CheckEditing, "set editing-mode vi");

    private static void CheckEditing()
    {
        foreach (var letter in new[] { "👍🏽", "👩‍👩‍👧", "🇵🇹", "e\u0301" })
        {
            Readline.Put(letter + "x");
            Readline.Take("\e[D"u8);
            Readline.Take("\e[D"u8);
            Assert.Equal(0, Readline.Caret);
            Readline.Take("\e[C"u8);
            Assert.Equal(letter.Length, Readline.Caret);
            Readline.Take("\u007f"u8);
            Assert.Equal("x", Readline.Text);
            Readline.Put(letter + "x", 0);
            Readline.Take("\e[3~"u8);
            Assert.Equal("x", Readline.Text);
        }
    }

    [Fact]
    public void Letters_and_keys_are_told_apart() =>
        Assert.Equal(["Typing a", "Enter  ", "Enter \r", "Other ^[A", "Other ^[1;3C", "Other ^OP", "Other ^OP", "Other ^a", "Other \u007f"], Read(false, "a \r\e[A\e[1;3C\eOP\e[[A\ea\u007f"));

    /// <summary>Older terminals, tmux, GNU Screen and consoles have forms of their own for the same keys.</summary>
    [Theory]
    [InlineData("^[1;5C", "\eOc", "\e[5C", "\eO5C", "\eO1;5C", "\e[1;5C")]
    [InlineData("^[1;2D", "\e[d", "\e[2D", "\e[1;2D")]
    [InlineData("^[1;3A", "\e\e[A", "\e\eOA", "\e[3A")]
    [InlineData("^[1;7B", "\e\eOb")]
    [InlineData("^[H", "\e[1~", "\e[7~", "\e[H")]
    [InlineData("^[F", "\e[4~", "\e[8~", "\e[F")]
    [InlineData("^[H", "\eOH")]
    [InlineData("^[1;5H", "\e[7^", "\e[1;5~", "\e[1;5H")]
    [InlineData("^[5;5~", "\e[5^", "\e[5;5~")]
    [InlineData("^[5;2~", "\e[5$")]
    [InlineData("^[5;6~", "\e[5@")]
    [InlineData("^[1;2P", "\e[25~", "\e[1;2P", "\eO2P", "\e[11;2~")]
    [InlineData("^[15;2~", "\e[31~", "\e[15;2~")]
    [InlineData("^OQ", "\e[[B", "\e[12~", "\eOQ")]
    [InlineData("^[15~", "\e[[E", "\e[15~")]
    [InlineData("^[24~", "\e[24~")]
    [InlineData("5", "\eOu")]
    [InlineData("\r", "\eOM", "\e[13u")]
    [InlineData("^\r", "\e[13;2u", "\e[27;2;13~", "\e\r")]
    [InlineData("\u0001", "\e[97;5u", "\u0001")]
    [InlineData("^a", "\e[97;3u", "\ea")]
    [InlineData("^[Z", "\e[9;2u", "\e[Z")]
    [InlineData("^[<0;1;2M", "\e[<0;1;2M", "\e[M0;1;2M")]
    [InlineData("^[<32;100;20m", "\e[<32;100;20m", "\e[M32;100;20m")]
    public void Every_form_of_a_key_is_the_same_key(string expected, params string[] sent)
    {
        foreach (var one in sent)
        {
            var keys = Read(false, one);
            Assert.Equal(expected, Assert.Single(keys).Split(' ', 2)[1]);
        }
    }

    [Fact]
    public void A_key_can_come_in_parts()
    {
        Assert.Equal(["Other ^[1;3A"], Read(false, "\e", "[1;", "3A"));
        Assert.Equal(["Typing é"], Read(false, "\u00c3", "\u00a9"));
        Assert.Equal(["Other ^[<0;75;10M", "Typing x"], Read(false, "\e[M0;7", "5;10Mx"));
    }

    [Theory]
    [InlineData("\e[1;3A")]
    [InlineData("\e[3~")]
    [InlineData("\e[<0;75;10M")]
    [InlineData("\e[M0;75;10M")]
    [InlineData("\e[?2004;1$y")]
    [InlineData("\e]11;rgb:1e1e/2020/ffff\a")]
    [InlineData("\eOP")]
    [InlineData("\e[200~one\rtwo\rthree\e[201~")]
    public void A_delay_in_a_key_or_a_paste_never_types_the_last_letters(string text)
    {
        for (var cut = 1; cut < text.Length; cut++)
        {
            var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
            var input = new Input { Clock = clock, Asking = () => false, UsesEscape = () => false };
            var got = new List<string>();
            input.Key += (key, kind) => got.Add($"{kind} {Encoding.UTF8.GetString(key).Replace("\e", "^", StringComparison.Ordinal)}");
            input.Answered += answer => got.Add("Answer " + answer);
            input.Pasted += pasted => got.Add("Pasted " + pasted);
            input.Add(Encoding.UTF8.GetBytes(text[..cut]));
            clock.Advance(TimeSpan.FromMilliseconds(200));
            input.Finish();
            input.Add(Encoding.UTF8.GetBytes(text[cut..]));
            Assert.Equal(Read(false, text), got);
            Assert.False(input.IsWaiting);
        }
    }

    [Theory]
    [InlineData(false, false, 2000, "a", "a")]
    [InlineData(false, false, 2000, "\r", "\r")]
    [InlineData(false, false, 300, "a", "\ea")]
    [InlineData(true, false, 100, "[A", "\e[A")]
    [InlineData(true, false, 300, "", "\e")]
    [InlineData(false, true, 50, "", "\e")]
    public void Escape_waits_for_a_letter_only_for_a_while(bool question, bool editing, int milliseconds, string next, string expected)
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var input = new Input { Clock = clock, Asking = () => question, UsesEscape = () => editing };
        var keys = new List<string>();
        input.Key += (key, _) => keys.Add(Encoding.UTF8.GetString(key));
        input.Add("\e"u8);
        clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        input.Finish();
        input.Add(Encoding.UTF8.GetBytes(next));
        Assert.Equal([expected], keys);
    }

    [Theory]
    [InlineData("\e[")]
    [InlineData("\e[20")]
    [InlineData("\eO")]
    public void A_key_without_its_end_is_forgotten(string prefix)
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var input = new Input { Clock = clock, Asking = () => true, UsesEscape = () => false };
        var keys = new List<string>();
        input.Key += (key, _) => keys.Add(Encoding.UTF8.GetString(key));
        input.Add(Encoding.UTF8.GetBytes(prefix));
        clock.Advance(TimeSpan.FromSeconds(2));
        input.Finish();
        input.Add("x"u8);
        Assert.Equal(["x"], keys);
    }

    [Fact]
    public void Escape_does_not_go_from_a_closed_question_to_the_message()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var question = true;
        var input = new Input { Clock = clock, Asking = () => question, UsesEscape = () => false };
        var keys = new List<string>();
        input.Key += (key, _) => keys.Add(Encoding.UTF8.GetString(key));
        input.Add("\e"u8);
        question = false;
        clock.Advance(TimeSpan.FromMilliseconds(300));
        input.Finish();
        input.Add("a"u8);
        Assert.Equal(["a"], keys);
    }

    [Fact]
    public void An_arrow_ends_a_stalled_paste()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var input = new Input { Clock = clock };
        var got = new List<string>();
        input.Pasted += text => got.Add(text);
        input.Key += (key, _) => got.Add(Encoding.UTF8.GetString(key));
        input.Add("\e[200~one\rtwo"u8);
        clock.Advance(TimeSpan.FromSeconds(2));
        input.Add("\e[A"u8);
        Assert.Equal(["one\ntwo", "\e[A"], got);
    }

    [Fact]
    public void Only_the_mark_of_a_paste_can_also_be_ended()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var input = new Input { Clock = clock };
        var parts = new List<string>();
        input.Pasted += text => parts.Add(text);
        input.Add("\e[200~"u8);
        input.Finish();
        Assert.True(input.IsWaiting);
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.True(input.EndPaste());
        Assert.Equal([""], parts);
        Assert.False(input.IsWaiting);
    }

    [Fact]
    public void Escape_by_itself_waits_until_nothing_more_comes()
    {
        Assert.Empty(Read(false, "\e"));
        Assert.Equal(["Other ^"], Read(true, "\e"));
    }

    [Fact]
    public void Pasted_text_keeps_its_lines_and_runs_nothing() =>
        Assert.Equal(["Pasted /quit\none\ntwo\e[A", "Typing x"], Read(false, "\e[200~/quit\rone\r\n", "two\e[A\e[20", "1~x"));

    [Fact]
    public void Several_lines_at_once_were_pasted_also_when_the_terminal_doesnt_say_so()
    {
        Assert.Equal(["Pasted one\ntwo\n"], Read(false, "one\rtwo\r"));
        Assert.Equal(["Pasted one\ncaf", "Pasted é", "Pasted  three\n"], Read(false, "one\ncaf\u00c3", "\u00a9", " three\r"));
        Assert.Equal(["Typing o", "Typing k", "Enter \r"], Read(false, "ok\r"));
        Assert.Equal(["Enter \r", "Enter \r"], Read(false, "\r\r"));
        Assert.Equal(["Other \u0015", "Typing a", "Enter \r", "Typing b"], Read(false, "\u0015a\rb"));

        // One that says what is pasted says so each time, and then these were typed on a slow line.
        Assert.Equal(["Pasted x", "Typing a", "Enter \r", "Typing b"], Read(false, "\e[200~x\e[201~", "a\rb"));

        // It can also say so when it is asked. 0 is for one that doesn't know what that is.
        Assert.Equal(["Typing a", "Enter \r", "Typing b"], Read(false, "\e[?2004;1$y", "a\rb"));
        Assert.Equal(["Pasted a\nb"], Read(false, "\e[?2004;0$y", "a\rb"));
        Assert.Equal(["Typing x", "Typing y"], Read(false, "x\e[?2004;2$", "yy"));
    }

    [Fact]
    public void A_paste_without_an_end_can_be_ended()
    {
        var all = new List<string>();
        var input = new Input { Stalled = TimeSpan.Zero };
        input.Key += (key, _) => all.Add(Encoding.UTF8.GetString(key));
        input.Pasted += text => all.Add("Pasted " + text);
        Assert.False(input.EndPaste());
        input.Add("\e[200~one\rtwo"u8);
        input.Add("x"u8);
        Assert.Empty(all);
        Assert.True(input.EndPaste());
        input.Add("y"u8);
        Assert.False(input.EndPaste());
        Assert.Equal(["Pasted one\ntwox", "y"], all);

        // It may still be coming in.
        var other = new Input();
        other.Add("\e[200~one"u8);
        Assert.False(other.EndPaste());
    }

    [Fact]
    public void A_letter_is_not_enough_for_what_is_risky()
    {
        Assert.True(Questions.Agrees("y", isRisky: false));
        Assert.Null(Questions.Agrees("Y", isRisky: true));
        Assert.True(Questions.Agrees("Yes", isRisky: true));
        Assert.All(["", "n", "no", "yess", "yes please"], text => Assert.False(Questions.Agrees(text, isRisky: true)));
    }

    [Fact]
    public void The_terminal_answers_and_tells_of_focus() =>
        Assert.Equal(["In", "Out", "Answer 11;rgb:1e1e/2020/ffff", "Answer 11;rgb:0/0/0"], Read(false, "\e[I\e[O\e]11;rgb:1e1e/2020/ffff\e\\\e]11;rgb:0/0/0\a"));

    [Theory]
    [InlineData("alt+a", "Alt+A", "\ea")]
    [InlineData("Alt+Shift+a", "Alt+Shift+A", "\eA")]
    [InlineData("ctrl+t", "Ctrl+T", "\u0014")]
    [InlineData("Alt+Right", "Alt+Right", "\e[1;3C")]
    [InlineData("Ctrl+Shift+PageUp", "Ctrl+Shift+Page up", "\e[5;6~")]
    [InlineData("F1", "F1", "\eOP")]
    [InlineData("F12", "F12", "\e[24~")]
    [InlineData("Shift+Tab", "Shift+Tab", "\e[Z")]
    [InlineData("Alt+1", "Alt+1", "\e1")]
    public void Keys_are_read_as_people_write_them(string text, string name, string sequence)
    {
        var key = TerminalKey.Parse(text);
        Assert.NotNull(key);
        Assert.Equal(name, key.Name);
        Assert.Contains(sequence, key.Sequences);
        Assert.Equal(name, TerminalKey.Parse(key.Name)?.Name);
    }

    [Theory]
    [InlineData("Ctrl+Shift+A")]
    [InlineData("Ctrl+Tab")]
    [InlineData("Ctrl+,")]
    [InlineData("a")]
    [InlineData("Win+A")]
    [InlineData("")]
    public void What_a_terminal_cant_send_is_no_key(string text) => Assert.Null(TerminalKey.Parse(text));

    [Fact]
    public void Shift_tab_always_completes_the_previous_match()
    {
        var tab = TerminalKey.Parse("Shift+Tab");
        Assert.NotNull(tab);
        Assert.True(tab.IsReserved);
        Assert.Null(TerminalKey.ParseAll("Shift+Tab, C"));
    }

    [Fact]
    public void A_shortcut_can_be_two_keys()
    {
        var key = TerminalKey.ParseAll("Alt+G, W");
        Assert.Equal("Alt+G, W", key?.Name);
        Assert.Contains("\egw", key!.Sequences);
        Assert.Equal(key.Name, TerminalKey.ParseAll(key.Name)?.Name);
        Assert.Equal("F9", TerminalKey.ParseAll("F9")?.Name);
        Assert.Null(TerminalKey.ParseAll("Alt+G, Alt+G, W"));
    }

    [Fact]
    public void The_list_of_shortcuts_has_only_the_keys_that_work()
    {
        static WorkingKeys Bound(string next, string also, string first)
        {
            var keys = new WorkingKeys();
            keys.Add(TerminalKey.Parse(next), "next", "Next buffer");
            keys.Add(TerminalKey.Parse(also), "next", "Next buffer");
            keys.Add(TerminalKey.Parse(first), "conversation_1", "Buffer 1");
            foreach (var i in Enumerable.Range(2, 9))
            {
                keys.Add(TerminalKey.Parse($"Alt+{i % 10}"), $"conversation_{i}", $"Buffer {i}");
            }

            return keys;
        }

        var keys = Bound("Alt+Right", "Ctrl+N", "Alt+1");
        Assert.Equal(["Alt+1 to Alt+0: The first ten buffers. The first is the status buffer", "Alt+Right or Ctrl+N: Next buffer"], keys.Lines());

        // A command got one of them, and another a number.
        keys.Add(TerminalKey.Parse("Ctrl+N"), "", "/away Lunch");
        keys.Add(TerminalKey.Parse("Alt+2"), "", "/lag");
        keys.Add(TerminalKey.Parse("Shift+Tab"), "status", "Status");
        keys.Take("\t", "\e[Z");
        var lines = keys.Lines().ToList();
        Assert.Equal(["Alt+1: Buffer 1, which is the status buffer", "Alt+3: Buffer 3"], lines[..2]);
        Assert.DoesNotContain(lines, l => l.Contains("Window 2", StringComparison.Ordinal) || l.Contains("Status", StringComparison.Ordinal));
        Assert.Equal(["Alt+Right: Next buffer", "Ctrl+N: /away Lunch", "Alt+2: /lag"], lines[^3..]);

        // An old form of a key that something else has doesn't take away the others.
        Assert.Contains("F9: Buffer 1, which is the status buffer", Bound("Alt+Right", "Ctrl+N", "F9").Lines());
    }

    [Fact]
    public void Every_key_is_one_key_to_the_input()
    {
        foreach (var name in new[] { "Alt+A", "Alt+Up", "Ctrl+Left", "F1", "F3", "F5", "F12", "Alt+Enter", "Shift+Tab", "Delete", "Alt+Home", "Alt+0" })
        {
            foreach (var sequence in TerminalKey.Parse(name)!.Sequences)
            {
                Assert.Equal(sequence.Length, Input.LengthOf(Encoding.UTF8.GetBytes(sequence)));
            }
        }
    }
}
