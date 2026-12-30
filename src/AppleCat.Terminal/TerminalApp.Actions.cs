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
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>What can be done besides the commands of the core, and the keys for all of it.</summary>
internal sealed partial class TerminalApp : IClientActions
{
    /// <summary>The window has other keys for actions of the same names, and both use the same settings.</summary>
    private const string OwnKeys = Shortcuts.TerminalPrefix;

    private const string NotAKey = "isn't a shortcut that a terminal can send. Type it as in Alt+A, Ctrl+T or F9";

    private readonly List<Doing> _actions = [];
    private readonly List<string> _bound = [];

    /// <summary>What each key is for, as the keys are bound now.</summary>
    private WorkingKeys _keys = new();
    private bool _isBinding;

    /// <summary>Something that can be done.</summary>
    internal sealed record Doing(string Id, string About, string Usual, Func<bool> Run)
    {
        public bool IsAdded { get; init; }

        /// <summary>Another key that many know for it, as long as the user hasn't chosen one.</summary>
        public string Also { get; init; } = "";
    }

    IReadOnlyList<ClientAction> IClientActions.Actions
    {
        get
        {
            MakeActions();
            return [.. _actions.Select(Bindings.AsClient)];
        }
    }

    TimeSpan? IClientActions.IdleTime => System.Diagnostics.Stopwatch.GetElapsedTime(_lastKeyAt);

    string IClientActions.Input
    {
        get
        {
            FinishChoice();
            return _questions.Written;
        }

        set
        {
            FinishChoice();
            _questions.Written = value;
        }
    }

    void IClientActions.Insert(string text)
    {
        FinishChoice();
        if (_questions.IsAsking)
        {
            _questions.Written += text;
            return;
        }

        Type(text);
    }

    private KeyBindings Bindings => new(_app, _actions);

    string? IClientActions.Bind(string action, string? keys) => Bindings.Bind(action, keys);

    string? IClientActions.BindCommand(string keys, string? command) => Bindings.BindCommand(keys, command);

    string? IClientActions.KeyOf(string text) => KeyBindings.KeyOf(text);

    ClientAction? IClientActions.ActionWith(string keys) => Bindings.ActionWith(keys);

    ClientAction? IClientActions.ResetKeys(string keys) => Bindings.ResetKeys(keys);

    /// <summary>The user's keys before giving them to Readline.</summary>
    internal sealed class KeyBindings(ChatApp app, List<Doing> actions)
    {
        public Dictionary<string, string> Commands()
        {
            Shortcuts.StartTerminal(app.Preferences, Free);
            return Shortcuts.CommandsFor(app.Preferences, ClientKind.Cli);
        }

        // The old list was shared. Give even an action's second choice priority on the first start.
        private string? Free(string keys)
        {
            if (KeyOf(keys) is not { } name)
            {
                return null;
            }

            var first = Shortcuts.Split(name)[0];
            return actions.Exists(a => KeyOf(a)?.Name == first ||
                (a.Also.Length > 0 && !app.Preferences.Keys.ContainsKey(OwnKeys + a.Id) && TerminalKey.Parse(a.Also)?.Name == first)) ? null : name;
        }

        public string? Bind(string action, string? keys)
        {
            var changed = app.Preferences.Keys;
            if (keys is null)
            {
                changed.Remove(OwnKeys + action);
            }
            else if (keys.Length == 0)
            {
                changed[OwnKeys + action] = "";
            }
            else if (TerminalKey.Parse(keys) is not { } key)
            {
                return $"{keys} {NotAKey}";
            }
            else if (key.IsReserved)
            {
                return $"{key.Name} is reserved";
            }
            else
            {
                // Whatever had it has none now.
                foreach (var other in actions.Where(a => a.Id != action && KeyOf(a)?.Name == key.Name).ToList())
                {
                    changed[OwnKeys + other.Id] = "";
                }

                // Commands are bound last, so free this key even when it begins a longer shortcut.
                var commands = Commands();
                foreach (var other in commands.Keys.Where(k => Shortcuts.Split(k)[0] == key.Name).ToList())
                {
                    commands.Remove(other);
                }

                Shortcuts.SetCommands(app.Preferences, ClientKind.Cli, commands);
                changed[OwnKeys + action] = key.Name;
            }

            app.ApplyPreferences();
            return null;
        }

