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


using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>
/// The questions about scripts and plugins, in words that are typed: before one is installed from a file, before one of
/// the user's own is replaced, and what becomes of the data of those that go. Without a question open, the commands of
/// the core answer, and these only add to them.
/// </summary>
/// <param name="ask">Asks something, with a label before the answer. Null when the user leaves it or it is taken back.</param>
/// <param name="agrees">Asks for the whole word yes.</param>
/// <param name="tell">Writes and speaks an answer.</param>
/// <param name="write">Writes a line of what a question is about.</param>
/// <param name="type">Does a command of the core.</param>
/// <param name="after">Does what was typed in place of an answer, when that is a command.</param>
internal sealed class ExtensionTalk(ChatApp app, Func<string, string, CancellationToken, Task<WrittenText?>> ask, Func<string, Task<bool>> agrees,
    Action<string> tell, Action<string> write, Func<string, Task<bool>> type, Func<WrittenText?, Task> after)
{
    /// <summary>How many are listed for cleaning up.</summary>
    private const int MostRows = 50;

    private const string Kept = "Nothing was changed";

    /// <summary>What a typed command does here, or null when the core does it. With an option, the user has said all that a question could ask.</summary>
    public Task<bool>? Own(Typed typed)
    {
        var (isPlugin, name) = (typed.Name == "plugin", typed.After);
        if (typed.Words.Skip(1).Any(w => w.StartsWith('-')))
        {
            return null;
        }

        name = !isPlugin && name.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name;
        var known = name.Length == 0 ? null : app.Extensions.Available(isPlugin).FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        return typed.First switch
        {
            "REMOVE" when known is not null && app.Extensions.AskRemoval(known, isPlugin) is { Data.IsEmpty: false } asked => RemoveAsync(known, isPlugin, asked),
            "CLEANUP" when name.Length == 0 && Left(isPlugin).Count > 0 => CleanUpAsync(isPlugin),
            "UPDATE" or "INSTALL" when known is not null && ExtensionInfo.IsName(name) && !(typed.First == "INSTALL" && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name))) => ReplaceAsync(typed, known, isPlugin),
            _ => null,
        };
    }

    private async Task<bool> RemoveAsync(string name, bool isPlugin, ExtensionQuestion asked)
    {
        var deletesData = false;
        if (asked.Delete is null)
        {
            if (!await agrees($"{asked.Text}. Remove {name}?"))
            {
                tell(Kept);
                return true;
            }
        }
        else
        {
            // Whole words, because what is deleted can't be brought back.
            const string How = "Type keep to remove it and keep its data, delete to remove it with its data, or press Enter to leave all as it is.";
            var question = $"{asked.Text}. What is deleted can't be brought back. {How}";
            while (true)
            {
                var written = (await ask(question, "Keep or delete: ", CancellationToken.None))?.Trimmed();
                if (written is not { Text: { Length: > 0 } answer } || Commands.IsCommand(answer, app.Preferences))
                {
                    tell(Kept);
                    await after(written);
                    return true;
                }

                if (answer.ToUpperInvariant() is "KEEP" or "DELETE")
                {
                    deletesData = answer.Equals("delete", StringComparison.OrdinalIgnoreCase);
                    break;
                }

                question = How;
            }
        }

        var gone = app.Extensions.InfoOf(name, isPlugin);
        var problem = app.Extensions.Remove(name, isPlugin, deletesData);
        tell(problem ?? app.Extensions.Farewell(gone));
        return problem is null;
    }

    /// <summary>What removed ones left behind. What nobody can tell the kind of is with both.</summary>
    private List<ExtensionData> Left(bool isPlugin) => [.. app.Extensions.LeftBehind().Left.Where(d => d.IsPlugin is null || d.IsPlugin == isPlugin)];

    private async Task<bool> CleanUpAsync(bool isPlugin)
    {
        var kind = isPlugin ? "plugin" : "script";
        var found = app.Extensions.LeftBehind();
        var said = found.Uncounted ?? "";
        while (true)
        {
            if (found is { Problem: { } problem, Uncounted: null })
            {
                tell(problem);
                return false;
            }

            var left = Left(isPlugin);
            if (left.Count == 0)
            {
                tell($"{(said.Length > 0 ? said + ". " : "")}"
                    + (found.Uncounted is { } uncounted ? $"No removed {kind} left settings or files behind now. {uncounted}" : $"No removed {kind} left anything behind now"));
                return true;
            }

            var shown = left.Take(MostRows).ToList();
            for (var i = shown.Count; i > 0; i--)
            {
                write($"{i}. {LeftBehindPages.TextOf(shown[i - 1])}");
            }

            const string How = "Type the number of what to delete, several numbers, all, or press Enter to close the list.";
            var question = (said.Length > 0 ? said + ". " : "") + Wording.Count(left.Count, $"removed {kind} left something behind", $"removed {kind}s left something behind")
                + (left.Count > shown.Count ? $", the first {shown.Count} listed" : "") + ". " + How;
            List<ExtensionData> which;
            while (true)
            {
                var written = (await ask(question, "Delete: ", CancellationToken.None))?.Trimmed();
                if (written is not { Text: { Length: > 0 } answer } || Commands.IsCommand(answer, app.Preferences))
                {
                    await after(written);
                    return true;
                }

                var all = answer.Equals("all", StringComparison.OrdinalIgnoreCase);
                var numbers = all ? [] : answer.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(n => TerminalApp.Numbered(n, shown.Count)).ToList();
                which = all ? left : numbers.Contains(null) ? [] : [.. numbers.Distinct().Select(n => shown[n!.Value])];
                if (which.Count > 0)
                {
                    break;
                }

                question = How;
            }

            var (what, words) = LeftBehindPages.WordsOf(which);
            said = !await agrees($"Delete {what}?\n{words}.\nThis can't be undone. A backup from before still has it.") ? Kept
                : app.Extensions.DeleteLeft(which) ?? $"Deleted {what}";
            found = app.Extensions.LeftBehind();
        }
    }

    /// <summary>Asks before one from the site takes the place of the user's own. Everything else about it is up to the core.</summary>
    private async Task<bool> ReplaceAsync(Typed typed, string name, bool isPlugin)
    {
        var command = $"/{typed.Name} {typed.Rest}";
        if (await app.Catalog.RefreshAsync() is not null || app.Catalog.Find(name, isPlugin) is not { } item
            || (typed.First == "UPDATE" && !app.Catalog.IsUpdate(item)) || app.Catalog.WhyAsk(item) is not { } why)
        {
            return await type(command);
        }

        if (!await agrees($"{why}. Replace it?"))
        {
            tell(Kept);
            return true;
        }

        return await type(command + " -yes");
    }

    /// <summary>Tells what a package from a file is, and installs it when the user agrees.</summary>
    public async Task InstallAsync(string path)
    {
        ExtensionPackage package;
        try
        {
            package = ExtensionPackage.Open(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            tell(e.Message);
            return;
        }

        var (all, info) = (app.Extensions, package.Info);
        var problem = all.WhyNot(package);
        write($"{info.Name} {info.Version}, {info.Kind}. {info.About}");
        write($"Author: {(info.Author.Length > 0 ? info.Author : "not given")}. License: {(info.License.Length > 0 ? info.License : "not given")}");
        write("Uses: " + (info.IsPlugin ? "anything, as every plugin can" : ExtensionPackage.UsesInWords(package.Uses)));
        if (info.Places.Length > 0)
        {
            write(info.Places);
        }

        List<string> needs = [.. info.Libraries.Where(l => all.WhyNoLibrary(l) is not null).Select(l => l.Name)];
        needs.ForEach(l => write($"Gets the library {l} from AppleCat's site, which it needs"));
        foreach (var file in info.Files)
        {
            write($"Comes with {file}");
        }

        if (problem is not null)
        {
            tell($"It can't be installed: {problem}");
            return;
        }

        var why = app.Catalog.WhyAsk(package);
        if (!await agrees($"These details come from the package, and nobody has checked them. Only install what you trust. {(why is null ? "" : why + ". ")}{(all.Has(package) ? "Replace the one you have with" : info.IsLibrary ? "Install" : "Install and load")} {info.Name}?"))
        {
            return;
        }

        // Only what comes from the site takes long enough to stop it.
        Task<string?> Install(CancellationToken stop) => app.Catalog.InstallAsync(package, loads: true, replaces: why is not null, stop);
        tell((needs.Count == 0 ? await Install(default) : await WhileAsync($"Getting the {(needs.Count == 1 ? "library" : "libraries")} {Wording.Names(needs)} from AppleCat's site. To cancel, press Escape.", Install)) ?? $"{info.Name} installed{(all.Find(info.Name) is null ? "" : " and loaded")}");
    }

    /// <summary>Does something that takes a while, and stops it when the user leaves the question that is open meanwhile.</summary>
    private async Task<string?> WhileAsync(string question, Func<CancellationToken, Task<string?>> work)
    {
        using var stop = new CancellationTokenSource();
        using var over = new CancellationTokenSource();
        var done = work(stop.Token);
        if (done.IsCompleted)
        {
            return await done;
        }

        var asking = AskAsync();
        try
        {
            return await done;
        }
        finally
        {
            await over.CancelAsync();
            await asking;
        }

        async Task AskAsync()
        {
            // Whoever goes on typing doesn't mean to stop it.
            while (!over.IsCancellationRequested && await ask(question, "Getting it: ", over.Token) is not null)
            {
                question = "Still getting it. To cancel, press Escape.";
            }

            if (!over.IsCancellationRequested)
            {
                await stop.CancelAsync();
            }
        }
    }
}
