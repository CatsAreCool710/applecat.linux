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

using System.Text;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// Where messages are written. Enter sends and Shift+Enter starts a new line, or Ctrl+Enter sends and
/// Enter starts one. Up and Down go through what was sent before, from the first and last line.
/// </summary>
internal sealed class WriteBox : ITextBox
{
    private readonly ChatApp _app;
    private readonly Gtk.TextBuffer _buffer;
    private bool _isPutting;
    private bool _isChanged;
    private bool _isTyped;
    private int _letters;

    /// <summary>What came into the box since the user was last told of a change, from where to where as GTK counts.</summary>
    private (int Start, int End)? _come;
    private bool _isDropping;
    private bool _isDropped;
    private bool _isBroughtBack;
    private bool _isNew;

    /// <param name="paste">Pastes files or a picture. False when there are none.</param>
    /// <param name="page">Scrolls the messages a page back or on.</param>
    /// <param name="speller">Marks what is spelled wrong.</param>
    public WriteBox(ChatApp app, IDialogs dialogs, Func<Task, Task> run, Func<bool> paste, Action<int> page, SpellingMarks speller)
    {
        _app = app;
        View = Gtk.TextView.New().Named("Message");
        View.WrapMode = Gtk.WrapMode.WordChar;
        View.AcceptsTab = false;
        View.NeverOverwrite();
        View.Margin(4);
        _buffer = View.GetBuffer();
        Writing = new Writing(app, dialogs, this);
        speller.Mark(View, () => new("_Send", () => Send()) { CanRun = Text.Length > 0 });
        _buffer.OnChanged += (_, _) =>
        {
            var before = _letters;
            _letters = _buffer.GetCharCount();
            _isNew = true;
            if (!_isPutting)
            {
                Edited?.Invoke();
                _isTyped = _letters == before + 1;
                _isChanged = true;

                // An emoji can take the place of what was typed, which GTK doesn't allow while it is still
                // putting that in. This comes before the next key.
                GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH, () =>
                {
                    Tell();
                    return false;
                });
            }
        };

        // GTK says that something was pasted once it is there, in the same step.
        _buffer.OnInsertText += (_, e) =>
        {
            if (!_isPutting)
            {
                var (at, more) = (e.Location.GetOffset(), e.Text.EnumerateRunes().Count());
                _come = _come is var (start, end) ? (Math.Min(start, at), Math.Max(at, end) + more) : (at, at + more);
                (_isDropping, _isDropped) = (false, _isDropped || _isDropping);
            }
        };
        _buffer.OnPasteDone += (_, _) => TellPasted();
        _buffer.OnUndo += (_, _) => BringBack();
        _buffer.OnRedo += (_, _) => BringBack();

        // Text that is dropped is put in by GTK too, a moment later and without a word about it.
        var drops = Gtk.EventControllerLegacy.New();
        drops.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        drops.OnEvent += (_, _) =>
        {
            // The one that comes with the signal can't be read from here.
            var type = drops.GetCurrentEvent()?.GetEventType();
            _isDropping = type == Gdk.EventType.DropStart || (_isDropping && type != Gdk.EventType.KeyPress);
            return false;
        };
        View.AddController(drops);

        // One for all that a key changes.
        var isMoving = false;
        void Move()
        {
            if (!isMoving)
            {
                isMoving = true;
                Widgets.Later(() =>
                {
                    isMoving = false;
                    if (!_isChanged)
                    {
                        Writing.Moved();
                    }

                    // The word that is just being typed isn't wrong yet.
                    speller.Look(Text, _isNew && _isTyped ? Caret : null);
                    _isNew = false;

                    Moved?.Invoke();
                });
            }
        }

        _buffer.OnChanged += (_, _) => Move();
        _buffer.OnMarkSet += (_, _) => Move();

        // While letters are put together, as in Japanese, the keys are for that.
        View.OnPreeditChanged += (_, e) => IsComposing = e.Preedit.Length > 0;
        View.OnKey(keys => !IsComposing && keys.ToString() switch
        {
            "Enter" when Writing.EnterTakesSuggestion() => true,
            "Tab" when Writing.TakeSuggestion() => true,
            "Up" when Writing.Suggestions.Move(-1) => true,
            "Down" when Writing.Suggestions.Move(1) => true,
            "Enter" when app.Preferences.SendsOnEnter => Send(),
            "Ctrl+Enter" when !app.Preferences.SendsOnEnter => Send(),
            "Ctrl+V" or "Shift+Insert" => paste(),
            "Tab" => Writing.Complete(1),
            "Shift+Tab" => Writing.Complete(-1),
            "Up" => !CanMove(-1) && Writing.GoBack(1),
            "Down" => !CanMove(1) && Writing.GoBack(-1),
            "Page up" when app.Preferences.PagesFromBox => Page(-1),
            "Page down" when app.Preferences.PagesFromBox => Page(1),
            _ => false,
        });
        Widget = Widgets.Scrolled(View, hasFrame: true).Margin(4).Styled("box");
        Widget.PropagateNaturalHeight = true;
        UseLines(app.Preferences.BoxLinesAtLeast, app.Preferences.BoxLines);
        _ = new SuggestionList(Widget, View, Writing.Suggestions, index => Writing.TakeSuggestion(index));
        var focus = Gtk.EventControllerFocus.New();
        focus.OnLeave += (_, _) => Writing.Suggestions.Hide();
        View.AddController(focus);

