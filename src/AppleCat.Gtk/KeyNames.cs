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
internal static class KeyNames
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

    private static readonly HashSet<string> Same = ["Escape", "Tab", "Delete", "Home", "End", "Up", "Down", "Left", "Right", "Menu"];

    /// <summary>The keys, or null for one that no shortcut has, such as Shift alone.</summary>
    public static KeyChord? From(string? name, KeyModifiers modifiers)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (name is "plus" or "colon")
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

    public static KeyChord? From(uint value, Gdk.ModifierType state) => From(Gdk.Functions.KeyvalName(value), Modifiers(state));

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
