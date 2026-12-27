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

namespace AppleCat.Desktop;

/// <summary>
/// A window with forms: the categories in a list at the side, and those within a category as tabs
/// in one row.
/// </summary>
internal sealed class DialogWindow
{
    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Pages _pages;
    private readonly WindowDialogs _dialogs;
    private readonly Gtk.Stack _stack = Gtk.Stack.New();
    private readonly List<(Gtk.Stack? Tabs, List<FormView> Forms)> _views = [];
    private readonly RowsView<string>? _categories;

    /// <param name="isModal">The window it belongs to waits for it.</param>
    public DialogWindow(Gtk.Window? owner, Action<string> say, Func<IDialogs, Pages> make, bool isModal)
    {
        _dialogs = new WindowDialogs(() => Window!, say);
        Window = Gtk.Window.New();
        _pages = make(_dialogs);
        Window.Title = _pages.Title;
        Window.Modal = isModal;
        Window.SetTransientFor(owner);
        Window.DestroyWithParent = true;
        var isLarge = _pages.All.Count > 1;
        Window.SetDefaultSize(isLarge ? 760 : 520, isLarge ? 600 : -1);

        foreach (var (title, forms) in _pages.All)
        {
            var views = forms.Select(f => new FormView(f, Accept, RunAsync)).ToList();
            Gtk.Stack? tabs = null;
            Gtk.Widget page;
            if (forms.Count == 1)
            {
                page = views[0].Widget;
            }
            else
            {
                tabs = Gtk.Stack.New();
                foreach (var (form, view) in forms.Zip(views))
                {
                    tabs.AddTitled(view.Widget, form.Title, form.Title);
                }

                var switcher = Gtk.StackSwitcher.New().Named(title).Margin(12, 6);
                switcher.SetStack(tabs);
                switcher.Halign = Gtk.Align.Start;
                page = Widgets.Column(0, switcher, tabs);
            }

            _views.Add((tabs, views));
            _stack.AddNamed(page, Name(_views.Count - 1));
        }

        _stack.Hexpand = _stack.Vexpand = true;
        var middle = Widgets.Row(0);
        if (isLarge)
        {
            _categories = new RowsView<string>("Categories", s => s, () => new TextRow<string>(s => s));
            _categories.Fill([.. _pages.All.Select(p => p.Title)]);
            _categories.SelectionChanged += () =>
            {
                if (_categories.Index >= 0)
                {
                    _stack.SetVisibleChildName(Name(_categories.Index));
                }
            };
            _categories.Widget.WidthRequest = 200;
            middle.Append(_categories.Widget);
            middle.Append(Gtk.Separator.New(Gtk.Orientation.Vertical));
        }

        middle.Append(_stack);
        var buttons = Widgets.Row(6).Margin(12, 8);
        buttons.Halign = Gtk.Align.End;
        buttons.Append(Widgets.Button(_pages.IsReading ? "_Close" : "Cancel", () => End(false)));
        if (!_pages.IsReading)
        {
            var ok = Widgets.Button(_pages.Ok, Accept).Styled("suggested-action");
            buttons.Append(ok);
            Window.SetDefaultWidget(ok);
        }

        Window.SetChild(Widgets.Column(0, middle, Gtk.Separator.New(Gtk.Orientation.Horizontal), buttons));
        Activity.Watch(Window);
        Window.OnKey(OnKey);
        Window.OnCloseRequest += (_, _) =>
        {
            _answer.TrySetResult(false);
            return false;
        };
    }

    public Gtk.Window Window { get; }

    /// <summary>Shows it until the user agrees or cancels.</summary>
    public Task<bool> ShowAsync()
    {
        Window.Present();
        if (_categories is not null)
        {
            _categories.Select(Math.Max(0, _pages.All.ToList().FindIndex(p => p.Title == _pages.Start)), focuses: true);
        }
        else
        {
            _stack.ChildFocus(Gtk.DirectionType.TabForward);
        }

        return _answer.Task;
    }

    private static string Name(int page) => page.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private bool OnKey(KeyChord keys)
    {
        switch (keys.ToString())
        {
            case "Escape":
                if (Window.GetFocus() is { } focus && MainWindow.IsInPopover(focus))
                {
                    // Only the list of choices is closed.
                    return false;
                }

                End(false);
                return true;
            case "Ctrl+Tab" or "Ctrl+Page down":
                return MoveTab(1);
            case "Ctrl+Shift+Tab" or "Ctrl+Page up":
                return MoveTab(-1);
            default:
                return false;
        }
    }

    /// <summary>Goes to the next tab, and from the last to the next category.</summary>
    private bool MoveTab(int by)
    {
        var all = _views.SelectMany((v, page) => v.Forms.Select((_, tab) => (Page: page, Tab: tab))).ToList();
        if (all.Count < 2)
        {
            return false;
        }

        var page = _categories?.Index ?? 0;
        var tab = _views[page].Tabs is { } tabs ? _pages.All[page].Tabs.ToList().FindIndex(t => t.Title == tabs.GetVisibleChildName()) : 0;
        var next = all[(all.IndexOf((page, tab)) + by + all.Count) % all.Count];
        Reveal(next.Page, next.Tab);
        _views[next.Page].Forms[next.Tab].Widget.ChildFocus(Gtk.DirectionType.TabForward);
        var title = _pages.All[next.Page].Tabs[next.Tab].Title;
        _dialogs.Say(next.Page == page && title.Length > 0 ? title : title.Length > 0 ? $"{_pages.All[next.Page].Title}, {title}" : _pages.All[next.Page].Title);
        return true;
    }

    private void Reveal(int page, int tab)
    {
        _categories?.Select(page);
        _stack.SetVisibleChildName(Name(page));
        _views[page].Tabs?.SetVisibleChildName(_pages.All[page].Tabs[tab].Title);
    }

    private async void Accept()
    {
        if (_answer.Task.IsCompleted || _pages.IsReading)
        {
            return;
        }

        if (_pages.Check() is not { } problem)
        {
            _pages.Accept();
            End(true);
            return;
        }

        for (var page = 0; page < _views.Count; page++)
        {
            for (var tab = 0; tab < _views[page].Forms.Count; tab++)
            {
                if (_pages.All[page].Tabs[tab].Fields.Contains(problem.Field))
                {
                    Reveal(page, tab);
                    await _dialogs.TellAsync(problem.Text);
                    _views[page].Forms[tab].Focus(problem.Field);
                    return;
                }
            }
        }

        await _dialogs.TellAsync(problem.Text);
    }

    private void End(bool isAgreed)
    {
        _answer.TrySetResult(isAgreed);
        Window.Destroy();
    }

    /// <summary>What a button does can take a while, and can go wrong.</summary>
    private async Task RunAsync(Task task)
    {
        try
        {
            await task;
        }
#pragma warning disable CA1031 // The user is told, and the window goes on.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
            await _dialogs.TellAsync("Something went wrong: " + e.Message);
        }
    }
}
