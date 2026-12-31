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
using System.Security.Cryptography;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>The windows with their numbers, the status, and the commands that mean something else in a terminal.</summary>
internal sealed partial class TerminalApp
{
    private const string NoNetwork = "No network is open. Type /connect and the name of a network, or its address. /network lists those you have";

    /// <summary>The window that was open before this one.</summary>
    private Conversation? _before;
    private string _title = "";

    /// <summary>
    /// Where commands go: the open conversation, and in the status buffer the network that was used
    /// last. Without one, a place that is on no network.
    /// </summary>
    private Conversation Here => _shown is { } open && open != _status.Window ? TalkOf(open)
        : _app.Current is { Kind: ConversationKind.Server } server && _status.Networks.Contains(server.Network) ? server : _status.Window;

    /// <summary>The one that the user types to in a buffer: the one that is open, or in a buffer of theirs the channel or chat they are at.</summary>
    private Conversation TalkOf(Conversation buffer) => _app.Current is { } current && current.Buffer == buffer ? current : buffer.Talk;

    /// <summary>What is written is kept with this, and sent from it. The status buffer has its own, whichever network commands go to.</summary>
    private Conversation? Writes => _shown is null || _shown == _status.Window ? _shown : Here;

    /// <summary>The network that commands go to, or null.</summary>
    private ChatNetwork? NetworkHere => Here is var here && here != _status.Window ? here.Network : null;

    private void Greet()
    {
        foreach (var text in new[]
        {
            $"AppleCat {ChatApp.Version}. Your nick is {UsualNick}",
            "Type /connect and the name of a network to start, or /help for the commands",
        })
        {
            _status.Print(text);
            Speak(text, interrupts: false);
        }
    }

