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

using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Text;

namespace AppleCat.Terminal;

/// <summary>What a line of a conversation looks like in the terminal, by the same settings as in a window.</summary>
/// <param name="known">The background, if the terminal told it.</param>
internal sealed partial class LineLayout
{
    /// <summary>More than these who are away are only counted.</summary>
    private const int MostAway = 20;

    /// <summary>About as wide as most nicks. The setting for it counts the points of a window.</summary>
    private const int PointsPerCell = 8;

    private readonly Preferences _preferences;
    private readonly Paint _paint;
    private readonly LineComposer _composer;
    private readonly bool _useColors;

    public LineLayout(Preferences preferences, Paint paint, Rgb? known)
    {
        var background = known ?? (preferences.Theme == ThemeChoice.Light ? Rgb.White : Rgb.Black);
        (_preferences, _paint) = (preferences, paint);
        _useColors = paint.HasColors && (known is not null || preferences.Theme != ThemeChoice.System);
        _composer = new(preferences, _useColors, background) { HomeOf = _ => _network, AllowsMessageColors = paint.HasColors };

        // It checks once more whether text can be read, in the colors that the terminal really has.
        (paint.Background, paint.Enough) = (background, preferences.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough);
    }

    /// <summary>What the line that is being laid out is about. Nicks can have colors of the user's there.</summary>
    private ChatNetwork? _network;

