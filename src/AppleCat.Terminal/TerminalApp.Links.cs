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
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>Opens links and copies messages, by key and by command.</summary>
internal sealed partial class TerminalApp
{
    /// <summary>The first of several messages to copy.</summary>
    private ChatLine? _copiesFrom;

    /// <summary>The message that the user is on, if they went to one.</summary>
    private ChatLine? Chosen => _reading is { } line && (_marksReading || !IsFull) && _shown!.Lines.Contains(line) ? line : null;

    private void AddLinks()
    {
        void Add(string id, string about, string keys, Action run) => _actions.Add(new(id, about, keys, () =>
        {
            if (_shown is null)
            {
                return false;
            }

            run();
            return true;
        }));

        Add("link", "Open the link in the message", "Alt+L", () => _ = OpenLinkInAsync());
        Add("copy", "Copy message", "Alt+C", () => CopyMessages(LineToCopy));
        Add("copy_link", "Copy the link in the message", "Alt+U", () => _ = CopyLinkInAsync());
        Add("copy_from", "Copy several messages, from this one on", "Alt+M", () =>
        {
            _copiesFrom = LineToCopy;
            Tell(_copiesFrom is null ? "No message" : "The first message to copy. Go to the last one and copy it");
        });
        Add("copy_words", "Copy only what was said", "", () => CopyOne(l => l.ShownPlainText));
        Add("copy_with_time", "Copy with time and nick", "", () => CopyOne(l => _app.Wording.Copied(l, Wording.CopyFormats[^1].Format)));
    }

    private ChatLine? LineToCopy => Chosen ?? _shown!.Lines.LastOrDefault(l => l.IsChat);

    private void CopyOne(Func<ChatLine, string> text)
    {
        if (LineToCopy is { } line)
        {
            _ = CopyAsync(text(line));
        }
        else
        {
            Tell("No message");
        }
    }

    private void CopyMessages(ChatLine? last)
    {
        var lines = _shown!.Lines;
        var (from, to) = (_copiesFrom is { } first ? lines.IndexOf(first) : -1, last is null ? -1 : lines.IndexOf(last));
        _copiesFrom = null;
        if (to < 0)
        {
            Tell("No message");
            return;
        }

        var (start, end) = from < 0 ? (to, to) : (Math.Min(from, to), Math.Max(from, to));
        _ = CopyAsync(string.Join(Environment.NewLine, lines.Skip(start).Take(end - start + 1).Where(l => !l.IsSeparator).Select(l => _app.Wording.Copied(l))));
    }

    private List<string> LinksIn(ChatLine line) => [.. _app.LinksOf(line, ChatApp.HomeOf(Here, line).Network.Rules).Select(l => l.Target).Distinct()];

    /// <summary>A link of the message that the user is on, or else of the newest that has one. They choose when it has several.</summary>
    private async Task<(ChatNetwork Network, string Target)?> ChooseLinkAsync(string what)
    {
        var line = Chosen ?? _shown!.Lines.LastOrDefault(l => l.IsChat && LinksIn(l).Count > 0);
        var links = line is null ? [] : LinksIn(line);
        if (line is null || links.Count == 0)
        {
            Tell(Chosen is null ? "No links here" : "No link in this message");
            return null;
        }

        return await ChooseLinkAsync(line, links, what, () => Here, question => _questions.AskAsync(question, "Number: "));
    }

    internal static async Task<(ChatNetwork Network, string Target)?> ChooseLinkAsync(ChatLine line, List<string> links, string what,
        Func<Conversation> here, Func<string, Task<string?>> ask)
    {
        var network = ChatApp.HomeOf(here(), line).Network;
        if (links.Count == 1)
        {
            return (network, links[0]);
        }

        var question = string.Join('\n', links.Select((l, i) => $"{i + 1}. {l}")) + $"\n{what} Type its number, or nothing for none.";
        while (await ask(question) is { } answer && answer.Trim() is { Length: > 0 } number)
        {
            if (LinkAt(links, number) is { } picked)
            {
                return (network, picked);
            }

            question = $"Type a number from 1 to {links.Count}, or nothing for none.";
        }

        return null;
    }

    internal static string? LinkAt(IReadOnlyList<string> links, string number) =>
        int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && at >= 1 && at <= links.Count ? links[at - 1] : null;

    private async Task OpenLinkInAsync()
    {
        if (await ChooseLinkAsync("Which link opens?") is not { } link)
        {
            return;
        }

        var network = link.Network;
        if (network.Rules.IsChannel(link.Target))
        {
            await _app.JoinAsync(network, link.Target);
        }
        else if (IrcLink.Parse(link.Target) is null)
        {
            await BrowseAsync(link.Target);
        }
        else if (await IsTrustedAsync(link.Target))
        {
            await OpenLinkAsync(link.Target);
        }
    }

    private async Task CopyLinkInAsync()
    {
        if (await ChooseLinkAsync("Which link is copied?") is { } link)
        {
            await CopyAsync(link.Target);
        }
    }

    /// <summary>
    /// It runs on this computer, and not on its desktop. That is most likely a console, also in GNU Screen,
    /// which doesn't say so.
    /// </summary>
    private static bool IsWithoutDesktop => !Has("SSH_CONNECTION") && !Has("DISPLAY") && !Has("WAYLAND_DISPLAY");

    private static bool Has(string variable) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 };

    internal static async Task<string?> CopyToTerminalAsync(string text, Abilities can, Action<string> send, Func<string, string?> variable)
    {
        var (copied, forwarded) = can.Inside == Multiplexer.Tmux
            ? await Programs.CopyToTmuxAsync(text, variable("TMUX"), variable("PATH")) : default;
        if (!forwarded && can.Copy(text) is { Length: > 0 } code)
        {
            send(code);
            if (!copied)
            {
                return "Sent to the terminal, which copies it if it can";
            }
        }

        return copied ? "Copied to tmux, and to your clipboard if the terminal allows it" : null;
    }

    private async Task CopyAsync(string text)
    {
        var paste = "";
        if (!await Programs.CopyAsync(text))
        {
            // A text console has no clipboard. Fenrir has one of its own.
            if ((_sight.IsOnConsole || IsWithoutDesktop) && await _readers.CopyAsync(text))
            {
                paste = ". Fenrir+V pastes it";
            }
            else if (_sight.IsOnConsole)
            {
                Tell("Not copied, because a text console has no clipboard: " + text);
                return;
            }
            else if (await CopyToTerminalAsync(text, Abilities.Now, Display.Send, Environment.GetEnvironmentVariable) is { } answer)
            {
                Tell(answer + ": " + text + _app.CopyNotice(text));
                return;
            }
            else
            {
                Tell("Not copied, because this terminal has no clipboard that AppleCat can use: " + text);
                return;
            }
        }

        Tell("Copied " + text + paste + _app.CopyNotice(text));
        _app.OwnSound(SoundEvent.Copied);
    }

    /// <summary>One that may be fake is asked about first.</summary>
    private async Task<bool> IsTrustedAsync(string address) => _app.WarningAbout(address) is not { } warning
        || await _questions.AgreesAsync(warning.Question.Replace("\n\n", "\n", StringComparison.Ordinal), isRisky: true);

    private async Task BrowseAsync(string address)
    {
        if (!await IsTrustedAsync(address))
        {
            return;
        }

        if (!Programs.HasPlaceForBrowser())
        {
            Tell("Not opened, because there is no desktop here for a browser: " + address);
            return;
        }

        Tell("Opening " + address);
        if (await Programs.BrowseAsync(address) is { } problem)
        {
            Tell($"{problem}: {address}");
        }
    }
}
