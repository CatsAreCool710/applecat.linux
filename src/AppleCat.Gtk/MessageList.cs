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
    private readonly HashSet<Conversation> _above = [];
    private Conversation? _conversation;
    private bool _isFollowing = true;
    private bool _isReading;
    private bool _isScrollWaiting;
    private bool _isCheckWaiting;
    private ChatLine? _visited;
    private double _height;
    private double _value;

    public MessageList(Func<MessageLook> look)
    {
        _rows = new RowsView<ChatLine>("Messages", PicturePages.SpokenOf, () => new MessageRow(look), takesSeveral: true) { Divides = l => l.IsSeparator };
        _rows.Widget.AddCssClass("messages");
        _rows.SelectionChanged += OnSelected;
        _rows.Chosen += line => Chosen?.Invoke(line);
        var focus = Gtk.EventControllerFocus.New();
        focus.OnEnter += (_, _) =>
        {
            // Tab only goes to a row, which is the newest for whoever wasn't reading. Commands, and going on
            // from there, need it to be selected.
            if (!_isReading || _rows.Index < 0)
            {
                _rows.Select(_rows.Items.Count - 1, scrolls: false);
            }

            _isReading = true;
        };
        focus.OnLeave += (_, _) =>
        {
            if (_rows.Index == _rows.Items.Count - 1)
            {
                _isReading = false;
            }
        };
        _rows.View.AddController(focus);
        var bar = _rows.Widget.GetVadjustment()!;
        bar.OnValueChanged += (_, _) =>
        {
            // GTK guesses how high rows are that it hasn't shown yet, and corrects itself as it goes. So
            // only going up, with the height as it was, is the user leaving the end.
            var (value, upper) = (bar.GetValue(), bar.GetUpper());
            if (value + bar.GetPageSize() >= upper - 4)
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
        _rows.Widget.OnEdgeReached += (_, e) =>
        {
            // When everything fits, nobody scrolled: the messages were cleared, and shouldn't come back.
            if (e.Pos == Gtk.PositionType.Top && !HasFocus && bar.GetUpper() > bar.GetPageSize())
            {
                OlderWanted?.Invoke(false);
            }
        };
    }

    public RowsView<ChatLine> Rows => _rows;

    public bool HasFocus => _rows.HasFocus;

    /// <summary>The line that commands are about, or null when the user isn't at any.</summary>
    public ChatLine? Selected => _isReading ? _rows.Selected : null;

    /// <summary>What is selected when it is more than one message, without what only divides them.</summary>
    public IReadOnlyList<ChatLine> Several => _isReading && _rows.AllSelected.Where(l => !l.IsSeparator).ToList() is { Count: > 1 } several ? several : [];

    /// <summary>The user is at the first line, and wants to go on from there.</summary>
    public bool IsAtTop => _rows.Index <= 0;

    public event Action<ChatLine>? Chosen;

    /// <summary>Older messages are wanted. True when that was by keyboard, and so has to be said.</summary>
    public event Action<bool>? OlderWanted;

    /// <summary><see cref="IsFarBack"/> or <see cref="IsUnreadAway"/> changed.</summary>
    public event Action? PlaceChanged;

    /// <summary>So far up that a whole screen or more is below, and at least ten lines.</summary>
    public bool IsFarBack { get; private set; }

    /// <summary>The first unread line is out of sight, and the user hasn't been there yet.</summary>
    public bool IsUnreadAway { get; private set; }

    /// <summary>Looks at what is in sight.</summary>
    public void CheckPlace()
    {
        var (isFar, isAway) = (false, false);
        var bar = _rows.Widget.GetVadjustment()!;
        if (_conversation is { } here && _rows.Items.Count > 0 && bar.GetUpper() > 0 && bar.GetPageSize() > 0)
        {
            var below = bar.GetUpper() - bar.GetValue() - bar.GetPageSize();
            isFar = below >= bar.GetPageSize() && below / bar.GetUpper() * _rows.Items.Count >= 10;
            if (here.FirstUnread is { } first && first != _visited && here.Lines.Contains(first))
            {
                var isInView = _rows.IsInView(first);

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

        if ((isFar, isAway) != (IsFarBack, IsUnreadAway))
        {
            (IsFarBack, IsUnreadAway) = (isFar, isAway);
            PlaceChanged?.Invoke();
        }
    }

    public void AskForOlder() => OlderWanted?.Invoke(true);

    public bool IsReadingAbove(Conversation conversation) => conversation == _conversation && (!_isFollowing || (HasFocus && _rows.Index < _rows.Items.Count - 1));

    public void Show(Conversation? conversation)
    {
        if (_conversation is { } old)
        {
            old.Lines.CollectionChanged -= OnLinesChanged;
            _above.Remove(old);
            if (Selected is not null && _rows.Index < _rows.Items.Count - 1)
            {
                _above.Add(old);
            }
        }

        // Whoever goes on from here to another conversation stays in the messages.
        var hadFocus = HasFocus;
        _conversation = conversation;
        _isReading = false;
        _rows.Swap(conversation is null ? [] : [.. conversation.Lines]);
        if (conversation is null)
        {
            return;
        }

        ShowName();
        conversation.Lines.CollectionChanged += OnLinesChanged;
        var place = conversation.Place is { } line ? _rows.Items.ToList().IndexOf(line) : -1;
        _rows.Select(place, scrolls: false);
        if (_above.Remove(conversation) && place >= 0)
        {
            _isReading = true;
            _isFollowing = false;
            _rows.ScrollTo(place);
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

    public void ShowName() => Widgets.SetName(_rows.View, $"{(Called.Length > 0 ? Called : _conversation?.Title)} messages");

    public void GoToEnd()
    {
        _isFollowing = true;
        _isReading = HasFocus;
        ScrollToEnd();
    }

    public void GoTo(ChatLine line, bool focuses = false)
    {
        _isFollowing = false;
        _isReading = true;
        _rows.Select(line, focuses || HasFocus);
    }

    /// <summary>Goes so many lines on, and gives the line that is now selected. From nowhere, one step is to the newest.</summary>
    public ChatLine? Move(int by)
    {
        var count = _rows.Items.Count;
        if (count == 0)
        {
            return null;
        }

        var isNowhere = !_isReading || _rows.Index < 0;
        var at = isNowhere && Math.Abs(by) == 1 ? count - 1 : Math.Clamp((isNowhere ? count - 1 : _rows.Index) + by, 0, count - 1);
        GoTo(_rows.Items[at]);
        _isFollowing = at == count - 1;
        return _rows.Items[at];
    }

    /// <summary>Goes to the nearest message that mentions the user, from where they are reading. Null when there is none that way.</summary>
    public ChatLine? MoveToMention(bool isBack)
    {
        var count = _rows.Items.Count;
        var at = ChatActions.MentionFrom(_rows.Items, _isReading && _rows.Index >= 0 ? _rows.Index : count, isBack);
        if (at < 0)
        {
            return null;
        }

        GoTo(_rows.Items[at]);
        _isFollowing = at == count - 1;
        return _rows.Items[at];
    }

    /// <summary>Scrolls a page or half of one, and leaves the selection and the keyboard where they are.</summary>
    public void Page(int step, bool isHalf)
    {
        var bar = _rows.Widget.GetVadjustment()!;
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
    public void MoveHalfPage(int step) => Move(step * Math.Max(1, _rows.CountInView() / 2));

    /// <summary>Goes into the list, to the last place there or the newest message.</summary>
    public void Focus()
    {
        var isAtNewest = (!_isReading && _conversation?.Network.App.Preferences.ListStartsAtNewest == true) || _rows.Index < 0;
        _isReading = true;
        if (isAtNewest)
        {
            _rows.Select(_rows.Items.Count - 1, focuses: true);
            if (_rows.Items.Count == 0)
            {
                _rows.View.GrabFocus();
            }
        }
        else
        {
            _rows.Focus();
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
        if (_conversation is { } here && _rows.Selected is { } line)
        {
            here.Place = line;
        }
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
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

    /// <summary>Once for however many lines came. With focus in the list, only while the user is at its end.</summary>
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
            var newest = _rows.Items.Count - 1;
            if (_isFollowing && !HasFocus && !_isReading)
            {
                _rows.StartAt(newest);
            }
            else if (_isFollowing && (!HasFocus || newest - _rows.Index < 7))
            {
                _rows.ScrollTo(newest);
            }
        });
    }
}
