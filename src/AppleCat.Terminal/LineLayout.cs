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
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Text;

namespace AppleCat.Terminal;

/// <summary>What a line of a conversation looks like in the terminal, by the same settings as in a window.</summary>
/// <param name="background">The background of the terminal, on which colors have to be readable.</param>
internal sealed class LineLayout(Preferences preferences, Paint paint, Rgb background)
{
    /// <summary>About as wide as most nicks. The setting for it counts the points of a window.</summary>
    private const int PointsPerCell = 8;

    private readonly bool _isDark = ReadableColors.Contrast(background, Rgb.White) > ReadableColors.Contrast(background, Rgb.Black);

    /// <summary>The rows of a line.</summary>
    public List<string> Rows(ChatLine line, ServerRules rules, int width)
    {
        var body = new List<Piece>();
        var time = Time(line);
        if (line.IsFirstUnread)
        {
            return [.. paint.Rows([new("New messages", new(IsBold: true))], width), .. Whole()];
        }

        return Whole();

        List<string> Whole()
        {
            if (preferences.Layout == MessageLayout.Custom && line.Kind != LineKind.Day)
            {
                AddCustom(body, line, rules);
                return paint.Rows(body, width);
            }

            if (!line.IsChat)
            {
                AddFrom(body, line);
                body.Add(new(line.LaidText ?? line.PlainText, LookOf(line)));
                return Timed(time, body, width);
            }

            AddFrom(body, line);
            var head = new List<Piece>();
            var isApart = preferences.Layout is MessageLayout.Columns or MessageLayout.Grouped;
            AddHead(isApart ? head : body, line, isApart);
            var text = new List<Piece>();
            AddAnswered(text, line);
            AddMessage(text, line, rules);
            AddState(text, line);
            switch (preferences.Layout)
            {
                case MessageLayout.Grouped when line.IsContinued:
                    return paint.Rows(text, width);
                case MessageLayout.Grouped:
                    return [.. Timed(time, [.. body, .. head], width), .. paint.Rows(text, width)];
                case MessageLayout.Columns:
                    var column = Math.Clamp(preferences.NickColumnWidth / PointsPerCell, 4, width / 2);
                    var free = column - head.Sum(p => Cells(p.Text));
                    return Timed(time, [.. body, new(new string(' ', Math.Max(0, free))), .. head, new(" "), .. text], width, column + 1);
                default:
                    return Timed(time, [.. body, .. text], width);
            }
        }
    }

    /// <summary>Something that isn't a line of a conversation, such as an answer to a command.</summary>
    public List<string> Rows(string text, int width) => paint.Rows([new(text, new(Chat("event")))], width);

    public List<string> Heading(string text, int width) => paint.Rows([new(text, new(IsBold: true))], width);

    private static int Cells(string text)
    {
        var letters = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        var cells = 0;
        while (letters.MoveNext())
        {
            cells += Paint.Width(letters.GetTextElement());
        }

        return cells;
    }

    private List<string> Timed(string time, List<Piece> body, int width, int indent = 0)
    {
        if (time.Length == 0)
        {
            return paint.Rows(body, width, indent);
        }

        var piece = new Piece(time, new(Chat("time")));
        return preferences.ShownTime == TimePlace.After ? paint.Rows([.. body, new(" "), piece], width, indent)
            : paint.Rows([piece, new(" "), .. body], width, indent == 0 ? 0 : indent + time.Length + 1);
    }

    private string Time(ChatLine line) => preferences.ShownTime == TimePlace.None || line.ShownTime.Length == 0
        || (preferences.ShowsTimeOnce && line.HasTimeOfPrevious) ? ""
        : preferences.TimeBrackets switch
        {
            Brackets.Square => $"[{line.ShownTime}]",
            Brackets.Round => $"({line.ShownTime})",
            Brackets.Angle => $"<{line.ShownTime}>",
            _ => line.ShownTime,
        };

    /// <summary>One of the colors of chat. What looks like any other text keeps the terminal's own color, unless the user chose one.</summary>
    private Rgb? Chat(string name)
    {
        var color = ChatColors.All.First(c => c.Name == name);
        var usual = ChatColors.All[0];
        return !paint.HasColors || (color.Light == usual.Light && color.Dark == usual.Dark && !preferences.Colors.ContainsKey(name)) ? null
            : ChatColors.Of(preferences, color, _isDark, background);
    }

