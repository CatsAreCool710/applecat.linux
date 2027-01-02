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
using AppleCat.Irc.Protocol;

namespace AppleCat.Forms;

/// <summary>What spam protection caught, on every network, and a way to say that it wasn't spam.</summary>
public static class SpamPages
{
    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => Make(own, app));
    }

    private static Pages Make(IDialogs dialogs, ChatApp app)
    {
        var list = new ListField("_Messages") { Empty = app.Preferences.GuardsSpam ? "Nothing caught" : "Spam protection is off. Settings, Privacy and security, Spam protection turns it on" };
        Action look = () => { };
        var pages = Pages.Reading("Caught spam", f => look = Fill(f, list, dialogs, app));
        pages.StartField = list;

        // Nothing tells when there is more.
        var second = new Pause(TimeSpan.FromSeconds(1));
        void Look()
        {
            look();
            second.Start(Look);
        }

        second.Start(Look);
        pages.Closed += second.Stop;
        return pages;
    }

    /// <summary>Gives what looks at the messages again.</summary>
    private static Action Fill(Form f, ListField list, IDialogs dialogs, ChatApp app)
    {
        f.Note("The newest messages that spam protection took for spam since AppleCat started. If one wasn't spam, say so, and what that person writes is never taken for it again.");
        f.Add(list);
        ButtonsField? buttons = null;
        List<(ChatNetwork Network, SpamMessage Message)> shown = [];
        string Row((ChatNetwork Network, SpamMessage Message) its)
        {
            var (network, message) = its;
            var time = message.Time.ToLocalTime();
            return $"{time.ToString(time.Date == app.Clock.GetLocalNow().Date ? "t" : "g", CultureInfo.CurrentCulture)}, {message.Nick}"
                + (network.Names.Equals(message.Conversation, message.Nick) ? "" : $" in {message.Conversation}") + (app.Networks.Count > 1 ? $", {network.Title}" : "")
                + $": {message.Text}. {message.Reason}";
        }

        void Show(int selected, bool focuses)
        {
            shown = Caught(app);
            list.Fill(shown.Select(Row), selected, focuses);
            buttons?.Refresh();
        }

        void Look()
        {
            if (!Caught(app).SequenceEqual(shown))
            {
                // More come above it. The one that the user is at stays selected.
                var at = list.Selected >= 0 ? shown[list.Selected] : default;
                var now = Caught(app).IndexOf(at);
                Show(now >= 0 ? now : Math.Max(0, list.Selected), focuses: false);
            }
        }

        void Allow()
        {
            if (shown.ElementAtOrDefault(list.Selected) is { Network: { } network, Message: { } message })
            {
                var said = Clear(network, message.Nick);
                Show(list.Selected, focuses: true);
                dialogs.Say(said);
            }
        }

        void Read()
        {
            if (shown.ElementAtOrDefault(list.Selected) is { Message: { } message })
            {
                dialogs.ShowText($"Message from {message.Nick}", message.Text);
            }
        }

        list.Chosen = () =>
        {
            Read();
            return Task.CompletedTask;
        };
        bool IsAny() => shown.Count > 0;
        buttons = f.Buttons(
            new ButtonAction("_It wasn't spam", Allow) { CanRun = IsAny },
            new ButtonAction("_View message", Read) { CanRun = IsAny },
            new ButtonAction("C_lear the list", () =>
            {
                foreach (var network in app.Networks)
                {
                    network.Spam.Forget();
                }

                Show(-1, focuses: true);
                dialogs.Say("The list is empty");
            })
            { CanRun = IsAny });
        Show(0, focuses: false);
        return Look;
    }

    /// <summary>The newest first. Who is known never sends spam, so what came from them was cleared since.</summary>
    private static List<(ChatNetwork Network, SpamMessage Message)> Caught(ChatApp app) =>
    [
        .. app.Networks.SelectMany(n => n.Spam.Caught.Where(m => !n.Config.Known.Contains(m.Nick, n.Names)).Select(m => (Network: n, Message: m))).OrderByDescending(c => c.Message.Time),
    ];

    /// <summary>Has someone count as known from now on, and ends what they were ignored for. Gives what to say.</summary>
    private static string Clear(ChatNetwork network, string nick)
    {
        network.Strangers.Accept(nick);

        // They are ignored by their address, which a channel that they are in tells.
        var user = network.Conversations.Select(c => c.FindPerson(nick)?.Member.User).FirstOrDefault(u => u is { User: not null, Host: not null });
        bool IsFor(string mask) => network.Names.Equals(mask, nick) || (user is not null && mask.Contains('!', StringComparison.Ordinal)
            && IrcMask.IsMatch(mask, $"{user.Nick}!{user.User}@{user.Host}", network.Rules.CaseMapping));
        List<IgnoredEntry> temporary = [.. network.IgnoredEntries.Where(i => !i.IsEverywhere && i.Text.Contains(" -until ", StringComparison.OrdinalIgnoreCase))];
        var ended = temporary.FindAll(i => IsFor(i.Mask));
        ended.ForEach(network.StopIgnoring);
        return $"{nick} is known now" + (ended.Count > 0 ? " and no longer ignored"
            : user is null && temporary.Count > 0 ? ". If they are still ignored, remove them under Ignored, friends, relay bots and nick colors in the Tools menu" : "");
    }
}
