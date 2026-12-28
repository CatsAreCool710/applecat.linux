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
using AppleCat.Forms;
using AppleCat.Irc.Protocol;

namespace AppleCat.Terminal;

/// <summary>What a line of a conversation looks like in the terminal, by the same settings as in a window.</summary>
/// <param name="background">The background of the terminal, on which colors have to be readable.</param>
internal sealed class LineLayout(Preferences preferences, Paint paint, Rgb background)
{
    /// <summary>About as wide as most nicks. The setting for it counts the points of a window.</summary>
    private const int PointsPerCell = 8;

    private readonly LineComposer _composer = new(preferences, paint.HasColors, background);

    /// <summary>The rows of a line.</summary>
    /// <param name="origin">The network it is from, where lines of several are together.</param>
    public List<string> Rows(ChatLine line, ServerRules rules, int width, string origin = "")
    {
        var body = new List<Piece>();
        if (origin.Length > 0 && !line.IsSeparator)
        {
            body.Add(new($"[{origin}] ", new(_composer.Chat("event"))));
        }

        var time = _composer.Time(line);
        if (preferences.Layout == MessageLayout.Custom && !line.IsSeparator)
        {
            _composer.AddCustom(body, line, rules);
            AddBehind(body, line);
            return paint.Rows(body, width);
        }

        if (!line.IsChat)
        {
            _composer.AddFrom(body, line);
            body.Add(new(line.LaidText ?? line.PlainText, _composer.LookOf(line)));
            AddBehind(body, line);
            return Timed(time, body, width);
        }

        _composer.AddFrom(body, line);
        var head = new List<Piece>();
        var isApart = preferences.Layout is MessageLayout.Columns or MessageLayout.Grouped;
        _composer.AddHead(isApart ? head : body, line, isApart);
        var text = new List<Piece>();
        _composer.AddAnswered(text, line);
        _composer.AddMessage(text, line, rules);
        AddBehind(text, line);
        _composer.AddState(text, line);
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

    /// <summary>What is said after a line about its link or picture, such as ", picture: Queen of hearts".</summary>
    public static string Behind(ChatLine line) => line is { IsDeleted: false, Preview.Spoken: { Length: > 0 } behind } ? ", " + behind : "";

    private void AddBehind(List<Piece> to, ChatLine line)
    {
        if (Behind(line) is { Length: > 0 } behind)
        {
            to.Add(new(behind, new(_composer.Chat("event"))));
        }
    }

    /// <summary>A color of the user's for something, such as "mention". Null for the terminal's own.</summary>
    public Rgb? Color(string name) => _composer.Chat(name);

    /// <summary>Someone in the list at the side of a channel.</summary>
    public IReadOnlyList<Piece> Nick(Person person)
    {
        var color = !paint.HasColors ? null : preferences.ColorsNicks ? ReadableColors.ForNick(person.Nick, background, preferences.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough)
            : _composer.Chat("nick");
        var dim = _composer.Chat("event");
        return person.IsAway ? [new(person.Status + person.Nick, new(dim)), new(" away", new(dim, IsItalic: true))] : [new(person.Status + person.Nick, new(color))];
    }

    /// <summary>Something that isn't a line of a conversation, such as an answer to a command.</summary>
    public List<string> Rows(string text, int width) => paint.Rows([new(text, new(_composer.Chat("event")))], width);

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

        var piece = new Piece(time, new(_composer.Chat("time")));
        return preferences.ShownTime == TimePlace.After ? paint.Rows([.. body, new(" "), piece], width, indent)
            : paint.Rows([piece, new(" "), .. body], width, indent == 0 ? 0 : indent + time.Length + 1);
    }
}
