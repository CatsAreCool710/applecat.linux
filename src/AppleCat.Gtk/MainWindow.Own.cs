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


using AppleCat.Core;

namespace AppleCat.Desktop;

/// <summary>
/// Conversations with a window of their own. Such a window does everything the main one does,
/// except for having the list of conversations. The one that the user is at decides what the open
/// conversation is.
/// </summary>
internal sealed partial class MainWindow
{
    /// <summary>How long (in milliseconds) the desktop may take to put windows that were opened again where they belong.</summary>
    private const int Settling = 1000;

    private readonly MainWindow? _main;

    /// <summary>Those that the main window has made.</summary>
    private readonly List<MainWindow> _own = [];
    private readonly WindowPlace _place;
    private long _openedAgainAt;

    public bool CanOwnWindow => true;

    private MainWindow Main => _main ?? this;

    /// <summary>The window that the open conversation is in.</summary>
    private MainWindow Front => Main.OwnWindowOf(_app.Current) ?? Main;

    private IEnumerable<MainWindow> All => Main._own.Prepend(Main);

    /// <summary>Opens a conversation in a window of its own, or puts it back among the others.</summary>
    public void ToggleOwnWindow(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        if (Main.OwnWindowOf(conversation) is { } window)
        {
            window.CloseOwn();
        }
        else
        {
            var made = Main.OpenOwn(conversation);
            made._window.Present();
            made.FocusBox();
        }
    }

    private MainWindow? OwnWindowOf(Conversation? conversation) => conversation is null ? null : _own.Find(w => w._active.Shown?.Buffer == conversation.Buffer);

    /// <summary>The user is in this window now, and so at its conversation.</summary>
    private void OnFront()
    {
        if (_main is not null && Environment.TickCount64 - _main._openedAgainAt < Settling)
        {
            // It is only being opened again, and the main window comes back before it.
            return;
        }

        if ((_main is null ? _app.Splits.Here.Shown?.Talk : _shown) is { } shown)
        {
            _app.Current = shown;
        }

        _app.Client = _actions;
        _speaker.Window = _window;
        Measure();
        Welcome();
    }

    /// <summary>The open conversation changed. The window that has it shows it, and comes to the front if another is there.</summary>
    private void FollowCurrent()
    {
        var next = _app.Current;
        ShowSplits();
        var untold = _untold;
        _untold = null;
        if (untold is not null && untold == next && untold == _shown)
        {
            ShowOpen(isQuiet: false);
        }

        var its = OwnWindowOf(next) ?? this;

        _arriving = null;
        if (!its._window.GetIsActive() && All.Any(w => w._window.GetIsActive()))
        {
            its._window.Present();
            its.FocusBox();
        }
    }

    private MainWindow OpenOwn(Conversation conversation)
    {
        var place = _app.GiveOwnWindow(conversation);
        if (_shown?.Buffer == conversation.Buffer)
        {
            // It lets go first, which keeps what was being written.
            ShowConversation(Another(conversation), isQuiet: true);
        }

        var window = new MainWindow(_program, Gtk.ApplicationWindow.New(_program), _speaker, _opened, _folder, this, conversation, place);
        _own.Add(window);
        return window;
    }

    /// <summary>Those that had a window of their own the last time have one again, behind the main one.</summary>
    private void OpenAgain()
    {
        var wanted = _app.Conversations.Where(c => _app.HasOwnWindow(c) && OwnWindowOf(c) is null).ToList();
        if (wanted.Count == 0 || _leaving is not null || _comes is not null || !_window.Visible)
        {
            return;
        }

        var hadFront = All.FirstOrDefault(w => w._window.GetIsActive());
        _openedAgainAt = Environment.TickCount64;
        foreach (var conversation in wanted)
        {
            var wasCurrent = _app.IsAt(conversation);
            OpenOwn(conversation)._window.Visible = true;
            if (wasCurrent)
            {
                // The user is still at the main window.
                _app.Current = _shown;
            }
        }

        hadFront?._window.Present();
    }

    /// <summary>A layout is saved, and needs to know where the windows are. Or it is used, which opens those that it has.</summary>
    private void OnLayoutStarting(bool isUse)
    {
        foreach (var window in All)
        {
            window.KeepPlace();
        }

        if (isUse)
        {
            foreach (var window in _own.ToList())
            {
                window.CloseOwn();
            }
        }
    }

    /// <summary>What the main window shows when a conversation leaves it.</summary>
    private Conversation? Another(Conversation than)
    {
        bool IsHere(Conversation? c) => c is not null && c.Buffer != than.Buffer && PaneOf(c) is null && !_app.HasOwnWindow(c) && _app.Conversations.Contains(c.Buffer);
        return IsHere(_app.Previous) ? _app.Previous : IsHere(than.Network.Server) ? than.Network.Server : _app.Conversations.FirstOrDefault(IsHere);
    }

    /// <summary>Conversations came or went. Once for all of them, as moving one is both.</summary>
    private void SettleWindows()
    {
        if (_leaving is not null)
        {
            return;
        }

        var all = _app.Conversations.ToList();
        foreach (var window in _own.Where(w => w._shown is { } its && !all.Contains(its.Buffer)).ToList())
        {
            window.CloseOwn();
        }

        if (_shown is not null && !all.Contains(_shown.Buffer))
        {
            ShowConversation(OwnWindowOf(_app.Current) is null ? _app.Current : Another(_shown));
        }

        OpenAgain();
    }

    /// <summary>A window of a conversation closes, and the conversation goes back to the main one.</summary>
    private void CloseOwn()
    {
        if (Main._leaving is not null || !Main._own.Remove(this))
        {
            return;
        }

        // Letting go of it keeps what was being written.
        var its = _shown!;
        KeepPlace();
        ShowConversation(null, isQuiet: true);
        _app.PreferencesChanged -= UsePreferences;
        _actions.Changed -= OnActionsChanged;
        _panes.ForEach(p => p.Dispose());
        _area.Forget();
        _sides.Forget();
        _actions.Dispose();
        _app.TakeOwnWindow(_place);
        if (_app.Client == _actions)
        {
            _app.Client = Main._actions;
        }

        if (_app.Conversations.Contains(its.Buffer))
        {
            // The title of the main window says which it is.
            if (_app.Splits.Of(its) is null)
            {
                Main.ShowConversation(its, isQuiet: true);
            }

            _app.Current = its;
        }

        _speaker.Window = Main._window;
        if (_app.IsActive)
        {
            Main._window.Present();
            Main.FocusBox();
        }

        _window.InsertActionGroup("buffer", null);
        _window.Empty();
        _window.Destroy();
    }

    /// <summary>Notes where the window is, for the next time.</summary>
    private void KeepPlace()
    {
        _panes.ForEach(p => p.Box.Writing.Keep());
        if (_comes is not null)
        {
            // It was never shown as it was left.
            return;
        }

        (_place.IsMaximized, _place.IsFullScreen) = (_window.Maximized, _window.Fullscreened);
        if (!_window.Maximized && !_window.Fullscreened && _window.GetWidth() > 0)
        {
            (_place.Width, _place.Height) = (_window.GetWidth(), _window.GetHeight());
        }
    }
}