        public string? BindCommand(string keys, string? command)
        {
            if (TerminalKey.ParseAll(keys) is not { } key)
            {
                return $"{keys} {NotAKey}";
            }

            if (key.IsReserved)
            {
                return $"{key.Name} is reserved";
            }

            var commands = Commands();
            if (command is null)
            {
                commands.Remove(key.Name);
            }
            else
            {
                // Whatever had them has none now, and so has what would come in the way of a second key.
                var first = Shortcuts.Split(key.Name)[0];
                foreach (var other in actions.Where(a => KeyOf(a)?.Name == first).ToList())
                {
                    app.Preferences.Keys[OwnKeys + other.Id] = "";
                }

                foreach (var gone in commands.Keys.Where(k => Shortcuts.IsStart(k, key.Name) || Shortcuts.IsStart(key.Name, k)).ToList())
                {
                    commands.Remove(gone);
                }

                commands[key.Name] = command;
            }

            Shortcuts.SetCommands(app.Preferences, ClientKind.Cli, commands);
            app.ApplyPreferences();
            return null;
        }

        public static string? KeyOf(string text) => TerminalKey.ParseAll(text) is { IsReserved: false } key ? key.Name : null;

        public ClientAction? ActionWith(string keys) =>
            TerminalKey.Parse(keys) is { } key && actions.Find(a => KeyOf(a)?.Name == key.Name) is { } action ? AsClient(action) : null;

        public ClientAction? ResetKeys(string keys)
        {
            if (TerminalKey.Parse(keys) is not { } key)
            {
                return null;
            }

            var commands = Commands();
            if (commands.Remove(key.Name))
            {
                Shortcuts.SetCommands(app.Preferences, ClientKind.Cli, commands);
            }

            var usual = actions.Find(a => TerminalKey.Parse(a.Usual)?.Name == key.Name);
            foreach (var other in actions.Where(a => a != usual && KeyOf(a)?.Name == key.Name).ToList())
            {
                app.Preferences.Keys.Remove(OwnKeys + other.Id);
            }

            if (usual is not null)
            {
                app.Preferences.Keys.Remove(OwnKeys + usual.Id);
            }

            app.ApplyPreferences();
            return usual is null ? null : AsClient(usual);
        }

        public ClientAction AsClient(Doing action) => new(action.Id, action.About, KeyOf(action)?.Name ?? "", action.Run);

        public TerminalKey? KeyOf(Doing action)
        {
            var keys = app.Preferences.Keys.GetValueOrDefault(OwnKeys + action.Id) ?? action.Usual;
            return keys.Length == 0 ? null : TerminalKey.Parse(keys);
        }
    }

    async Task<string?> IClientActions.PickFileAsync(string title, IReadOnlyList<string> types)
    {
        // Not inside the script that asks, which would count the time until something is chosen.
        await _loop.YieldAsync();
        return await AskFileAsync(title + (types.Count > 0 ? $" ({string.Join(", ", types)})" : ""));
    }

    private void MakeActions()
    {
        if (_actions.Count == 0)
        {
            AddOwn();
        }

        // Scripts and plugins come and go.
        _actions.RemoveAll(a => a.IsAdded);
        _actions.AddRange(_app.Extensions.Actions.Where(a => !_actions.Exists(o => o.Id.Equals(a.Name, StringComparison.OrdinalIgnoreCase))).ToList()
            .Select(a => new Doing(a.Name, a.About, a.Keys, a.Run) { IsAdded = true }));
    }