    /// <summary>What changed in each version, one change in a line, with what it is about before it.</summary>
    /// <param name="news">In Markdown, with a heading for each version.</param>
    internal static IEnumerable<string> NewsLines(string news)
    {
        var kind = "";
        foreach (var line in news.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                kind = line[4..] + ": ";
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                kind = "";
                yield return "What's new in AppleCat " + line[3..];
            }
            else
            {
                yield return line.StartsWith("- ", StringComparison.Ordinal) ? kind + MorePages.TextOf(line[2..]) : MorePages.TextOf(line);
            }
        }
    }

    // ---- The nick.

    internal string UsualNick => _app.UsualNick is { Length: > 0 } known ? known : _nick;

    /// <summary>For whoever doesn't choose one. The name of the user on this computer is often their real one, so it isn't taken.</summary>
    private readonly string _guest = "guest" + RandomNumberGenerator.GetInt32(1000, 10000).ToString(CultureInfo.InvariantCulture);

    /// <summary>For networks that are still to come, while there are none.</summary>
    private string _nick;

    /// <summary>What is in the field when the nick is asked for: the one that the user chose before, or nothing.</summary>
    internal string NickToOffer => UsualNick == _guest ? "" : UsualNick;

    internal static bool CanBeNick(string nick) => Nicks.WhyDoubtful(nick).Problem is null;

    private void FillInNicks() => _app.UseNick(UsualNick);

    /// <summary>Changes the nick to connect with, everywhere where it was the same.</summary>
    private bool ChangeNick(string nick)
    {
        if (!CanBeNick(nick))
        {
            Tell("A nick is one word that starts with a letter, such as ann or ann_away");
            return false;
        }

        var old = UsualNick;
        _nick = nick;
        _app.ChangeUsualNick(old, nick);
        FillInNicks();
        Tell($"Your nick is {nick}{(_app.Networks.Any(n => n.IsConnected) ? " the next time you connect" : "")}");
        return true;
    }

    // ---- What is where.

    /// <summary>A window as it is spoken when it opens.</summary>
    private string SpokenOf(Conversation window) => window != _status.Window ? window.Parts.Count > 0 ? MorePages.SpokenOf(TalkOf(window)) : window.Spoken
        : "Status" + (NetworkHere is { } network ? ", " + Wording.StateOf(network) : "") + (_status.UnreadOf(window) is > 0 and var unread && window != _shown ? $", {unread} unread" : "");

    /// <summary>What a status bar says, which is in the title of the terminal too.</summary>
    private string StatusText()
    {
        var network = NetworkHere;
        List<string> parts = [_shown == _status.Window || network is null ? _shown?.Title ?? StatusWindow.Name : (Here.IsPart ? Here.Title + " in " : "") + $"{_shown!.Title}{(Here.IsPart && _shown.Title.Length > 0 ? "" : " on " + network.Title)}"];
        if (_shown == _status.Window && network is not null)
        {
            parts.Add($"{network.Title}{(network.IsConnected ? "" : ", " + Wording.State(network.State).ToLowerInvariant())}");
        }
        else if (network is { IsConnected: false })
        {
            parts.Add(Wording.State(network.State).ToLowerInvariant());
        }

        parts.Add((network?.Nick is { Length: > 0 } nick ? nick : UsualNick) + (network?.IsAway == true ? ", away" : ""));
        if (network is { IsConnected: true, Lag: { } lag } && lag.TotalMilliseconds > _app.Preferences.LeastLag * 10)
        {
            parts.Add("lag " + Wording.Lag(lag));
        }

        if (_status.Activity(_shown!) is { Length: > 0 } activity)
        {
            parts.Add("unread: " + activity);
        }

        parts.AddRange(_app.Extensions.StatusTexts);

        return string.Join(" | ", parts);
    }

    /// <summary>
    /// Brings the title of the terminal up to date, and the status bar when there is one. The title is
    /// for everyone: screen readers read it when they are asked to, and not each time it changes.
    /// </summary>
    private void ShowStatus()
    {
        if (_shown == _status.Window && _app.IsActive && _app.IsEndShown())
        {
            _status.MarkRead();
        }

        if (IsFull && _display.HasRoom && _app.IsActive)
        {
            // Whoever sees the end of a conversation beside this one has read it.
            foreach (var pane in _splits.All.Where(p => p is { Top: null, Place.Height: > 0 } && p.Shown is { } shown && shown != _shown && shown.Unread + shown.Mentions > 0))
            {
                pane.Shown!.MarkAllRead();
            }
        }

        if (!_questions.IsAsking)
        {
            // Whoever this is a chat with can have another nick by now.
            _display.Prompt(Prompt());
        }

        var text = StatusText();
        if (text != _title)
        {
            _title = text;
            Display.Title(text + " - AppleCat");
        }

        if (IsFull)
        {
            DrawAll();
        }
        else
        {
            _display.Bar(_display.HasRoom && _display.Height >= 3 && ShowsBar ? BarRow(_display.Width) : null);
        }
    }

    private bool ShowsBar => TerminalOptions.StatusBar.IsOn(_app.Preferences);

    private void ShowStatusBar(bool shows)
    {
        _ = TerminalOptions.StatusBar.Write(_app.Preferences, shows ? "on" : "off");
        _app.ApplyPreferences();
        Tell("Status bar " + (shows ? "on" : "off"));
    }

    // ---- Going around.

    /// <summary>Goes to a window, and says where the user is when it is open already.</summary>
    private bool Go(Conversation? to, string otherwise)
    {
        if (to is null)
        {
            Tell(otherwise);
            return false;
        }

        var talk = to.Talk;
        to = _status.ViewOf(to);
        if (to == _shown && talk != Here && talk.IsPart)
        {
            // Another one in the same buffer, and the core says which.
            _app.Current = talk;
        }
        else if (to == _shown)
        {
            Tell(SpokenOf(to));
        }
        else if (to == _status.Window)
        {
            // Commands go on to the network that the user was at.
            _app.Current = (_status.Networks.FirstOrDefault(n => n == _shown?.Network) ?? (_status.Networks is [var first, ..] ? first : null))?.Server;
        }
        else
        {
            _app.Current = talk;
        }

        return true;
    }

    private bool GoToNumber(int number) => Go(_status.Numbered.ElementAtOrDefault(number - 1), $"There is no buffer {number}");

    private bool GoToLast()
    {
        var last = _status.Numbered.Contains(_before) ? _before : null;
        if (last is not null && _app.Previous is { } previous && _status.ViewOf(previous) == last)
        {
            // It has a sound of its own.
            _app.GoingBack();
        }

        return Go(last, "No other buffer was open");
    }

    /// <summary>In a buffer with several channels, what is typed goes to the next one from now on, and the core says which. False when there is no other.</summary>
    private bool TypeToNext()
    {
        if (_app.NeighborPart(1) is not { } part)
        {
            return false;
        }

        _app.Current = part;
        return true;
    }

    /// <summary>Has commands in the status buffer go to the next network. Elsewhere, goes to what was open there.</summary>
    private void GoToNextNetwork()
    {
        var all = _status.Networks;
        if (TypeToNext())
        {
            return;
        }

        if (all.Count == 0)
        {
            Tell(NoNetwork);
        }
        else if (_shown != _status.Window)
        {
            Go(_app.NeighborNetwork(1), "No other network is open");
        }
        else
        {
            var next = all[(all.ToList().IndexOf(NetworkHere!) + 1) % all.Count];
            _app.Current = next.Server;
            Tell(Wording.StateOf(next));
        }
    }

    private void TellWindows() => Tell(string.Join('\n', _status.Numbered.Index().Where(w => w.Item is not null)
        .Select(w => $"{w.Index + 1}. {SpokenOf(w.Item!)}{(w.Item == _shown ? ", open" : "")}")));

    // ---- Commands.

    /// <summary>Does what was typed, or what a key was given to do.</summary>
    /// <param name="to">Where it goes, when that isn't what is open.</param>
    private Task<bool> DoAsync(string text, ChatLine? replyTo = null, bool isKey = false, Conversation? to = null) =>
        Typed.Read(_app, text) is { } typed && (typed.IsHushed ? Hushed(typed) : Own(typed)) is { } own ? own
            : isKey ? Commands.KeyedAsync(_app, Here, text) : Commands.TypedAsync(_app, to ?? Here, text, replyTo);

    private bool _isHushed;

    /// <summary>The same without a word about it.</summary>
    private Task<bool>? Hushed(Typed typed)
    {
        _isHushed = true;
        try
        {
            return Own(typed);
        }
        finally
        {
            _isHushed = false;
        }
    }

    /// <summary>What a command does here, or null when it does what it does everywhere.</summary>
    private Task<bool>? Own(Typed typed)
    {
        var (isStatus, isNowhere) = (_shown == _status.Window, Here == _status.Window);
        Task<bool> Problem(string text)
        {
            Tell(text);
            return Task.FromResult(false);
        }

        static Task<bool> Done(bool isDone = true) => Task.FromResult(isDone);
        switch (typed.Name)
        {
            case "buffer":
                return Window(typed) is { } went ? Done(went) : null;
            case "layout" when typed.First == "SAVE":
                // The core numbers the networks too, which leaves alone what has a number.
                _status.KeepNumbers();
                return null;
            case "goto" when IsStatus(typed.Rest):
                return Done(Go(_status.Window, ""));
            case "close" or "wc" when isStatus && typed.Rest.Length == 0:
                return Problem("The status buffer stays open. /disconnect disconnects from a network, and /quit leaves AppleCat");
            case "quit":
                return QuitAsync(typed.Rest);
            case "help" when typed.Rest.TrimStart('/').Equals("quit", StringComparison.OrdinalIgnoreCase):
                Tell("/quit [REASON]. Disconnects from every network and leaves AppleCat. The reason is for the others to see. To disconnect from one network only, type /disconnect");
                return Done();
            case "help" when typed.Rest.TrimStart('/').Equals("window", StringComparison.OrdinalIgnoreCase):
                return Commands.TypedAsync(_app, Here, "/help buffer");
            case "guide":
                Watch(ReadGuideAsync(typed.Rest));
                return Done();
            case "script" or "plugin" when !typed.IsHushed && _extensions.Own(typed) is { } asked:
                return asked;
            case "nick" when typed.Rest.Length == 0:
                Tell("Your nick is " + (NetworkHere is { IsConnected: true } there ? there.Nick : UsualNick));
                return Done();
            case "nick" when NetworkHere is not { IsConnected: true }:
                return Done(ChangeNick(typed.Rest));
            case "set" when typed.First == "NICK":
                if (typed.After.Length > 0)
                {
                    return Done(ChangeNick(typed.After));
                }

                Write("nick: " + UsualNick);
                return null;
            case "connect" when typed.Rest.Length == 0 && isNowhere:
                return Problem("Type /connect and the name of a network, or its address. You have " + NamesOfNetworks());
            case "connect" when typed.Rest.Length > 0 && !_app.Networks.Any(n => n.Title.StartsWith(typed.Rest, StringComparison.OrdinalIgnoreCase)):
                return LooksLikeServer(typed.Rest) ? Commands.TypedAsync(_app, Here, "/server " + typed.Rest)
                    : Problem($"There is no network {Wording.Shorten(typed.Rest, 40)}. You have {NamesOfNetworks()}. An address works too, such as irc.example.org");
            case "unfold" when typed.Rest.Length == 0 && _shown!.Lines.LastOrDefault(l => !l.Group.IsEmpty || l.IsFolded) is { IsFolded: false } group:
                return Done(WriteEach(group));
            case "history" when typed.Rest.Length == 0:
                return EarlierAsync();
            case "version" when typed.Rest.Length == 0 && isNowhere:
                Tell("AppleCat " + ChatApp.Version);
                return Done();
            case "status_bar" when typed.First is "ON" or "OFF" or "":
                ShowStatusBar(typed.First.Length == 0 ? !ShowsBar : typed.First == "ON");
                return Done();
            default:
                return DoOwnSetting(typed) ?? (isNowhere && typed.NeedsNetwork ? Problem(NoNetwork) : null);
        }
    }

    /// <summary>Writes the lines that are together in one.</summary>
    private bool WriteEach(ChatLine group)
    {
        _gathered.Clear();
        Tell(Wording.Viewed(group).Text);
        return true;
    }

    private async Task<bool> EarlierAsync()
    {
        await WriteEarlierAsync(_shown!);
        return true;
    }

    private bool? Window(Typed typed)
    {
        if (int.TryParse(typed.Rest, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return GoToNumber(number);
        }

        if (Split(typed) is { } done)
        {
            KeepSplits();
            return done;
        }

        switch (typed.First)
        {
            case "" or "LIST":
                TellWindows();
                return true;
            case "NEXT":
                return Go(_status.Neighbor(_shown!, 1), "");
            case "PREV" or "PREVIOUS":
                return Go(_status.Neighbor(_shown!, -1), "");
            case "LAST":
                return GoToLast();
            case "GOTO" when int.TryParse(typed.After, NumberStyles.None, CultureInfo.InvariantCulture, out var wanted):
                return GoToNumber(wanted);
            case "GOTO" when IsStatus(typed.After):
                return Go(_status.Window, "");
            case "STATUS":
                return GoToStatus(typed.After);
            case "CLOSE" when typed.After.Length > 0 && char.IsAsciiDigit(typed.After[0]):
                // The core closes them by number, from here too.
                return null;
            case "MOVE" when _shown != _status.Window:
                return MoveWindow(typed.After);
            case "CLOSE" or "NUMBER" or "MOVE" or "PROTECT" when _shown == _status.Window:
                Tell("The status buffer stays open, and is always number 1");
                return false;
            default:
                return null;
        }
    }

    /// <summary>"/buffer status": the status buffer, with commands going to that network when one is named.</summary>
    private bool GoToStatus(string name)
    {
        if (name.Length == 0)
        {
            return Go(_status.Window, "");
        }

        if (_status.Networks.FirstOrDefault(n => n.Title.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } network)
        {
            Tell($"There is no network {Wording.Shorten(name, 40)}");
            return false;
        }

        _app.Current = network.Server;
        Tell(Wording.StateOf(network));
        return true;
    }

    private bool MoveWindow(string where)
    {
        var all = _status.Numbered.ToList();
        var at = all.IndexOf(_shown) + 1;
        int? to = where.ToUpperInvariant() switch
        {
            // Past the next window, which can be a few numbers away.
            "UP" or "LEFT" or "PREV" or "PREVIOUS" => all.FindLastIndex(at - 2, w => w is not null) is > 0 and var before ? before + 1 : all.Count,
            "DOWN" or "RIGHT" or "NEXT" => at < all.Count ? all.FindIndex(at, w => w is not null) + 1 : 2,
            "FIRST" => 2,
            "LAST" => all.Count,
            _ => int.TryParse(where, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 2 and <= 999 ? number : null,
        };
        if (to is not { } place)
        {
            Tell("/buffer move needs up, down, first, last or a number from 2, as the status buffer is always number 1");
            return false;
        }

        _status.Move(_shown!, place);
        Tell($"{_shown!.Title} is buffer {_status.Numbered.ToList().IndexOf(_shown) + 1}");
        return true;
    }

    private static bool IsStatus(string name) => name.Trim('(', ')').Equals("status", StringComparison.OrdinalIgnoreCase);

    internal static bool LooksLikeServer(string text) =>
        text.StartsWith('-') || text.Split(' ')[0] is var host && (host.Contains('.', StringComparison.Ordinal) || host.Contains(':', StringComparison.Ordinal) || host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

    private string NamesOfNetworks() => _app.Networks.Count == 0 ? "no networks yet" : string.Join(", ", _app.Networks.Select(n => n.Title));

    private async Task<bool> QuitAsync(string reason)
    {
        if ((_app.Preferences.AsksBeforeExit && !await _questions.AgreesAsync("Leave AppleCat?")) || !await MayLeaveAsync())
        {
            return true;
        }

        if (reason.Length > 0)
        {
            // Each is told why. One that doesn't answer isn't waited for.
            try
            {
                await Task.WhenAll(_app.Networks.Where(n => n.IsConnected).Select(n => n.DisconnectAsync(reason))).WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (TimeoutException)
            {
            }
        }

        await LeaveAsync();
        return true;
    }

    // ---- Page by page.

    /// <summary>The first and last line of the page that was written last.</summary>
    private (ChatLine First, ChatLine Last)? _page;

    /// <summary>Writes the page before or after the last one. The first is the one before what fits on the screen.</summary>
    private async Task PageAsync(int step)
    {
        if (IsFull)
        {
            await ScrollPageAsync(step);
            return;
        }

        var where = _shown!;
        var first = _page is { } known ? where.Lines.IndexOf(known.First) : -1;
        var last = _page is { } old ? where.Lines.IndexOf(old.Last) : -1;
        if (step > 0)
        {
            if (last < 0 || last + 1 >= where.Lines.Count)
            {
                _page = null;
                Tell("No newer messages");
                return;
            }

            Show(last + 1, FitsFrom(where, last + 1));
            return;
        }

        var end = first >= 0 ? first : FitsBefore(where, where.Lines.Count);
        if (end <= 0)
        {
            if (where != _status.Window && await Commands.LoadOlderAsync(_app, TalkOf(where), says: false) > 0 && _shown == where)
            {
                end = _page is { } still ? where.Lines.IndexOf(still.First) : FitsBefore(where, where.Lines.Count);
            }

            if (_shown != where)
            {
                return;
            }

            if (end <= 0 && _page is not null)
            {
                Tell("No older messages");
                return;
            }
        }

        // All of a short conversation is one page.
        if (end <= 0)
        {
            end = where.Lines.Count;
        }

        Show(FitsBefore(where, end), end);

        void Show(int from, int to)
        {
            if (from >= to)
            {
                Tell("No older messages");
                return;
            }

            _page = (where.Lines[from], where.Lines[to - 1]);
            Write($"From {Wording.Moment(where.Lines[from].Time)}:");
            for (var i = from; i < to; i++)
            {
                _display.Add(RowsOf(where.Lines[i]));
            }

            Write(to == where.Lines.Count ? "End, nothing newer" : "End of the page");
        }
    }

    /// <summary>How many rows of messages a page has. Two more say where it begins and ends.</summary>
    private int PageRows => Math.Max(3, _display.Height - (ShowsBar ? 4 : 3));

    /// <summary>The first line of a page that ends before a place.</summary>
    private int FitsBefore(Conversation where, int end)
    {
        var (at, rows) = (end, 0);
        while (at > 0 && (rows += RowsOf(where.Lines[at - 1]).Count) <= PageRows)
        {
            at--;
        }

        // One that is longer than the screen is a page by itself.
        return at == end && end > 0 ? end - 1 : at;
    }

    /// <summary>The end of a page that begins at a place.</summary>
    private int FitsFrom(Conversation where, int start)
    {
        var (at, rows) = (start, 0);
        while (at < where.Lines.Count && (rows += RowsOf(where.Lines[at]).Count) <= PageRows)
        {
            at++;
        }

        return at == start ? start + 1 : at;
    }
}
