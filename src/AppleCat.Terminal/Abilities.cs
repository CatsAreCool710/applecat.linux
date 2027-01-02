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
using System.Text;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>How many colors the terminal has.</summary>
internal enum ColorDepth
{
    None,
    Eight,
    Sixteen,
    EightyEight,
    Many,
    All,
}

/// <summary>A program that shows several terminals in one, and understands some things itself.</summary>
internal enum Multiplexer
{
    None,
    Screen,
    Tmux,
}

/// <summary>
/// What the terminal can do. The system's description of it says most (see <see cref="Terminfo"/>).
/// What that has no word for, such as links, goes by the kind of terminal.
/// </summary>
internal sealed record Abilities
{
    /// <summary>Those of the terminal that this runs in, once that is known.</summary>
    public static Abilities Now { get; set; } = new();

    public ColorDepth Depth { get; init; } = ColorDepth.All;

    public Multiplexer Inside { get; init; }

    public bool HasItalic { get; init; } = true;

    public bool HasStrike { get; init; } = true;

    public bool HasUnderline { get; init; } = true;

    /// <summary>What is underlined loses its color, as on the Linux console, which has only colors to show it with.</summary>
    public bool UnderlinesByColor { get; init; }

    /// <summary>Bold text in one of the first eight colors is surely shown in the bright one.</summary>
    public bool BoldIsBright { get; init; }

    /// <summary>It knows links that say where they go. Others would show them wrong.</summary>
    public bool HasLinks { get; init; } = true;

    /// <summary>It takes what is for the program around the text, such as a title. Others write it on the screen.</summary>
    public bool HasTitle { get; init; } = true;

    /// <summary>It says when something is pasted.</summary>
    public bool MarksPastes { get; init; } = true;

    /// <summary>It can be asked about that, and writes nothing for it.</summary>
    public bool AsksAboutPastes { get; init; } = true;

    /// <summary>It says when it comes to the front.</summary>
    public bool TellsFocus { get; init; } = true;

    /// <summary>It says where it is clicked, in the form that has no letters of its own.</summary>
    public bool HasMouse { get; init; } = true;

    /// <summary>It says which colors it has, when asked.</summary>
    public bool TellsColors { get; init; } = true;

    public bool InsertsRows { get; init; } = true;

    public bool InsertsLetters { get; init; } = true;

    public bool RemovesLetters { get; init; } = true;

    public bool GoesToColumns { get; init; } = true;

    /// <summary>It can show emoji. The Linux console has no letters for them.</summary>
    public bool HasEmoji { get; init; } = true;

    /// <summary>What it says by itself about its background, before it is asked.</summary>
    public Rgb? Background { get; init; }

    /// <summary>The colors of the user's theme that the terminal has for now, or null while it has its own.</summary>
    public (Rgb Back, Rgb Text)? Worn { get; init; }

