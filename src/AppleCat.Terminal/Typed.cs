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
using System.Collections.Frozen;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>What was typed after a slash, as the terminal looks at it before the core does.</summary>
internal readonly record struct Typed(string Name, string Rest)
{
    /// <summary>The commands of the core that do nothing without a network.</summary>
    private static readonly FrozenSet<string> _ofNetworks = new[]
    {
        "accept", "admin", "ame", "amsg", "anick", "as", "away", "awaylist", "awaytell", "back", "ban", "bans", "bitlbee", "bookmark", "bot", "bouncer", "bouncerserv", "bridge", "bs",
        "cancel", "cap", "catchup", "certificate", "chanset", "clientinfo", "close", "controlpanel", "count", "cs", "ctcp", "ctcpreplies", "cycle",
        "dcc", "dehalfop", "deletehistory", "delkey", "deop", "describe", "detach", "devoice", "die", "disconnect", "dline", "dns", "eline", "exceptions",
        "export", "finger", "friend", "gline", "globops", "gzline", "halfop", "hs", "import_log", "info", "invite", "invites", "ison", "join", "key", "keys", "kick",
        "kickban", "kill", "kline", "knock", "knockout", "lag", "links", "list", "locops", "login", "lusers", "map", "me", "metadata", "mode",
        "monitor", "motd", "ms", "msg", "mute", "names", "nctcp", "nick_color", "notice", "ns", "onotice", "op", "oper", "operwall", "otr", "part", "partall", "paste",
        "persistence", "picture", "pin", "ping", "playback", "profile", "qline", "query", "quiets", "raw", "react", "reconnect", "recv", "redact", "register", "rehash", "reopen", "reply", "requests", "resend", "restart",
        "rmreconns", "rmrejoins", "rules", "sajoin", "samode", "sanick", "sapart", "sconnect", "servlist", "setkey", "setname", "shun", "silence", "slap", "source", "squery", "squit", "stats", "tempshun", "time",
        "topic", "trace", "typing", "umode", "unban", "unbridge", "unfriend", "unmute", "unpin", "unreact", "upload", "uptime", "userhost", "userinfo",
        "verify", "voice", "wait", "wall", "wallops", "wc", "who", "whois", "whowas", "wii", "x3", "zline", "znc",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>It has a ^ in front, so that nothing is shown or said of what comes of it.</summary>
    public bool IsHushed { get; init; }

    public bool NeedsNetwork => _ofNetworks.Contains(Name) || (Name == "network" && ((First == "MOVE" && Words.Length < 3) || (First == "SET" && !After.StartsWith('-'))));

    /// <summary>The first word after the command, in capitals.</summary>
    public string First => Words is [var first, ..] ? first.ToUpperInvariant() : "";

    /// <summary>What comes after that word.</summary>
    public string After => Rest.IndexOf(' ', StringComparison.Ordinal) is > 0 and var space ? Rest[space..].Trim() : "";

    public string[] Words => Rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Reads a command, by its full name if it was typed by a short one. Null for a message, and for
    /// what the user, a script or a plugin made, which goes before what is here.
    /// </summary>
    public static Typed? Read(ChatApp app, string text)
    {
        text = Commands.Meant(text.Trim(), app.Preferences);
        if (!text.StartsWith('/') || text.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        var end = text.IndexOfAny([' ', '\t', '\n', '\r']);
        var (name, rest) = end < 0 ? (text[1..], "") : (text[1..end], text[end..].Trim());
        var isHushed = name is ['^', _, ..];
        name = isHushed ? name[1..].TrimStart('/') : name;

        // One can stand for another, as /w for /window did, which is /buffer now.
        for (var i = 0; i < 5 && app.Settings.Aliases.FirstOrDefault(a => a.Key.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Key: not null } alias; i++)
        {
            if (alias.Value.TrimStart('/').Split(' ') is not [{ Length: > 0 } command, "$*"])
            {
                return null;
            }

            if (command.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            name = command;
        }

        if (app.Preferences.HasNumberCommands && rest.Length == 0 && name.Length is > 0 and < 4 && name.All(char.IsAsciiDigit))
        {
            (name, rest) = ("buffer", name);
        }

        if (app.Extensions.Commands.Any(c => c.Command.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var known = Commands.All.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || (c.Aliases.Contains(name, StringComparer.OrdinalIgnoreCase) && !name.Equals("quit", StringComparison.OrdinalIgnoreCase)));
        return new(known?.Name ?? name.ToLowerInvariant(), rest) { IsHushed = isHushed };
    }
}
