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

using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// The messages of a conversation. It follows new ones as long as its end is in sight, and stays
/// where it is for whoever reads further up.
/// </summary>
internal sealed class MessageList
{
    private readonly RowsView<ChatLine> _rows;

    /// <summary>Those that were left while reading further up, and whether new messages were still followed there.</summary>
    private readonly ConditionalWeakTable<Conversation, Place> _above = new();

    private sealed record Place(bool WasFollowing);
    private Conversation? _conversation;
    private bool _isFollowing = true;
    private bool _isReading;

    /// <summary>Coming into the list goes to the newest message: nobody was reading an older one, and the user didn't choose otherwise.</summary>
    private bool StartsAtNewest => Rows.Index < 0 || (!_isReading && _conversation?.Network.App.Preferences.ListStartsAtNewest != false);

    /// <summary>Something went to a line, or to another conversation, since <see cref="Answering"/>.</summary>
    private bool _hasMoved;
    private bool _isScrollWaiting;

    /// <summary>The rows don't have all lines yet.</summary>
    private bool _isBehind;
    private bool _isCheckWaiting;
    private ChatLine? _visited;
    private double _height;
    private double _value;

    public MessageList(Func<MessageLook> look)
    {
        _rows = new RowsView<ChatLine>("Messages", PicturePages.SpokenOf, () => new MessageRow(look), takesSeveral: true) { Divides = l => l.IsSeparator };
        Rows.Widget.AddCssClass("messages");
        Rows.SelectionChanged += OnSelected;
        Rows.Chosen += line => Chosen?.Invoke(line);
        var focus = Gtk.EventControllerFocus.New();
        focus.OnEnter += (_, _) =>
        {
            // Tab only goes to a row. Commands, and going on from there, need it to be selected.
            if (StartsAtNewest)
            {
                Rows.Select(Rows.Items.Count - 1, scrolls: false);
            }

            _isReading = true;
        };
        focus.OnLeave += (_, _) =>
        {
            if (Rows.Index == Rows.Items.Count - 1)
            {
                _isReading = false;
            }

            // What came while the keyboard was here can be further down. A menu gives it back.
            Widgets.Later(() =>
            {
                if (_isFollowing && !HasFocus && (Rows.View.GetRoot() as Gtk.Window)?.GetFocus()?.GetAncestor(Gtk.Popover.GetGType()) is null)
                {
                    ScrollToEnd();
                }
            });
        };
        Rows.View.AddController(focus);
        var bar = Rows.Widget.GetVadjustment()!;
        bar.OnValueChanged += (_, _) =>
        {
            // GTK guesses how high rows are that it hasn't shown yet, and corrects itself as it goes. So
            // only going up, with the height as it was, is the user leaving the end.
            var (value, upper) = (bar.GetValue(), bar.GetUpper());
            if (ScrollRules.IsAtEnd(Rows.RowsIn(upper - value - bar.GetPageSize())))
            {
                _isFollowing = true;
            }
            else if (value < _value - 1 && Math.Abs(upper - _height) < 1)
            {
                _isFollowing = false;
            }

            (_value, _height) = (value, upper);
            CheckSoon();
        };
        bar.OnChanged += (_, _) =>
        {
            _height = bar.GetUpper();
            if (_isFollowing)
            {
                ScrollToEnd();
            }

            CheckSoon();
        };
        Rows.Widget.OnEdgeReached += (_, e) =>
        {
            // When everything fits, nobody scrolled: the messages were cleared, and shouldn't come back.
            if (e.Pos == Gtk.PositionType.Top && !HasFocus && bar.GetUpper() > bar.GetPageSize())
            {
                OlderWanted?.Invoke(false);
            }
        };
    }

    /// <summary>
    /// The rows. Older lines come one by one, hundreds in a row, and each would have the list work out
    /// everything again. So they are put in together, before anyone looks at the rows.
    /// </summary>
    public RowsView<ChatLine> Rows
    {
        get
        {
            CatchUp();
            return _rows;
        }
    }

    private void CatchUp()
    {
        if (_isBehind)
        {
            _isBehind = false;
            _rows.Fill([.. _conversation?.Lines ?? []]);
            if (_isFollowing)
            {
                ScrollToEnd();
            }
        }
    }

