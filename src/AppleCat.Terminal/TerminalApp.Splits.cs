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
using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Session;

namespace AppleCat.Terminal;

/// <summary>The layout with windows: the whole screen, split if the user wants, with bars, and nicks at the side.</summary>
internal sealed partial class TerminalApp
{
    /// <summary>What does the same where AppleCat has windows. They are taken for those of the terminal, as far as it has them.</summary>
    private static readonly string[] ForWindows =
        ["beside", "below", "next_split", "previous_split", "prev_split", "close_split", "swap_splits", "split_size", "grid", "row_size"];

    private static readonly string[] SplitWords =
        ["split", "unsplit", "up", "down", "left", "right", "grow", "shrink", "wider", "narrower", "balance", "zoom", "stick",
            .. ForWindows];

    private const string SplitUsage = "/buffer split, split right, or either with a number or name: shows another buffer below this one, or beside it. unsplit takes one away, and unsplit all the others. "
        + "up, down, left and right go to the one there. grow, shrink and balance change how high they are, and wider and narrower how wide. "
        + "zoom shows only this one until you type it again. stick keeps a buffer where it is, whatever else you open";

    /// <summary>What was written in a conversation that is no line of it, such as answers, by the line that it came after.</summary>
    private readonly ConditionalWeakTable<Conversation, Notes> _notes = [];
    private Splits _splits = new();

    private sealed class Notes
    {
        public List<string> First { get; } = [];

        public ConditionalWeakTable<ChatLine, List<string>> After { get; } = [];

        /// <summary>What comes after a line, or before the first.</summary>
        public List<string> Of(ChatLine? line) => line is null ? First : After.TryGetValue(line, out var there) ? there : [];
    }

    private bool IsFull => _display.IsFull;

    /// <summary>Goes by what the user chose.</summary>
    private void UseLayout()
    {
        var p = _app.Preferences;
        var wasFull = IsFull;
        _display.Use(TerminalOptions.Layout.IsOn(p), TerminalOptions.Mouse.IsOn(p) && Abilities.Now.HasMouse);
        if (IsFull == wasFull || _shown is null)
        {
            return;
        }

        if (IsFull)
        {
            // What was there the last time comes back once it is open again.
            var awaited = _splits.Active.Awaited;
            Place(_shown);
            _splits.Active.Awaited = awaited;
        }
        else
        {
            // What came in the meantime wasn't written there.
            _display.Add(_layout.Heading(SpokenOf(_shown), _display.Width));
            WriteNew(_shown);
        }
    }

    private void Note(string text)
    {
        if (_shown is not { } where)
        {
            return;
        }

        var notes = _notes.GetOrCreateValue(where);
        var all = where.Lines.Count == 0 ? notes.First : notes.After.GetOrCreateValue(where.Lines[^1]);
        all.Add(text);
        if (all.Count > 1000)
        {
            all.RemoveRange(0, 500);
        }

        if (_splits.All.FirstOrDefault(p => p.Shown == where) is { } pane)
        {
            // An answer is what the user waits for.
            pane.Top = null;
        }
    }

    // ---- What is where.

    /// <summary>Finds a place for the window that is opened: where it is already, or in the active one.</summary>
    private void Place(Conversation next)
    {
        if (_splits.All.FirstOrDefault(p => p.Shown == next || (p.Shown is null && p.Awaited == NameOf(next))) is { } there)
        {
            (_splits.Active, there.Shown, there.Awaited) = (there, next, null);
            return;
        }

        if (_splits.Active.IsStuck && _splits.Active.Shown is not null && _splits.All.FirstOrDefault(p => !p.IsStuck) is { } free)
        {
            _splits.Active = free;
        }

        (_splits.Active.Shown, _splits.Active.Awaited, _splits.Active.Top, _splits.Active.FirstNick) = (next, null, null, 0);
    }

