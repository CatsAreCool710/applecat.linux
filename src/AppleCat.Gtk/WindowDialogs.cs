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
using AppleCat.Forms;
using AppleCat.Linux;

namespace AppleCat.Desktop;

/// <summary>Questions that belong to a window.</summary>
internal class WindowDialogs(Func<Gtk.Window> owner, Action<string> say) : IDialogs
{
    /// <summary>How many windows want an answer before anything else can be done.</summary>
    private static int _questions;

    /// <summary>Such a window came up while there was none, or the last one went.</summary>
    public static event Action<bool>? Asking;

    /// <summary>Something was copied from one of our windows.</summary>
    public static event Action? Copied;

    public static bool IsAsking => _questions > 0;

    public bool HasWebPages => WebPage.IsThere;

    public Task<bool> ShowAsync(Func<IDialogs, Pages> make) => AskAsync(() => new DialogWindow(owner(), say, make, isModal: true).ShowAsync());

    public Task<bool> ShowApartAsync(Func<IDialogs, Pages> make) => new DialogWindow(owner(), say, make, isModal: false).ShowAsync();

    public void Open(Func<IDialogs, Pages> make) => _ = ShowApartAsync(make);

    internal static void Changed(ChatApp app, bool asking)
    {
        app.HasDialog = asking;
        if (!asking)
        {
            app.LookedAgain();
        }
    }

    internal static async Task<T> AskAsync<T>(Func<Task<T>> ask)
    {
        if (_questions++ == 0)
        {
            Asking?.Invoke(true);
        }

        try
        {
            return await ask();
        }
        finally
        {
            if (--_questions == 0)
            {
                Asking?.Invoke(false);
            }
        }
    }

    public async Task<bool> AgreesAsync(string question, bool isRisky = false, string yes = "") =>
        await ChooseAsync(question, isRisky ? 0 : 1, yes.Length > 0 ? ["Cancel", yes] : ["No", "Yes"]) == 1;

    public Task<bool?> AskToSaveAsync(string question) => ChooseAsync(question, 2, "_Save", "_Don't save");

    public Task<bool?> ChooseAsync(string title, string question, string first, string second) => ChooseAsync(question, 0, first, second);

    private async Task<bool?> ChooseAsync(string question, int usual, string first, string second) =>
        await ChooseAsync(question, usual, ["Cancel", second, first]) switch { 0 => null, var chosen => chosen == 2 };

    public async Task TellAsync(string problem) => await ChooseAsync(problem, 0, ["OK"]);

    public string? WhyNotPicture(string file) => Pictures.Backdrops.WhyNot(file);

    public bool ReducesMotion => Moving.IsStill;

    public async Task<string?> OpenFileAsync(string title, params string[] types)
    {
        using var dialog = Make(title);
        if (types.Length > 0)
        {
            var filter = Gtk.FileFilter.New();
            filter.Name = string.Join(", ", types);
            Array.ForEach(types, filter.AddSuffix);
            var all = Gtk.FileFilter.New();
            all.Name = "All files";
            all.AddPattern("*");
            var filters = Gio.ListStore.New(Gtk.FileFilter.GetGType());
            filters.Append(filter);
            filters.Append(all);
            dialog.SetFilters(filters);
        }

        return await AskAsync(() => PickAsync(dialog.OpenAsync(owner())));
    }

    public async Task<IReadOnlyList<string>> OpenFilesAsync(string title)
    {
        using var dialog = Make(title);
        try
        {
            var picked = await AskAsync(() => dialog.OpenMultipleAsync(owner()));
            return picked is null ? [] : [.. Enumerable.Range(0, (int)picked.GetNItems()).Select(i => (picked.GetObject((uint)i) as Gio.File)?.GetPath()).OfType<string>()];
        }
        catch (GLib.GException)
        {
            // Cancelled.
            return [];
        }
    }

    public async Task<string?> SaveFileAsync(string title, string name)
    {
        using var dialog = Make(title);
        dialog.SetInitialName(name);
        return await AskAsync(() => PickAsync(dialog.SaveAsync(owner())));
    }

