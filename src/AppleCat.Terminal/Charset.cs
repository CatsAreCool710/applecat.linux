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

using System.Buffers;
using System.Globalization;
using System.Text;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>
/// The letters that the terminal can take. All of today use UTF-8. An old one, or a system that was set
/// to something else on purpose, gets the closest letters that it has.
/// </summary>
internal sealed class Charset
{
    /// <summary>What to write for letters that are more than one with a mark on it: each, and then what is there for it.</summary>
    private static readonly Dictionary<string, string> _plain = """
        ß ss ẞ SS æ ae Æ AE œ oe Œ OE ø o Ø O ł l Ł L đ d Đ D ð d Ð D þ th Þ Th ı i ħ h Ħ H ŋ ng Ŋ NG ĸ k
        ŧ t Ŧ T ə e Ə E ‘ ' ’ ' ‚ ' ‛ ' ′ ' “ " ” " „ " ‟ " ″ " « << » >> ‹ < › > ‐ - ‑ - ‒ - – -
        — - ― - − - • * · . ‣ * … ... ¡ ! ¿ ? € EUR £ GBP ¥ JPY ¢ c © (c) ® (r) ™ (tm) ° deg ± +- × x ÷ / § S. ¶ P.
        ¹ 1 ² 2 ³ 3 ¼ 1/4 ½ 1/2 ¾ 3/4 µ u ª a º o ¦ | ¬ not ´ ' ¨ " ¸ , ¯ - ← <- → -> ↑ ^ ↓ v ↔ <-> ⇐ <= ⇒ =>
        ≤ <= ≥ >= ≠ != ≈ ~ ∞ inf √ sqrt ✓ v ✔ v ✗ x ✘ x █ # ▓ # ▒ # ░ : ▀ " ▄ _ ■ # □ [] ● * ○ o ◌ none
        """.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Chunk(2).ToDictionary(p => p[0], p => p[1] == "none" ? "" : p[1]);

    /// <summary>What starts a command with text in it, in terminals that take these as a single byte.</summary>
    private static readonly SearchValues<byte> _commands = SearchValues.Create([0x90, 0x98, 0x9B, 0x9D, 0x9E, 0x9F]);

    private static readonly Lazy<Dictionary<string, string>> _emoji = new(() => Emoji.All.DistinctBy(e => Bare(e.Text)).ToDictionary(e => Bare(e.Text), e => e.Name));

    private readonly Encoding? _encoding;

    /// <summary>Letters are left out whose byte starts a command in a terminal that has another encoding.</summary>
    private readonly bool _isCareful;

    private Charset(string name, Encoding? encoding, bool isCareful = false) => (Name, _encoding, _isCareful) = (name, encoding, isCareful);

    public static Charset Utf8 { get; } = new("UTF-8", null);

    /// <summary>Only what every terminal has had since the first.</summary>
    public static Charset Ascii { get; } = new("ASCII", Encoding.ASCII);

    /// <summary>That of the terminal which this runs in.</summary>
    public static Charset Now { get; set; } = Utf8;

    public string Name { get; }

    public bool IsUtf8 => _encoding is null;

