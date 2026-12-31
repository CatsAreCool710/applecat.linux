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
    /// <summary>What the environment says the terminal has, worked out once.</summary>
    private readonly Charset _charset = Charset.Of(Environment.GetEnvironmentVariable, Environment.GetEnvironmentVariable("TERM") ?? "", Native.TerminalSaysUtf8(), Native.CodesetOf);

    /// <summary>What the user set, or what was found out.</summary>
    private void UseLooks()
    {
        Native.UseUtf8();
        Charset.Now = Charset.Find(TerminalOptions.Encoding.Read(_app.Preferences)) is { } chosen ? chosen.For(_charset) : _charset;
        Letters.HasWideSigns = TerminalOptions.WideSigns.IsOn(_app.Preferences);
        _paint.Use(DepthOf(TerminalOptions.Colors.Read(_app.Preferences)));
        Abilities.Now = _paint.Can with { Worn = ThemeBackground() };
    }

    /// <summary>The colors of the theme for the terminal itself, where the user wants them.</summary>
    private (Rgb Back, Rgb Text)? ThemeBackground()
    {
        if (!TerminalOptions.Background.IsOn(_app.Preferences) || !_paint.Can.TakesColors)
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

    /// <summary>What only the terminal has is a command too, with the name of its setting. Null for any other.</summary>
    private Task<bool>? DoOwnSetting(Typed typed)
    {
        NamedSetting<Preferences>? Find(string name) => TerminalOptions.All.FirstOrDefault(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        // Some have a subject of the same name, which tells more. And what goes in a pager all comes from one place.
        if (typed.Name == "help" && !OpensHelp && Find(typed.Rest.TrimStart('/')) is { } asked && Help.Topic(asked.Name, _app) is null)
        {
            var (value, now) = (asked.Read(_app.Preferences), NowOf(asked));
            return Task.FromResult(Told(string.Join('\n',
            [
                .. SettingHelp.For(_app, asked.Name, Here) ?? [],
                .. value.Length > 0 && now != value ? (string[])[$"Now it is {now}"] : [],
                $"/{asked.Name} shows it too, and /{asked.Name} VALUE changes it",
            ])));
        }

        return Find(typed.Name) is not { } setting ? null
            : typed.Rest.Length == 0 ? Task.FromResult(Told($"{setting.Name}: {NowOf(setting)}. {setting.About}"))
            : Commands.TypedAsync(_app, Here, $"/set {setting.Name} {typed.Rest}");
    }

    private bool Told(string text)
    {
        Tell(text);
        return true;
    }

    /// <summary>What one of them is set to, and with auto what that comes to.</summary>
    private string NowOf(NamedSetting<Preferences> setting) => setting.Read(_app.Preferences) is var value && setting == TerminalOptions.Colors && value == TerminalOptions.Auto
        ? $"auto, which is {NameOf(_paint.Can.Depth)}"
        : setting == TerminalOptions.Encoding && value.Length == 0 ? $"auto, which is {_charset.Name.ToLowerInvariant()}"
        : setting == TerminalOptions.Background && setting.IsOn(_app.Preferences) && Abilities.Now.Worn is null ? $"{value}, but this terminal keeps its own"
        : value.Length == 0 ? "nothing" : value;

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
        foreach (var setting in TerminalOptions.All.Where(o => o != TerminalOptions.StatusBar))
        {
            _actions.Add(new(setting.Name, setting.About, "", () => setting.IsSwitch ? Turn(setting) : Told($"{setting.Name}: {NowOf(setting)}. {setting.About}")));
        }
    }

    private bool Turn(NamedSetting<Preferences> setting)
    {
        Watch(ShortcutAsync(Here, new("toggle", setting.Name), Own));
        return true;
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
