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
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Desktop;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>Real rows and windows, in a test process with its own display that nobody sees.</summary>
public sealed class WidgetTests(ITestOutputHelper output)
{
    private const string Worker = "APPLECAT_TEST_WIDGETS";

    [Fact]
    public void An_answer_stays_for_at_least_ten_seconds_and_until_typing()
    {
        var answer = new MainWindow.AnswerCaption();
        answer.Show(100);
        Assert.False(answer.MayHide(60000));
        answer.Typed();
        Assert.True(answer.MayHide(60000));
        answer.Show(61000);
        Assert.False(answer.MayHide(81000));
        answer.Show(83000);
        answer.Typed();
        Assert.False(answer.MayHide(92999));
        Assert.True(answer.MayHide(93000));
        answer.Hide();
        Assert.False(answer.MayHide(97000));
        answer.Show(100000, seconds: 60);
        Assert.False(answer.MayHide(159999));
        Assert.True(answer.MayHide(160000));
    }

    [Fact]
    public async Task Rows_menus_and_windows_can_go_away()
    {
        if (Environment.GetEnvironmentVariable(Worker) is "yes")
        {
            Assert.Equal("broadway", Environment.GetEnvironmentVariable("GDK_BACKEND"));
            Assert.Null(Environment.GetEnvironmentVariable("DISPLAY"));
            Assert.Null(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
            OneThread.Run(MeasureAsync);
            return;
        }

        var program = new[] { "/usr/bin/gtk4-broadwayd", "/usr/sbin/gtk4-broadwayd" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(program is null, "GTK's off-screen display isn't installed");
        var folder = Directory.CreateTempSubdirectory("applecat-widgets-");
        try
        {
            ProcessStartInfo Start(string path)
            {
                var start = new ProcessStartInfo(path) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                start.Environment.Remove("DISPLAY");
                start.Environment.Remove("WAYLAND_DISPLAY");
                foreach (var name in new[] { "HOME", "XDG_RUNTIME_DIR", "XDG_CACHE_HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME" })
                {
                    start.Environment[name] = folder.FullName;
                }

                start.Environment["GDK_BACKEND"] = "broadway";
                start.Environment["GSK_RENDERER"] = "broadway";
                start.Environment["GTK_A11Y"] = "test";
                start.Environment["GSETTINGS_BACKEND"] = "memory";
                start.Environment["DBUS_SESSION_BUS_ADDRESS"] = "unix:path=/nonexistent";
                start.Environment["PULSE_SERVER"] = "unix:/nonexistent";
                start.Environment["PIPEWIRE_REMOTE"] = "/nonexistent";
                return start;
            }

            var socket = Path.Combine(folder.FullName, "display");
            var name = $":{Environment.ProcessId}";
            var display = Start(program!);
            display.ArgumentList.Add("--unixsocket=" + socket);
            display.ArgumentList.Add(name);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(120));
            using var server = Process.Start(display)!;
            try
            {
                while (!File.Exists(socket))
                {
                    Assert.False(server.HasExited, "The off-screen display didn't start");
                    await Task.Delay(20, limit.Token);
                }

                var start = Start(Environment.ProcessPath!);
                if (Path.GetFileName(start.FileName) == "dotnet")
                {
                    start.ArgumentList.Add(typeof(WidgetTests).Assembly.Location);
                }

                start.ArgumentList.Add("-method");
                start.ArgumentList.Add($"{typeof(WidgetTests).FullName}.{nameof(Rows_menus_and_windows_can_go_away)}");
                start.ArgumentList.Add("-noColor");
                start.ArgumentList.Add("-maxThreads");
                start.ArgumentList.Add("1");
                start.Environment["BROADWAY_DISPLAY"] = name;
                start.Environment[Worker] = "yes";
                using var test = Process.Start(start)!;
                try
                {
                    var read = test.StandardOutput.ReadToEndAsync(limit.Token);
                    var errors = test.StandardError.ReadToEndAsync(limit.Token);
                    await test.WaitForExitAsync(limit.Token);
                    var result = await read + await errors;
                    output.WriteLine(result);
                    Assert.True(test.ExitCode == 0, result);
                }
                finally
                {
                    Stop(test);
                }
            }
            finally
            {
                Stop(server);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
            Assert.False(Directory.Exists(folder.FullName));
        }
    }

    private static void Stop(Process child)
    {
        if (!child.HasExited)
        {
            child.Kill();
            Assert.True(child.WaitForExit(5000));
        }
    }

    private static async Task MeasureAsync()
    {
        Gtk.Module.Initialize();
        var errors = new List<Exception>();
        GLib.UnhandledException.SetHandler(errors.Add);
        Assert.True(Gtk.Functions.InitCheck(), "GTK couldn't open the private display");
        var loop = GLib.MainContext.Default();
        Assert.True(loop.Acquire());
        try
        {
            // What the Insert key turns on goes off again at once.
            var view = Gtk.TextView.New();
            view.NeverOverwrite();
            view.Overwrite = true;
            Assert.False(view.Overwrite);
            foreach (var entry in new Gtk.Editable[] { Gtk.Entry.New(), Gtk.PasswordEntry.New() })
            {
                var inside = Assert.IsType<Gtk.Text>(entry.GetDelegate());
                entry.NeverOverwrite();
                inside.OverwriteMode = true;
                Assert.False(inside.OverwriteMode);
            }

            await using var test = new TestApp();
            var owner = Gtk.Window.New();
            new Theme(owner.GetDisplay()).Use(test.App.Preferences);
            owner.SetDefaultSize(640, 480);
            var box = Gtk.Box.New(Gtk.Orientation.Vertical, 0);
            owner.SetChild(box);
            owner.Present();
            Settle(loop);

            var look = new MessageLook(test.App.Preferences, WindowColors.Of(test.App.Preferences, false), _ => null, (_, _) => false);
            var list = new MessageList(() => look);
            await CheckTypingAsync(test);
            CheckTrash();
            CheckArrow(test);
            CheckTopic();
            CheckSuggestions(test, box, loop);
            CheckButtons(look);
            CheckReadings(test);
            CheckNarrow(owner, loop);
            CheckAnswer(owner, loop);
            CheckEmptyList(box, loop);
            CheckWhyEmpty(box, loop);
            CheckOffButtons(box, loop);
            CheckTurnedOff(box, loop);
            CheckDialogButtons(owner, loop);
            CheckPicture(owner, loop);
            CheckWayThroughSettings(test, owner, loop);
            var above = CloseWhileReading(test, list);
            Settle(loop);
            var rows = ChangeBuffers(test, loop, box, look);
            var menu = CloseMenu(box, loop);
            var text = Read(owner, loop);
            var settings = Settings(test, owner, loop);
            Settle(loop);
            owner.SetChild(null);
            owner.Destroy();
            Settle(loop);

            Assert.Empty(errors);
            var made = rows.Count;
            var kept = rows.Count(r => r.IsAlive);
            var dialogs = settings.Count(r => r.IsAlive);
            var result = $"Made {made} rows, kept {kept}, settings kept {dialogs}, menu {menu.IsAlive}, text {text.IsAlive}, closed buffer {above.IsAlive}";
            Console.WriteLine(result);
            Assert.True(made <= 40 && kept == 0 && settings.Count == 21 && dialogs == 0 && !menu.IsAlive && !text.IsAlive && !above.IsAlive, result);
            GC.KeepAlive(list);
        }
        finally
        {
            loop.Release();
        }
    }

    private static void CheckArrow(TestApp test)
    {
        var tree = new ConversationTree();
        test.Network.OpenChat("jan");
        var row = new ConversationRow(tree, _ => { });
        var preferences = test.App.Preferences;
        var normal = preferences.HasLargeTargets;
        try
        {
            foreach (var large in new[] { false, true })
            {
                preferences.HasLargeTargets = large;
                row.Show(test.Network.Server);
                var arrow = row.Widget.GetFirstChild()!;
                var size = large ? 44 : 24;
                Assert.True(arrow.WidthRequest >= size && arrow.HeightRequest >= size,
                    $"Arrow is {arrow.WidthRequest} by {arrow.HeightRequest} instead of {size}");
            }
        }
        finally
        {
            preferences.HasLargeTargets = normal;
            row.End();
        }
    }

    private static void CheckTopic()
    {
        var buffer = Gtk.TextView.New().GetBuffer();
        MainWindow.PutTopic(buffer, "news");
        buffer.GetEndIter(out var end);
        buffer.PlaceCursor(end);
        MainWindow.PutTopic(buffer, "news");
        Assert.Equal(4, buffer.CursorPosition);
        MainWindow.PutTopic(buffer, "other");
        Assert.Equal(0, buffer.CursorPosition);
    }

    private static void CheckSuggestions(TestApp test, Gtk.Box box, GLib.MainContext loop)
    {
        var view = Gtk.TextView.New();
        var around = Widgets.Scrolled(view);
        box.Append(around);
        Settle(loop);
        var suggestions = new SuggestionList(around, view, new Suggestions(test.App), _ => { });
        suggestions.Show(new(["ann", "ana", "annie"], 1, ""));
        Settle(loop);
        var list = Inside(around).OfType<Gtk.ListBox>().Single();
        var row = list.GetSelectedRow()!;
        Assert.Equal(Gtk.AccessibleRole.List, list.AccessibleRole);
        Assert.Equal(1, row.GetIndex());
        Assert.Equal(Gtk.AccessibleRole.ListItem, row.AccessibleRole);
        Assert.True(Gtk.Functions.TestAccessibleHasState(row, Gtk.AccessibleState.Selected));
        Assert.True(Gtk.Functions.TestAccessibleHasRelation(view, Gtk.AccessibleRelation.ActiveDescendant));
        suggestions.Show(null);
        Assert.False(Gtk.Functions.TestAccessibleHasRelation(view, Gtk.AccessibleRelation.ActiveDescendant));
        box.Remove(around);
        Widgets.TakeApart(around);
    }

    private static void CheckButtons(MessageLook look)
    {
        var direction = Gtk.Widget.GetDefaultDirection();
        try
        {
            Gtk.Widget.SetDefaultDirection(Gtk.TextDirection.Rtl);
            var messages = new MessageList(() => look);
            using var pane = new MessagePane(messages, () => throw new InvalidOperationException(), () => look, _ => { });
            pane.Make([MessageButton.Reply, MessageButton.React, MessageButton.Copy], 32, Rgb.Black);
            var inside = Inside(pane.Widget).ToList();
            var buttons = inside.Single(w => w.HasCssClass("message-buttons"));
            Assert.Equal(Gtk.TextDirection.Ltr, buttons.GetDirection());
            Assert.Equal(Gtk.TextDirection.Ltr, buttons.GetParent()!.GetDirection());
            Assert.Equal(Gtk.TextDirection.Rtl, messages.Rows.View.GetDirection());
            var actions = Inside(buttons).OfType<Gtk.Button>().ToArray();
            Assert.Equal(3, actions.Length);
            Assert.All(actions, b =>
            {
                Assert.False(b.Focusable);
                Assert.True(Gtk.Functions.TestAccessibleHasProperty(b, Gtk.AccessibleProperty.Label));
            });
            Assert.Contains(inside.OfType<Gtk.DrawingArea>(),
                a => Gtk.Functions.TestAccessibleHasProperty(a, Gtk.AccessibleProperty.Description));
            Widgets.TakeApart(pane.Widget);
        }
        finally
        {
            Gtk.Widget.SetDefaultDirection(direction);
        }
    }

    private static void CheckReadings(TestApp test)
    {
        var window = new TestWindow(test.App);
        using var actions = new ChatActions(test.App, window);
        var line = new ChatLine(test.App.Wording)
        {
            Kind = LineKind.Message,
            Sender = "ann",
            Time = test.App.Clock.GetUtcNow(),
            Text = "\U0001F408 \u0002tea\u0002 at \u001efive\u001e \u000304six\u000f",
        };
        actions.View(line);
        var form = Assert.Single(Assert.Single(Assert.Single(window.Opened).All).Tabs);
        var view = new FormView(form, () => { }, task => task);
        try
        {
            var buffer = Assert.Single(Inside(view.Widget).OfType<Gtk.TextView>()).GetBuffer();
            var tags = new List<Gtk.TextTag>();
            buffer.GetTagTable().Foreach(tags.Add);
            bool Marked(int start, Func<Gtk.TextTag, bool> has)
            {
                buffer.GetIterAtOffset(out var at, start);
                return tags.Any(t => has(t) && at.HasTag(t));
            }

            Assert.True(Marked(2, t => t.WeightSet));
            Assert.False(Marked(5, t => t.WeightSet));
            Assert.True(Marked(9, t => t.Strikethrough));
            Assert.True(Marked(14, t => t.ForegroundSet && t.BackgroundSet));
        }
        finally
        {
            Widgets.TakeApart(view.Widget);
        }
    }

    private static void CheckNarrow(Gtk.Window owner, GLib.MainContext loop)
    {
        var dialog = new DialogWindow(owner, _ => { }, _ =>
        {
            var pages = new Pages("Buttons");
            var form = new Form();
            form.Text("_A fairly long explanation that has to fit beside the categories", "", _ => { });
            form.Buttons([.. Enumerable.Range(1, 6).Select(i => new ButtonAction($"Choose this very long example {i}", () => { }))]);
            pages.Add("First", form);
            pages.Add("Second", new Form());
            pages.Extras.AddRange([.. Enumerable.Range(1, 4).Select(i => new ButtonAction($"More actions like {i}", () => { }))]);
            return pages;
        }, isModal: false);
        dialog.Window.SetDefaultSize(390, 520);
        _ = dialog.ShowAsync();
        Settle(loop);
        try
        {
            var inside = Inside(dialog.Window).ToList();
            var pick = Assert.Single(inside.OfType<Gtk.DropDown>());
            Assert.True(pick.Visible);
            var stack = Assert.Single(inside.OfType<Gtk.Stack>(), s => s.GetVisibleChildName() == "0");
            pick.Selected = 1;
            Assert.Equal("1", stack.GetVisibleChildName());
            pick.Selected = 0;
            Assert.Equal("0", stack.GetVisibleChildName());
            dialog.Window.Measure(Gtk.Orientation.Horizontal, -1, out var min, out _, out _, out _);
            Assert.InRange(min, 1, 390);
            var rows = inside.OfType<Gtk.FlowBox>().ToList();
            Assert.Equal(2, rows.Count);
            foreach (var row in rows)
            {
                var buttons = Inside(row).OfType<Gtk.Button>().ToList();
                Assert.Equal(6, buttons.Count);
                Assert.All(buttons, b => Assert.False(b.GetParent()!.Focusable));
                Assert.All(buttons, b => Assert.True(b.Focusable));
                row.Measure(Gtk.Orientation.Vertical, 360, out _, out var height, out _, out _);
                Assert.True(height > buttons[0].GetHeight());
            }
        }
        finally
        {
            dialog.Window.Close();
        }
    }

    private static void CheckAnswer(Gtk.Window owner, GLib.MainContext loop)
    {
        var words = new List<string>();
        IDialogs? answers = null;
        var dialog = new DialogWindow(owner, words.Add, dialogs =>
        {
            answers = dialogs;
            return Pages.Reading("Editor", form => form.Reading("_Script"));
        }, isModal: false);
        _ = dialog.ShowAsync();
        Settle(loop);
        try
        {
            answers!.Say("Nothing selected");
            answers.Say("Nothing to change");
            Assert.Equal(["Nothing selected", "Nothing to change"], words);
            var answer = Assert.Single(Inside(dialog.Window).OfType<Gtk.Label>(), l => l.GetText() == "Nothing to change");
            Assert.True(answer.Wrap);
            Assert.True(answer.IsVisible());
            var reached = Reached(dialog.Window, dialog.Window, 6, loop);
            Assert.Contains(answer, reached);
            Assert.DoesNotContain(reached, w => w is Gtk.ScrolledWindow);
        }
        finally
        {
            dialog.Window.Close();
        }
    }

    /// <summary>What it scrolls in has no name for a screen reader, so that never has the keyboard.</summary>
    private static void CheckEmptyList(Gtk.Box box, GLib.MainContext loop)
    {
        RowsView<string> Make(string name) => new(name, s => s, () => new TextRow<string>(s => s));
        var (empty, full) = (Make("Empty"), Make("Full"));
        full.Fill(["one", "two"]);
        var (before, after) = (Gtk.Button.NewWithLabel("Before"), Gtk.Button.NewWithLabel("After"));
        var all = Widgets.Column(0, before, empty.Widget, full.Widget, after);
        box.Append(all);
        Settle(loop);
        var window = (Gtk.Window)box.GetRoot()!;
        before.GrabFocus();
        var there = Reached(window, all, 3, loop);
        Assert.Equal(3, there.Count);
        Assert.Same(empty.View, there[0]);
        Assert.True(there[1].IsAncestor(full.View));
        Assert.Same(after, there[2]);
        var back = Reached(window, all, 3, loop, Gtk.DirectionType.TabBackward);
        Assert.Equal(3, back.Count);
        Assert.True(back[0].IsAncestor(full.View));
        Assert.Same(empty.View, back[1]);
        Assert.Same(before, back[2]);

        // With rows, it is at one of them as before.
        empty.Fill(["three"]);
        Settle(loop);
        Assert.True(Assert.Single(Reached(window, all, 1, loop)).IsAncestor(empty.View));
        box.Remove(all);
        Widgets.TakeApart(all);
    }

    /// <summary>Why a list is empty is there for the eye too, and only as long as it is empty.</summary>
    private static void CheckWhyEmpty(Gtk.Box box, GLib.MainContext loop)
    {
        var form = new Form();
        var field = form.Add(new ListField("_Timers") { Empty = "No timers running" });
        var view = new FormView(form, () => { }, _ => Task.CompletedTask);
        box.Append(view.Widget);
        Settle(loop);
        Gtk.Label? Why() => Inside(view.Widget).OfType<Gtk.Label>().SingleOrDefault(l => l.GetMapped() && l.GetText() == field.Empty);
        Assert.Equal(Gtk.AccessibleRole.Presentation, Why()?.AccessibleRole);
        field.Fill(["one"], 0);
        Settle(loop);
        Assert.Null(Why());
        field.Fill([], 0);
        field.Empty = "None left";
        Settle(loop);
        Assert.NotNull(Why());
        box.Remove(view.Widget);
        Widgets.TakeApart(view.Widget);
    }

    /// <summary>Tab goes past buttons that can't be used, wherever in a row they are.</summary>
    private static void CheckOffButtons(Gtk.Box box, GLib.MainContext loop)
    {
        foreach (var first in new[] { "0111", "1011", "1101", "1110", "0101", "1010", "0010", "0000", "1111" })
        {
            var on = first;
            bool IsOn(int at) => on[at] == '1';
            var form = new Form();
            form.Check("Before", false);
            var row = form.Buttons([.. Enumerable.Range(0, 4).Select(i => new ButtonAction($"b{i}", () => { }) { CanRun = () => IsOn(i) })]);
            form.Check("After", false);
            var view = new FormView(form, () => { }, _ => Task.CompletedTask);
            box.Append(view.Widget);
            Settle(loop);
            Check();

            // Those that are turned on later are reached too, and the others no longer.
            on = string.Concat(first.Select(c => c == '1' ? '0' : '1'));
            row.Refresh();
            Check();
            box.Remove(view.Widget);
            Widgets.TakeApart(view.Widget);

            void Check()
            {
                var window = (Gtk.Window)box.GetRoot()!;
                string[] way = ["Before", .. Enumerable.Range(0, 4).Where(IsOn).Select(i => $"b{i}"), "After"];
                view.FocusFirst();
                Assert.Equal(way[1..], Reached(window, view.Widget, way.Length - 1, loop).Select(NameOf));
                Assert.Equal(way[..^1].Reverse(), Reached(window, view.Widget, way.Length - 1, loop, Gtk.DirectionType.TabBackward).Select(NameOf));
            }
        }
    }

    /// <summary>From every tab of Settings, Tab gets to OK, past all that is off or empty, and never to what has no name.</summary>
    private static void CheckWayThroughSettings(TestApp test, Gtk.Window owner, GLib.MainContext loop)
    {
        Pages? pages = null;
        var dialog = new DialogWindow(owner, _ => { }, dialogs => pages = SettingsPages.Make(new(test.App, []), dialogs), isModal: false);
        _ = dialog.ShowAsync();
        Settle(loop);
        try
        {
            for (var page = 0; page < pages!.All.Count; page++)
            {
                for (var tab = 0; tab < pages.All[page].Tabs.Count; tab++)
                {
                    dialog.Reveal(page, tab);
                    Run(loop);
                    var where = $"{pages.All[page].Title}, {pages.All[page].Tabs[tab].Title}";
                    for (var at = 0; NameOf(dialog.Window.GetFocus()) != "OK"; at++)
                    {
                        Assert.True(at < 300, $"{where}: Tab doesn't get to OK");
                        var before = dialog.Window.GetFocus();
                        dialog.Window.ChildFocus(Gtk.DirectionType.TabForward);
                        var now = dialog.Window.GetFocus();
                        Assert.NotNull(now);
                        Assert.True(now != before, $"{where}: Tab stays at {NameOf(now)}");
                        Assert.False(now is Gtk.ScrolledWindow, $"{where}: Tab goes to what scrolls");
                    }

                    dialog.Window.SetFocus(null);
                }
            }
        }
        finally
        {
            dialog.Window.Close();
        }
    }

    private static string? NameOf(Gtk.Widget? widget) => widget switch { Gtk.Button button => button.Label, Gtk.CheckButton check => check.Label, _ => widget?.GetType().Name };

    /// <summary>A button that turns itself off, such as the one that removes the last entry, hands the keyboard on.</summary>
    private static void CheckTurnedOff(Gtk.Box box, GLib.MainContext loop)
    {
        var window = (Gtk.Window)box.GetRoot()!;
        foreach (var (off, hasList, to) in new[] { ("a", false, "b"), ("ab", false, "c"), ("c", false, "a"), ("abc", false, "After"), ("b", true, "list"), ("abc", true, "list") })
        {
            var now = "";
            var form = new Form();
            form.Note("What it is for");
            var list = hasList ? form.Add(new ListField("_List")) : null;
            var row = form.Buttons([.. "abc".Select(n => new ButtonAction(n.ToString(), () => { }) { CanRun = () => !now.Contains(n, StringComparison.Ordinal) })]);
            form.Check("After", false);
            var view = new FormView(form, () => { }, _ => Task.CompletedTask);
            box.Append(view.Widget);
            Settle(loop);
            Assert.True(Inside(view.Widget).OfType<Gtk.Button>().First(b => b.Label == off[..1]).GrabFocus());
            now = off;
            row.Refresh();
            Run(loop);
            var focus = window.GetFocus();
            Assert.NotNull(focus);
            Assert.Equal(to, list is not null && view.Focused == list ? "list" : NameOf(focus));
            box.Remove(view.Widget);
            Widgets.TakeApart(view.Widget);
        }
    }

    /// <summary>The same for the buttons at the bottom of a window.</summary>
    private static void CheckDialogButtons(Gtk.Window owner, GLib.MainContext loop)
    {
        Pages? pages = null;
        var isOn = false;
        var dialog = new DialogWindow(owner, _ => { }, _ =>
        {
            pages = new Pages("Buttons");
            var form = new Form();
            form.Check("Field", false);
            pages.Add("", form);
            pages.Extras.Add(new ButtonAction("More", () => { }) { CanRun = () => isOn });
            return pages;
        }, isModal: false);
        _ = dialog.ShowAsync();
        Settle(loop);
        try
        {
            Assert.Equal(["Cancel", "OK"], Reached(dialog.Window, dialog.Window, 2, loop).Select(NameOf));
            Assert.Equal(["Cancel", "Field"], Reached(dialog.Window, dialog.Window, 2, loop, Gtk.DirectionType.TabBackward).Select(NameOf));
            isOn = true;
            pages!.RefreshExtras();
            Assert.Equal(["More"], Reached(dialog.Window, dialog.Window, 1, loop).Select(NameOf));
            isOn = false;
            pages.RefreshExtras();
            Assert.Equal("Cancel", NameOf(dialog.Window.GetFocus()));
        }
        finally
        {
            dialog.Window.Close();
        }
    }

    /// <summary>The picture has the keyboard, with its name, and not what it scrolls in.</summary>
    private static void CheckPicture(Gtk.Window owner, GLib.MainContext loop)
    {
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var dialog = new DialogWindow(owner, _ => { }, own => PicturePages.Of(own, new ShownPicture("Cats", "Two cats", bytes), _ => { }), isModal: false);
        _ = dialog.ShowAsync();
        Settle(loop);
        try
        {
            var reached = Reached(dialog.Window, dialog.Window, 8, loop);
            Assert.DoesNotContain(reached, w => w is Gtk.ScrolledWindow);
            Assert.Equal("Two cats", Assert.Single(reached.OfType<Gtk.Picture>().Distinct()).AlternativeText);
        }
        finally
        {
            dialog.Window.Close();
        }
    }

    /// <summary>Everything that has the keyboard on the way, when Tab is pressed so many times.</summary>
    private static List<Gtk.Widget> Reached(Gtk.Window window, Gtk.Widget within, int times, GLib.MainContext loop, Gtk.DirectionType way = Gtk.DirectionType.TabForward)
    {
        // Tab goes by where things are, which is known once they were drawn.
        var limit = Stopwatch.StartNew();
        while (within.GetHeight() == 0)
        {
            Assert.True(limit.Elapsed < TimeSpan.FromSeconds(10), "The window was never drawn");
            Thread.Sleep(5);
            Run(loop);
        }

        var reached = new List<Gtk.Widget>();
        void Note(GObject.Object sender, GObject.Object.NotifySignalArgs e)
        {
            if (e.Pspec.GetName() == "focus-widget" && window.GetFocus() is { } now)
            {
                reached.Add(now);
            }
        }

        window.OnNotify += Note;
        for (var at = 0; at < times; at++)
        {
            within.ChildFocus(way);
            Run(loop);
        }

        window.OnNotify -= Note;
        return reached;
    }

    /// <summary>Everything is in a folder of the test here, also the trash.</summary>
    private static void CheckTrash()
    {
        var home = Environment.GetEnvironmentVariable("XDG_DATA_HOME")!;
        Assert.Contains("applecat-widgets-", home, StringComparison.Ordinal);
        var script = Path.Combine(home, "my greeting.js");
        File.WriteAllText(script, "// mine");
        Assert.True(MainWindow.Trash(script));
        Assert.False(File.Exists(script));
        Assert.Equal("// mine", File.ReadAllText(Path.Combine(home, "Trash", "files", "my greeting.js")));
        Assert.False(MainWindow.Trash(script));
    }

    private static async Task CheckTypingAsync(TestApp test)
    {
        var form = new Form();
        var answers = new Answers();
        void Add(Pages pages, TextPurpose purpose)
        {
            form.Add(pages.All.SelectMany(group => group.Tabs).SelectMany(tab => tab.Fields).OfType<TextField>().First(f => f.Purpose == purpose));
        }

        answers.Next.Enqueue(network =>
        {
            Add(network, TextPurpose.UserName);
            Add(network, TextPurpose.Name);
            return false;
        });
        await NetworkPages.EditAsync(answers, test.App, test.Network);
        answers.Next.Enqueue(registration =>
        {
            Add(registration, TextPurpose.Email);
            return false;
        });
        await AccountPages.RegisterAsync(answers, test.Network);
        var settings = SettingsPages.Make(new(test.App, []), answers);
        Add(settings, TextPurpose.Number);
        Add(settings, TextPurpose.Url);
        form.Secret("_Password", "cats");
        var view = new FormView(form, () => { }, task => task);
        try
        {
            Assert.Equal([Gtk.InputPurpose.Name, Gtk.InputPurpose.Name, Gtk.InputPurpose.Email, Gtk.InputPurpose.Number, Gtk.InputPurpose.Url],
                Inside(view.Widget).OfType<Gtk.Entry>().Select(e => e.InputPurpose));
            Assert.Equal(Gtk.InputPurpose.Password, Assert.IsType<Gtk.Text>(Assert.Single(Inside(view.Widget).OfType<Gtk.PasswordEntry>()).GetDelegate(), exactMatch: false).InputPurpose);
        }
        finally
        {
            Widgets.TakeApart(view.Widget);
        }
    }

    private static void Run(GLib.MainContext loop)
    {
        for (var at = 0; at < 1000 && loop.Pending(); at++)
        {
            loop.Iteration(false);
        }
    }

    private static void Settle(GLib.MainContext loop)
    {
        for (var at = 0; at < 5; at++)
        {
            Run(loop);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Run(loop);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CloseWhileReading(TestApp test, MessageList list)
    {
        var where = new Conversation(test.Network, "old", ConversationKind.Chat);
        where.Lines.Add(Line(test, "first"));
        where.Lines.Add(Line(test, "second"));
        list.Show(where);
        list.GoTo(where.Lines[0]);
        Assert.Same(where.Lines[0], list.Selected);
        list.Show(null);
        return new(where);
    }

    private static ChatLine Line(TestApp test, string text) => new(test.App.Wording)
    {
        Time = DateTimeOffset.Now,
        Kind = LineKind.Message,
        Sender = "ann",
        Text = text,
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> ChangeBuffers(TestApp test, GLib.MainContext loop, Gtk.Box box, MessageLook look)
    {
        var made = new List<WeakReference>();
        var items = new RowsView<ChatLine>("Messages", line => line.Text, () =>
        {
            var row = new MessageRow(() => look);
            made.Add(new(row));
            return row;
        }, takesSeveral: true);
        box.Append(items.Widget);
        var chats = Enumerable.Range(0, 30).Select(n => Enumerable.Range(0, 12).Select(i => Line(test, $"Message {i} in {n}")).ToArray()).ToArray();
        items.Swap(chats[^1]);
        items.Select(0, scrolls: false);
        Assert.Same(chats[^1][0], items.Selected);
        Settle(loop);
        var before = Environment.WorkingSet;
        for (var at = 0; at < 200; at++)
        {
            items.Swap(chats[at % chats.Length]);
            Run(loop);
            if (at == 0)
            {
                Assert.Null(items.Selected);
                Assert.Contains(Inside(items.Widget).OfType<Gtk.Label>(), label => label.GetText().Contains(chats[0][0].Text, StringComparison.Ordinal));
            }

            if (made.Count > 300)
            {
                break;
            }
        }

        Settle(loop);
        Console.WriteLine($"Buffer changes used {Environment.WorkingSet - before:N0} bytes");
        Assert.NotEmpty(made);
        items.Swap([]);
        box.Remove(items.Widget);
        return made;
    }

    private static IEnumerable<Gtk.Widget> Inside(Gtk.Widget widget)
    {
        for (var child = widget.GetFirstChild(); child is not null; child = child.GetNextSibling())
        {
            yield return child;
            foreach (var part in Inside(child))
            {
                yield return part;
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CloseMenu(Gtk.Box box, GLib.MainContext loop)
    {
        var owner = new object();
        Menus.Show(box, 1, 1, [new MenuEntry("Run", () => GC.KeepAlive(owner))]);
        Run(loop);
        var menu = Assert.IsAssignableFrom<Gtk.Popover>(box.GetLastChild());
        menu.Popdown();
        Run(loop);
        return new(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Read(Gtk.Window owner, GLib.MainContext loop)
    {
        var text = new TextWindow(owner, "Words", "Hello", false);
        text.Window.Present();
        Run(loop);
        text.Window.Close();
        Run(loop);
        return new(text);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference OpenSettings(TestApp test, Gtk.Window owner, GLib.MainContext loop, List<WeakReference>? texts)
    {
        Pages? pages = null;
        var dialog = new DialogWindow(owner, _ => { }, dialogs => pages = SettingsPages.Make(new(test.App, []), dialogs), isModal: false);
        dialog.Window.Present();
        Run(loop);
        if (texts is not null)
        {
            // Each tab is made when it is first opened.
            for (var page = 0; page < pages!.All.Count; page++)
            {
                for (var tab = 0; tab < pages.All[page].Tabs.Count; tab++)
                {
                    dialog.Reveal(page, tab);
                }
            }

            Run(loop);

            // A text buffer's callbacks can keep its view alive even after the dialog itself goes away.
            texts.AddRange(Inside(dialog.Window).OfType<Gtk.TextView>().Select(t => new WeakReference(t)));

            // The stack measures all categories, even those that aren't open.
            using var style = Gtk.CssProvider.New();
            var screen = dialog.Window.GetDisplay();
            dialog.Window.AddCssClass("large-text-test");
            Gtk.StyleContext.AddProviderForDisplay(screen, style, Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
            try
            {
                var oldHeight = Widgets.LineOf(dialog.Window);
                foreach (var scale in new[] { 2, 4 })
                {
                    style.LoadFromString($"window.large-text-test {{ font-size: {scale}em; }}");
                    // CSS takes effect when GTK lays out the next frame.
                    Assert.True(SpinWait.SpinUntil(() =>
                    {
                        Run(loop);
                        return Widgets.LineOf(dialog.Window) > oldHeight * scale * 0.75;
                    }, TimeSpan.FromSeconds(3)), $"Text at {scale} times the size went from {oldHeight} to {Widgets.LineOf(dialog.Window)} pixels");
                    dialog.Window.Measure(Gtk.Orientation.Horizontal, -1, out var least, out _, out _, out _);
                    Assert.InRange(least, 1, 1366);
                }
            }
            finally
            {
                Gtk.StyleContext.RemoveProviderForDisplay(screen, style);
            }
        }

        dialog.Window.Close();
        return new(dialog);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> Settings(TestApp test, Gtk.Window owner, GLib.MainContext loop)
    {
        List<WeakReference> made = [];
        var texts = new List<WeakReference>();
        made.Add(OpenSettings(test, owner, loop, texts));
        Settle(loop);
        var before = Environment.WorkingSet;
        for (var at = 0; at < 20; at++)
        {
            made.Add(OpenSettings(test, owner, loop, null));
            Settle(loop);

            // Don't let a broken version fill the computer's memory.
            if (made.Count(r => r.IsAlive) > 2)
            {
                break;
            }
        }

        Console.WriteLine($"Settings used {Environment.WorkingSet - before:N0} bytes");
        Assert.NotEmpty(texts);
        Assert.All(texts, text => Assert.False(text.IsAlive));
        return made;
    }
}
