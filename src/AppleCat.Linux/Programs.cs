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

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using AppleCat.Core;
using Microsoft.Win32.SafeHandles;

namespace AppleCat.Linux;

/// <summary>Other programs that AppleCat hands things to.</summary>
public static class Programs
{
    /// <summary>Where a program is, or null when it isn't installed.</summary>
    public static string? Find(string name) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);

    /// <summary>Opens a web address in the browser. Nothing else, whatever it says. Gives what went wrong, or null.</summary>
    public static string? Browse(string target) => !Links.IsSafe(target) ? "That link can't be opened" : Open(target);

    /// <summary>Opens a folder in the file manager, or a file in the program for it. Gives what went wrong, or null.</summary>
    public static string? Open(string target)
    {
        try
        {
            using var nothing = File.OpenNullHandle();
            using var process = Process.Start(Apart("xdg-open", [target], nothing, nothing));
            return null;
        }
        catch (Win32Exception e)
        {
            ErrorLog.Write(e);
            return "It couldn't be opened, because xdg-open isn't installed";
        }
    }

    /// <summary>
    /// A program that has nothing to do with the terminal that this one runs in. It writes nothing there,
    /// goes on when the terminal is closed, and Ctrl+C and Ctrl+Z are not for it.
    /// </summary>
    internal static ProcessStartInfo Apart(string name, IEnumerable<string> arguments, SafeFileHandle input, SafeFileHandle nothing) =>
        new(name, arguments) { StartDetached = true, StandardInputHandle = input, StandardOutputHandle = nothing, StandardErrorHandle = nothing };

    /// <summary>The user's folder for downloads, which can have another name or place.</summary>
    public static string Downloads()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".config");
        try
        {
            const string Name = "XDG_DOWNLOAD_DIR=";
            if (File.ReadLines(Path.Combine(config, "user-dirs.dirs")).FirstOrDefault(l => l.StartsWith(Name, StringComparison.Ordinal)) is { } line)
            {
                var folder = line[Name.Length..].Trim().Trim('"').Replace("$HOME", home, StringComparison.Ordinal).TrimEnd('/');

                // Home itself means that there is none.
                if (Path.IsPathFullyQualified(folder) && folder != home.TrimEnd('/'))
                {
                    return folder;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then it is the usual one.
        }

        return Path.Combine(home, "Downloads");
    }

    /// <summary>
    /// Puts text on the clipboard with whichever program there is for it. It goes in through a pipe, so
    /// that other users don't see it among the running programs. Gives whether there is such a program.
    /// </summary>
    public static async Task<bool> CopyAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        (string Name, string[] Arguments)[] all = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } ? [("wl-copy", [])]
            : Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 } ? [("xclip", ["-selection", "clipboard"]), ("xsel", ["--clipboard", "--input"])] : [];
        foreach (var (name, arguments) in all.Where(p => Find(p.Name) is not null))
        {
            try
            {
                using var nothing = File.OpenNullHandle();
                SafeFileHandle.CreateAnonymousPipe(out var input, out var output);
                await using var pipe = new FileStream(output, FileAccess.Write);
                using (input)
                {
                    using var process = Process.Start(Apart(name, arguments, input, nothing));
                }

                await pipe.WriteAsync(Encoding.UTF8.GetBytes(text)).ConfigureAwait(false);
                return true;
            }
            catch (Exception e) when (e is Win32Exception or IOException)
            {
                ErrorLog.Write(e);
            }
        }

        return false;
    }
}