    public async Task<string?> OpenFolderAsync(string title)
    {
        using var dialog = Make(title);
        return await AskAsync(() => PickAsync(dialog.SelectFolderAsync(owner())));
    }

    public Task<KeyChord?> AskKeysAsync(string title) => AskAsync(() =>
    {
        var answer = new TaskCompletionSource<KeyChord?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = Gtk.Window.New();
        window.Title = title;
        window.Modal = true;
        window.SetTransientFor(owner());
        window.SetDefaultSize(420, -1);
        var text = Widgets.Text("Press the new keys. Escape cancels.");

        // It has the keyboard, so that a screen reader reads it.
        text.Selectable = true;
        window.SetChild(Widgets.Column(0, text).Margin(18));
        void End(KeyChord? keys)
        {
            answer.TrySetResult(keys);
            window.Destroy();
        }

        void Explain(string problem)
        {
            text.SetText(problem + ". Press other keys, or Escape to cancel.");
            say(problem);
        }

        window.OnKey(keys =>
        {
            if (keys == new KeyChord("Escape", KeyModifiers.None))
            {
                End(null);
            }
            else if (keys.IsUsable)
            {
                End(keys);
            }
            else if (keys.Key != "Tab" || keys.Modifiers != KeyModifiers.None)
            {
                Explain(keys.Problem!);
            }

            return true;
        }, () => Explain("That key can't be a shortcut"));
        window.OnCloseRequest += (_, _) =>
        {
            answer.TrySetResult(null);
            return false;
        };
        window.Present();
        return answer.Task;
    });

    public bool HasColorPicker => true;

    public Task<Rgb?> AskColorAsync(string title, Rgb now) => AskAsync(() => ColorPicker.AskAsync(owner(), title, now));

    public void Say(string text) => say(text);

    public void Copy(string text, string said)
    {
        owner().GetClipboard().SetText(text);
        say(said);
        Copied?.Invoke();
    }

    public bool CopyPicture(ReadOnlyMemory<byte> picture, string said)
    {
        if (Pictures.Read(picture) is not { } texture)
        {
            return false;
        }

        owner().GetClipboard().SetTexture(texture);
        say(said);
        Copied?.Invoke();
        return true;
    }

    public async void Browse(string address)
    {
        // Without a program for it, nothing would show that nothing came of it.
        if (await SystemPrograms.BrowseAsync(address) is { } problem)
        {
            say(problem);
        }
    }

    public void OpenPath(string folder)
    {
        if ((Directory.Exists(folder) ? SystemPrograms.Open(folder) : "That folder isn't there any more") is { } problem)
        {
            say(problem);
        }
    }

    public async void ShowFile(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                using var launcher = Gtk.FileLauncher.New(Gio.FileHelper.NewForPath(path));
                if (await launcher.OpenContainingFolderAsync(owner()))
                {
                    return;
                }
            }
            catch (GLib.GException)
            {
                // Not every program for files can select one. Then it is just the folder.
            }
        }

        OpenPath(Path.GetDirectoryName(path) ?? "/");
    }

    private static Gtk.FileDialog Make(string title)
    {
        var dialog = Gtk.FileDialog.New();
        dialog.SetTitle(title);
        return dialog;
    }

    private static async Task<string?> PickAsync(Task<Gio.File?> asked)
    {
        try
        {
            return (await asked)?.GetPath();
        }
        catch (GLib.GException)
        {
            // Cancelled.
            return null;
        }
    }

    private async Task<int> ChooseAsync(string text, int usual, string[] buttons)
    {
        // The first line is the question, and the rest explains it.
        var end = text.IndexOf("\n\n", StringComparison.Ordinal);
        using var dialog = Gtk.AlertDialog.NewWithProperties([]);
        dialog.Message = end < 0 ? text : text[..end];
        if (end >= 0)
        {
            // Given an empty one, GTK makes an empty label, and screen readers find it.
            dialog.Detail = text[(end + 2)..];
        }

        dialog.Buttons = buttons;
        (dialog.CancelButton, dialog.DefaultButton, dialog.Modal) = (0, usual, true);
        try
        {
            return await AskAsync(() => dialog.ChooseAsync(owner()));
        }
        catch (GLib.GException)
        {
            return 0;
        }
    }
}