    /// <summary>Fills those whose window is there again, and takes away those whose window was closed.</summary>
    private void LookAfterPanes()
    {
        foreach (var pane in _splits.All)
        {
            if (pane == _splits.Active && pane.Awaited is not null && !_app.MayOpen())
            {
                // Not while the user is typing there.
                continue;
            }

            if (pane.Awaited is { } awaited && _status.Numbered.FirstOrDefault(c => c is not null && NameOf(c) == awaited) is { } back && !_splits.All.Any(p => p.Shown == back))
            {
                (pane.Shown, pane.Awaited) = (back, null);
                if (pane == _splits.Active && back != _shown)
                {
                    _app.Current = back;
                }
            }
            else if (pane != _splits.Active && pane.Shown is { } closed && closed != _status.Window && !_app.Conversations.Contains(closed))
            {
                _splits.Remove(pane);
            }
        }
    }

    private (string Network, string Name) NameOf(Conversation where) => where == _status.Window ? ("", StatusWindow.Name) : (where.Network.Config.Id, where.Name);

    private void KeepSplits()
    {
        var saved = _splits.All.Count > 1 ? _splits.Save(p => p.Shown is { } shown ? NameOf(shown) : p.Awaited ?? ("", "")) : null;
        if (saved is not null || _own.Splits is not null)
        {
            _own.Splits = saved;
            _own.Save();
        }
    }

    // ---- Commands.