    private void AddOwn()
    {
        void Add(string id, string about, string keys, Action run, Func<bool>? canRun = null) => _actions.Add(new(id, about, keys, () =>
        {
            if (canRun?.Invoke() == false)
            {
                return false;
            }

            run();
            return true;
        }));

        // What is a command of the core gets only a key.
        void AddCommand(string id, string about, string keys, string command, string rest = "") =>
            Add(id, about, keys, () => Watch(ShortcutAsync(Here, new(command, rest), Own)));

        _actions.Add(new("next_conversation", "Next buffer", "Alt+Right", () => Go(_status.Neighbor(_shown!, 1), "")) { Also = "Ctrl+N" });
        _actions.Add(new("previous_conversation", "Previous buffer", "Alt+Left", () => Go(_status.Neighbor(_shown!, -1), "")) { Also = "Ctrl+P" });
        Add("activity", "Next unread", "Alt+A", () => Go(_app.NextWithActivity(), "Nothing unread"));
        Add("previous_activity", "Previous unread", "", () => Go(_app.NextWithActivity(isBack: true), "Nothing unread"));
        Add("last_window", "Last viewed buffer", "Alt+Z", () => GoToLast());
        Add("next_network", "Next channel to type to, in a buffer that has several. Elsewhere the next network, which commands in the status buffer go to", "Ctrl+X", GoToNextNetwork);
        Add("next_channel", "Type to the next channel of a buffer that has several", "", () =>
        {
            if (!TypeToNext())
            {
                Tell("There is no other channel in this buffer");
            }
        }, () => _shown is not null);
        Add("last_query", "Last private chat", "Alt+Q", () => Go(_app.NextQuery(), "No private chats"));
        for (var i = 1; i <= 10; i++)
        {
            var number = i;
            Add($"conversation_{i}", $"Buffer {i}", $"Alt+{i % 10}", () => GoToNumber(number));
        }

        Add("conversations", "List buffers", "Alt+W", TellWindows);
        Add("page_up", "The page of messages before", "Page up", () => Watch(PageAsync(-1)), () => _shown is not null);
        Add("page_down", "The page of messages after", "Page down", () => Watch(PageAsync(1)), () => _shown is not null);
        Add("next_split", "Next part of a split screen", "F6", () => GoToNextPane(1));
        Add("previous_split", "Previous part of a split screen", "Shift+F6", () => GoToNextPane(-1));
        Add("nicks_up", "Page up in the nicks at the side", "Alt+Page up", () => ScrollNicks(-1), () => IsFull);
        Add("nicks_down", "Page down in the nicks at the side", "Alt+Page down", () => ScrollNicks(1), () => IsFull);
        Add("to_end", "Go to the newest message", "Ctrl+End", GoToEnd, () => _shown is not null);
        Add("message_up", "Previous message", "Alt+Up", () => Read(-1), () => _shown is not null);
        Add("message_down", "Next message", "Alt+Down", () => Read(1), () => _shown is not null);
        Add("message_first", "First message", "Alt+Home", () => Read(-1_000_000), () => _shown is not null);
        Add("message_last", "Last message", "Alt+End", () => Read(1_000_000), () => _shown is not null);
        Add("mention_up", "Previous mention", "Alt+Shift+Up", () => ReadTo(StepTo.Mention, isBack: true), () => _shown is not null);
        Add("mention_down", "Next mention", "Alt+Shift+Down", () => ReadTo(StepTo.Mention, isBack: false), () => _shown is not null);
        Add("person_up", "Previous message of the same person", "Alt+Shift+Left", () => ReadTo(StepTo.SamePerson, isBack: true), () => _shown is not null);
        Add("person_down", "Next message of the same person", "Alt+Shift+Right", () => ReadTo(StepTo.SamePerson, isBack: false), () => _shown is not null);
        Add("link_up", "Previous message with a link", "Alt+Shift+Page up", () => ReadTo(StepTo.Link, isBack: true), () => _shown is not null);
        Add("link_down", "Next message with a link", "Alt+Shift+Page down", () => ReadTo(StepTo.Link, isBack: false), () => _shown is not null);
        Add("answer", "Reply to the message last read", "Alt+R", () =>
        {
            var line = _reading is { } read && _shown!.Lines.Contains(read) ? read : _shown!.Lines.LastOrDefault(l => l is { IsChat: true, IsOwn: false });
            if (line is not { IsChat: true })
            {
                Tell("No message");
                return;
            }

            // In a buffer with several channels, the reply goes to the one that the message is from.
            var to = Here.IsPart && ChatApp.ReplyPlace(Here, line) is { } its && its.Buffer == _shown ? its : Writes!;
            if (to != Writes)
            {
                _app.Current = to;
            }

            to.ReplyingTo = to.ReplyingTo == line ? null : line;
            Tell(to.ReplyingTo is null ? "No longer replying" : $"Replying to {line.Sender}: {Wording.Shorten(line.ShownPlainText)}");
        }, () => _shown is not null);
        AddLinks();
        AddCommand("nick_list", "Nick list", "Alt+N", "names");
        AddCommand("say_topic", "Topic", "Alt+T", "topic");
        Add("first_unread", "First unread message", "Alt+J", () =>
        {
            if (!_app.Finding.GoToFirstUnread(Here))
            {
                Tell("Nothing unread here");
            }
        }, () => _shown is not null);
        AddCommand("mark_all_read", "Mark all as read", "", "markread", "all");
        Add("older", "Older messages", "Alt+O", () => Watch(WriteEarlierAsync(_shown!)), () => _shown is not null);
        AddCommand("say_lag", "Lag", "", "lag");
        Add("status", "Status", "Alt+S", TellStatus);
        Add("status_bar", "Status bar on or off", "", () => ShowStatusBar(!ShowsBar));
        AddLooks();
        Add("repeat", "Repeat last speech", "F12", _app.Announcer.Repeat);
        Add("earlier_speech", "Repeat earlier speech", "Shift+F12", _app.Announcer.Earlier);
        Add("do_not_disturb", "Do not disturb", "", () =>
        {
            _app.Quiet.Toggle();
            Tell(_app.Quiet.Text);
        });
        Add("new_line", "Start a new line in the message", "Alt+Enter", () =>
        {
            Type("\n");
        }, () => !_questions.IsAsking);
        Add("bold", "Bold", "", () => Format('\u0002'));
        Add("italic", "Italic", "", () => Format('\u001d'));
        Add("underline", "Underline", "", () => Format('\u001f'));
        Add("strikethrough", "Strikethrough", "", () => Format('\u001e'));
        Add("monospace", "Monospace", "", () => Format('\u0011'));
        Add("reverse", "Reverse colors", "", () => Format('\u0016'));
        Add("color", "Color, with its number after it", "", () => Format('\u0003'));
        Add("plain", "Plain text", "", () => Format('\u000f'));
        Add("redraw", "Empty the screen, or with windows draw it again", "Ctrl+L", _display.Wipe);
        Add("raw_log", "Raw log on or off", "", () =>
        {
            _app.ShowRawLines(!_app.ShowsRawLines);
            Tell("Raw log " + (_app.ShowsRawLines ? "on" : "off"));
        });
        Add("networks", "List networks", "", TellNetworks);
        Add("commands_in_full", "List all commands with what they do", "", () => Write(string.Join('\n', Commands.Offered(_app).Select(c => $"/{c.Name} {c.Usage}".TrimEnd() + $". {c.About}"))));
        Add("shortcuts", "List keyboard shortcuts", "Alt+K", TellKeys);
        Add("setup", "Setup", "", () => Watch(SetUpAsync()));
        Add("backup", "Back up", "", () => Watch(BackUpAsync()));
        Add("restore", "Restore a backup", "", () => Watch(RestoreAsync()));
        Add("guide", "Guide", "F1", () => Watch(ReadGuideAsync("")));
        Add("whats_new", "What's new in each version", "", () => Write(MorePages.TextOf(MorePages.WhatIsNew(_app))));
        Add("about", "About AppleCat", "", () => Tell($"AppleCat {ChatApp.Version} for Linux, in the terminal. Free software under the GNU General Public License, version 3 or later. Your data is in {_folder}"));
        Add("exit", "Quit", "", () => Watch(QuitAsync("")));
    }