    /// <summary>The rows of a line.</summary>
    /// <param name="origin">The network it is from, where lines of several are together.</param>
    /// <param name="network">The network it is about, which knows who is away.</param>
    public List<string> Rows(ChatLine line, ServerRules rules, int width, string origin = "", ChatNetwork? network = null)
    {
        _network = network;
        var body = new List<Piece>();
        if (origin.Length > 0 && !line.IsSeparator)
        {
            body.Add(new($"[{origin}] ", new(_composer.Chat("event"))));
        }

        // In the terminal the screen is what gets read.
        var time = _preferences.SkipsAnswerTimes && line.IsAnswer ? "" : _composer.Time(line);
        if (_preferences.Layout == MessageLayout.Custom && !line.IsSeparator)
        {
            _composer.AddCustom(body, line, rules);
            AddBehind(body, line);
            return _paint.Rows(body, width);
        }

        if (!line.IsChat)
        {
            var indents = _preferences.IndentsAnswers && line.IsAnswer && time.Length == 0;
            if (indents)
            {
                body.Add(new(LineComposer.Indent));
            }

            _composer.AddFrom(body, line);
            AddTold(body, line, network);
            AddBehind(body, line);
            return Timed(time, body, width, indents ? LineComposer.Indent.Length : 0);
        }

        _composer.AddFrom(body, line);
        var head = new List<Piece>();
        var isApart = _preferences.Layout is MessageLayout.Columns or MessageLayout.Grouped;
        _composer.AddHead(isApart ? head : body, line, isApart);
        EndDirection(isApart ? head : body, line.Sender);
        var text = new List<Piece>();
        _composer.AddAnswered(text, line);
        _composer.AddMessage(text, line, rules);
        var end = text.Count;
        AddBehind(text, line);
        _composer.AddState(text, line);
        if ((text.Count > end || (time.Length > 0 && _preferences.ShownTime == TimePlace.After)) && Letters.HasRightToLeft(line.ShownPlainText))
        {
            text.Insert(end, new(Letters.LeftToRight));
        }

        switch (_preferences.Layout)
        {
            case MessageLayout.Grouped when line.IsContinued:
                return _paint.Rows(text, width);
            case MessageLayout.Grouped:
                return [.. Timed(time, [.. body, .. head], width), .. _paint.Rows(text, width)];
            case MessageLayout.Columns:
                var column = Math.Clamp(_preferences.NickColumnWidth / PointsPerCell, 4, width / 2);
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

    /// <summary>The topic of a channel as it was written, on a bar.</summary>
    public IReadOnlyList<Piece> Topic(Conversation channel, Look bar)
    {
        // The first says how the rest of the bar looks.
        List<Piece> pieces = [new("", bar)];
        _composer.AddFormatted(pieces, channel.FormattedTopic, bar);
        return pieces;
    }

    /// <summary>Someone in the list at the side of a channel.</summary>
    public IReadOnlyList<Piece> Nick(Person person)
    {
        var color = !_useColors ? null : _preferences.ColorsNicks ? ReadableColors.ForNick(person.Nick, _paint.Background, _paint.Enough)
            : _composer.Chat("nick");
        var dim = _composer.Chat("event");
        return person.IsAway ? [new(person.Status + person.Nick, new(dim)), new(" away", new(dim, IsItalic: true))] : [new(person.Status + person.Nick, new(color))];
    }

    /// <summary>Something that isn't a line of a conversation, such as an answer to a command.</summary>
    public List<string> Rows(string text, int width) => _paint.Rows([new(text, new(_composer.Chat("event")))], width);

    public List<string> Heading(string text, int width) => _paint.Rows([new(text, new(IsBold: true))], width);

    private static int Cells(string text) => Letters.WidthOf(Letters.Plain(text));

    /// <summary>
    /// A nick from right to left would take the brackets after it, and what is said, along to its side in terminals
    /// that turn such text around.
    /// </summary>
    private static void EndDirection(List<Piece> head, string nick)
    {
        if (Letters.HasRightToLeft(nick) && head.FindIndex(p => p.Text.EndsWith(nick, StringComparison.Ordinal)) is >= 0 and var at)
        {
            head.Insert(at + 1, new(Letters.LeftToRight));
        }
    }

    // ---- What isn't from a person.

    private void AddTold(List<Piece> to, ChatLine line, ChatNetwork? network)
    {
        if (network is not null && _preferences.DimsAway && line is { Kind: LineKind.Info } && AddNames(to, line, network))
        {
            return;
        }

        // In the list of colors, each is there as it is too. As text it may have to be lighter or darker.
        if (_paint.HasColors && Sample().Match(line.Text) is { Success: true } sample && int.Parse(sample.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture) is < 99 and var number
            && sample.Groups[2].Value == ColorNames.All[number])
        {
            to.Add(new($"{number}: ", _composer.LookOf(line)));
            to.Add(new("    ", new(Back: ChatColors.Of(_preferences, TextColor.Numbered(number)))));
            to.Add(new(" " + sample.Groups[2].Value, _composer.LookOf(line)));
            return;
        }

        _composer.AddTold(to, line);
    }

    [GeneratedRegex("^([0-9]{1,2}): \u0003[0-9]{2}([^\u0003]+)\u0003$", RegexOptions.CultureInvariant)]
    private static partial Regex Sample();

    /// <summary>
    /// The nicks of a channel, with those who are away fainter. The line after them, which counts them, says who
    /// that is. False when the line is another one.
    /// </summary>
    private bool AddNames(List<Piece> to, ChatLine line, ChatNetwork network)
    {
        var faint = new Look(_composer.Chat("event"));
        var usual = new Look(_composer.Chat("text"));
        bool IsAway(string nick) => network.Conversations.Any(c => c.FindPerson(nick)?.IsAway == true);
        var marks = !_useColors || _preferences.ShowsNickShapes;
        void AddNick(string sign, string nick, bool column = false)
        {
            to.Add(new(sign, _preferences.ColorsRoles && RoleOf(sign) is { } role ? new(_composer.Chat(role)) : faint));
            var away = IsAway(nick);
            to.Add(new(nick + (marks && away ? "*" : column && marks ? " " : ""), away ? faint : usual));
        }

        if (line.LaidText is { } laid)
        {
            foreach (Match one in Column().Matches(laid))
            {
                // The spaces for the brackets leave room for a star even at the longest nick in a column.
                to.Add(new((one.Index == 0 ? "" : " ") + (marks ? " " : "["), faint));
                AddNick(one.Groups[1].Value, one.Groups[2].Value, column: true);
                to.Add(new(one.Groups[3].Value + (marks ? "" : "]"), faint));
            }

            return true;
        }

        if (Total().Match(line.PlainText) is { Success: true } total && network.Find(total.Groups[1].Value) is { } where)
        {
            _composer.AddTold(to, line);
            var away = where.People.Where(p => p.IsAway).Select(p => p.Nick).ToList();
            if (away.Count > 0)
            {
                to.Add(new($". Away: {(away.Count > MostAway ? away.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) + ". /awaylist says who" : string.Join(", ", away))}", faint));
            }

            return true;
        }

        // Without columns they are one after the other.
        if (!_preferences.ListsNicksInColumns && line.PlainText.Split(", ") is var all && network.Conversations.Any(c => all.All(n => c.FindPerson(Bare(n)) is not null)))
        {
            for (var i = 0; i < all.Length; i++)
            {
                to.Add(new(i == 0 ? "" : ", ", faint));
                AddNick(all[i][..^Bare(all[i]).Length], Bare(all[i]));
            }

            return true;
        }

        return false;
    }

    private static string Bare(string nick) => nick.TrimStart('~', '&', '@', '%', '+', '!');

    private static string? RoleOf(string sign) => sign switch { "~" or "!" => "owner", "&" => "admin", "@" => "op", "%" => "halfop", "+" => "voice", _ => null };

    [GeneratedRegex(@"\[(.)(\S+?)( *)\](?= |$)", RegexOptions.CultureInvariant)]
    private static partial Regex Column();

    [GeneratedRegex(@"^(\S+): Total of [0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex Total();

    private List<string> Timed(string time, List<Piece> body, int width, int indent = 0)
    {
        if (time.Length == 0)
        {
            return _paint.Rows(body, width, indent);
        }

        var piece = new Piece(time, new(_composer.Chat("time")));
        return _preferences.ShownTime == TimePlace.After ? _paint.Rows([.. body, new(" "), piece], width, indent)
            : _paint.Rows([piece, new(" "), .. body], width, indent == 0 ? 0 : indent + time.Length + 1);
    }
}
