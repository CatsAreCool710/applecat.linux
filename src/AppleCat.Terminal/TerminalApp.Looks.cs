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

namespace AppleCat.Terminal;

/// <summary>What AppleCat takes the terminal for, and what the user sets when it guesses wrong.</summary>
internal sealed partial class TerminalApp
{
    /// <summary>The commands for it. Each has the same name as its setting.</summary>
    private static readonly (string Name, string About)[] _lookCommands =
    [
        ("terminal_colors", "How many colors the terminal has: auto, all, 256, 16, 8 or none"),
        ("terminal_encoding", "The letters that the terminal can show: auto, utf-8, ascii, or another encoding such as ISO-8859-1"),
        ("terminal_background", "The background of the terminal: own, or theme for that of the color theme"),
        ("terminal_wide_signs", "On when the terminal shows signs such as arrows and Greek letters twice as wide, as some do for Chinese, Japanese and Korean"),
    ];

    /// <summary>What the environment says the terminal has, worked out once.</summary>
    private readonly Charset _charset = Charset.Of(Environment.GetEnvironmentVariable, Environment.GetEnvironmentVariable("TERM") ?? "", Native.TerminalSaysUtf8(), Native.CodesetOf);

    /// <summary>What the user set, or what was found out.</summary>
    private void UseLooks()
    {
        Native.UseUtf8();
        Charset.Now = _own.Encoding == TerminalSettings.Auto ? _charset : Charset.Find(_own.Encoding) ?? _charset;
        Letters.HasWideSigns = _own.HasWideSigns;
        _paint.Use(DepthOf(_own.Colors));
        Abilities.Now = _paint.Can with { Worn = ThemeBackground() };
    }

    /// <summary>The colors of the theme for the terminal itself, where the user wants them.</summary>
    private (Rgb Back, Rgb Text)? ThemeBackground()
    {
        if (!_own.UsesThemeBackground || !_paint.Can.TakesColors)
        {
            return null;
        }

        var colors = WindowColors.Of(_app.Preferences, ReadableColors.IsDark(_background ?? _paint.Can.Background ?? Rgb.Black));
        return (colors.Back, colors.Text);
    }

    /// <summary>What is behind messages now, as far as that is known.</summary>
    private Rgb? KnownBackground => Abilities.Now.Worn?.Back ?? _background ?? _paint.Can.Background;

    /// <summary>The number of colors by its name, or null for as many as there are.</summary>
    private static ColorDepth? DepthOf(string name) => name.ToUpperInvariant() switch
    {
        "ALL" => ColorDepth.All,
        "256" => ColorDepth.Many,
        "88" => ColorDepth.EightyEight,
        "16" => ColorDepth.Sixteen,
        "8" => ColorDepth.Eight,
        "NONE" => ColorDepth.None,
        _ => null,
    };

    private static string NameOf(ColorDepth depth) => depth switch
    {
        ColorDepth.All => "all",
        ColorDepth.Many => "256",
        ColorDepth.EightyEight => "88",
        ColorDepth.Sixteen => "16",
        ColorDepth.Eight => "8",
        _ => "none",
    };

    /// <summary>Does one of these commands, also as /set and its name. Null for any other.</summary>
    private bool? DoLook(Typed typed)
    {
        var (name, value) = typed.Name == "set" ? (typed.First.ToLowerInvariant(), typed.After) : (typed.Name, typed.Rest);
        value = value.Trim().TrimStart('=').Trim();
        var known = Array.Find(_lookCommands, c => c.Name == name);
        if (known.Name is null)
        {
            return typed.Name == "help" && Array.Find(_lookCommands, c => c.Name.Equals(typed.Rest.TrimStart('/'), StringComparison.OrdinalIgnoreCase)) is { Name: not null } asked ? Told($"/{asked.Name}. {asked.About}. Now {LookOf(asked.Name)}") : null;
        }

        if (value.Length == 0)
        {
            return Told($"{name}: {LookOf(name)}. {known.About}");
        }

        switch (name)
        {
            case "terminal_colors" when value.Equals(TerminalSettings.Auto, StringComparison.OrdinalIgnoreCase) || DepthOf(value) is not null:
                _own.Colors = value.ToLowerInvariant();
                break;
            case "terminal_encoding" when value.Equals(TerminalSettings.Auto, StringComparison.OrdinalIgnoreCase):
                _own.Encoding = TerminalSettings.Auto;
                break;
            case "terminal_encoding" when Charset.Find(value) is { } charset:
                _own.Encoding = charset.Name;
                break;
            case "terminal_encoding":
                Tell($"There is no encoding {Wording.Shorten(value, 40)}. Most terminals have utf-8");
                return false;
            case "terminal_background" when value.ToUpperInvariant() is "THEME" or "OWN":
                _own.UsesThemeBackground = value.Equals("theme", StringComparison.OrdinalIgnoreCase);
                break;
            case "terminal_wide_signs" when value.ToUpperInvariant() is "ON" or "OFF":
                _own.HasWideSigns = value.Equals("on", StringComparison.OrdinalIgnoreCase);
                break;
            default:
                Tell($"{name}: {Wording.Shorten(value, 40)} isn't one of its values. {known.About}");
                return false;
        }

        _own.Save();
        _display.Flush();
        _layout = NewLayout();
        Readline.DrawAgain();
        Tell($"{name}: {LookOf(name)}");
        return name != "terminal_background" || !_own.UsesThemeBackground || Abilities.Now.Worn is not null || Told("This terminal doesn't take a background from programs");
    }

    private bool Told(string text)
    {
        Tell(text);
        return true;
    }

    /// <summary>What one of them is set to, and with auto what that comes to.</summary>
    private string LookOf(string name) => name switch
    {
        "terminal_colors" => _own.Colors == TerminalSettings.Auto ? $"auto, which is {NameOf(_paint.Can.Depth)}" : _own.Colors,
        "terminal_encoding" => _own.Encoding == TerminalSettings.Auto ? $"auto, which is {_charset.Name.ToLowerInvariant()}" : _own.Encoding.ToLowerInvariant(),
        "terminal_background" => _own.UsesThemeBackground ? "theme" : "own",
        _ => _own.HasWideSigns ? "on" : "off",
    };

    /// <summary>Puts the background of the theme in the terminal, or its own back, when that changed.</summary>
    private void WearTheme(Abilities before)
    {
        if (before.Worn != Abilities.Now.Worn && _hasBegun)
        {
            Display.Send(Abilities.Now.Worn is { } colors ? Abilities.Wear(colors) : Abilities.UsualColors);
        }
    }

    /// <summary>The colors go to the terminal only while AppleCat has it.</summary>
    private bool _hasBegun;

    /// <summary>These are among what can be done, so that help has them and keys can be given to them.</summary>
    private void AddLooks()
    {
        foreach (var (name, about) in _lookCommands)
        {
            _actions.Add(new(name, about, "", () => Told($"{name}: {LookOf(name)}. {about}")));
        }
    }

    /// <summary>Takes what the terminal answers about its colors.</summary>
    private bool LearnColors(string text)
    {
        if (_paint.Learn(text))
        {
            return true;
        }

        if (text.Split(';') is not ["11", var color] || Paint.ReadColor(color) is not { } background)
        {
            return false;
        }

        _background = background;
        _layout = NewLayout();
        return true;
    }
}