    internal static Task<bool> ShortcutAsync(Conversation where, Typed command, Func<Typed, Task<bool>?> own) =>
        own(command) ?? Commands.RunOwnAsync(where.Network.App, where, command.Name, command.Rest);

    private void BindKeys()
    {
        if (_isBinding)
        {
            return;
        }

        _isBinding = true;
        MakeActions();
        foreach (var sequence in _bound)
        {
            Readline.Unbind(sequence);
        }

        _bound.Clear();
        _keys = new();
        void Bind(TerminalKey? key, string id, string about, Action run)
        {
            _keys.Add(key, id, about);
            foreach (var sequence in key?.Sequences ?? [])
            {
                Readline.Bind(sequence, run);
                _bound.Add(sequence);
            }
        }

        var bindings = Bindings;
        var commands = bindings.Commands();
        foreach (var action in _actions)
        {
            Bind(bindings.KeyOf(action), action.Id, action.About, () => action.Run());
            if (action.Also.Length > 0 && !_app.Preferences.Keys.ContainsKey(OwnKeys + action.Id)
                && TerminalKey.Parse(action.Also) is { } also && !commands.ContainsKey(also.Name) && !_actions.Exists(a => bindings.KeyOf(a)?.Name == also.Name))
            {
                Bind(also, action.Id, action.About, () => action.Run());
            }
        }

        foreach (var (keys, command) in commands)
        {
            if (TerminalKey.ParseAll(keys) is not { IsReserved: false })
            {
                continue;
            }

            Bind(TerminalKey.ParseAll(keys), "", Commands.HasSecret(command) ? "A command with a password in it" : command, () => _ = DoAsync(command, isKey: true));
        }

        // These are always what they are.
        _keys.Take("\r", "\n", "\t", "\e[Z");
        Readline.Bind("\r", Accept);
        Readline.Bind("\n", Accept);
        Readline.Bind("\t", () => Complete(1));
        Readline.Bind("\e[Z", () => Complete(-1));
        _isBinding = false;
    }

    private void Format(char code) => Type(code.ToString());

    /// <summary>Puts something where the cursor is, as if it was typed.</summary>
    private void Type(string text)
    {
        Readline.Insert(text);
        _questions.Follow();
        Readline.Draw();
    }

    private void TellStatus()
    {
        if (IsFull && _splits.Active.Top is not null)
        {
            var text = $"{MoreOf(_splits.Active)}. {WhereText()}";
            _splits.Active.Notice = text;
            SpeakRead(text);
        }
        else
        {
            Tell(WhereText());
        }
    }

