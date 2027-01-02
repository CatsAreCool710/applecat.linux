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
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;

namespace AppleCat.Terminal;

/// <summary>The layout with windows: the whole screen, split if the user wants, with bars, and nicks at the side.</summary>
internal sealed partial class TerminalApp
{
    /// <summary>What does the same where AppleCat has windows.</summary>
    private static readonly string[] ForWindows = ["beside", "below", "next_split", "previous_split", "prev_split", "close_split"];

    /// <summary>The lists at the sides, which /buffer shows, hides and resizes.</summary>
    private static readonly string[] SideWords = ["nicks", "buffers"];

    private static readonly string[] SplitWords =
        ["split", "unsplit", "up", "down", "left", "right", "grow", "shrink", "wider", "narrower", "balance", "zoom", "stick",
            .. SideWords, .. ForWindows];

    /// <summary>What was written in a conversation that is no line of it, such as answers, by the line that it came after.</summary>
    private readonly ConditionalWeakTable<Conversation, Notes> _notes = [];
    private Splits _splits = new();

    private readonly SoundCaption _caption;

    internal sealed class SoundCaption
    {
        private readonly ChatApp _app;
        private string _text = "";
        private long _at;

        public SoundCaption(ChatApp app)
        {
            _app = app;
            app.Sounded += sound => Show(Sounds.Of(sound).Name);
            app.SoundTried += (sound, _) => Show(Sounds.Of(sound).Name);
            app.FileSounded += (_, about) => Show(Wording.Shorten(about, 100));
            app.PreferencesChanged += () =>
            {
                if (!app.Preferences.ShowsSounds)
                {
                    _text = "";
                }
            };
        }

        private void Show(string name)
        {
            if (_app.Preferences.ShowsSounds)
            {
                _text = "Sound: " + name;
                _at = _app.Clock.GetTimestamp();
            }
        }

        public string Text => _app.Preferences.ShowsSounds && _app.Clock.GetElapsedTime(_at) < TimeSpan.FromSeconds(5) ? _text : "";
    }

    internal sealed class Notes
    {
        /// <summary>Messages that were only written once more, for a screen reader that has nothing else to read, and where each is.</summary>
        private readonly List<(List<IReadOnlyList<ChatLine>> In, IReadOnlyList<ChatLine> Note)> _again = [];

        private sealed record Wrapped(LineLayout Layout, int Width, int Count, List<string> Rows);

        private readonly ConditionalWeakTable<List<IReadOnlyList<ChatLine>>, Wrapped> _wrapped = [];

        /// <param name="rowsOf">Lays out a message that is written again.</param>
        public List<string> Rows(ChatLine? line, LineLayout layout, ServerRules rules, int width, Func<ChatLine, List<string>>? rowsOf = null)
        {
            var notes = Of(line);
            if (notes.Count == 0)
            {
                return [];
            }

            if (!_wrapped.TryGetValue(notes, out var saved) || saved.Layout != layout || saved.Width != width || saved.Count != notes.Count)
            {
                saved = new(layout, width, notes.Count, [.. notes.SelectMany(n => n).SelectMany(n => rowsOf is not null && _again.Exists(a => a.Note[0] == n) ? rowsOf(n) : layout.Rows(n, rules, width))]);
                _wrapped.AddOrUpdate(notes, saved);
            }

            return saved.Rows;
        }

        /// <summary>Writes a message again below the others, where it is new on the screen.</summary>
        public void AddAgain(Pane pane, ChatLine line, Func<int> height)
        {
            IReadOnlyList<ChatLine> note = [line];
            _again.Add((Add(pane, note, isAnswer: true, height), note));
        }

        /// <summary>Takes those away, when nobody is there any more to whom it would look as if something else came.</summary>
        public void ForgetAgain()
        {
            foreach (var (there, note) in _again)
            {
                there.Remove(note);
                _wrapped.Remove(there);
            }

            _again.Clear();
        }

