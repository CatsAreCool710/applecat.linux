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

using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>What a key is called, from what GTK calls it.</summary>
internal static partial class KeyNames
{
    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["plus"] = "Plus",
        ["equal"] = "Plus",
        ["minus"] = "Minus",
        ["comma"] = "Comma",
        ["period"] = "Period",
        ["semicolon"] = "Semicolon",
        ["colon"] = "Semicolon",
        ["slash"] = "Slash",
        ["backslash"] = "Backslash",
        ["apostrophe"] = "Quote",
        ["grave"] = "Grave",
        ["bracketleft"] = "Left bracket",
        ["bracketright"] = "Right bracket",
        ["Page_Up"] = "Page up",
        ["Page_Down"] = "Page down",
        ["Return"] = "Enter",
        ["KP_Enter"] = "Enter",
        ["BackSpace"] = "Backspace",
        ["ISO_Left_Tab"] = "Tab",
        ["space"] = "Space",
        ["KP_Add"] = "Numpad plus",
        ["KP_Subtract"] = "Numpad minus",
    };

    private static readonly HashSet<string> Same = ["Escape", "Tab", "Insert", "Delete", "Home", "End", "Up", "Down", "Left", "Right", "Menu"];

    /// <summary>The keys, or null for one that no shortcut has, such as Shift alone.</summary>
    public static KeyChord? From(string? name, KeyModifiers modifiers)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (name.StartsWith("KP_", StringComparison.Ordinal) && name is not ("KP_Add" or "KP_Subtract" or "KP_Enter"))
        {
            name = name switch
            {
                "KP_Prior" => "Page_Up",
                "KP_Next" => "Page_Down",
                _ => name[3..],
            };
        }

        if (name == "question" && modifiers == (KeyModifiers.Ctrl | KeyModifiers.Shift))
        {
            // The key without Shift needn't be a slash.
            return new("Slash", modifiers);
        }

        if (name is "plus" or "equal")
        {
            // On some keyboards Shift is what makes it this letter, and isn't part of the shortcut.
            modifiers &= ~KeyModifiers.Shift;
        }

        if (Named.TryGetValue(name, out var known))
        {
            return new(known, modifiers);
        }

        if (Same.Contains(name))
        {
            return new(name, modifiers);
        }

        return name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]) ? new(name.ToUpperInvariant(), modifiers)
            : name[0] == 'F' && int.TryParse(name.AsSpan(1), out var number) && number is >= 1 and <= 24 ? new(name, modifiers) : null;
    }

    /// <param name="value">What the key types.</param>
    /// <param name="place">Its number, which is the same on every keyboard.</param>
    public static KeyChord? From(uint value, uint place, Gdk.ModifierType state) =>
        From(Gdk.Functions.KeyvalName(value), place, state, null);

    internal static KeyChord? From(string? name, uint place, Gdk.ModifierType state, Action? unknown)
    {
        if (name is "Shift_L" or "Shift_R" or "Control_L" or "Control_R" or "Alt_L" or "Alt_R"
            or "Super_L" or "Super_R" or "Meta_L" or "Meta_R" or "Hyper_L" or "Hyper_R" or "ISO_Level3_Shift")
        {
            return null;
        }

        const Gdk.ModifierType Other = Gdk.ModifierType.SuperMask | Gdk.ModifierType.MetaMask | Gdk.ModifierType.HyperMask;
        if ((state & Other) == 0 && From(name, () => Alone(place), place, Modifiers(state)) is { } keys)
        {
            return keys;
        }

        unknown?.Invoke();
        return null;
    }

    /// <summary>
    /// With Shift, a number types a sign, and with other alphabets there are no letters that a shortcut
    /// has. Then it goes by what the key types alone, in any layout that the user has, and by the place
    /// that it has on a US keyboard when none of them has Latin letters.
    /// </summary>
    internal static KeyChord? From(string? name, Func<IEnumerable<string?>> alone, uint place, KeyModifiers modifiers) =>
        // On a German keyboard Shift+7 gives a slash. On a French one 6 alone can give a minus.
        place is >= 10 and <= 19 && (modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0 ? new(Places[place], modifiers)
        : From(name, modifiers)
        ?? ((modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) == 0 ? null
            : alone().Append(Places.GetValueOrDefault(place)).Select(n => From(n, modifiers)).FirstOrDefault(k => k is not null));

    private static Dictionary<uint, string> Places { get; } = new (uint First, string[] Names)[]
    {
        (10, ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "minus", "equal"]),
        (24, ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "bracketleft", "bracketright"]),
        (38, ["a", "s", "d", "f", "g", "h", "j", "k", "l", "semicolon", "apostrophe", "grave"]),
        (51, ["backslash", "z", "x", "c", "v", "b", "n", "m", "comma", "period", "slash"]),
    }.SelectMany(r => r.Names.Select((n, i) => (Place: r.First + (uint)i, Name: n))).ToDictionary(p => p.Place, p => p.Name);

    private static IEnumerable<string?> Alone(uint place)
    {
        if (Gdk.Display.GetDefault() is not { } display)
        {
            yield break;
        }

        // There are at most four layouts.
        for (var layout = 0; layout < 4; layout++)
        {
            if (gdk_display_translate_key(display.Handle.DangerousGetHandle(), place, 0, layout, out var value, 0, 0, 0) != 0)
            {
                yield return Gdk.Functions.KeyvalName(value);
            }
        }
    }

    /// <summary>The bindings leave this one out.</summary>
    [System.Runtime.InteropServices.LibraryImport("libgtk-4.so.1")]
    private static partial int gdk_display_translate_key(nint display, uint place, uint state, int layout, out uint value, nint usedLayout, nint level, nint consumed);

    public static KeyModifiers Modifiers(Gdk.ModifierType state) =>
        (state.HasFlag(Gdk.ModifierType.ControlMask) ? KeyModifiers.Ctrl : 0)
        | (state.HasFlag(Gdk.ModifierType.AltMask) ? KeyModifiers.Alt : 0)
        | (state.HasFlag(Gdk.ModifierType.ShiftMask) ? KeyModifiers.Shift : 0);

    /// <summary>The way GTK writes keys, which menus show beside an entry.</summary>
    public static string ToGtk(KeyChord keys)
    {
        var name = Named.FirstOrDefault(n => n.Value == keys.Key).Key ?? (keys.Key.Length == 1 ? keys.Key.ToLowerInvariant() : keys.Key);
        return (keys.Modifiers.HasFlag(KeyModifiers.Ctrl) ? "<Control>" : "") + (keys.Modifiers.HasFlag(KeyModifiers.Alt) ? "<Alt>" : "")
            + (keys.Modifiers.HasFlag(KeyModifiers.Shift) ? "<Shift>" : "") + name;
    }
}