    private string WhereText() => SpokenOf(_shown!)
        + (NetworkHere is null ? $". No network is open. Your nick is {UsualNick}" : "")
        + (NetworkHere is { } network && _shown != _status.Window ? ". " + Wording.StateOf(network) : "")
        + (_status.Activity(_shown!) is { Length: > 0 } activity ? ". Unread: " + activity : "")
        + string.Concat(_app.Extensions.StatusTexts.Select(t => ". " + t))
        + (_outside.Player.TakeMissingDevice() is { } missing ? ". " + missing : "");

    // ---- Reading back.

    private ChatLine? _reading;

    /// <summary>It is marked on the screen, until something is sent or another window is opened.</summary>
    private bool _marksReading;

    private void Read(int step)
    {
        var lines = _shown!.Lines;
        if (lines.Count == 0)
        {
            Tell("No messages");
            return;
        }

        var at = _reading is null ? -1 : lines.IndexOf(_reading);
        Read(lines[at < 0 ? (step is -1 or 1 ? lines.Count - 1 : step < 0 ? 0 : lines.Count - 1) : Math.Clamp(at + step, 0, lines.Count - 1)]);
    }

    private void ReadTo(StepTo to, bool isBack)
    {
        var lines = _shown!.Lines;
        var at = _reading is null ? -1 : lines.IndexOf(_reading);
        var (found, problem) = Stepping.Find(_shown, lines, at < 0 ? lines.Count : at, isBack, to);
        if (found >= 0)
        {
            Read(lines[found]);
        }
        else
        {
            Tell(problem);
        }
    }

    private void Read(ChatLine line)
    {
        _reading = line;

        // Whoever goes to a long one wants to read it.
        _reading.Unfold();

        if (IsFull)
        {
            _marksReading = true;
            Reveal(_splits.Active, line);
            SpeakRead(line.ToString());
            return;
        }

        // It is written again, at the place where the user is, and doesn't count as new.
        _display.Add(RowsOf(_reading));
        SpeakWritten(_reading.ToString());
    }

    // ---- Lists.

    private void TellNetworks() => Tell(NetworkList(_app.Networks));

    internal static string NetworksAfterSetup(ChatApp app)
    {
        var nick = app.UsualNick;
        var own = app.Networks.Where(n => !CommonNetworks.IsUnused(n, nick)).ToList();
        if (own.Count > 0 || app.Networks.Count == 0)
        {
            return NetworkList(own);
        }

        var examples = app.Networks.Select(n => n.Title).OrderByDescending(n => n is "Libera.Chat" or "OFTC").Take(2);
        return $"AppleCat knows {Wording.Count(app.Networks.Count, "network", "networks")}, including {string.Join(" and ", examples)}. Type /connect NAME to connect, or /network list for all.";
    }

    private static string NetworkList(IEnumerable<ChatNetwork> networks)
    {
        var lines = networks.Select(n => Wording.StateOf(n)).ToList();
        lines.Add(lines.Count == 0 ? "No networks. Type /network add NAME ADDRESS to add one" : "Type /connect NAME to connect, or /network add NAME ADDRESS for another network");
        return string.Join('\n', lines);
    }

    private void TellCommands() => Tell(
        $"Commands: {string.Join(", ", Commands.Offered(_app).Select(c => c.Name).Order(StringComparer.Ordinal))}\n"
        + $"In the terminal: {string.Join(", ", _actions.Where(a => !a.Id.StartsWith("conversation_", StringComparison.Ordinal)).Select(a => a.Id).Order(StringComparer.Ordinal))}\n"
        + "Type /help and a command, a setting or a subject such as timestamps to read about it, /help topics for the subjects, /shortcuts for the keys, /set for the settings, and /guide for the guide");

    private void TellKeys()
    {
        var lines = _keys.Lines().ToList();
        if (_app.Preferences.TabCompletes)
        {
            lines.Add("Tab: Complete a nick, channel, command or what comes after one. In an empty line, write to whoever you wrote with last");
        }

        lines.Add("Up and Down: What you sent before");
        lines.Add("Type /bind and a key with what it is for to change one, and /bind -list for everything that can have one");
        Tell(string.Join('\n', lines));
    }

    internal static Task<WrittenText?> AskWithRowsAsync(int count, Func<int, string> text, Action<string> write,
        Func<Action?, Task<WrittenText?>> ask, Action? about = null) => ask(() =>
    {
        // Only when it is this list's turn. The first row comes last, right above the question.
        about?.Invoke();
        for (var i = count; i > 0; i--)
        {
            write($"{i}. {text(i - 1)}");
        }
    });