        /// <returns>Where it is now.</returns>
        public List<IReadOnlyList<ChatLine>> Add(Pane pane, IReadOnlyList<ChatLine> lines, bool isAnswer, Func<int> height)
        {
            var all = pane.Shown?.Lines.LastOrDefault() is { } line ? After.GetOrCreateValue(line) : First;
            if (all.Count >= 1000)
            {
                all.RemoveRange(0, 500);
                _wrapped.Remove(all);
            }

            // An answer is one note, even when it fills many screens.
            var first = isAnswer ? height() : 0;
            all.Add(lines);
            AfterNote(pane, isAnswer, first, isAnswer ? height() - first : 0);
            return all;
        }

        public List<IReadOnlyList<ChatLine>> First { get; } = [];

        public ConditionalWeakTable<ChatLine, List<IReadOnlyList<ChatLine>>> After { get; } = [];

        /// <summary>What comes after a line, or before the first.</summary>
        public List<IReadOnlyList<ChatLine>> Of(ChatLine? line) => line is null ? First : After.TryGetValue(line, out var there) ? there : [];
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
            _app.LookedAgain();
        }
    }

    /// <summary>What AppleCat says looks like all other lines, with the time as the user wants it.</summary>
    private IReadOnlyList<ChatLine> LinesFor(string text) => LinesFor(text, _app.Wording, _app.Clock.GetUtcNow());

    internal static IReadOnlyList<ChatLine> LinesFor(string text, Wording wording, DateTimeOffset now) =>
        [.. text.ReplaceLineEndings("\n").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => ChatLine.Saying(wording, l.TrimEnd(), now))];

    private void Note(string text, bool isAnswer, bool urgent)
    {
        if (_shown is not { } where)
        {
            return;
        }

        var pane = _splits.Active;
        var wasAbove = pane.Top is not null;
        _notes.GetOrCreateValue(where).Add(pane, LinesFor(text), isAnswer, () => HeightOfLast(pane, where));
        if (!isAnswer)
        {
            Arrived(pane, urgent ? text : "");
        }
        else if (wasAbove && pane.Top is null)
        {
            _app.LookedAgain();
        }
    }

    private string _toldInPlace = "";

    private int HeightOfLast(Pane pane, Conversation where) => BlockOf(where, where.Lines.Count - 1, WidthOf(pane)).Count;

    /// <summary>A message that the user went to, as the plain layout writes it. Nothing else moves, so that only this is read.</summary>
    private void NoteAgain(ChatLine line)
    {
        var (pane, where) = (_splits.Active, _shown!);
        var wasAbove = pane.Top is not null;
        _notes.GetOrCreateValue(where).AddAgain(pane, line, () => HeightOfLast(pane, where));
        if (wasAbove && pane.Top is null)
        {
            _app.LookedAgain();
        }
    }

    /// <summary>Tells something without going away from where the user reads back: in the row below the messages.</summary>
    private async Task TellInPlaceAsync(Pane pane, string text)
    {
        _toldInPlace = text;
        if (pane.Notice == text && _readers.IsThere)
        {
            // It is there already, so nobody would read it again.
            SpeakRead(text);
            return;
        }

        if (pane.Notice.Length > 0 && !_readers.IsThere)
        {
            // Some compare the screen with how it was, and say only the letters that differ (see PutChoice).
            pane.Notice = " ";
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }

        if (pane.Top is not null)
        {
            pane.Notice = text;
            Speak(text, interrupts: true);
        }
    }

    internal static void AfterNote(Pane pane, bool isAnswer, int first, int rows)
    {
        if (!isAnswer)
        {
            return;
        }

        // A list and the question just after it are one answer until the screen is drawn.
        var line = pane.Shown?.Lines.LastOrDefault();
        if (pane.Pending is { } start && start.Line == line && start.Row <= first)
        {
            rows += first - start.Row;
            first = start.Row;
        }

        pane.Top = null;
        pane.Pending = (line, first);
        if (rows > pane.Rows)
        {
            pane.Top = (line, first);
            pane.Answer = (line, first, first + rows);
        }
    }

    internal static void FollowPosition(ChatApp app, StatusWindow status, Func<Splits> splits, Func<bool> full, Func<ChatLine?> reading, Func<bool>? hasRoom = null)
    {
        // When Current changes, the core looks before the terminal has changed panes.
        bool Above(Conversation where) => splits().All.Any(p => p.Shown == where && p.Top is not null);
        bool IsRead(Conversation where) => reading() is { } line && where.Lines.Contains(line);
        app.IsEndShown = () => hasRoom?.Invoke() != false && (!full() || !Above(status.ViewOf(app.Current)));
        app.IsBeingReadAbove = where => IsRead(where) || (full() && Above(status.ViewOf(where)));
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
            Watch(SaveOwnAsync());
        }
    }

    private async Task SaveOwnAsync()
    {
        if (await _own.SaveAsync() is { } problem)
        {
            Tell("Terminal settings couldn't be saved: " + problem);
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
            case "NICKS" or "BUFFERS":
                return ChangeList(typed.First == "NICKS", typed.After);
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
        var wasAbove = pane.Top is not null;
        var page = pane.Rows - Math.Max(1, pane.HintRows);
        var rows = Math.Max(1, _app.Preferences.ScrollsHalfPages ? Math.Min(page, pane.Rows / 2) : page) * step;
        if (Scroll(pane, rows) || step > 0)
        {
            if (pane.Notice == _toldInPlace)
            {
                // It was about where the user was.
                pane.Notice = "";
            }

            return;
        }

        var loaded = where == _status.Window ? 0 : await Commands.LoadOlderAsync(_app, TalkOf(where), says: false);
        if (_shown != where)
        {
            return;
        }

        if (loaded > 0)
        {
            Scroll(pane, rows);
            return;
        }

        var problem = loaded < 0 ? "Older messages can't be read" : "No older messages";
        if (wasAbove && pane.Top is not null)
        {
            await TellInPlaceAsync(pane, problem);
        }
        else
        {
            // All of it is on the screen, and there is room below it.
            Tell(problem);
        }
    }

    /// <summary>Moves what a pane shows by so many rows, down or, below 0, up. False when it is at the end of that already.</summary>
    private bool Scroll(Pane pane, int rows) => Scroll(pane, rows, at => BlockOf(pane.Shown!, at, WidthOf(pane)));

    internal static bool Scroll(Pane pane, int rows, Func<int, List<string>> blockAt)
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
            row += blockAt(at).Count;
        }

        for (; row > 0 && at < where.Lines.Count && blockAt(at).Count is var count && row >= count; at++)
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
        if (IsFull)
        {
            _app.LookedAgain();
        }
        else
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

    internal sealed record MouseRow(object Item, Action Open);

    internal sealed class SplitMouse(Func<int, int, Action<int, int>?> gripAt, Func<int, int, MouseRow?> rowAt, Action keep)
    {
        private Action<int, int>? _drags;
        private bool _wasDragged;
        private bool _held;
        private (int X, int Y) _pressedAt;
        private object? _pressed;

        /// <summary>False for the wheel away from a line, which scrolls as usual.</summary>
        public bool Take(int button, int x, int y, bool isLetGo)
        {
            const int moving = 32;
            if (button is not (0 or moving))
            {
                Cancel();
                if (!isLetGo && button is 64 or 65 && gripAt(x, y) is { } move)
                {
                    var step = button == 64 ? -1 : 1;
                    move(x + step, y + step);
                    keep();
                    return true;
                }

                return isLetGo;
            }

            if (_drags is { } drags)
            {
                if (_held && !isLetGo && button == 0)
                {
                    _wasDragged = true;
                }

                if (_wasDragged || (x, y) != _pressedAt)
                {
                    _wasDragged = true;
                    drags(x, y);
                    if (isLetGo)
                    {
                        Cancel();
                    }
                }
                else if (isLetGo)
                {
                    _held = true;
                }

                return true;
            }

            if (isLetGo)
            {
                var pressed = _pressed;
                _pressed = null;
                if (pressed is not null && y == _pressedAt.Y && rowAt(x, y) is { } row && Equals(pressed, row.Item))
                {
                    row.Open();
                }
            }
            else if (button == 0)
            {
                _pressedAt = (x, y);
                _drags = gripAt(x, y);
                _pressed = _drags is null ? rowAt(x, y)?.Item : null;
            }

            return true;
        }

        public void Cancel()
        {
            _pressed = null;
            _drags = null;
            _held = false;
            if (_wasDragged)
            {
                _wasDragged = false;
                keep();
            }
        }
    }

    private SplitMouse? _mouse;

    /// <summary>A click, a move with the button down, or the wheel, as in ESC [ &lt; 0 ; 12 ; 5 M. False for any other key.</summary>
    private bool TakeMouse(byte[] key)
    {
        if (key is not [0x1B, (byte)'[', (byte)'<', .., (byte)'M' or (byte)'m'])
        {
            _mouse?.Cancel();
            return false;
        }

        var numbers = System.Text.Encoding.ASCII.GetString(key.AsSpan(3, key.Length - 4)).Split(';');
        if (IsFull && _display.HasRoom && numbers.Length == 3 && int.TryParse(numbers[0], out var button) && int.TryParse(numbers[1], out var x) && int.TryParse(numbers[2], out var y))
        {
            Mouse(button, x - 1, y - 1, isLetGo: key[^1] == 'm');
        }

        return true;
    }

    private MouseRow? RowAt(int x, int y)
    {
        if (_buffersPlace.Has(x, y))
        {
            return _status.Numbered.ElementAtOrDefault(_firstBuffer + y - _buffersPlace.Y) is { } there
                ? new(there, () => Go(there, "")) : null;
        }

        if (_splits.All.FirstOrDefault(p => p.Place.Has(x, y)) is not { } pane)
        {
            return null;
        }

        if (InNicks(pane, x, y) && TalkIn(pane) is { } channel && channel.People.ElementAtOrDefault(pane.FirstNick + y - pane.Place.Y) is { } person
            && !channel.Network.Names.Equals(person.Nick, channel.Network.Nick))
        {
            return new((pane, channel, person, person.Nick), () =>
            {
                if (GoToPane(pane))
                {
                    Go(channel.Network.OpenChat(person.Nick), "");
                }
            });
        }

        return new(pane, () => GoToPane(pane));
    }

    private bool InNicks(Pane pane, int x, int y) => NickWidthOf(pane) is > 0 and var nicks
        && x >= pane.Place.X + pane.Place.Width - nicks && y < pane.Place.Y + pane.Rows;

    private void Mouse(int button, int x, int y, bool isLetGo)
    {
        _mouse ??= new(GripAt, RowAt, () =>
        {
            KeepSplits();
            _app.ApplyPreferences();
        });
        if (_mouse.Take(button, x, y, isLetGo) || button is not (64 or 65))
        {
            return;
        }

        var rows = button == 64 ? -3 : 3;
        if (_buffersPlace.Has(x, y))
        {
            _firstBuffer = Math.Clamp(_firstBuffer + rows, 0, Math.Max(0, _status.Numbered.Count - _buffersPlace.Height));
        }
        else if (_splits.All.FirstOrDefault(p => p.Place.Has(x, y)) is { } pane)
        {
            if (InNicks(pane, x, y))
            {
                pane.FirstNick = Math.Clamp(pane.FirstNick + rows, 0, Math.Max(0, TalkIn(pane)!.People.Count - pane.Rows));
            }
            else
            {
                Scroll(pane, rows);
            }
        }
    }

    /// <summary>What is moved when the mouse is dragged from a place, or null where there is nothing to take hold of.</summary>
    private Action<int, int>? GripAt(int x, int y)
    {
        if (_buffersPlace.Width > 0 && x == _buffersPlace.Width && y >= _buffersPlace.Y && y < _buffersPlace.Y + _buffersPlace.Height)
        {
            return (toX, _) => Widen(TerminalOptions.BufferListWidth, toX, MostForBuffers);
        }

        if (_splits.All.FirstOrDefault(p => p.Place.Has(x, y)) is { } pane && NickWidthOf(pane) is > 0 and var nicks
            && x == pane.Place.X + pane.Place.Width - nicks - 1 && y < pane.Place.Y + pane.Rows)
        {
            return (toX, _) => Widen(TerminalOptions.NickListWidth, pane.Place.X + pane.Place.Width - toX - 1, MostForNicks(pane));
        }

        return _splits.Grip(x, y);
    }

    // ---- The lists at the sides.

    /// <summary>With less room for messages, there is no list beside them.</summary>
    private const int LeastBesideList = 30;

    /// <summary>Where the buffers are, or nowhere.</summary>
    private Area _buffersPlace;
    private int _firstBuffer;

    /// <summary>The open buffer when the list was drawn last. It is only looked for in the list when that changes, so that the wheel can go elsewhere.</summary>
    private Conversation? _listed;

    private int MostForBuffers => _display.Width - 1 - Math.Max(LeastBesideList, _splits.WidthNeeded);

    private static int MostForNicks(Pane pane) => pane.Place.Width - 1 - LeastBesideList;

    internal static int ListWidth(int now, string how, int step, int most)
    {
        if (how == "WIDER" && now >= most)
        {
            return now;
        }

        step = Math.Min(step, TerminalOptions.MostWidth);
        var width = how switch { "WIDER" => now + step, "NARROWER" => now - step, _ => step };
        return Math.Clamp(width, TerminalOptions.LeastWidth, Math.Clamp(most, TerminalOptions.LeastWidth, TerminalOptions.MostWidth));
    }

    /// <summary>Makes a list so many letters wide, as far as there is room. False when it is that already.</summary>
    private bool Widen(NamedSetting<Preferences> setting, int step, int most, string how = "")
    {
        var now = setting.WidthOf(_app.Preferences);
        var width = ListWidth(now, how, step, most);
        if (width == now)
        {
            return false;
        }

        _ = setting.Write(_app.Preferences, width.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>/buffer nicks and /buffer buffers, which show a list, hide it, or make it wider or narrower.</summary>
    private bool ChangeList(bool isNicks, string how)
    {
        var (shows, width, name) = isNicks ? (TerminalOptions.NickList, TerminalOptions.NickListWidth, "Nicks") : (TerminalOptions.BufferList, TerminalOptions.BufferListWidth, "Buffers");
        var words = how.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isNumber = int.TryParse(words.ElementAtOrDefault(words is ["WIDER" or "NARROWER", ..] ? 1 : 0), NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        var isOn = shows.IsOn(_app.Preferences);
        switch (words)
        {
            case [] or ["ON"] or ["OFF"]:
                isOn = words is [] ? !isOn : words[0] == "ON";
                break;
            case ["WIDER" or "NARROWER"] or ["WIDER" or "NARROWER", _] or [_] when isNumber || words is ["WIDER" or "NARROWER"]:
                var now = width.WidthOf(_app.Preferences);
                var step = isNumber ? number : 2;
                Arrange();
                var most = isNicks ? MostForNicks(_splits.Active) : MostForBuffers;
                if (!Widen(width, step, most, words[0]))
                {
                    Tell(words[0] == "NARROWER" ? "That is as narrow as it gets" : words[0] == "WIDER" ? "There is no room for that" : $"{name} at the side: {LettersOf(now)} wide");
                    return isNumber && words.Length == 1;
                }

                isOn = true;
                break;
            default:
                Tell($"/buffer {name.ToLowerInvariant()} takes on, off, wider, narrower or a number of letters");
                return false;
        }

        _ = shows.Write(_app.Preferences, isOn ? "on" : "off");
        if (isOn && !IsFull)
        {
            _ = TerminalOptions.Layout.Write(_app.Preferences, "windows");
        }

        _app.ApplyPreferences();
        Arrange();
        var hasRoom = !isOn || (isNicks ? NickWidthOf(_splits.Active) > 0 || TalkIn(_splits.Active) is not { Kind: ConversationKind.Channel } : _buffersPlace.Width > 0);
        Tell(!isOn ? $"{name} at the side off" : $"{name} at the side on, {LettersOf(width.WidthOf(_app.Preferences))} wide{(hasRoom ? "" : ". The terminal is too narrow to show them")}");
        return true;
    }

    private static string LettersOf(int count) => Wording.Count(count, "letter", "letters");

    private void DrawBuffers(List<List<(int X, string Text, int Width)>> rows)
    {
        var place = _buffersPlace;
        if (place.Width == 0)
        {
            return;
        }

        var all = _status.Numbered;
        if (_listed != _shown)
        {
            _listed = _shown;
            var at = all.ToList().IndexOf(_shown);
            _firstBuffer = at < _firstBuffer ? at : Math.Max(_firstBuffer, at - place.Height + 1);
        }

        _firstBuffer = Math.Clamp(_firstBuffer, 0, Math.Max(0, all.Count - place.Height));
        for (var i = 0; i < place.Height; i++)
        {
            var number = _firstBuffer + i + 1;
            var text = all.ElementAtOrDefault(number - 1) is { } buffer
                ? _paint.Row(BufferRow(number, buffer.Title, buffer == _shown, _status.UnreadOf(buffer), _status.MentionsOf(buffer), place.Width), place.Width, fills: buffer == _shown) : "";
            rows[place.Y + i].Add((0, text, place.Width));
            rows[place.Y + i].Add((place.Width, Letters.Beside, 1));
        }
    }

    /// <summary>
    /// A buffer in the list, such as "3 #cats 12" with 12 unread, or "4 ann 1!" where someone wants the user. The open one has
    /// signs around it, as below a split. What is unread stays there when a long name doesn't.
    /// </summary>
    private List<Piece> BufferRow(int number, string title, bool isOpen, int unread, int mentions, int width)
    {
        var plain = new Look();
        var count = isOpen || unread + mentions == 0 ? "" : mentions > 0 ? $" {Math.Max(unread, mentions)}!" : $" {unread}";
        var name = Frame.Cut($"{number} {Letters.Plain(title)}", Math.Max(1, width - count.Length - (isOpen ? 2 : 0)));
        return isOpen ? [new($"[{name}]", BarColors.Look(_paint, _app.Preferences, BarPart.Plain) with { IsBold = true })]
            : [new(name, plain with { IsBold = count.Length > 0 }), new(count, plain with { IsBold = true, IsUnderlined = mentions > 0 })];
    }

    // ---- Drawing.

    /// <summary>The rows of a line and of what was written after it. Before the first line is -1.</summary>
    private List<string> BlockOf(Conversation where, int at, int width)
    {
        var line = at < 0 ? null : where.Lines[at];
        var rows = line is null ? [] : RowsOf(where, line, width);
        if (line is not null && _marksReading && line == _reading && where == _shown && !ReadsOnlyScreen)
        {
            rows = [.. rows.Select(r => Frame.Marked(r, width))];
        }

        if (_notes.TryGetValue(where, out var notes))
        {
            rows.AddRange(notes.Rows(line, _layout, where.Network.Rules, width, again => RowsOf(where, again, width)));
        }

        return rows;
    }

    /// <summary>The channel or chat that a part of the screen is about, which in a buffer with several is the one to type to.</summary>
    private Conversation? TalkIn(Pane pane) => pane.Shown is { } shown && shown != _status.Window ? TalkOf(shown) : pane.Shown;

    /// <summary>How wide the nicks at the side are, or 0 when they aren't there.</summary>
    private int NickWidthOf(Pane pane) => TalkIn(pane) is { Kind: ConversationKind.Channel } && TerminalOptions.NickList.IsOn(_app.Preferences)
        && TerminalOptions.NickListWidth.WidthOf(_app.Preferences) is var width && width <= MostForNicks(pane) ? width : 0;

    private int WidthOf(Pane pane) => Math.Max(1, pane.Place.Width - (NickWidthOf(pane) is > 0 and var nicks ? nicks + 1 : 0));

    private bool HasBar => ShowsBar && _display.Height >= 4;

    /// <summary>The line at the very top, which is about where the user is, however the screen is split.</summary>
    private bool HasTop => IsFull && TerminalOptions.TopicBar.IsOn(_app.Preferences) && _display.Height >= 5;

    private void Arrange()
    {
        var top = HasTop ? 1 : 0;
        var height = Math.Max(1, _display.Height - top - (HasBar ? 2 : 1));
        var buffers = IsFull && TerminalOptions.BufferList.IsOn(_app.Preferences) && TerminalOptions.BufferListWidth.WidthOf(_app.Preferences) is var width && width <= MostForBuffers ? width : 0;
        _buffersPlace = new(0, top, buffers, height);
        var left = buffers > 0 ? buffers + 1 : 0;
        _splits.Arrange(new(left, top, _display.Width - left, height));
    }

    private void DrawAll()
    {
        LookAfterPanes();
        if (!_display.HasRoom)
        {
            return;
        }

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

        DrawBuffers(rows);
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
        var wasAbove = pane.Top is not null;
        var lines = LinesOf(pane, count, at => BlockOf(pane.Shown!, at, width), text => _layout.Rows(text, width), TerminalOptions.ShortBuffers.Read(_app.Preferences) == "top");
        if (wasAbove && pane.Top is null && pane == _splits.Active)
        {
            _app.LookedAgain();
        }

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

    /// <summary>The rows of messages that a pane has room for.</summary>
    /// <param name="fromTop">Those of a short conversation begin at the top, and otherwise end at the bottom.</param>
    internal static List<string> LinesOf(Pane pane, int count, Func<int, List<string>> blockAt, Func<string, List<string>>? wrap = null, bool fromTop = false)
    {
        pane.Pending = null;
        var rows = new List<string>();
        if (pane.Shown is { } where)
        {
            var from = pane.Top is { Line: { } line } ? where.Lines.IndexOf(line) : -1;
            if (pane.Top is { } top && (top.Line is null || from >= 0))
            {
                var at = from;
                for (; at < where.Lines.Count && rows.Count < count; at++)
                {
                    var block = blockAt(at);
                    rows.AddRange(at == from ? block.Skip(Math.Min(top.Row, Math.Max(0, block.Count - 1))) : block);
                }

                if (at < where.Lines.Count || rows.Count > count)
                {
                    (pane.Drawn, pane.Below) = (top, where.Lines.Count - at);
                    var hints = Hints(pane, count, top, wrap ?? (text => [text]));
                    pane.HintRows = hints.Count;
                    rows.RemoveRange(count - hints.Count, rows.Count - count + hints.Count);
                    rows.AddRange(hints);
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
                rows.InsertRange(0, blockAt(first));
            }

            var above = Math.Max(0, rows.Count - count);
            pane.Drawn = (first < 0 ? null : where.Lines[first], above);
            rows.RemoveRange(0, above);
        }

        rows.InsertRange(fromTop ? rows.Count : 0, Enumerable.Repeat("", count - rows.Count));
        return rows;
    }

    private static List<string> Hints(Pane pane, int count, (ChatLine? Line, int Row) top, Func<string, List<string>> wrap)
    {
        List<string> hints = [];
        if (count < 2)
        {
            return hints;
        }

        // Leave at least the first row of the message in place, even in a very small split.
        var answer = pane.Answer;
        var left = answer is { } a && a.Line == top.Line && top.Row >= a.First ? a.End - top.Row : 0;
        if (pane.Notice.Length > 0)
        {
            hints.AddRange(wrap(pane.Notice).Take(count - (left > count ? 2 : 1)));
        }

        if (left > count - hints.Count && count - hints.Count > 1)
        {
            var room = count - hints.Count;
            List<string> More(int rows) => wrap($"{Wording.Count(left - room + rows, "more row", "more rows")}, Page down goes on");
            var more = More(1);
            hints.InsertRange(0, more.Count == 1 ? more : More(Math.Min(room - 1, more.Count)).Take(room - 1));
        }

        return hints;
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
        foreach (var part in parts.OrderByDescending(part => part == "more"))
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
                case "sound":
                    Add(_caption.Text);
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