    private Look LookOf(ChatLine line) => line.Kind switch
    {
        LineKind.Day => new(IsBold: true),
        LineKind.Error => new(Chat("error"), IsBold: true),
        _ when line.IsChat => new(Chat(line.IsMention ? "mention" : line.IsOwn ? "own" : line.Kind switch { LineKind.Action => "action", LineKind.Notice => "notice", _ => "text" }),
            IsBold: preferences.HasBoldText || line.IsMention),
        _ when !preferences.ColorsEvents => new(Chat("event")),
        _ when (line.Level & Levels.Joins) != 0 => new(Chat("join")),
        _ when (line.Level & (Levels.Parts | Levels.Quits | Levels.Kicks)) != 0 => new(Chat("part")),
        _ => new(Chat("event")),
    };

    private void AddFrom(List<Piece> to, ChatLine line)
    {
        if (line.From.Length > 0)
        {
            to.Add(new(line.From + " ", new(Chat("event"))));
        }
    }

    private Piece Nick(ChatLine line) => new(line.Sender, new(
        !paint.HasColors ? null : preferences.ColorsNicks && !line.IsOwn ? ReadableColors.ForNick(line.Sender, background) : Chat(line.IsOwn ? "own_nick" : "nick"),
        IsBold: true));

    private void AddHead(List<Piece> to, ChatLine line, bool isApart)
    {
        var dim = new Look(Chat("event"));
        var (before, after) = line.Kind == LineKind.Action ? (isApart ? "" : "* ", "") : preferences.NickMarks switch
        {
            NickMarks.Angle => ("<", ">"),
            NickMarks.Square => ("[", "]"),
            NickMarks.Colon when !isApart => ("", ":"),
            _ => ("", ""),
        };
        if (line.Kind == LineKind.Notice)
        {
            to.Add(new("Notice from ", dim));
        }

        if (isApart && line.Kind == LineKind.Action && preferences.Layout == MessageLayout.Columns)
        {
            // The nick is part of what is said here.
            to.Add(new("*"));
            return;
        }

        to.Add(new(before));
        AddRoles(to, line);
        to.Add(Nick(line));
        AddAbout(to, line);
        to.Add(new(after + (isApart ? "" : " ")));
    }

    /// <summary>A terminal has no pictures, so signs stand for them.</summary>
    private void AddRoles(List<Piece> to, ChatLine line)
    {
        foreach (var role in preferences.MessageRoles == RoleStyle.None ? [] : line.Roles)
        {
            var text = preferences.MessageRoles == RoleStyle.Words ? role.Name + " " : role.Sign;
            to.Add(new(text, new(preferences.ColorsRoles ? Chat(role.Color) : null)));
        }
    }

    private void AddAbout(List<Piece> to, ChatLine line)
    {
        void Say(string text) => to.Add(new($" ({text})", new(Chat("event"))));
        if (preferences.MessageRoles is RoleStyle.Signs or RoleStyle.Icons)
        {
            foreach (var role in line.Roles.Where(r => r.Sign.Length == 0))
            {
                Say(role.Name);
            }
        }

        if (line.RelayedBy.Length > 0)
        {
            Say("via " + line.RelayedBy);
        }

        if (line.OnlyFor.Length > 0 || line.IsPrivateInChannel)
        {
            Say(line.OnlyFor.Length > 0 ? $"to {line.OnlyFor} only" : "to you only");
        }

        if (line.IsNotEncrypted)
        {
            Say("not encrypted");
        }
    }

    private void AddAnswered(List<Piece> to, ChatLine line)
    {
        if (line.RepliesTo is { } original)
        {
            to.Add(new($"(to {original.Sender}: {Wording.Shorten(original.ShownPlainText)}) ", new(Chat("event"))));
        }
    }

