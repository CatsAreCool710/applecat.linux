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

using System.Runtime.InteropServices;
using System.Text.Json;
using AppleCat.Core;

namespace AppleCat.Desktop;

/// <summary>What draws the windows. GTK looks at that only once, before the first one comes up.</summary>
internal static partial class Renderer
{
    private const string Name = "GSK_RENDERER";

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int setenv(string name, string value, int replaces);

    /// <summary>Has the processor draw when the user doesn't want the graphics card to. What they set for GTK themselves goes before it.</summary>
    public static void Choose(string folder)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Name)) && !UsesCard(folder))
        {
            // .NET keeps its own copy of these, which GTK doesn't see. So programs that AppleCat starts don't get it either.
            _ = setenv(Name, "cairo", 1);
        }
    }

    /// <summary>
    /// What the settings say. They are only looked at here: the first window can be a question, long
    /// before they are opened.
    /// </summary>
    internal static bool UsesCard(string folder)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(folder, "settings.json"));
            using var all = JsonDocument.Parse(file);
            return !(all.RootElement.TryGetProperty(nameof(Settings.Preferences), out var preferences)
                && preferences.TryGetProperty(nameof(Preferences.UsesGraphicsCard), out var its) && its.ValueKind == JsonValueKind.False);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return true;
        }
    }
}
