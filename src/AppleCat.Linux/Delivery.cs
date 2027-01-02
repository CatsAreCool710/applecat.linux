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

/// <summary>What tells the user of a message that is for them.</summary>
[Flags]
public enum NotifyWays
{
    None = 0,

    /// <summary>Fenrir speaks it, and keeps it in its list.</summary>
    Fenrir = 1,

    /// <summary>A notification of the desktop. The screen reader there speaks it.</summary>
    Desktop = 2,

    /// <summary>The terminal makes a notification of it, if it can.</summary>
    Terminal = 4,
    Bell = 8,
}

/// <summary>When something gets a message besides what is chosen for the place where the user is.</summary>
public enum NotifyWhen
{
    /// <summary>What is chosen for each place counts.</summary>
    Background,

    /// <summary>Every message for the user goes there too, but not those in the open buffer.</summary>
    Always,
    Off,
}

/// <summary>
/// Decides who tells the user of a message that is for them, so that it is heard once: whatever keeps it
/// in a list also speaks it. The core says it first and has it notified right after that. So what it says
/// is held back for that moment.
/// </summary>
public sealed class Delivery(ScreenReaders readers)
{
    /// <summary>Programs that show notifications in a way that no screen reader of the desktop can read.</summary>
    private static readonly string[] _unread = ["awesome", "deadd-notification-center", "dunst", "fnott", "mako", "naughty", "notify-osd", "twmnd", "wired"];

    private (string Text, ChatLine Line, Action<bool> Say)? _held;

    public Place Place { get; set; }

    /// <summary>The program that shows the notifications of the desktop, or null when there is none.</summary>
    public Func<string?> Notifier { get; set; } = static () => null;

    /// <summary>What was chosen for everywhere, and for each place that has its own. Null for whatever suits it.</summary>
    public IReadOnlyDictionary<Place, NotifyWays?> Chosen { get; set; } = new Dictionary<Place, NotifyWays?>();

    public NotifyWhen Fenrir { get; set; }

    public NotifyWhen Desktop { get; set; }

    /// <summary>Notifications of the desktop are wanted at all.</summary>
    public bool HasDesktop { get; set; } = true;

    /// <summary>What has become a notification is also spoken.</summary>
    public bool SpeaksToo { get; set; }

    /// <summary>Encrypted messages may be shown in notifications, and so be kept by other programs.</summary>
    public bool KeepsEncrypted { get; set; }

    /// <summary>The last one went nowhere.</summary>
    public bool HadNoWay { get; private set; }

    /// <summary>What became of the last one, for the user to read.</summary>
    public string Last { get; private set; } = "No message for you has come since AppleCat was started";

    /// <summary>
    /// Holds back what is said about a message until it is known whether something else tells it. Returns
    /// false when it is to be said at once.
    /// </summary>
    /// <param name="say">Says it. It is given whether the user has heard it already.</param>
    public bool Hold(string text, bool interrupts, ChatLine? about, Action<bool> say)
    {
        Release();
        if (interrupts || about is not { IsChat: true, IsOwn: false, IsHistory: false } || SynchronizationContext.Current is not { } turn)
        {
            return false;
        }

        _held = (text, about, say);
        turn.Post(_ =>
        {
            if (_held?.Line == about)
            {
                Release();
            }
        }, null);
        return true;
    }

    /// <summary>Sends a message on its way, and says what else is to be done with it.</summary>
    /// <param name="isOpen">It is in the buffer that is open.</param>
    /// <param name="notifiesInFront">Notifications are wanted while the user is in AppleCat too.</param>
    /// <returns>The ways that the program has to see to, and whether the desktop only keeps it.</returns>
    public (NotifyWays Ways, bool IsQuiet) Take(Alert alert, bool isOpen, bool notifiesInFront, bool popsUpSpoken)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var held = _held is { } one && one.Line == alert.Line ? one : ((string Text, ChatLine Line, Action<bool> Say)?)null;
        if (alert.IsSeen || (Place == Place.Here && isOpen))
        {
            Release();
            return default;
        }

        var ways = WaysFor(alert, notifiesInFront);
        var hidesText = alert.Line.IsEncrypted && !KeepsEncrypted;
        var isTold = ways.HasFlag(NotifyWays.Fenrir) && !hidesText && readers.Notify(held?.Text ?? $"{alert.Title}: {(alert.Line.IsChat ? alert.Line.ShownPlainText : alert.Text)}");
        if (!isTold)
        {
            ways &= ~NotifyWays.Fenrir;
        }

        HadNoWay = ways == NotifyWays.None;

        // One that shows no text has told nothing yet.
        var isRead = ways.HasFlag(NotifyWays.Desktop) && !hidesText && IsReadAloud;
        if (held is not null)
        {
            _held = null;
            held.Value.Say((isTold || isRead) && !SpeaksToo);
        }

        if (alert.Kind == AlertKind.Test && ways == NotifyWays.None)
        {
            Last = "The test had nowhere to go";
            return default;
        }