    public bool HasFocus => Rows.HasFocus;

    /// <summary>The line that commands are about, or null when the user isn't at any.</summary>
    public ChatLine? Selected => _isReading ? Rows.Selected : null;

    /// <summary>What is selected when it is more than one message, without what only divides them.</summary>
    public IReadOnlyList<ChatLine> Several => _isReading && Rows.AllSelected.Where(l => !l.IsSeparator).ToList() is { Count: > 1 } several ? several : [];

    /// <summary>The user is at the first line, and wants to go on from there.</summary>
    public bool IsAtTop => Rows.Index <= 0;

    /// <summary>The user is at the newest message.</summary>
    public bool IsAtNewest => Rows.Items.Count > 0 && Rows.Index == Rows.Items.Count - 1;

    public event Action<ChatLine>? Chosen;

    /// <summary>Older messages are wanted. True when that was by keyboard, and so has to be said.</summary>
    public event Action<bool>? OlderWanted;

    /// <summary><see cref="IsFarBack"/> or <see cref="IsUnreadAway"/> changed.</summary>
    public event Action? PlaceChanged;

    /// <summary>So far up that a whole screen or more is below, and as many messages as the user wants.</summary>
    public bool IsFarBack { get; private set; }

    /// <summary>The first unread line is out of sight, and the user hasn't been there yet.</summary>
    public bool IsUnreadAway { get; private set; }

    /// <summary>What the button to that line says.</summary>
    public string UnreadText { get; private set; } = ScreenRows.ToUnread(null);

    /// <summary>Looks at what is in sight.</summary>
    public void CheckPlace()
    {
        var (isFar, isAway) = (false, false);
        var bar = Rows.Widget.GetVadjustment()!;
        if (_conversation is { } here && Rows.Items.Count > 0 && bar.GetUpper() > 0 && bar.GetPageSize() > 0)
        {
            var (below, visible) = Rows.Seen;
            isFar = visible > 0 && ScrollRules.ShowsLatest(here.Network.App.Preferences, below, visible);
            if (here.Network.App.Preferences.JumpsToUnread && here.FirstUnread is { } first && first != _visited && here.Lines.Contains(first))
            {
                var isInView = Rows.IsInView(first);

                // Behind other windows, nobody sees it.
                if (Selected == first || (isInView && here.Network.App.IsReading(here)))
                {
                    _visited = first;
                }
                else
                {
                    isAway = !isInView;
                }
            }
        }

        var text = isAway ? ScreenRows.ToUnread(_conversation?.FirstUnread) : UnreadText;
        if ((isFar, isAway, text) != (IsFarBack, IsUnreadAway, UnreadText))
        {
            (IsFarBack, IsUnreadAway, UnreadText) = (isFar, isAway, text);
            PlaceChanged?.Invoke();
        }
    }

    public void AskForOlder() => OlderWanted?.Invoke(true);

    /// <summary>
    /// To be called before older messages come in above. What it gives is to be done when they are
    /// there. The list keeps a message where it is, but a date stays at the top while older ones of
    /// its day come in under it. So whoever is at the date goes on at the message that was below it.
    /// </summary>
    public Action Staying()
    {
        var (here, at, seen) = (_conversation, Selected, Rows.RowAt(1)?.Item);
        var (line, top) = (here?.StayingAt(at), here?.StayingAt(seen));
        var place = top is null || top == seen ? null : Rows.PlaceIn(Rows.Items.ToList().IndexOf(top));
        var from = place is null && line == at ? -1 : (here?.Lines.Count ?? 0);
        return () =>
        {
            // Whoever moved on in the meantime stays where they are now.
            if (from < 0 || here is null || here != _conversation || at != Selected || here.Lines.Count <= from)
            {
                return;
            }

            if (line is not null && line != at)
            {
                Rows.Select(line, HasFocus);
            }

            if (place is var (height, _) && !_isFollowing)
            {
                Rows.KeepAt(top!, height);
            }
        };
    }

    public bool IsReadingAbove(Conversation conversation) => conversation == _conversation && (!_isFollowing || (HasFocus && Rows.Index < Rows.Items.Count - 1));

    /// <summary>What it shows now.</summary>
    public Conversation? Shown => _conversation;

