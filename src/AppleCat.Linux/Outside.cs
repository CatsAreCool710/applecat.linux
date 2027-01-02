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

namespace AppleCat.Linux;

/// <summary>Sounds and notifications: what reaches a user who is doing something else.</summary>
public sealed class Outside : IDisposable
{
    private readonly ChatApp _app;
    private readonly Action<Conversation?> _open;
    private readonly Notifications _notifications;
    private readonly Delivery _delivery;
    private IReadOnlyDictionary<SoundEvent, string>? _files;

    /// <param name="delivery">Decides what tells the user of something.</param>
    /// <param name="open">Brings AppleCat to the front, with a conversation if one is given.</param>
    public Outside(ChatApp app, Delivery delivery, Action<Conversation?> open, Notifications? notifications = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(delivery);
        (_app, _delivery, _open, _notifications) = (app, delivery, open, notifications ?? new Notifications());
        delivery.Notifier = () => _notifications.Program;
        Player.Hearing = app.Hearing;
        _ = _notifications.LookAsync();
        _notifications.Chosen += Chosen;
        app.Alerted += OnAlert;
        app.Sounded += OnSound;
        app.SoundTried += OnSoundTried;
        app.FileSounded += OnFileSound;
        app.PreferencesChanged += OnPreferences;
        OnPreferences();
    }

    public SoundPlayer Player { get; } = new();

    /// <summary>What to do instead of playing a sound, such as ringing the bell of a terminal on another computer. It says whether it did that. One from a file of a script or plugin has no event.</summary>
    public Func<SoundEvent?, bool>? Takes { get; init; }

    /// <summary>Something to do besides, when an alert comes that the user hasn't seen.</summary>
    public event Action<Alert>? Alerted;

    /// <summary>Something that goes to the terminal, as a notification or its bell.</summary>
    public event Action<Alert, NotifyWays>? Rang;

    /// <summary>Takes away the notifications about what was read since.</summary>
    public void Clean() => _notifications.Clean(_app.IsActive);

    /// <summary>What came with a click on a notification, and allows a window to come to the front.</summary>
    public string? TakeToken() => _notifications.TakeToken();

    /// <summary>Shows something about AppleCat itself as a notification.</summary>
    public void Tell(string title, string text) => _ = _notifications.TellAsync(title, text);

    public void Dispose()
    {
        _app.Alerted -= OnAlert;
        _app.Sounded -= OnSound;
        _app.SoundTried -= OnSoundTried;
        _app.FileSounded -= OnFileSound;
        _app.PreferencesChanged -= OnPreferences;
        _notifications.Dispose();
        Player.Dispose();
    }

    internal static bool IsOpen(ChatApp app, Alert alert) => alert.Kind != AlertKind.Test && app.Sees(alert.Conversation);

    private void OnAlert(Alert alert)
    {
        var p = _app.Preferences;

        // The user waits for a test, wherever they are.
        var isTest = alert.Kind == AlertKind.Test;
        var isOpen = IsOpen(_app, alert);
        var (ways, isQuiet) = _delivery.Take(alert, isOpen, p.NotifiesInFront, p.PopsUpSpoken || isTest);
        if (isTest && _delivery.HadNoWay)
        {
            _app.Announcer.Answer("The test notification had nowhere to go. /notifications status says what there is");
        }

        if (!alert.IsSeen && !isTest && (!_app.IsActive || (p.NotifiesInFront && !isOpen)))
        {
            Alerted?.Invoke(alert);
        }

        if ((ways & (NotifyWays.Terminal | NotifyWays.Bell)) != NotifyWays.None)
        {
            Rang?.Invoke(alert, ways);
        }

        if (ways.HasFlag(NotifyWays.Desktop))
        {
            _ = _notifications.ShowAsync(alert, _app.Networks.Count(n => n.IsConnected) > 1, isQuiet);
        }
    }

    private void OnSound(SoundEvent sound)
    {
        if (Takes?.Invoke(sound) != true)
        {
            Player.Play(sound, _files ??= SoundThemes.FilesOf(_app.DataFolder, _app.Preferences.SoundTheme, _app.Preferences.SoundFiles), _app.Preferences.SoundVolume);
        }
    }

    private void OnSoundTried(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files)
    {
        if (Takes?.Invoke(sound) != true)
        {
            Player.Play(sound, files, _app.Preferences.SoundVolume);
        }
    }

    /// <summary>One that a script or plugin plays.</summary>
    private void OnFileSound(string path, string about)
    {
        if (Takes?.Invoke(null) != true)
        {
            Player.Play(path, _app.Preferences.SoundVolume);
        }
    }

    private void OnPreferences()
    {
        _files = null;
        Player.Use(_app.Preferences);
    }

    private void Chosen(Alert alert, string what, string text)
    {
        var where = alert.Conversation;
        switch (what)
        {
            case "reply":
                if (text.Trim().Length > 0)
                {
                    _ = alert.ReplyAsync(text);
                }

                break;
            case "read":
                where.MarkAllRead();
                _app.Announcer.Answer($"{where.SpokenTitle} marked as read");
                break;
            case "mute":
                where.NotificationsMutedUntil = _app.Clock.GetUtcNow().AddHours(1);
                _app.Announcer.Answer($"{where.SpokenTitle}: notifications off for 1 hour");
                break;
            default:
                _open(alert.Kind != AlertKind.Test && _app.Conversations.Contains(where.Buffer) ? where : null);
                break;
        }
    }
}
