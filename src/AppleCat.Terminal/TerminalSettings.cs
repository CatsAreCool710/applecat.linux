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
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>The little that only the terminal has to remember. Everything else is in the settings that all versions share.</summary>
internal sealed partial class TerminalSettings
{
    private const string FileName = "terminal.json";
    private string _path = "";

    /// <summary>How the screen was split.</summary>
    public SavedSplit? Splits { get; set; }

    /// <summary>From before the status bar was one of the settings: what the user chose. It goes there at the next start.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowsStatusBar { get; set; }

    /// <summary>The user was asked whether they use a screen reader, whatever they said.</summary>
    public bool WasAskedForReader { get; set; }

    /// <summary>With a screen reader, the top line was off in earlier versions. It was turned on again once.</summary>
    public bool HasTopLineAgain { get; set; }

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
        found._path = path;
        return found;
    }

    /// <summary>Apply the earlier choices before the first screen, but keep them until the shared file has them.</summary>
    public async Task<string?> MoveAsync(Preferences preferences, Func<Task<string?>> save)
    {
        if (ShowsStatusBar is null && HasTopLineAgain)
        {
            return null;
        }

        if (ShowsStatusBar is { } shows)
        {
            _ = TerminalOptions.StatusBar.Write(preferences, shows ? "on" : "off");
        }

        if (!HasTopLineAgain && TerminalOptions.ScreenReader.IsOn(preferences))
        {
            _ = TerminalOptions.TopicBar.Write(preferences, "on");
        }

        if (await save() is { } problem)
        {
            return problem;
        }

        ShowsStatusBar = null;
        HasTopLineAgain = true;
        return await SaveAsync();
    }

    internal Task<string?> Saved { get; private set; } = Task.FromResult<string?>(null);

    // Capture the settings on the loop. Each write waits for the one before it, even while leaving.
    public Task<string?> SaveAsync(Action<byte[]>? write = null)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, TerminalJson.Default.TerminalSettings);
        var before = Saved;
        Saved = Task.Run(async () =>
        {
            await before;
            try
            {
                if (write is null)
                {
                    CompleteFile.Write(_path, file => file.Write(bytes));
                }
                else
                {
                    write(bytes);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ErrorLog.Write(e);
                return e.Message;
            }

            return null;
        });
        return Saved;
    }

    [JsonSerializable(typeof(TerminalSettings))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    private sealed partial class TerminalJson : JsonSerializerContext;
}