    /// <summary>One by its name, such as ISO-8859-1. Null for one that doesn't exist.</summary>
    public static Charset? Find(string name)
    {
        name = name.Trim();
        switch (name.ToUpperInvariant())
        {
            case "UTF-8" or "UTF8":
                return Utf8;
            case "ASCII" or "US-ASCII" or "ANSI_X3.4-1968" or "646":
                return Ascii;
        }

        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var encoding = Encoding.GetEncoding(name.StartsWith("ISO8859", StringComparison.OrdinalIgnoreCase) ? "ISO-8859" + name[7..] : name, new EncoderReplacementFallback("?"), new DecoderReplacementFallback("?"));

            // Escape has to be itself, or nothing could be sent but text.
            return encoding.GetBytes("\e[m") is [0x1B, (byte)'[', (byte)'m'] ? new(encoding.WebName.ToUpperInvariant(), encoding) : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// This one, chosen by the user for a terminal that says it has another. If the terminal is right, a letter
    /// such as "›" in windows-1252 would be the start of a command to it, and someone else could write the rest.
    /// Encodings with more than a byte for a letter stay as they are, as most of their letters have such bytes.
    /// </summary>
    public Charset For(Charset terminal) => _encoding is { IsSingleByte: true } && terminal.Name != Name ? new(Name, _encoding, isCareful: true) : this;

    /// <summary>
    /// Works out which one the terminal has. What the system was told counts when someone chose it: an old
    /// encoding by its name, or plain letters with LC_ALL=C. A system where nothing was chosen says C too,
    /// and there it is UTF-8, unless the terminal is one from before that.
    /// </summary>
    /// <param name="term">The kind of terminal.</param>
    /// <param name="saysUtf8">The terminal told the system that it sends UTF-8 (the setting iutf8 of stty).</param>
    /// <param name="ofLocale">What the system says that a locale has, or null for one that isn't installed.</param>
    public static Charset Of(Func<string, string?> variable, string term, bool saysUtf8, Func<string, string?> ofLocale)
    {
        static bool IsNone(string? locale) => locale is null or "" or "C" or "POSIX";
        string? Set(string name) => variable(name) is { Length: > 0 } value ? value : null;
        var chosen = Set("LC_ALL") ?? Set("LC_CTYPE");
        var locale = chosen ?? Set("LANG");
        if (!IsNone(locale))
        {
            // The name often says it, also where the locale isn't installed.
            var name = ofLocale(locale!) ?? (locale!.IndexOf('.', StringComparison.Ordinal) is > 0 and var dot ? locale[(dot + 1)..].Split('@')[0] : null);
            return name is null ? Utf8 : Find(name) ?? Utf8;
        }

        var isOld = term.StartsWith("vt", StringComparison.Ordinal) && !saysUtf8;
        return chosen is not null || isOld ? Ascii : Utf8;
    }

    /// <summary>The bytes of a text, with other letters for what isn't in there.</summary>
    public byte[] Bytes(string text) => _encoding is null || !text.AsSpan().ContainsAnyExceptInRange('\0', '\x7F') ? Encoding.UTF8.GetBytes(text)
        : _encoding.GetBytes(string.Concat(Letters.Of(text).Select(Fit)));

    /// <summary>Turns what the terminal sends into UTF-8, or null when it is that already.</summary>
    public Decoder? Reader() => _encoding is null || this == Ascii ? null : _encoding.GetDecoder();

    /// <summary>A letter as this can have it: "e" for "é" and ":thumbs up:" for that emoji, or "?" when there is nothing like it.</summary>
    public string Fit(string letter)
    {
        if (letter is [<= '\x7F'])
        {
            return letter;
        }

        letter = Letters.Whole(letter);
        if (_encoding is null)
        {
            return Abilities.Now.HasEmoji ? letter : NameOf(letter) ?? letter;
        }

        if (Has(letter))
        {
            return letter;
        }

        var whole = letter.Normalize(NormalizationForm.FormC);
        if (Has(whole))
        {
            return whole;
        }

        if (NameOf(letter) is { } name)
        {
            return name;
        }

        var plain = new StringBuilder();
        foreach (var rune in letter.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            var one = rune.ToString();
            if (_plain.TryGetValue(one, out var other) || Has(one))
            {
                plain.Append(other ?? one);
            }
            else if (Rune.IsWhiteSpace(rune))
            {
                plain.Append(' ');
            }
            else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Format))
            {
                plain.Append(rune.Value switch { >= 0x2550 and < 0x2580 => '=', >= 0x2500 and < 0x2550 => (rune.Value & ~1) is 0x2502 ? '|' : rune.Value < 0x2502 ? '-' : '+', _ => '?' });
            }
        }

        return plain.ToString();
    }

    /// <summary>The name of an emoji between colons, as people write it who have none on their keyboard.</summary>
    private static string? NameOf(string letter) =>
        letter[0] >= '\u2190' && _emoji.Value.TryGetValue(Bare(letter), out var name) ? $":{name.Normalize(NormalizationForm.FormD).Where(c => c < '\x7F').Aggregate("", (all, c) => all + c)}:" : null;

    /// <summary>An emoji without the skin tone and without what says that it is one, which is left out as often as not.</summary>
    private static string Bare(string emoji) => string.Concat(emoji.EnumerateRunes().Where(r => r.Value is not (0xFE0F or (>= 0x1F3FB and <= 0x1F3FF)))) is { Length: > 0 } bare ? bare : emoji;

    private bool Has(string text)
    {
        var bytes = _encoding!.GetBytes(text);
        return _encoding.GetString(bytes) == text && !(_isCareful && bytes.AsSpan().ContainsAny(_commands));
    }
}