    public void Show(Conversation? conversation)
    {
        _hasMoved |= conversation != _conversation;
        if (_conversation is { } old)
        {
            old.Lines.CollectionChanged -= OnLinesChanged;
            _above.Remove(old);
            if (Selected is not null && Rows.Index < Rows.Items.Count - 1)
            {
                _above.Add(old, new(_isFollowing));
            }
        }

        // Whoever goes on from here to another conversation stays in the messages.
        var hadFocus = HasFocus;
        _conversation = conversation;
        _isReading = false;
        Rows.Swap(conversation is null ? [] : [.. conversation.Lines]);
        if (conversation is null)
        {
            return;
        }

        ShowName();
        conversation.Lines.CollectionChanged += OnLinesChanged;
        var place = conversation.Place is { } line ? Rows.Items.ToList().IndexOf(line) : -1;
        Rows.Select(place, scrolls: false);
        if (_above.Remove(conversation, out var previous) && place >= 0)
        {
            // Whoever only read a few lines back goes on following the newest, with that line still selected.
            _isReading = true;
            _isFollowing = previous.WasFollowing;
            if (_isFollowing)
            {
                ScrollToEnd();
            }
            else
            {
                Rows.ScrollTo(place);
            }
        }
        else if (conversation.Network.App.Preferences.OpensAtUnread && conversation.FirstUnread is { } unread && conversation.Lines.Contains(unread))
        {
            GoTo(unread);
        }
        else
        {
            GoToEnd();
        }

        if (hadFocus)
        {
            Focus();
        }
    }

    /// <summary>What the conversation is called while there are others beside it. Otherwise its title is enough.</summary>
    public string Called
    {
        get;
        set
        {
            field = value;
            ShowName();
        }
    } = "";

    public void ShowName() => Widgets.SetName(Rows.View, $"{(Called.Length > 0 ? Called : _conversation?.Title)} messages");

    public void GoToEnd()
    {
        _isFollowing = true;
        _isReading = HasFocus;
        ScrollToEnd();
    }

    /// <summary>Something is about to be sent. A command can move the view by itself.</summary>
    public void Answering() => _hasMoved = false;

    /// <summary>The user wrote something here, so there is no going back to what was missed. The button for it goes away.</summary>
    public void Answered()
    {
        // What a command went to stays in view.
        if (_hasMoved)
        {
            return;
        }

        _visited = _conversation?.FirstUnread;
        GoToEnd();
        CheckSoon();
    }

    /// <summary>
    /// Goes to a line that is a step away. New messages go on being followed for as long as it is on
    /// the last screen and the keyboard isn't at it.
    /// </summary>
    private ChatLine StepTo(int at)
    {
        var line = Rows.Items[at];
        GoTo(line);
        _isFollowing = ScrollRules.StillFollows(Rows.Items.Count - 1 - at, Rows.Seen.Visible);
        return line;
    }

    public void GoTo(ChatLine line, bool focuses = false)
    {
        _hasMoved = true;
        _isFollowing = false;
        _isReading = true;
        Rows.Select(line, focuses || HasFocus);
    }

    /// <summary>Goes so many lines on, and gives the line that is now selected. From nowhere, one step is to the newest.</summary>
    public ChatLine? Move(int by)
    {
        var count = Rows.Items.Count;
        if (count == 0)
        {
            return null;
        }

        var isNowhere = !_isReading || Rows.Index < 0;
        var at = isNowhere && Math.Abs(by) == 1 ? count - 1 : Math.Clamp((isNowhere ? count - 1 : Rows.Index) + by, 0, count - 1);
        return StepTo(at);
    }

    /// <summary>Goes to the nearest message of a kind, from where the user is reading. Without one, it is what to say.</summary>
    public (ChatLine? Line, string Problem) MoveTo(Conversation where, StepTo to, bool isBack)
    {
        var (at, problem) = Stepping.Find(where, Rows.Items, _isReading && Rows.Index >= 0 ? Rows.Index : Rows.Items.Count, isBack, to);
        return at < 0 ? (null, problem) : (StepTo(at), "");
    }