    /// <summary>Works out what a terminal can do, from what it tells programs that start in it.</summary>
    /// <param name="info">What the system knows about it, or null when it doesn't.</param>
    public static Abilities Of(Func<string, string?> variable, Terminfo? info)
    {
        var term = variable("TERM") ?? "";
        bool Has(string name) => variable(name) is { Length: > 0 };
        bool Starts(params ReadOnlySpan<string> names)
        {
            foreach (var name in names)
            {
                if (term.StartsWith(name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // The variables of one that runs in the other are there too. TERM is that of the inner one.
        var inside = Starts("tmux") ? Multiplexer.Tmux
            : Starts("screen") ? (Has("TMUX") && !Has("STY") ? Multiplexer.Tmux : Multiplexer.Screen)
            : Has("TMUX") ? Multiplexer.Tmux : Has("STY") ? Multiplexer.Screen : Multiplexer.None;

        // Those that would write what they don't know. Many descriptions are older than what they describe,
        // so a terminal that the system doesn't know counts as one of today.
        var isOld = term is "" or "dumb" || IsVt(term) || Starts("linux", "ansi", "cons", "pcansi", "cygwin", "sun", "wy", "hp", "ibm", "tvi", "qnx", "minitel");
        var isConsole = Starts("linux");
        var depth = DepthOf(variable, info, term, inside);
        return new()
        {
            Depth = depth,
            Inside = inside,
            HasItalic = info?.Has("sitm") ?? !isOld,
            HasStrike = !isOld && inside != Multiplexer.Screen && (inside == Multiplexer.Tmux || info is null || info.Has("smxx") || info.Is("XT")),
            HasUnderline = info?.Has("smul") ?? true,
            UnderlinesByColor = isConsole || ((info?.Number("ncv") ?? 0) & 2) != 0,
            BoldIsBright = isConsole,
            HasLinks = !isOld && inside != Multiplexer.Screen,
            HasTitle = !isOld,
            MarksPastes = !isOld,
            AsksAboutPastes = inside != Multiplexer.Screen && variable("TERM_PROGRAM") != "Apple_Terminal",
            TellsFocus = !isOld,
            HasMouse = !isOld,

            // Screen would only pass the question on, and to a terminal of which nothing is known here.
            TellsColors = !isOld && (inside != Multiplexer.Screen || Has("COLORTERM") || Has("VTE_VERSION") || Has("KONSOLE_VERSION") || Has("TERM_PROGRAM") || Has("WT_SESSION") || Has("WINDOWID")),
            InsertsRows = info?.Has("il1") ?? !Starts("vt100", "vt52"),
            InsertsLetters = info is null ? !isOld : info.Has("ich") || info.Has("ich1"),
            RemovesLetters = info?.Has("dch") ?? !isOld,
            GoesToColumns = info?.Has("hpa") ?? !isOld,
            HasEmoji = !isConsole || inside != Multiplexer.None,
            Background = GuessBackground(variable("COLORFGBG")),
        };
    }

    internal static bool IsVt(string term) => term is ['v', 't', >= '0' and <= '9', ..];

    private static ColorDepth DepthOf(Func<string, string?> variable, Terminfo? info, string term, Multiplexer inside)
    {
        if (variable("NO_COLOR") is { Length: > 0 } || term is "" or "dumb" || term.EndsWith("-m", StringComparison.Ordinal) || term.EndsWith("-mono", StringComparison.Ordinal))
        {
            return ColorDepth.None;
        }

        var colors = info?.Number("colors") ?? 0;
        if (term.EndsWith("-direct", StringComparison.Ordinal) || colors > 0xFFFF || info?.Is("RGB") == true || info?.Is("Tc") == true || info?.Number("RGB") is > 0)
        {
            return ColorDepth.All;
        }

        // In Screen and tmux that was said by the terminal around them, and they may not pass such colors on.
        if (inside == Multiplexer.None && variable("COLORTERM") is ("truecolor" or "24bit"))
        {
            return ColorDepth.All;
        }

        if (colors >= 256 || term.Contains("256color", StringComparison.Ordinal))
        {
            return ColorDepth.Many;
        }

        if (info is null)
        {
            // One of today, whatever it is, has sixteen at least.
            return IsVt(term) ? ColorDepth.None : term is "linux" or "ansi" or "screen" ? ColorDepth.Eight : ColorDepth.Sixteen;
        }

        // The description of xterm itself says 8, and all that go by that name have the bright ones.
        return colors >= 88 ? ColorDepth.EightyEight : colors >= 16 ? ColorDepth.Sixteen : colors <= 0 ? ColorDepth.None : info.Is("XT") ? ColorDepth.Sixteen : ColorDepth.Eight;
    }

    /// <summary>Some say it in numbers of the sixteen colors, as in 15;0 for white on black.</summary>
    private static Rgb? GuessBackground(string? text) =>
        text?.Split(';') is [_, .., var last] && int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 0 and < 16 ? Palette.Usual[number] : null;

    // ---- What to send.

    /// <summary>Turns on what is needed while AppleCat has the terminal.</summary>
    /// <remarks>
    /// Not all that seem to know about pasting do, so it is asked as well. GNU Screen takes the question for something else. Terminal
    /// of macOS writes its last letter. Over SSH nobody knows that it is that one, so whatever was written is taken away again.
    /// </remarks>
    public string Begin => (MarksPastes ? "\e[?2004h" + (AsksAboutPastes ? "\e7\e[?2004$p\e8\e[K" : "") : "") + (TellsFocus ? "\e[?1004h" : "") + (Worn is { } colors ? Wear(colors) : "");

    public string End => (Worn is null ? "" : UsualColors) + (TellsFocus ? "\e[?1004l" : "") + (MarksPastes ? "\e[?2004l" : "");

    /// <summary>Has the terminal remember the title that the shell gave it, and go back to that.</summary>
    public string KeepTitle => HasTitle ? "\e[22;0t" : "";

    public string TitleBack => HasTitle ? "\e[23;0t" : "";

    /// <summary>Only a terminal that says which colors it has is given others, so that it is known what to go back to.</summary>
    public bool TakesColors => TellsColors && Inside != Multiplexer.Screen && Depth != ColorDepth.None;

    /// <summary>Gives the terminal a background of ours, and a color for all text that has none.</summary>
    public static string Wear((Rgb Back, Rgb Text) colors) => $"\e]11;{ChatColors.Write(colors.Back)}\a\e]10;{ChatColors.Write(colors.Text)}\a";

    /// <summary>Gives the terminal its own again.</summary>
    public const string UsualColors = "\e]111\a\e]110\a";

    /// <summary>Asks for the background, and for the sixteen colors when those are all there is.</summary>
    public string AskColors
    {
        get
        {
            if (!TellsColors || Depth == ColorDepth.None)
            {
                return "";
            }

            var questions = new StringBuilder(Passed("\e]11;?\a"));
            for (var i = 0; Depth is ColorDepth.Eight or ColorDepth.Sixteen && Inside == Multiplexer.None && i < (Depth == ColorDepth.Eight ? 8 : 16); i++)
            {
                questions.Append(CultureInfo.InvariantCulture, $"\e]4;{i};?\a");
            }

            return questions.ToString();
        }
    }

    public string Title(string text) => HasTitle ? $"\e]2;{text}\a" : "";

    /// <summary>Puts text on the clipboard, also from another computer over SSH, where the terminal allows it.</summary>
    public string Copy(string text) => !HasTitle ? "" : Passed($"\e]52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\a");

    /// <summary>
    /// Has the terminal show a notification. There are two ways to say it, and each terminal knows one of them at
    /// most. One that knows neither shows nothing. The second way begins with AppleCat, since some terminals take a
    /// number at its start for something else.
    /// </summary>
    public static string Notify(string title, string text, Multiplexer inside, Func<string, string?> variable)
    {
        static string Plain(string text) => new([.. text.Where(c => !char.IsControl(c))]);
        var term = variable("TERM") ?? "";
        var hasTitle = !string.IsNullOrEmpty(variable("VTE_VERSION")) || term.StartsWith("rxvt", StringComparison.Ordinal) || term.StartsWith("foot", StringComparison.Ordinal);
        var code = hasTitle ? $"\e]777;notify;{Plain(title).Replace(';', ',')};{Plain(text)}\a" : $"\e]9;AppleCat: {Plain(title)}: {Plain(text)}\a";
        return inside switch
        {
            Multiplexer.Screen => string.Concat(code.Chunk(200).Select(part => $"\eP{new string(part)}\e\\")),
            Multiplexer.Tmux => $"\ePtmux;{code.Replace("\e", "\e\e", StringComparison.Ordinal)}\e\\",
            _ => code,
        };
    }

    /// <summary>
    /// Screen has a wrapping for what is meant for the terminal around it. It takes only so much at once,
    /// so a long one goes in parts. In tmux only the fallback uses this code.
    /// </summary>
    private string Passed(string code) => Inside != Multiplexer.Screen ? code : string.Concat(code.Chunk(200).Select(part => $"\eP{new string(part)}\e\\"));

    /// <summary>
    /// Puts rows above the last ones where the terminal can't make room between rows: those above are
    /// moved up as a part of the screen by itself.
    /// </summary>
    public static string InsertByScrolling(IReadOnlyList<string> rows, int height, int below)
    {
        var all = new StringBuilder();
        all.Append(CultureInfo.InvariantCulture, $"\e7\e[1;{height - below}r\e[{height - below};1H");
        foreach (var row in rows)
        {
            all.Append("\r\n").Append(row);
        }

        return all.Append("\e[r\e8").ToString();
    }
}