    private async Task SearchAsync(Conversation where, string text)
    {
        if (text.Length == 0)
        {
            text = (await _questions.AskAsync("What to search for in the history?", "Search: "))?.Trim() ?? "";
        }

        if (text.Length == 0)
        {
            return;
        }

        if (_app.Finding.Read(text).Problem is { } problem)
        {
            Tell(problem);
            return;
        }

        const int Most = 50;
        var found = await _app.Finding.SearchAsync(text, network: null, conversation: null, sender: null, asksBouncer: false, Most);
        if (found.IsEmpty)
        {
            Tell("Nothing found");
            return;
        }

        string Row(int i)
        {
            var one = found[i];
            var network = _app.Networks.Count > 1 ? _app.Networks.FirstOrDefault(n => n.Config.Id == one.NetworkId)?.Title : null;
            return $"{one.Conversation}{(network is null ? "" : " on " + network)}, {one.Line.Sender}{(one.Line.Kind == LineKind.Action ? " " : ": ")}{FormattedText.Strip(one.Line.Text)}, {Wording.Moment(one.Line.Time)}";
        }

        var answer = (await AskWithRowsAsync(found.Length, Row, row => Write(row), shows => _questions.AnswerAsync(
            $"{(found.Length == Most ? "The newest " : "")}{Wording.Count(found.Length, "message", "messages")} found. Type the number of one to go there, or press Enter.", "Go to: ", shows: shows)))?.Text;
        if (int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= found.Length)
        {
            var place = await _app.OpenAsync(found[number - 1], _app.Ask());
            if (place is null)
            {
                Tell("That message isn't there any more");
            }
            else if (place is { Went: true } opened)
            {
                await ShowFromAsync(opened.Where, opened.Line);
            }
        }
    }

    private async Task ListChannelsAsync(ChatNetwork network, string text)
    {
        Tell("Loading channels");
        (var state, text) = await _channelLists.AskAsync(network, text);
        switch (state)
        {
            case ChannelListState.NotConnected:
                Tell("Not connected");
                return;
            case ChannelListState.Lost:
                Tell($"{network.Title} disconnected before its channels were all here");
                return;
            case ChannelListState.AskedBefore:
                return;
        }

        const int Most = 50;
        var where = _app.Networks.Count > 1 ? " on " + network.Title : "";
        while (true)
        {
            var all = network.FindChannels(text, isByName: false);
            var answer = (await _questions.AskAsync(
                $"{Wording.Count(all.Count, "channel", "channels")}{where}{(all.Count > Most ? $", the largest {Most} listed" : "")}. Type the number of one to join it, words to look for, or press Enter to close the list.",
                "Channel: ", shows: () =>
                {
                    // Not before, or the numbers of another list would be above this question.
                    for (var i = Math.Min(all.Count, Most); i > 0; i--)
                    {
                        var one = all[i - 1];
                        Write($"{i}. {one.Channel}, {Wording.Count(one.Users, "user", "users")}{(one.Topic.Length > 0 ? ": " + one.Topic : "")}");
                    }
                }))?.Trim() ?? "";
            if (answer.Length == 0)
            {
                return;
            }

            if (int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= Math.Min(all.Count, Most))
            {
                await _app.JoinAsync(network, all[number - 1].Channel);
                return;
            }

            if (network.Rules.IsChannel(answer))
            {
                await _app.JoinAsync(network, answer);
                return;
            }

            text = answer;
        }
    }

    // ---- Longer things.

    internal static async Task<string?> AskNickAsync(string usual, Func<string, string, string, Task<string?>> ask, Func<string, bool> change)
    {
        var nick = await ask("Which nick do you want to use?", "Nick: ", usual);
        while (nick is { Length: > 0 } && nick != usual)
        {
            var use = true;
            if (Nicks.WhyDoubtful(nick).Question is { } question)
            {
                if (await ask(question, "Yes or no: ", "") is not { } answer)
                {
                    return null;
                }

                use = Questions.Agrees(answer.Trim(), isRisky: false) == true;
            }

            if (use && change(nick))
            {
                break;
            }

            nick = await ask("Which nick do you want to use?", "Nick: ", nick);
        }

        return nick;
    }

    internal const string ReaderQuestion = "Do you use a screen reader? Then AppleCat leaves out the status bar and the lists at the sides. Alt+S says what is in the status bar. Type yes or no.";

    internal static string UseReader(Preferences preferences, bool does)
    {
        var lists = TerminalOptions.BufferList.IsOn(preferences) || TerminalOptions.NickList.IsOn(preferences);
        _ = TerminalOptions.ScreenReader.Write(preferences, does ? "on" : "off");
        var answer = !does ? "The status bar is on" : lists ? "The status bar and the lists at the sides are off" : "The status bar is off";
        return answer + ". /set screen_reader changes it";
    }

