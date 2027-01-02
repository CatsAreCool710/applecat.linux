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
public static class SystemPrograms
{
    private static string Opener => OperatingSystem.IsMacOS() ? MacSystem.Opener : "xdg-open";

    /// <summary>Asks a desktop program a question. It may be missing, busy or no longer runnable.</summary>
    /// <param name="name">Its name, or its whole path.</param>
    internal static async Task<string?> AskAsync(string name, int seconds, params string[] arguments)
    {
        if (Programs.Find(name) is not { } program)
        {
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return null;
            }

            process.StandardInput.Close();
            var answer = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            try
            {
                await Task.WhenAll(process.WaitForExitAsync(), answer, errors).WaitAsync(TimeSpan.FromSeconds(seconds)).ConfigureAwait(false);
                return process.ExitCode == 0 ? await answer.ConfigureAwait(false) : null;
            }
            catch (TimeoutException)
            {
                process.Kill();
                return null;
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Opens a folder in the file manager, or a file in the program for it. Gives what went wrong, or null.</summary>
    public static string? Open(string target)
    {
        if (Programs.Find(Opener) is not { } program)
        {
            return Missing(Opener);
        }

        try
        {
            using var nothing = File.OpenNullHandle();
            using var process = Process.Start(Apart(program, [target], nothing, nothing));
            return null;
        }
        catch (Win32Exception e)
        {
            ErrorLog.Write(e);
            return "It couldn't be opened: " + e.Message;
        }
    }

    private static string Missing(string name) => $"It couldn't be opened, because {name} isn't installed";

    /// <summary>
    /// A program that has nothing to do with the terminal that this one runs in. It writes nothing there,
    /// goes on when the terminal is closed, and Ctrl+C and Ctrl+Z are not for it.
    /// </summary>
    /// <param name="program">Its whole path, as <see cref="Programs.Find(string)"/> gives it. A name alone could also be found in the current folder.</param>
    internal static ProcessStartInfo Apart(string program, IEnumerable<string> arguments, SafeFileHandle input, SafeFileHandle nothing)
    {
        var start = new ProcessStartInfo(program, arguments) { StartDetached = true, StandardInputHandle = input, StandardOutputHandle = nothing, StandardErrorHandle = nothing };
        if (OperatingSystem.IsMacOS())
        {
            // Over SSH there can be no language, and then the clipboard takes text for that of an old Mac.
            start.Environment["LC_ALL"] = "en_US.UTF-8";
        }

        return start;
    }

    /// <summary>The user's folder for downloads, which can have another name or place.</summary>
    public static string Downloads() =>
        Downloads(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));

    internal static string Downloads(string home, string? place)
    {
        var config = Path.IsPathFullyQualified(place ?? "") ? place! : Path.Combine(home, ".config");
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
    /// Whether a browser can come up at all: on a desktop, or where the user has named one that needs none,
    /// such as one that hands links to another computer. One of text would need the terminal of this program.
    /// </summary>
    /// <param name="isOverSsh">Where the user is now, or null when only what AppleCat was started with tells that.</param>
    public static bool HasPlaceForBrowser(Func<string, string?>? variable = null, bool? isOverSsh = null)
    {
        variable ??= Environment.GetEnvironmentVariable;
        if (OperatingSystem.IsMacOS())
        {
            return !(isOverSsh ?? MacSystem.IsOverSsh(variable));
        }

        bool Has(string name) => variable(name) is { Length: > 0 };
        return (!HasLeftDesktop(variable, isOverSsh) && (Has("DISPLAY") || Has("WAYLAND_DISPLAY") || Has("WSL_DISTRO_NAME"))) || (variable("BROWSER") ?? "")
            .Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(b => !_textBrowsers.Contains(Path.GetFileName(b.Split(' ')[0])));
    }

    /// <summary>
    /// AppleCat was started on the desktop of this computer, and its tmux or GNU Screen is attached from another one now. A desktop
    /// that came along over SSH is still the one of the user.
    /// </summary>
    private static bool HasLeftDesktop(Func<string, string?> variable, bool? isOverSsh) => isOverSsh == true && !MacSystem.IsOverSsh(variable);

    private static readonly HashSet<string> _textBrowsers = ["www-browser", "links", "links2", "elinks", "lynx", "w3m", "browsh", "chawan", "cha"];

    /// <summary>
    /// Opens a web address, and nothing that isn't one, whatever it says. Then it waits a little for what comes of it. Gives what went wrong, or null. A browser
    /// that is still there after that has opened it.
    /// </summary>
    public static async Task<string?> BrowseAsync(string target, string? name = null, TimeSpan? limit = null)
    {
        if (!Links.IsSafe(target))
        {
            return "That link can't be opened";
        }

        name ??= Opener;
        if (Programs.Find(name) is not { } program)
        {
            return Missing(name);
        }

        try
        {
            using var nothing = File.OpenNullHandle();
            using var process = Process.Start(Apart(program, [target], nothing, nothing))!;
            return await HasEndedAsync(process, limit ?? TimeSpan.FromSeconds(10)).ConfigureAwait(false) && process.ExitCode != 0 ? target.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? "No browser opened it" : "No program opened it" : null;
        }
        catch (Win32Exception e)
        {
            ErrorLog.Write(e);
            return "It couldn't be opened: " + e.Message;
        }
    }

    private static async Task<bool> HasEndedAsync(Process process, TimeSpan limit)
    {
        using var end = new CancellationTokenSource(limit);
        try
        {
            await process.WaitForExitAsync(end.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Puts text on the clipboard with whichever program there is for it. It goes in through a pipe, so
    /// that other users don't see it among the running programs. Gives whether one of them took it.
    /// </summary>
    /// <param name="isOverSsh">Where the user is now, or null when only what AppleCat was started with tells that.</param>
    public static async Task<bool> CopyAsync(string text, bool? isOverSsh = null)
    {
        if (OperatingSystem.IsMacOS())
        {
            return !(isOverSsh ?? MacSystem.IsOverSsh()) && await CopyAsync(text, MacSystem.Clipboard, []).ConfigureAwait(false);
        }

        if (HasLeftDesktop(Environment.GetEnvironmentVariable, isOverSsh))
        {
            return false;
        }

        (string Name, string[] Arguments)[] all = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } ? [("wl-copy", [])] : [];
        if (Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 })
        {
            // Most desktops with Wayland have X too, and keep both clipboards the same.
            all = [.. all, ("xclip", ["-selection", "clipboard"]), ("xsel", ["--clipboard", "--input"])];
        }

        foreach (var (name, arguments) in all.Where(p => Programs.Find(p.Name) is not null))
        {
            if (await CopyAsync(text, name, arguments).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Keep a copy in this tmux server. Older versions cannot send it on to the terminal.</summary>
    public static async Task<(bool Copied, bool Forwarded)> CopyToTmuxAsync(string text, string? tmux, string? program)
    {
        // TMUX ends in the process and session numbers. The socket name can itself have a comma.
        var last = tmux?.LastIndexOf(',') ?? -1;
        var end = last > 0 ? tmux!.LastIndexOf(',', last - 1) : -1;
        if (end <= 0)
        {
            return default;
        }

        var socket = tmux![..end];
        if (!Path.IsPathFullyQualified(socket) || program is null)
        {
            return default;
        }

        if (await CopyAsync(text, program, ["-S", socket, "load-buffer", "-w", "-"]).ConfigureAwait(false))
        {
            return (true, true);
        }

        return (await CopyAsync(text, program, ["-S", socket, "load-buffer", "-"]).ConfigureAwait(false), false);
    }

    /// <summary>All of them take the text, leave a part of themselves behind that keeps it, and end.</summary>
    internal static async Task<bool> CopyAsync(string text, string name, string[] arguments, TimeSpan? limit = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Programs.Find(name) is not { } program)
        {
            return false;
        }

        var most = limit ?? TimeSpan.FromSeconds(3);
        try
        {
            using var nothing = File.OpenNullHandle();
            SafeFileHandle.CreateAnonymousPipe(out var input, out var output);
            Process process;
            using (input)
            {
                process = Process.Start(Apart(program, arguments, input, nothing))!;
            }

            using (process)
            {
                // One that doesn't read holds this up as soon as the pipe is full.
                var writing = Task.Run(() =>
                {
                    using var pipe = new FileStream(output, FileAccess.Write);
                    pipe.Write(Encoding.UTF8.GetBytes(text));
                });
                if (await HasEndedAsync(process, most).ConfigureAwait(false))
                {
                    await writing.ConfigureAwait(false);
                    return process.ExitCode == 0;
                }

                ErrorLog.Write(name + " didn't answer");
                process.Kill(entireProcessTree: true);
                await writing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return false;
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            ErrorLog.Write(e);
            return false;
        }
    }
}