    /// <summary>What /buffer does with splits, or null when it is none of that.</summary>
    private bool? Split(Typed typed)
    {
        var side = typed.First switch { "UP" => Side.Up, "DOWN" => Side.Down, "LEFT" => Side.Left, "RIGHT" => Side.Right, _ => (Side?)null };
        if (!SplitWords.Contains(typed.First, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        switch (typed.First)
        {
            case "SPLIT" or "BELOW":
                return Split(typed.After);
            case "BESIDE":
                return Split("right " + typed.After);
            case "SWAP_SPLITS" or "SPLIT_SIZE" or "GRID" or "ROW_SIZE":
                Tell(SplitUsage);
                return false;
            case "NEXT_SPLIT" or "PREVIOUS_SPLIT" or "PREV_SPLIT":
                GoToNextPane(typed.First == "NEXT_SPLIT" ? 1 : -1);
                return true;
        }

        if (!IsFull || _splits.All.Count == 1)
        {
            Tell("The screen isn't split. /buffer split shows another buffer below this one");
            return false;
        }

        var cells = int.TryParse(typed.After, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        switch (typed.First)
        {
            case "UNSPLIT" when typed.After.Equals("all", StringComparison.OrdinalIgnoreCase):
                _splits.RemoveOthers();
                Tell("Only this buffer is shown");
                return true;
            case "UNSPLIT" or "CLOSE_SPLIT":
                _splits.Remove(_splits.Active);
                if (_splits.Active.Shown is null)
                {
                    if (_splits.All.FirstOrDefault(p => p.Shown is not null) is { } filled)
                    {
                        _splits.Active = filled;
                    }
                    else
                    {
                        Place(_shown!);
                    }
                }

                return GoToPane(_splits.Active);
            case "GROW" or "SHRINK" or "WIDER" or "NARROWER":
                if (!_splits.Grow(_splits.Active, typed.First is "GROW" or "WIDER" ? cells : -cells, typed.First is "WIDER" or "NARROWER"))
                {
                    Tell("There is no room for that");
                    return false;
                }

                return true;
            case "BALANCE":
                _splits.Balance();
                return true;
            case "ZOOM":
                _splits.IsZoomed = !_splits.IsZoomed;
                Tell(_splits.IsZoomed ? "Only this buffer is shown, until you type /buffer zoom again" : "All are shown again");
                return true;
            case "STICK":
                _splits.Active.IsStuck = typed.After.ToUpperInvariant() switch { "ON" => true, "OFF" => false, _ => !_splits.Active.IsStuck };
                Tell(_splits.Active.IsStuck ? $"{_shown!.Title} stays here" : $"{_shown!.Title} no longer stays here");
                return true;
            default:
                if (_splits.Neighbor(side!.Value) is not { } pane)
                {
                    Tell($"Nothing is {side switch { Side.Up => "above", Side.Down => "below", Side.Left => "to the left", _ => "to the right" }}");
                    return false;
                }

                return GoToPane(pane);
        }
    }

    private bool Split(string how)
    {
        var words = how.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isBeside = words is [var first, ..] && first.ToUpperInvariant() is "RIGHT" or "BESIDE";
        var rest = isBeside ? words[1..] : words;
        Conversation? to;
        if (rest.Length > 0)
        {
            to = int.TryParse(rest[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? _status.Numbered.ElementAtOrDefault(number - 1)
                : _app.Search(rest[0]) is [{ } found, ..] ? found : null;
            if (to is null)
            {
                Tell($"There is no buffer {rest[0]}");
                return false;
            }
        }
        else
        {
            // What the user was in before, or else the next that isn't there yet.
            to = new[] { _before }.Concat(Enumerable.Range(1, _status.Numbered.Count).Select(i => _status.Neighbor(_shown!, i)))
                .FirstOrDefault(c => c is not null && c != _shown && _status.Numbered.Contains(c) && !_splits.All.Any(p => p.Shown == c));
            if (to is null)
            {
                Tell("There is no other buffer to show");
                return false;
            }
        }

        if (!IsFull)
        {
            _ = TerminalOptions.Layout.Write(_app.Preferences, "windows");
            _app.ApplyPreferences();
        }

        if (_splits.All.FirstOrDefault(p => p.Shown == to) is { } there)
        {
            return GoToPane(there);
        }

        Arrange();
        var place = _splits.Active.Place;
        if (isBeside ? place.Width < (2 * Splits.LeastWidth) + 1 : place.Height < 2 * Splits.LeastHeight)
        {
            Tell("There is no room for another one");
            return false;
        }

        _splits.Split(isBeside).Shown = to;
        return GoToPane(_splits.Active);
    }

    private bool GoToPane(Pane pane)
    {
        if (pane.Shown is not { } there)
        {
            // What is typed goes to what is open, so nothing else may look as if it were.
            Tell($"{pane.Awaited?.Name ?? "That window"} isn't open yet");
            return false;
        }

        _splits.Active = pane;
        return there == _shown || Go(there, "");
    }

    private void GoToNextPane(int step)
    {
        if (!IsFull || _splits.All.Count == 1)
        {
            Tell("The screen isn't split");
            return;
        }

        var next = _splits.Next(step, p => p.Shown is not null);
        if (next == _splits.Active)
        {
            Tell("No other buffer is open yet");
            return;
        }

        GoToPane(next);
    }

    // ---- Scrolling.

    /// <summary>A page back or on. More is loaded at the beginning.</summary>
    private async Task ScrollPageAsync(int step)
    {
        var (pane, where) = (_splits.Active, _shown!);
        var rows = Math.Max(1, _app.Preferences.ScrollsHalfPages ? pane.Rows / 2 : pane.Rows - 1) * step;
        if (Scroll(pane, rows) || step > 0)
        {
            return;
        }

        if (where != _status.Window && await Commands.LoadOlderAsync(_app, TalkOf(where), says: false) > 0 && _shown == where)
        {
            Scroll(pane, rows);
        }
        else if (_shown == where)
        {
            SpeakOnly("No older messages");
        }
    }

    /// <summary>Moves what a pane shows by so many rows, down or, below 0, up. False when it is at the end of that already.</summary>
    private bool Scroll(Pane pane, int rows)
    {
        if (pane.Shown is not { } where || rows == 0)
        {
            return false;
        }

        var (line, row) = pane.Top ?? pane.Drawn;
        var at = line is null ? -1 : where.Lines.IndexOf(line);
        if ((line is not null && at < 0) || (rows > 0 && pane.Top is null))
        {
            return false;
        }

        var before = (at, row);
        row += rows;
        while (row < 0 && at >= 0)
        {
            at--;
            row += BlockOf(where, at, WidthOf(pane)).Count;
        }

        for (; row > 0 && at < where.Lines.Count && BlockOf(where, at, WidthOf(pane)).Count is var count && row >= count; at++)
        {
            row -= count;
        }

        (at, row) = (Math.Min(at, where.Lines.Count - 1), Math.Max(0, row));
        pane.Top = (at < 0 ? null : where.Lines[at], row);
        return (at, row) != before;
    }

    /// <summary>Has a line where it can be seen, with something before it.</summary>
    private void ScrollTo(Pane pane, ChatLine line)
    {
        if (pane.Shown is { } where && where.Lines.Contains(line))
        {
            pane.Top = (line, 0);
            Scroll(pane, -(pane.Rows / 3));
        }
    }

    /// <summary>Has a line where it can be seen, and leaves everything as it is when it is there already.</summary>
    private void Reveal(Pane pane, ChatLine line)
    {
        if (pane.Shown is not { } where || where.Lines.IndexOf(line) is not (>= 0 and var at))
        {
            return;
        }

        var (first, row) = pane.Top ?? pane.Drawn;
        var from = first is null ? -1 : where.Lines.IndexOf(first);
        if (at < from || (at == from && row > 0) || at > where.Lines.Count - 1 - pane.Below)
        {
            ScrollTo(pane, line);
        }
    }

    private void GoToEnd()
    {
        _splits.Active.Top = null;
        _marksReading = false;
        if (!IsFull)
        {
            Read(1_000_000);
        }
    }

    private void ScrollNicks(int step)
    {
        var pane = _splits.Active;
        var count = TalkIn(pane)?.People.Count ?? 0;
        pane.FirstNick = Math.Clamp(pane.FirstNick + (step * Math.Max(1, pane.Rows - 1)), 0, Math.Max(0, count - pane.Rows));
    }

    // ---- The mouse.

    /// <summary>A click or the wheel, as in ESC [ &lt; 0 ; 12 ; 5 M. False for any other key.</summary>
    private bool TakeMouse(byte[] key)
    {
        if (key is not [0x1B, (byte)'[', (byte)'<', .., (byte)'M' or (byte)'m'])
        {
            return false;
        }

        var numbers = System.Text.Encoding.ASCII.GetString(key.AsSpan(3, key.Length - 4)).Split(';');
        if (IsFull && key[^1] == 'M' && numbers.Length == 3 && int.TryParse(numbers[0], out var button) && int.TryParse(numbers[1], out var x) && int.TryParse(numbers[2], out var y)
            && _splits.All.FirstOrDefault(p => p.Place.Has(x - 1, y - 1)) is { } pane)
        {
            switch (button)
            {
                case 0:
                    GoToPane(pane);
                    break;
                case 64 when NickWidthOf(pane) is > 0 and var nicks && x - 1 >= pane.Place.X + pane.Place.Width - nicks:
                    pane.FirstNick = Math.Max(0, pane.FirstNick - 3);
                    break;
                case 65 when NickWidthOf(pane) is > 0 and var nicks && x - 1 >= pane.Place.X + pane.Place.Width - nicks:
                    pane.FirstNick = Math.Clamp(pane.FirstNick + 3, 0, Math.Max(0, TalkIn(pane)!.People.Count - pane.Rows));
                    break;
                case 64 or 65:
                    Scroll(pane, button == 64 ? -3 : 3);
                    break;
            }
        }

        return true;
    }

    // ---- Drawing.

    /// <summary>The rows of a line and of what was written after it. Before the first line is -1.</summary>
    private List<string> BlockOf(Conversation where, int at, int width)
    {
        var line = at < 0 ? null : where.Lines[at];
        List<string> rows = line is null ? []
            : _layout.Rows(line, (_status.NetworkOf(line) ?? ChatApp.HomeOf(where, line).Network).Rules, width, where == _status.Window ? _status.OriginOf(line) : "", _status.NetworkOf(line) ?? ChatApp.HomeOf(where, line).Network);
        if (line is not null && _marksReading && line == _reading && where == _shown)
        {
            rows = [.. rows.Select(r => Frame.Marked(r, width))];
        }

        if (_notes.TryGetValue(where, out var notes))
        {
            rows.AddRange(notes.Of(line).SelectMany(n => _layout.Rows(n, width)));
        }

        return rows;
    }

    /// <summary>How wide the nicks at the side are, or 0 when they aren't there.</summary>
    /// <summary>The channel or chat that a part of the screen is about, which in a buffer with several is the one to type to.</summary>
    private Conversation? TalkIn(Pane pane) => pane.Shown is { } shown && shown != _status.Window ? TalkOf(shown) : pane.Shown;

    private int NickWidthOf(Pane pane) => TalkIn(pane) is { Kind: ConversationKind.Channel } && TerminalOptions.NickList.IsOn(_app.Preferences)
        && TerminalOptions.WidthOf(_app.Preferences) is var width && pane.Place.Width - width - 1 >= 30 ? width : 0;

    private int WidthOf(Pane pane) => Math.Max(1, pane.Place.Width - (NickWidthOf(pane) is > 0 and var nicks ? nicks + 1 : 0));

    private bool HasBar => ShowsBar && _display.Height >= 4;

    /// <summary>The line at the very top, which is about where the user is, however the screen is split.</summary>
    private bool HasTop => IsFull && TerminalOptions.TopicBar.IsOn(_app.Preferences) && _display.Height >= 5;

    private void Arrange()
    {
        var top = HasTop ? 1 : 0;
        _splits.Arrange(new(0, top, _display.Width, Math.Max(1, _display.Height - top - (HasBar ? 2 : 1))));
    }

    private void DrawAll()
    {
        LookAfterPanes();
        var (width, height) = (_display.Width, _display.Height);
        var rows = Enumerable.Range(0, height - 1).Select(_ => new List<(int X, string Text, int Width)>()).ToList();
        var moving = new List<(int Top, int Count)>();
        Arrange();
        foreach (var pane in _splits.All.Where(p => p.Place is { Width: > 0, Height: > 0 }))
        {
            DrawPane(pane, rows, moving);
        }

        foreach (var line in _splits.Lines)
        {
            for (var y = line.Y; y < line.Y + line.Height; y++)
            {
                rows[y].Add((line.X, Letters.Beside, 1));
            }
        }

        if (HasTop)
        {
            rows[0].Add((0, _paint.Row(PartsRow(TerminalOptions.TopPartsOf(_app.Preferences)), width), width));
        }

        if (HasBar)
        {
            rows[^1].Add((0, BarRow(width), width));
        }

        _display.Draw([.. rows.Select(r => Frame.Beside([.. r.OrderBy(p => p.X).Select(p => (p.Text, p.Width))]))], moving);
    }

    private void DrawPane(Pane pane, List<List<(int X, string Text, int Width)>> rows, List<(int Top, int Count)> moving)
    {
        var place = pane.Place;
        var (top, count) = (place.Y, place.Height);
        if (_splits.All.Count > 1 && !_splits.IsZoomed && count >= 2)
        {
            count--;
            rows[top + count].Add((place.X, _paint.Row(TitleOf(pane), place.Width), place.Width));
        }

        pane.Rows = count;
        var (width, nicks) = (WidthOf(pane), NickWidthOf(pane));
        var lines = LinesOf(pane, width, count);
        for (var i = 0; i < count; i++)
        {
            rows[top + i].Add((place.X, lines[i], width));
        }

        if (nicks > 0)
        {
            var people = TalkIn(pane)!.People;
            pane.FirstNick = Math.Clamp(pane.FirstNick, 0, Math.Max(0, people.Count - count));
            for (var i = 0; i < count; i++)
            {
                rows[top + i].Add((place.X + width, Letters.Beside, 1));
                rows[top + i].Add((place.X + width + 1, pane.FirstNick + i < people.Count ? _paint.Row(_layout.Nick(people[pane.FirstNick + i]), nicks, fills: false) : "", nicks));
            }
        }
        else if (place.Width == _display.Width)
        {
            moving.Add((top, count));
        }
    }

    /// <summary>What is on the line below a pane. The active one has signs around its name, so that it isn't told by color alone.</summary>
    private List<Piece> TitleOf(Pane pane)
    {
        var isActive = pane == _splits.Active;
        var plain = BarColors.Look(_paint, _app.Preferences, BarPart.Plain);
        var name = pane.Shown is { } shown ? $"{_status.Numbered.ToList().IndexOf(shown) + 1} {shown.Title}" : pane.Awaited?.Name ?? "";
        return
        [
            new(isActive ? $"[{name}]" : $" {name} ", plain with { IsBold = isActive }),
            new((pane.IsStuck ? " stays" : "") + (pane.Top is not null ? $" {MoreOf(pane)}" : ""), plain),
        ];
    }

    private static string MoreOf(Pane pane) => pane.Below > 0 ? $"-- {Wording.Count(pane.Below, "line", "lines")} more --" : "-- more --";

    /// <summary>The rows of messages that a pane has room for. Those of a short conversation are at the bottom.</summary>
    private List<string> LinesOf(Pane pane, int width, int count)
    {
        var rows = new List<string>();
        if (pane.Shown is { } where)
        {
            var from = pane.Top is { Line: { } line } ? where.Lines.IndexOf(line) : -1;
            if (pane.Top is { } top && (top.Line is null || from >= 0))
            {
                var at = from;
                for (; at < where.Lines.Count && rows.Count < count; at++)
                {
                    var block = BlockOf(where, at, width);
                    rows.AddRange(at == from ? block.Skip(Math.Min(top.Row, Math.Max(0, block.Count - 1))) : block);
                }

                if (at < where.Lines.Count || rows.Count > count)
                {
                    (pane.Drawn, pane.Below) = (top, where.Lines.Count - at);
                    rows.RemoveRange(count, rows.Count - count);
                    return rows;
                }
            }

            // At the end, and new lines come in there.
            (pane.Top, pane.Below) = (null, 0);
            rows.Clear();
            var first = where.Lines.Count;
            while (rows.Count < count && first >= 0)
            {
                first--;
                rows.InsertRange(0, BlockOf(where, first, width));
            }

            var above = Math.Max(0, rows.Count - count);
            pane.Drawn = (first < 0 ? null : where.Lines[first], above);
            rows.RemoveRange(0, above);
        }

        rows.InsertRange(0, Enumerable.Repeat("", count - rows.Count));
        return rows;
    }

    // ---- The status bar and the top line.

    private string BarRow(int width) => _paint.Row(PartsRow(TerminalOptions.PartsOf(_app.Preferences)), width);

    private List<Piece> PartsRow(IReadOnlyList<string> parts)
    {
        var plain = BarColors.Look(_paint, _app.Preferences, BarPart.Plain);
        List<Piece> pieces = [];
        void Add(string text)
        {
            if (text.Length > 0)
            {
                pieces.Add(new((pieces.Count > 0 ? " | " : "") + text, plain));
            }
        }

        var (network, open, talk) = (NetworkHere, _shown!, Writes!);
        foreach (var part in parts)
        {
            switch (part)
            {
                case TerminalOptions.Topic when talk is { Kind: ConversationKind.Channel, Topic.Length: > 0 }:
                    if (pieces.Count > 0)
                    {
                        pieces.Add(new(" | ", plain));
                    }

                    pieces.AddRange(_layout.Topic(talk, plain));
                    break;
                case TerminalOptions.Topic:
                    Add(talk.Title);
                    break;
                case "time":
                    Add(_app.Clock.GetLocalNow().ToString("t", CultureInfo.CurrentCulture));
                    break;
                case "window":
                    Add($"{_status.Numbered.ToList().IndexOf(open) + 1} {open.Title}{(talk.IsPart ? ": " + talk.Title : "")}");
                    break;
                case "network" when network is not null:
                    Add(network.Title + (network.IsConnected ? "" : ", " + Wording.State(network.State).ToLowerInvariant()));
                    break;
                case "nick":
                    Add((network?.Nick is { Length: > 0 } nick ? nick : UsualNick) + (network?.IsAway == true ? ", away" : ""));
                    break;
                case "modes" when talk.Kind == ConversationKind.Channel && talk.KnowsModes:
                    Add(talk.ModeText);
                    break;
                case "lag" when network is { IsConnected: true, Lag: { } lag } && lag.TotalMilliseconds > _app.Preferences.LeastLag * 10:
                    Add("lag " + Wording.Lag(lag));
                    break;
                case "typing":
                    Add(talk.TypingText);
                    break;
                case "activity":
                    var all = _status.Unread(open).Where(w => !IsFull || _splits.All.All(p => p.Shown != w.Window || p.Place.Width == 0 || p.Top is not null)).ToList();
                    if (all.Count > 0)
                    {
                        Add("unread: ");
                        foreach (var (i, (number, window, wantsUser)) in all.Index())
                        {
                            pieces.Add(new($"{(i > 0 ? ", " : "")}", plain));
                            pieces.Add(new($"{number} {window.Title}{(wantsUser ? "!" : "")}", BarColors.Look(_paint, _app.Preferences, wantsUser ? BarPart.Mention : BarPart.Message)));
                        }
                    }

                    break;
                case "scripts":
                    foreach (var text in _app.Extensions.StatusTexts)
                    {
                        Add(text);
                    }

                    break;
                case "more" when IsFull && _splits.Active.Top is not null:
                    Add(MoreOf(_splits.Active));
                    break;
            }
        }

        return pieces;
    }
}