        void Tell()
        {
            if (_isDropped)
            {
                TellPasted();
            }

            if (_isChanged)
            {
                if (_isBroughtBack)
                {
                    Writing.WasBroughtBack();
                }

                _isChanged = false;
                Writing.Changed(_isTyped);
            }

            (_come, _isBroughtBack) = (null, false);
        }

        void TellPasted()
        {
            if (_come is var (start, end))
            {
                var text = Text;
                Writing.WasPasted(ToLetters(text, start), ToLetters(text, end));
            }

            (_come, _isDropped) = (null, false);
        }

        // It isn't done yet, and there can be nothing to undo.
        void BringBack()
        {
            _isBroughtBack = true;
            Widgets.Later(() => _isBroughtBack = false);
        }

        bool Page(int step)
        {
            page(step);
            return true;
        }

        bool Send()
        {
            _ = run(Writing.SendAsync());
            return true;
        }
    }

    /// <summary>The text, the caret or what is selected is new.</summary>
    public event Action? Moved;

    /// <summary>The user changed the text. Restoring a draft doesn't count.</summary>
    public event Action? Edited;

    public Gtk.TextView View { get; }

    public Gtk.ScrolledWindow Widget { get; }

    public Writing Writing { get; }

    public bool IsComposing { get; private set; }

    public string Text
    {
        get
        {
            _buffer.GetBounds(out var start, out var end);
            return _buffer.GetText(start, end, true);
        }
    }

    public int Caret
    {
        get
        {
            _buffer.GetIterAtMark(out var at, _buffer.GetInsert());
            return ToLetters(Text, at.GetOffset());
        }
    }

    public (int Start, int Length) Selection
    {
        get
        {
            if (!_buffer.GetSelectionBounds(out var start, out var end))
            {
                return (Caret, 0);
            }

            var text = Text;
            var from = ToLetters(text, start.GetOffset());
            return (from, ToLetters(text, end.GetOffset()) - from);
        }
    }

    public void Put(string text, int caret)
    {
        (_isPutting, _isChanged, _come, _isDropped) = (true, false, null, false);
        if (text != Text)
        {
            _buffer.SetText(text, -1);
        }

        // Undo must not bring back what was written to someone else, even when both texts are the same now.
        _buffer.EnableUndo = false;
        _buffer.EnableUndo = true;

        _buffer.GetIterAtOffset(out var at, ToRunes(text, caret));
        _buffer.PlaceCursor(at);
        View.ScrollToMark(_buffer.GetInsert(), 0, false, 0, 0);
        _isPutting = false;
    }

    /// <summary>Selects a part of the text, with the caret at its end.</summary>
    public void Select(int start, int length)
    {
        var text = Text;
        _buffer.GetIterAtOffset(out var from, ToRunes(text, start));
        _buffer.GetIterAtOffset(out var to, ToRunes(text, start + length));
        _buffer.SelectRange(to, from);
    }

    /// <summary>Screen readers read the line that the caret is on by themselves, but only that one.</summary>
    public void Read(string text, bool waits = false)
    {
        if (!waits && text.Contains('\n', StringComparison.Ordinal))
        {
            _app.Announcer.Answer(text);
        }
    }

    /// <summary>How many lines it has while it is empty, and how many it grows to.</summary>
    public void UseLines(int least, int most)
    {
        var line = Widgets.LineOf(View);

        // GTK takes no least that is more than the most.
        Widget.MaxContentHeight = -1;
        Widget.MinContentHeight = Math.Max(34, (least * line) + Around);
        Widget.MaxContentHeight = Math.Max(Widget.MinContentHeight, (Math.Max(least, most) * line) + Around);
    }

    /// <summary>How many lines fit into a height.</summary>
    public int LinesIn(double height) => Math.Clamp((int)Math.Round((height - Around) / Widgets.LineOf(View)), 1, 30);

    /// <summary>What is above and below the lines.</summary>
    private const int Around = 10;

    /// <summary>GTK counts whole characters, and .NET counts an emoji as two.</summary>
    internal static int ToLetters(string text, int runes)
    {
        var letters = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (runes-- <= 0)
            {
                break;
            }

            letters += rune.Utf16SequenceLength;
        }

        return letters;
    }

    internal static int ToRunes(string text, int letters) => text.AsSpan(0, letters).EnumerateRunes().Count();

    /// <summary>The caret has another line to go to, as the text is shown.</summary>
    private bool CanMove(int by)
    {
        _buffer.GetIterAtMark(out var at, _buffer.GetInsert());
        return by < 0 ? View.BackwardDisplayLine(at) : View.ForwardDisplayLine(at);
    }
}

/// <summary>Counts what can only be gone through.</summary>
internal static class Runes
{
    public static int Count(this SpanRuneEnumerator runes)
    {
        var count = 0;
        foreach (var _ in runes)
        {
            count++;
        }

        return count;
    }
}