        Last = $"The last message for you, at {alert.Line.Time.ToLocalTime():t}, {(ways == NotifyWays.None ? "was not a notification" : "went to " + Name(ways))}{(ways.HasFlag(NotifyWays.Desktop) && Notifier() is null ? ", but nothing here shows notifications of the desktop" : "")}";
        return (ways & ~NotifyWays.Fenrir, (isTold || (!isRead && alert.IsSpoken && Place == Place.Here)) && !popsUpSpoken);
    }

    /// <summary>Says what is held back, if anything is.</summary>
    public void Release()
    {
        if (_held is { } held)
        {
            _held = null;
            held.Say(false);
        }
    }

    /// <summary>A screen reader speaks what the desktop shows.</summary>
    public bool IsReadAloud => readers.IsAnyOfDesktop && Notifier() is { } program
        && (!_unread.Contains(program, StringComparer.OrdinalIgnoreCase) || (readers.IsCthulhuThere && program.Equals("mako", StringComparison.OrdinalIgnoreCase)));

    /// <summary>What a message for the user would go through now.</summary>
    public NotifyWays Now => At(Place, isNews: false, notifiesInFront: false);

    /// <summary>All that is known here about notifications, one thing on each line.</summary>
    /// <param name="source">How it is known where the user is, or null when that needs no words.</param>
    /// <param name="places">The places that there are for this version.</param>
    public string Describe(string? source, params IReadOnlyList<Place> places)
    {
        var found = readers.Found;
        var program = Notifier();
        List<string> lines =
        [
            found.Length > 0 ? $"Screen readers found: {found}" : OperatingSystem.IsMacOS() ? "VoiceOver isn't running here" : "No screen reader that takes text from programs was found",
            program is null ? "Nothing here shows notifications of the desktop"
                : $"Notifications of the desktop are shown by {program}" + (readers.IsAnyOfDesktop && !IsReadAloud ? ". The screen reader can't read those, so AppleCat speaks the messages too" : ""),
        ];
        if (source is not null)
        {
            lines.Add($"Where you are: {source}");
        }

        lines.AddRange(places.Select(p => $"{p switch
        {
            Place.Window => "In another window of GNU Screen or tmux",
            Place.Desktop => "In another window of the desktop",
            Place.Console => "On a console with text",
            Place.Detached => "While GNU Screen or tmux is detached",
            _ => "In AppleCat",
        }}, messages for you {To(At(p, isNews: false, notifiesInFront: false) & (HasDesktop ? ~NotifyWays.None : ~NotifyWays.Desktop))}"));
        if (readers.FenrirTrouble is { Length: > 0 } trouble)
        {
            lines.Add($"Fenrir refused the last text: {trouble}");
        }

        lines.Add(Last);
        return string.Join('\n', lines);

        static string To(NotifyWays ways) => ways == NotifyWays.None ? "make no notification" : $"go to {Name(ways)}";
    }

    /// <summary>These ways in words, such as Fenrir and the notifications of the desktop.</summary>
    public static string Name(NotifyWays ways)
    {
        string[] all =
        [
            .. ways.HasFlag(NotifyWays.Fenrir) ? ["Fenrir"] : Array.Empty<string>(),
            .. ways.HasFlag(NotifyWays.Desktop) ? ["the notifications of the desktop"] : Array.Empty<string>(),
            .. ways.HasFlag(NotifyWays.Terminal) ? ["the terminal"] : Array.Empty<string>(),
            .. ways.HasFlag(NotifyWays.Bell) ? ["the bell"] : Array.Empty<string>(),
        ];
        return all.Length switch
        {
            0 => "nothing",
            1 => all[0],
            _ => string.Join(", ", all[..^1]) + " and " + all[^1],
        };
    }

    private NotifyWays WaysFor(Alert alert, bool notifiesInFront)
    {
        // Only messages belong in the list of a screen reader by themselves, and not that a connection was lost.
        var ways = At(Place, alert.Kind is AlertKind.Connection or AlertKind.Error, notifiesInFront);
        if (alert.Kind is AlertKind.Mention or AlertKind.PrivateMessage)
        {
            ways |= (Fenrir == NotifyWhen.Always ? NotifyWays.Fenrir : 0) | (Desktop == NotifyWhen.Always ? NotifyWays.Desktop : 0);
        }

        // The user waits for a test, so it comes in front too.
        if (alert.Kind == AlertKind.Test && Place == Place.Here && ways == NotifyWays.None && Desktop != NotifyWhen.Off && Chosen.GetValueOrDefault(Place) is null)
        {
            ways = NotifyWays.Desktop;
        }

        return HasDesktop ? ways : ways & ~NotifyWays.Desktop;
    }

    private NotifyWays At(Place place, bool isNews, bool notifiesInFront)
    {
        var chosen = Chosen.GetValueOrDefault(place);
        var ways = chosen ?? place switch
        {
            Place.Here => readers.HasFenrirHere && !isNews ? NotifyWays.Fenrir : NotifyWays.None,
            Place.Window when readers.HasFenrirHere && Fenrir != NotifyWhen.Off => isNews ? NotifyWays.None : NotifyWays.Fenrir,
            Place.Console when readers.HasFenrir && Fenrir != NotifyWhen.Off => isNews ? NotifyWays.None : NotifyWays.Fenrir,
            Place.Detached when readers.IsOnText && readers.HasFenrir && Fenrir != NotifyWhen.Off => isNews ? NotifyWays.None : NotifyWays.Fenrir,

            // The desktop of this computer isn't the one that the user sits at.
            Place.Desktop or Place.Window when readers.IsOverSsh => NotifyWays.Terminal,
            _ => NotifyWays.Desktop,
        };
        if (place == Place.Here)
        {
            // In front, only the list of Fenrir takes the place of what the screen shows.
            ways = (ways & NotifyWays.Fenrir) | (notifiesInFront ? chosen is null ? NotifyWays.Desktop : ways & ~NotifyWays.Fenrir : 0);
        }

        ways &= ~((Fenrir == NotifyWhen.Off ? NotifyWays.Fenrir : 0) | (Desktop == NotifyWhen.Off ? NotifyWays.Desktop : 0));
        return ways;
    }
}