    /// <summary>What the first start asks, and /setup again. A command instead of an answer ends it.</summary>
    /// <param name="isWhole">Not only what nobody has been asked yet.</param>
    private async Task SetUpAsync(bool isWhole = true)
    {
        WrittenText? command = null;
        async Task<string?> AskAsync(string question, string label, string usual = "")
        {
            var answer = (await _questions.AnswerAsync(question, label, usual))?.Trimmed();
            command = answer is not null && IsCommand(answer.Text) ? answer : null;
            return command is null ? answer?.Text : null;
        }

        var nick = isWhole ? await AskNickAsync(UsualNick, AskAsync, ChangeNick) : "";

        // Whoever leaves the first question doesn't want the others.
        if (nick is not null)
        {
            var asked = ReaderQuestion;
            while (await AskAsync(asked, "Yes or no: ") is { } answer)
            {
                bool? uses = answer.Length == 0 ? null : "yes".StartsWith(answer, StringComparison.OrdinalIgnoreCase) ? true : "no".StartsWith(answer, StringComparison.OrdinalIgnoreCase) ? false : null;
                if (uses is { } does)
                {
                    Tell(UseReader(_app.Preferences, does));
                    break;
                }

                asked = "Type yes or no. Escape leaves it as it is.";
            }
        }

        if (command is null)
        {
            _own.WasAskedForReader = true;
            await SaveOwnAsync();
        }

        if (isWhole)
        {
            _app.Settings.IsSetUp = true;
        }

        _app.ApplyPreferences();
        if (command is not null)
        {
            await DoAfterAsync(command);
        }
        else if (isWhole)
        {
            Tell(NetworksAfterSetup(_app));
        }
    }

