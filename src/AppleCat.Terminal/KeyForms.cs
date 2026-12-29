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

namespace AppleCat.Terminal;

/// <summary>
/// Terminals send the same key in many forms: older ones, tmux and GNU Screen, and the Linux console each
/// in their own. Here all of them become the form that xterm has, which everything else goes by.
/// </summary>
internal static class KeyForms
{
    /// <summary>The letter that others have for keys that end in "~", by their number: Home, End, and F1 to F4.</summary>
    private static char? LetterOf(int number) => number switch
    {
        1 or 7 => 'H',
        4 or 8 => 'F',
        >= 11 and <= 14 => (char)('P' + number - 11),
        _ => null,
    };

    /// <summary>The numbers of F1 to F12, and of F13 to F20, which are the first with Shift on the Linux console and in many old terminals.</summary>
    private static readonly int[] _functions = [11, 12, 13, 14, 15, 17, 18, 19, 20, 21, 23, 24, 25, 26, 28, 29, 31, 32, 33, 34];

    /// <summary>What the keypad sends when it is set to send keys of its own: the signs from "*" to "9", and "=".</summary>
    private const string Keypad = "jklmnopqrstuvwxyX";

    private const string KeypadSigns = "*+,-./0123456789=";

    /// <summary>The usual form of a key, or the key as it is.</summary>
    /// <param name="term">The kind of terminal, as some have forms that mean something else elsewhere.</param>
    public static byte[] Usual(byte[] key, string term)
    {
        // Alt+Tab goes to another window everywhere but on the console, which has this for Shift+Tab.
        if (key is [0x1B, (byte)'\t'] && term.StartsWith("linux", StringComparison.Ordinal))
        {
            return "\e[Z"u8.ToArray();
        }

        if (key is not [0x1B, (byte)'[' or (byte)'O' or 0x1B, _, ..])
        {
            return key;
        }

        if (Input.IsMouseInScreen(key))
        {
            return [.. "\e[<"u8, .. key.AsSpan(3)];
        }

        var text = Encoding.Latin1.GetString(key);
        var usual = Usual(text, term.StartsWith("rxvt", StringComparison.Ordinal));
        return usual == text ? key : Encoding.Latin1.GetBytes(usual);
    }

    private static string Usual(string key, bool isRxvt)
    {
        // Alt can be an Escape before the key.
        if (key.StartsWith("\e\e", StringComparison.Ordinal))
        {
            return Read(key[1..], isRxvt) is { } held ? Write(held with { Held = held.Held | Alt }) : key;
        }

        return Read(key, isRxvt) is { } read ? Write(read) : key;
    }

    /// <summary>A key by its letter or number, with what is held down.</summary>
    /// <param name="IsText">It is what the key types, and not its name.</param>
    private readonly record struct Pressed(string Key, int Held, bool IsText = false);

    private const int Shift = 1;
    private const int Alt = 2;
    private const int Ctrl = 4;

    /// <summary>Reads a key, or gives null for what isn't one of these.</summary>
    private static Pressed? Read(string key, bool isRxvt)
    {
        if (key.Length < 3)
        {
            return null;
        }

        var (isLong, last) = (key[1] == '[', key[^1]);
        if (key.StartsWith("\e[[", StringComparison.Ordinal))
        {
            // F1 to F5 on the Linux console.
            return last is >= 'A' and <= 'E' ? new(last == 'E' ? "15" : ((char)('P' + last - 'A')).ToString(), 0) : null;
        }

        var parts = key[2..^1].Split(';');
        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            // Before a colon is the key. After it is what else is on it.
            if (parts[i].Length > 0 && !int.TryParse(parts[i].Split(':')[0], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        var hasNone = parts is [""];
        var held = numbers.Length > 1 ? Math.Max(0, numbers[^1] - 1) : 0;
        if (last is 'u' && isLong)
        {
            return OfLetter(numbers[0], held);
        }

        if (last == '~' && numbers is [27, var modifier, var letter])
        {
            return OfLetter(letter, Math.Max(0, modifier - 1));
        }

        switch (last)
        {
            case >= 'a' and <= 'd' when hasNone:
                return new(char.ToUpperInvariant(last).ToString(), isLong ? Shift : Ctrl);
            case (>= 'A' and <= 'D') or 'H' or 'F' or (>= 'P' and <= 'S') when numbers.Length < 3:
                // The one number that some send is what is held down.
                held = numbers.Length == 1 && numbers[0] > 1 ? numbers[0] - 1 : held;
                return held < 16 ? new(last.ToString(), held & (Shift | Alt | Ctrl)) : null;
            case 'M' when !isLong && hasNone:
                return new("\r", 0, IsText: true);
            case not ('~' or '^' or '$' or '@') when !isLong && hasNone && Keypad.IndexOf(last, StringComparison.Ordinal) is >= 0 and var sign:
                return new(KeypadSigns[sign].ToString(), 0, IsText: true);
            case '~' or '^' or '$' or '@' when isLong && !hasNone && numbers.Length < 3:
                held |= last switch { '^' => Ctrl, '$' => Shift, '@' => Ctrl | Shift, _ => 0 };
                var number = numbers[0];
                var function = Array.IndexOf(_functions, number);
                if (function >= 12 && !isRxvt)
                {
                    (number, held) = (_functions[function - 12], held | Shift);
                }
                else if (function >= 12)
                {
                    // There F11 and F12 are F1 and F2 with Shift too.
                    (number, held) = (_functions[function - 10], held | Shift);
                }

                return new(LetterOf(number) is { } its ? its.ToString() : number.ToString(CultureInfo.InvariantCulture), held);
            default:
                return null;
        }
    }

    /// <summary>A letter with what is held down, which newer terminals can send as numbers.</summary>
    private static Pressed? OfLetter(int letter, int held)
    {
        // Caps Lock and Num Lock are among them too.
        held &= Shift | Alt | Ctrl;
        var (hasShift, hasCtrl) = ((held & Shift) != 0, (held & Ctrl) != 0);
        return letter switch
        {
            // A new line in the message, as Alt+Enter is.
            '\r' => new("\r", held == 0 ? 0 : Alt, IsText: true),
            '\t' when hasShift => new("\e[Z", 0, IsText: true),
            0x7F when hasCtrl => new("\u0017", 0, IsText: true),
            _ when hasCtrl && letter < 0x80 && char.IsAsciiLetter((char)letter) => new(((char)(letter & 0x1F)).ToString(), held & Alt, IsText: true),
            > 0 and < 0x80 when !hasCtrl => new((hasShift ? char.ToUpperInvariant((char)letter) : (char)letter).ToString(), held & Alt, IsText: true),
            _ => null,
        };
    }

    private static string Write(Pressed key) => key switch
    {
        { IsText: true } => (key.Held & Alt) != 0 ? "\e" + key.Key : key.Key,
        { Held: 0, Key: [>= 'P' and <= 'S'] } => "\eO" + key.Key,
        { Key: [>= 'A' and <= 'Z'] } => key.Held == 0 ? "\e[" + key.Key : string.Create(CultureInfo.InvariantCulture, $"\e[1;{key.Held + 1}{key.Key}"),
        _ => key.Held == 0 ? $"\e[{key.Key}~" : string.Create(CultureInfo.InvariantCulture, $"\e[{key.Key};{key.Held + 1}~"),
    };
}