    private void AddState(List<Piece> to, ChatLine line)
    {
        // A line that is on its way is shown once, as sent. Trouble is told when it comes.
        if (line.SendState == SendState.Failed)
        {
            to.Add(new($" (not sent{(line.Trouble.Length > 0 ? ": " + line.Trouble : "")})", new(Chat("error"))));
        }
        else if (line.SendState == SendState.Unknown)
        {
            to.Add(new(" (may not have been sent)", new(Chat("error"))));
        }

        if (!line.Reactions.IsEmpty)
        {
            to.Add(new($" ({Wording.Reactions(line.Reactions)})", new(Chat("event"))));
        }
    }

    private void AddMessage(List<Piece> to, ChatLine line, ServerRules rules)
    {
        if (preferences.Layout == MessageLayout.Columns && line.Kind == LineKind.Action)
        {
            to.Add(Nick(line));
            AddAbout(to, line);
            to.Add(new(" "));
        }

        if (line.IsDeleted)
        {
            to.Add(new("deleted message", new(IsItalic: true)));
        }
        else
        {
            AddText(to, line, rules);
        }
    }

    /// <summary>The text in pieces that look the same, cut again where links begin and end.</summary>
    private void AddText(List<Piece> to, ChatLine line, ServerRules rules)
    {
        var usual = LookOf(line);
        var links = Links.Find(FormattedText.Strip(line.ShownText), rules);
        var at = 0;
        var link = 0;
        foreach (var span in FormattedText.Parse(line.ShownText))
        {
            var text = span.Text;
            while (text.Length > 0)
            {
                while (link < links.Length && links[link].Start + links[link].Length <= at)
                {
                    link++;
                }

                var isInside = link < links.Length && links[link].Start <= at;
                var next = link >= links.Length ? int.MaxValue : isInside ? links[link].Start + links[link].Length : links[link].Start;
                var length = Math.Min(text.Length, next - at);
                var look = Dress(usual, span.Style);
                if (isInside && Links.IsSafe(links[link].Target))
                {
                    look = look with { Front = look.Front ?? Chat("link"), IsUnderlined = true, Link = links[link].Target };
                }

                to.Add(new(text[..length], look));
                at += length;
                text = text[length..];
            }
        }
    }

    private Look Dress(Look look, TextStyle style)
    {
        if (preferences.ShowsFormatting)
        {
            look = look with { IsBold = look.IsBold || style.Bold, IsItalic = style.Italic, IsUnderlined = style.Underline, IsStruck = style.Strikethrough };
        }

        if (!preferences.ShowsColors || !paint.HasColors)
        {
            return look;
        }

        var (front, back) = style.Reversed ? (style.Background, style.Foreground) : (style.Foreground, style.Background);
        if (style.Reversed && front is null && back is null)
        {
            return look with { IsReversed = true };
        }

        if (back is { } b)
        {
            var behind = ReadableColors.From(b);

            // Text in the color of its background is hidden on purpose.
            return look with
            {
                Back = behind,
                Front = front is not { } f ? ReadableColors.On(behind, _isDark ? Rgb.White : Rgb.Black) : f == b ? behind : ReadableColors.On(behind, ReadableColors.From(f)),
            };
        }

        return front is { } own ? look with { Front = ReadableColors.On(background, ReadableColors.From(own)) } : look;
    }

    /// <summary>In the order that the user's own formats give.</summary>
    private void AddCustom(List<Piece> to, ChatLine line, ServerRules rules)
    {
        AddAnswered(to, line);
        foreach (var (name, text) in line.Pieces)
        {
            switch (name)
            {
                case "time":
                    to.Add(new(text, new(Chat("time"))));
                    break;
                case "nick":
                    to.Add(Nick(line));
                    AddAbout(to, line);
                    break;
                case "role" or "sign":
                    to.Add(new(text, new(preferences.ColorsRoles && line.Roles.Length > 0 ? Chat(line.Roles[0].Color) : null)));
                    break;
                case "channel":
                    to.Add(new(text, new(Chat("event"))));
                    break;
                case "message" when line.IsChat:
                    AddMessage(to, line, rules);
                    break;
                case "message":
                    to.Add(new(line.LaidText ?? line.PlainText, LookOf(line)));
                    break;
                default:
                    to.Add(new(text));
                    break;
            }
        }

        AddState(to, line);
    }
}
