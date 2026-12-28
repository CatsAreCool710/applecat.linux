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
    private readonly FormView? _below;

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
        var isTall = _pages.All.Any(p => p.Tabs.Any(t => t.Fields.Any(f => f is TextField { Fills: true })));
        Window.SetDefaultSize(isLarge ? 760 : isTall ? 640 : 520, isLarge ? 600 : isTall ? 480 : -1);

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
                MakeOneStop(switcher, tabs);

                // Many tabs, or large text, would make the window wider than some screens are.
                var row = Gtk.ScrolledWindow.New();
                row.SetPolicy(Gtk.PolicyType.Automatic, Gtk.PolicyType.Never);
                row.OverlayScrolling = false;
                row.SetChild(switcher);
                page = Widgets.Column(0, row, tabs);
            }

            _views.Add((tabs, views));
            _stack.AddNamed(page, Name(_views.Count - 1));
        }

        _stack.Hexpand = _stack.Vexpand = true;
        _stack.OnNew("visible-child", FindOpenForm);
        _views.ForEach(v => v.Tabs?.OnNew("visible-child", FindOpenForm));
        FindOpenForm();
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
        foreach (var extra in Enumerable.Reverse(_pages.Extras))
        {
            buttons.Prepend(Widgets.Button(extra.Label, () => _ = RunAsync(extra.Run())));
        }

        if (!_pages.IsReading)
        {
            var ok = Widgets.Button(_pages.Ok, Accept).Styled("suggested-action");
            buttons.Append(ok);
            Window.SetDefaultWidget(ok);
        }

        if (_pages.Below is { } below)
        {
            _below = new FormView(below, Accept, RunAsync);
            _below.Widget.Vexpand = false;
            middle = Widgets.Column(0, middle, Gtk.Separator.New(Gtk.Orientation.Horizontal), _below.Widget);
        }

        Window.SetChild(Widgets.Column(0, middle, Gtk.Separator.New(Gtk.Orientation.Horizontal), buttons));
        Activity.Watch(Window);
        Window.OnKey(OnKey);
        Window.OnCloseRequest += (_, _) =>
        {
            _answer.TrySetResult(false);
            return false;
        };
        Window.OnDestroy += (_, _) =>
        {
            _answer.TrySetResult(false);
            _pages.OnClosed();
        };
        Window.OnNew("is-active", () =>
        {
            if (Window.IsActive && !_pages.IsClosed)
            {
                _pages.Activated?.Invoke();
            }
        });
        _pages.Closing += () => End(false);
        _pages.Agreeing += Accept;
        _pages.Going += field => GoTo(field);
        _pages.Rising += Window.Present;
    }

    public Gtk.Window Window { get; }

    /// <summary>Shows it until the user agrees or cancels.</summary>
    public Task<bool> ShowAsync()
    {
        Window.Present();
        if (_categories is not null)
        {
            _categories.Select(Math.Max(0, _pages.All.ToList().FindIndex(p => p.Title == _pages.Start)), focuses: _pages.StartField is null);
        }

        if (_pages.StartField is { } field)
        {
            GoTo(field);
        }
        else if (_categories is null)
        {
            _views[0].Forms[0].FocusFirst();
        }

        return _answer.Task;
    }

    /// <summary>Tab goes to the tab that is open and then on, and Left and Right go from one tab to the next.</summary>
    private static void MakeOneStop(Gtk.StackSwitcher switcher, Gtk.Stack tabs)
    {
        List<Gtk.ToggleButton> All()
        {
            var all = new List<Gtk.ToggleButton>();
            for (var at = switcher.GetFirstChild(); at is not null; at = at.GetNextSibling())
            {
                if (at is Gtk.ToggleButton button)
                {
                    all.Add(button);
                }
            }

            return all;
        }

        void Update() => All().ForEach(b => b.Focusable = b.Active);
        Update();
        tabs.OnNew("visible-child", () => Widgets.Later(Update));
        switcher.OnKey(keys =>
        {
            var by = keys.ToString() switch { "Right" => 1, "Left" => -1, _ => 0 };
            var all = All();
            if (by != 0)
            {
                var next = all[Math.Clamp(all.FindIndex(b => b.Active) + by, 0, all.Count - 1)];
                next.Focusable = true;
                next.Active = true;
                next.GrabFocus();
            }

            return by != 0;
        });
    }

    private void FindOpenForm()
    {
        if (int.TryParse(_stack.GetVisibleChildName(), out var page))
        {
            var tabs = _pages.All[page].Tabs;
            _pages.OpenForm = tabs.FirstOrDefault(t => t.Title == _views[page].Tabs?.GetVisibleChildName()) ?? tabs[0];
        }
    }

    private static string Name(int page) => page.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private bool OnKey(KeyChord keys)
    {
        if (_pages.Pressed?.Invoke(keys) == true)
        {
            return true;
        }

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
        _views[next.Page].Forms[next.Tab].FocusFirst();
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

    /// <summary>Opens the tab that a field is on, and gives it the keyboard.</summary>
    private bool GoTo(Field field)
    {
        for (var page = 0; page < _views.Count; page++)
        {
            for (var tab = 0; tab < _views[page].Forms.Count; tab++)
            {
                if (_pages.All[page].Tabs[tab].Fields.Contains(field))
                {
                    Reveal(page, tab);
                    return _views[page].Forms[tab].Focus(field);
                }
            }
        }

        return _below?.Focus(field) == true;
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

        GoTo(problem.Field);
        await _dialogs.TellAsync(problem.Text);
        GoTo(problem.Field);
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