    /// <summary>Scrolls a page or half of one, and leaves the selection and the keyboard where they are.</summary>
    public void Page(int step, bool isHalf)
    {
        var bar = Rows.Widget.GetVadjustment()!;
        var before = bar.GetValue();
        if (step < 0 && before > 0)
        {
            _isFollowing = false;
        }

        // The buttons to other places can take a little room, so a page back and one on aren't quite the same.
        var (wanted, most) = (before + (step * bar.GetPageSize() * (isHalf ? 0.5 : 1)), bar.GetUpper() - bar.GetPageSize());
        bar.SetValue(step > 0 && wanted > most - 40 ? most : wanted);
        if (step < 0 && before <= 0)
        {
            OlderWanted?.Invoke(true);
        }
    }

    /// <summary>Goes half as many lines on as are in sight.</summary>
    public void MoveHalfPage(int step) => Move(step * Math.Max(1, Rows.CountInView() / 2));

    /// <summary>Goes into the list, to the last place there or the newest message.</summary>
    public void Focus()
    {
        var isAtNewest = StartsAtNewest;
        _isReading = true;
        if (isAtNewest)
        {
            Rows.Select(Rows.Items.Count - 1, focuses: true);
            if (Rows.Items.Count == 0)
            {
                Rows.View.GrabFocus();
            }
        }
        else
        {
            Rows.Focus();
        }
    }

    private void CheckSoon()
    {
        if (!_isCheckWaiting)
        {
            _isCheckWaiting = true;
            Widgets.Later(() =>
            {
                _isCheckWaiting = false;
                CheckPlace();
            });
        }
    }

    private void OnSelected()
    {
        CheckSoon();
        if (_conversation is { } here && Rows.Selected is { } line)
        {
            here.Place = line;
        }
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isBehind)
        {
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Add && ((ChatLine)e.NewItems![0]!).IsHistory)
        {
            _isBehind = true;
            Widgets.Later(CatchUp);
            return;
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                _rows.Replace(e.NewStartingIndex, 0, [.. e.NewItems!.Cast<ChatLine>()]);
                break;
            case NotifyCollectionChangedAction.Remove:
                _rows.Replace(e.OldStartingIndex, e.OldItems!.Count, []);
                break;
            case NotifyCollectionChangedAction.Replace:
                _rows.Replace(e.NewStartingIndex, e.OldItems!.Count, [.. e.NewItems!.Cast<ChatLine>()]);
                break;
            default:
                _rows.Fill([.. _conversation!.Lines]);
                break;
        }

        if (_isFollowing)
        {
            // Tab goes to the newest, also while everything fits and nothing scrolls.
            ScrollToEnd();
        }
    }

    /// <summary>With the keyboard in the list, only as far as its row stays on the screen.</summary>
    private bool MayMove()
    {
        if (!HasFocus || Rows.Index < 0)
        {
            return true;
        }

        // What comes can be higher than all the rows that go by the rule, so it also goes by where the row would be.
        var bar = Rows.Widget.GetVadjustment()!;
        var moves = bar.GetUpper() - bar.GetPageSize() - bar.GetValue();
        return ScrollRules.MayMove(true, Rows.Items.Count - 1 - Rows.Index, Rows.Seen.Visible) && Rows.PlaceIn(Rows.Index) is var (top, _) && top >= moves;
    }

    /// <summary>Once for however many lines came. With focus in the list, only while that stays on the screen.</summary>
    private void ScrollToEnd()
    {
        if (_isScrollWaiting)
        {
            return;
        }

        _isScrollWaiting = true;
        Widgets.Later(() =>
        {
            _isScrollWaiting = false;
            var newest = Rows.Items.Count - 1;
            if (_isFollowing && !HasFocus && StartsAtNewest)
            {
                Rows.StartAt(newest);
            }
            else if (_isFollowing && MayMove())
            {
                Rows.ScrollTo(newest);
                if (HasFocus)
                {
                    Widgets.Later(KeepInSight);
                }
            }
        });
    }

    /// <summary>GTK only guessed how high the new rows are. When they turn out higher, the one with the keyboard comes back.</summary>
    private void KeepInSight()
    {
        if (HasFocus && Rows.Selected is { } line && !Rows.IsInView(line))
        {
            Rows.ScrollTo(Rows.Index);
        }
    }
}