    private async Task<string?> AskFileAsync(string question, string usual = "")
    {
        var path = (await _questions.AskAsync(question, "File: ", usual, isFile: true))?.Trim().Trim('"', '\'') ?? "";
        return path.Length == 0 ? null
            : Path.GetFullPath(path.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..]) : path);
    }

    private Task BackUpAsync() => AskForHistoryAsync(text => _questions.AskAsync(text, "Yes or no: "), text => Tell(text), BackUpAsync);

    internal static async Task AskForHistoryAsync(Func<string, Task<string?>> ask, Action<string> say, Func<bool, Task> start)
    {
        var hasHistory = await Questions.YesNoAsync("Settings and scripts are always in the backup. Put the history in it too? It is not encrypted there.", ask);
        if (hasHistory is { } choice)
        {
            await start(choice);
        }
        else
        {
            say("No backup made");
        }
    }

    private async Task BackUpAsync(bool hasHistory)
    {
        var password = await _questions.AskAsync(
            "Saved passwords and encryption keys are only in the backup when you type a password for it. Type one, or press Enter to leave them out. It isn't shown.", "Password: ", isSecret: true);
        if (password is null || (password.Length > 0 && password != await _questions.AskAsync("Type the password again.", "Password: ", isSecret: true)))
        {
            Tell(password is null ? "No backup made" : "The two passwords are not the same. No backup made");
            return;
        }

        var path = await AskFileAsync("Where should the backup go?", Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), AppleCat.Forms.MorePages.BackupName(_app.Clock.GetLocalNow())));
        if (path is null || (File.Exists(path) && !await _questions.AgreesAsync($"There is a file {path} already. Replace it?", isRisky: true)))
        {
            Tell("No backup made");
            return;
        }

        Tell("Backing up");
        try
        {
            Tell(await SaveBackupAsync(_app, path, hasHistory, password));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            Tell("The backup couldn't be made: " + e.Message);
        }
    }

    internal static async Task<string> SaveBackupAsync(ChatApp app, string path, bool hasHistory, string password)
    {
        var (_, leftOut) = await Backup.CreateWithReportAsync(app, path, hasHistory, password);
        return $"Backup saved in {path}{(password.Length > 0 ? ", with your saved passwords" : ", without saved passwords")}{leftOut}";
    }

    async Task<ClientAnswer> IClientActions.RestoreBackupAsync(string path, string password)
    {
        if (!await MayLeaveAsync())
        {
            return new(false, "AppleCat stays open");
        }

        await Backup.PrepareAsync(path, _folder, password, LinuxSecrets.Open, _app.Settings.AgreedLimits);
        StartsAgain = true;
        Watch(LeaveSoonAsync());
        return new(true, "The backup is ready. AppleCat restarts to use it");
    }

    /// <summary>Leaves once the command that wants it has answered.</summary>
    private async Task LeaveSoonAsync()
    {
        await _loop.YieldAsync();
        await LeaveAsync("Restarting");
    }

    private async Task RestoreAsync()
    {
        if (await AskFileAsync("Which backup do you want to restore?") is not { } path)
        {
            return;
        }

        while (true)
        {
            try
            {
                var contents = Backup.Look(path);
                if (!await _questions.AgreesAsync(contents.Replaces + " AppleCat restarts to do it. Restore the backup?", isRisky: true))
                {
                    return;
                }

                var password = !contents.HasPasswords ? ""
                    : await _questions.AskAsync("Type the password of the backup, or press Enter to leave saved passwords as they are. It isn't shown.", "Password: ", isSecret: true);
                if (password is null)
                {
                    return;
                }

                if (!await MayLeaveAsync())
                {
                    return;
                }

                Tell("Restoring");
                await Backup.PrepareAsync(path, _folder, password, LinuxSecrets.Open, _app.Settings.AgreedLimits);
                StartsAgain = true;
                await LeaveAsync();
                return;
            }
            catch (WrongPasswordException)
            {
                Tell("That isn't the password of this backup");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ErrorLog.Write(e);
                Tell("The backup can't be used, and nothing was changed: " + e.Message);
                return;
            }
        }
    }

    internal static async Task<int?> PickNetworkAsync(string question, IReadOnlyList<string> choices, Func<string, Task<string?>> ask)
    {
        var rows = string.Join('\n', choices.Select((name, i) => $"{i + 1}. {name}"));
        var answer = await ask($"{question}\n{rows}\nType the number or press Enter to cancel.");
        return Numbered(answer?.Trim(), choices.Count);
    }

    // ---- Links and packages that AppleCat was started with.

    private async Task OpenLinkAsync(string text)
    {
        if (text.EndsWith(ExtensionPackage.Ending, StringComparison.OrdinalIgnoreCase))
        {
            await InstallAsync(text);
            return;
        }

        if (IrcLink.Parse(text) is not { } link)
        {
            return;
        }

        if (await ChatActions.ChooseNetworkAsync(_app, link, (question, choices) =>
            PickNetworkAsync(question, choices, text => _questions.AskAsync(text, "Network: "))) is not { } plan)
        {
            return;
        }

        if (plan.Place is { } place)
        {
            _app.Current = place;
        }
        else if (plan.ToAdd is { } config)
        {
            // Links come from anywhere, so the network isn't connected to before the user says so.
            if (!await _questions.AgreesAsync($"Add the network {config.Host}, port {config.Port}{(config.UseTls ? "" : ", without encryption")}, and connect to it{(link.Channel is null ? "" : $" to join {link.Channel}")}?"))
            {
                return;
            }

            config.Name = config.Host;
            config.Nick = _app.UsualNick;
            if (config.Nick.Length == 0)
            {
                await SetUpAsync();
                config.Nick = _app.UsualNick;
            }

            config.ConnectAtStart = false;
            var network = _app.AddNetwork(config);
            if (link.Channel is { } channel)
            {
                await _app.ConnectToJoinAsync(network, channel, link.Key);
            }
            else
            {
                await network.ConnectAsync();
            }
        }
        else if (plan.Network is { } chosen && await ChatActions.MayFollowAsync(chosen, link, () => _questions.AgreesAsync(plan.Question)))
        {
            await plan.FollowAsync(link);
        }
    }

    private async Task InstallAsync(string path)
    {
        ExtensionPackage package;
        try
        {
            package = ExtensionPackage.Open(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Tell(e.Message);
            return;
        }

        var info = package.Info;
        var problem = _app.Extensions.WhyNot(package);
        Write($"{info.Name} {info.Version}, {info.Kind}. {info.About}");
        Write($"Author: {(info.Author.Length > 0 ? info.Author : "not given")}. License: {(info.License.Length > 0 ? info.License : "not given")}");
        Write("Uses: " + (info.IsPlugin ? "anything, as every plugin can" : package.Uses.Count == 0 ? "nothing outside AppleCat" : string.Join(", ", package.Uses)));
        if (info.Places.Length > 0)
        {
            Write(info.Places);
        }

        foreach (var library in info.Libraries.Where(l => _app.Extensions.WhyNoLibrary(l) is not null))
        {
            Write($"Gets the library {library.Name} from AppleCat's site, which it needs");
        }

        foreach (var file in info.Files)
        {
            Write($"Comes with {file}");
        }

        if (problem is not null)
        {
            Tell($"It can't be installed: {problem}");
            return;
        }

        if (!await _questions.AgreesAsync($"These details come from the package, and nobody has checked them. Only install what you trust. {(_app.Extensions.Has(package) ? "Replace the one you have with" : info.IsLibrary ? "Install" : "Install and load")} {info.Name}?", isRisky: true))
        {
            return;
        }

        Tell(await _app.Catalog.InstallAsync(package, loads: true) ?? $"{info.Name} installed{(_app.Extensions.Find(info.Name) is null ? "" : " and loaded")}");
    }
}
