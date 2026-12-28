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
using System.Text.Json;
using System.Text.Json.Serialization;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>The little that only the terminal has to remember. Everything else is in the settings that all versions share.</summary>
internal sealed partial class TerminalSettings
{
    private const string FileName = "terminal.json";
    private string _path = "";

    /// <summary>Off at first: a screen reader reads whatever changes on a terminal, and this changes often.</summary>
    public bool ShowsStatusBar { get; set; }

    /// <summary>What isn't chosen by the user is found out from the terminal.</summary>
    public const string Auto = "auto";

    /// <summary>How many colors the terminal has: auto, all, 256, 88, 16, 8 or none.</summary>
    public string Colors { get; set; } = Auto;

    /// <summary>The encoding that the terminal has, by its name, or auto.</summary>
    public string Encoding { get; set; } = Auto;

    /// <summary>The terminal shows some signs twice as wide.</summary>
    public bool HasWideSigns { get; set; }

    /// <summary>The terminal has the background of the color theme while AppleCat runs, and not its own.</summary>
    public bool UsesThemeBackground { get; set; }

    public static TerminalSettings Load(string folder)
    {
        var path = Path.Combine(folder, FileName);
        TerminalSettings? found = null;
        try
        {
            found = File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllBytes(path), TerminalJson.Default.TerminalSettings) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorLog.Write(e);
        }

        found ??= new();
        found.Colors ??= Auto;
        found.Encoding ??= Auto;
        found._path = path;
        return found;
    }

    public void Save()
    {
        try
        {
            File.WriteAllBytes(_path, JsonSerializer.SerializeToUtf8Bytes(this, TerminalJson.Default.TerminalSettings));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }
    }

    [JsonSerializable(typeof(TerminalSettings))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    private sealed partial class TerminalJson : JsonSerializerContext;
}
