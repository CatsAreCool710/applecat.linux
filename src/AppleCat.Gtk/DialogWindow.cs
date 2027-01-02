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

    /// <summary>The categories. Each has its tabs and forms only once it was open, as all of Settings at once would take a while.</summary>
    private readonly Page[] _views;
    private readonly RowsView<string>? _categories;
    private readonly Gtk.DropDown? _picker;
    private readonly FormView? _above;
    private readonly FormView? _below;
    private bool _isAsking;
    private bool _isAccepting;

    /// <param name="isModal">The window it belongs to waits for it.</param>
    public DialogWindow(Gtk.Window? owner, Action<string> say, Func<IDialogs, Pages> make, bool isModal)
    {
        var answer = Widgets.Text("").Margin(12, 6);

        // Tab goes to the text then, and not to what it scrolls in, which has no name.
        answer.Selectable = true;
        var spoken = Widgets.Scrolled(answer);
        spoken.PropagateNaturalHeight = true;
        spoken.MaxContentHeight = 144;
        spoken.Visible = false;
        _dialogs = new WindowDialogs(() => Window!, text =>
        {
            if (!_answer.Task.IsCompleted)
            {
                answer.SetText(text);
                spoken.Visible = text.Length != 0;
                spoken.GetVadjustment().Value = 0;
            }

            say(text);
        });
        Window = Gtk.Window.New();
        _pages = make(_dialogs);
        Window.Title = _pages.Title;
        Window.Modal = isModal;
        Window.SetTransientFor(owner);
        Window.DestroyWithParent = true;
        var isLarge = _pages.All.Count > 1;
        bool Has(Func<Field, bool> what) => _pages.Made.Any(t => t.Fields.Any(what));
        var isTall = Has(f => f is TextField { Fills: true });
        var needsRoom = isLarge || Has(f => f is CodeField or PictureField or WebField);
        var usual = (needsRoom ? 780 : isTall ? 640 : 520, needsRoom ? 600 : isTall ? 480 : -1);
        var (width, height) = DialogSizes.Of(_pages, usual);
        Window.SetDefaultSize(width, height);
        KeepSize(usual);

        _views = [.. _pages.All.Select(p => new Page(Widgets.Column(0), new FormView?[p.Tabs.Count]))];
        foreach (var (at, view) in _views.Index())
        {
            _stack.AddNamed(view.Place, Name(at));
        }

        if (_pages.OpenForm is { } first)
        {
            Open(first);
        }
        else
        {
            _stack.SetVisibleChildName(Name(Math.Max(0, _pages.All.ToList().FindIndex(p => p.Title == _pages.Start))));
        }

        _stack.Hexpand = _stack.Vexpand = true;
        _stack.OnNew("visible-child", FindOpenForm);
        FindOpenForm();
        var middle = Widgets.Row(0);
        if (isLarge)
        {
            _categories = new RowsView<string>("Categories", s => s, () => new TextRow<string>(s => s));
            var names = _pages.All.Select(p => p.Title).ToArray();
            _categories.Fill(names);
            _picker = ChoiceBox.Make(names, 0).Named("Categories").Margin(12, 6);
            _picker.OnNew("selected", () =>
            {
                if (_picker.Selected < names.Length && _categories.Index != (int)_picker.Selected)
                {
                    _categories.Select((int)_picker.Selected, scrolls: false);
                }
            });
            _categories.SelectionChanged += () =>
            {
                if (_categories.Index >= 0)
                {
                    _picker.Selected = (uint)_categories.Index;
                    _stack.SetVisibleChildName(Name(_categories.Index));
                }
            };
            _categories.Widget.WidthRequest = 200;
            var side = Widgets.Row(0, _categories.Widget, Gtk.Separator.New(Gtk.Orientation.Vertical));
            middle.Append(side);

            // A change of width can come from the window manager or a new text size.
            var edge = Gtk.DrawingArea.New();
            edge.AccessibleRole = Gtk.AccessibleRole.Presentation;
            edge.ContentHeight = 1;
            edge.OnResize += (_, _) => Widgets.Later(() => Fit(Window.GetWidth()));
            middle.Append(_stack);
            middle = Widgets.Column(0, _picker, middle, edge);
            Fit(width);

            void Fit(int available)
            {
                if (available <= 0 || _answer.Task.IsCompleted)
                {
                    return;
                }

                using var letters = side.CreatePangoLayout(new string('n', 40));
                letters.GetPixelSize(out var across, out _);
                var narrow = available < _categories.Widget.WidthRequest + across;
                if (narrow == _picker.Visible && side.Visible == !narrow)
                {
                    return;
                }

                var focus = _categories.HasFocus || _picker.HasFocusWithin();
                side.Visible = !narrow;
                _picker.Visible = narrow;
                if (!narrow && _categories.Index >= 0)
                {
                    // Tab into the list should return to the category last chosen above the page.
                    _categories.Select(_categories.Index);
                }

                if (focus)
                {
                    FocusCategories();
                }
            }
        }
        else
        {
            middle.Append(_stack);
        }

        var buttons = Widgets.Buttons().Margin(12, 8);
        buttons.Halign = Gtk.Align.End;
        var cancel = Widgets.Button(_pages.IsReading ? _pages.Leave : "Cancel", () => _ = CloseAsync());
        foreach (var extra in _pages.Extras)
        {
            var button = Widgets.Button(extra.Label, () => _ = RunAsync(extra.Run()));
            buttons.AddButton(button);
            void Update()
            {
                var hadFocus = button.IsFocus();
                button.Sensitive = extra.CanRun?.Invoke() ?? true;
                if (hadFocus && !button.Sensitive)
                {
                    cancel.GrabFocus();
                }
            }

            _pages.ExtrasRefreshed += Update;
            Update();
        }

        buttons.AddButton(cancel);
        if (!_pages.IsReading)
        {
            var ok = Widgets.Button(_pages.Ok, Accept).Styled("suggested-action");
            buttons.AddButton(ok);
            Window.SetDefaultWidget(ok);
        }

        if (_pages.Above is { } above)
        {
            _above = new FormView(above, Accept, RunAsync);
            _above.Widget.Vexpand = false;
            middle = Widgets.Column(0, _above.Widget, middle);
        }

        if (_pages.Below is { } below)
        {
            _below = new FormView(below, Accept, RunAsync);
            _below.Widget.Vexpand = false;
            middle = Widgets.Column(0, middle, Gtk.Separator.New(Gtk.Orientation.Horizontal), _below.Widget);
        }

        Window.SetChild(Widgets.Column(0, middle, Gtk.Separator.New(Gtk.Orientation.Horizontal), spoken, buttons));
        Activity.Watch(Window);
        Window.OnKey(OnKey);
        if (_pages.Dropped is { } dropped)
        {
            Window.Watch(Files.WhenDropped(dropped));
        }

        Window.OnCloseRequest += (_, _) =>
        {
            KeepSizeNow();
            if (_pages.MayClose is not null && !_answer.Task.IsCompleted)
            {
                _ = CloseAsync();
                return true;
            }

            // GTK tells that a window is gone only once nothing holds it any more, which can be much later.
            _pages.OnClosed();
            _answer.TrySetResult(false);
            Window.Empty();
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
        _pages.FindFocus = FindFocus;
        _pages.Opening += Open;
        _pages.Closing += () => End(false);
        _pages.Agreeing += Accept;
        _pages.Going += field => GoTo(field);
        _pages.Rising += Window.Present;
    }

    public Gtk.Window Window { get; }

    /// <summary>The size that it has by itself, and the one that it opened with.</summary>
    private (int, int) _usual;
    private (int, int)? _opened;

    /// <summary>Remembers the size that the user gives it, for the next of its kind.</summary>
    private void KeepSize((int, int) usual)
    {
        _usual = usual;

        // By then the desktop has given it the size that it opens with.
        var weak = new WeakReference<DialogWindow>(this);
        Window.OnMap += (_, _) => GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 400, () =>
        {
            if (weak.TryGetTarget(out var dialog) && !dialog._answer.Task.IsCompleted && dialog.Window.GetWidth() > 0)
            {
                dialog._opened ??= (dialog.Window.GetWidth(), dialog.Window.GetHeight());
            }

            return false;
        });
    }

    /// <summary>To be called while it is still there.</summary>
    private void KeepSizeNow()
    {
        if (_opened is { } opened && !Window.Maximized && !Window.Fullscreened && Window.GetWidth() > 0)
        {
            DialogSizes.Keep(_pages, _usual, opened, (Window.GetWidth(), Window.GetHeight()));
        }
    }

    /// <summary>Shows it until the user agrees or cancels.</summary>
    public Task<bool> ShowAsync()
    {
        if (Activity.IsAny || Window.Modal)
        {
            Window.Present();
        }
        else
        {
            // Such as a list of a script, which can come at any time. Another program keeps the keyboard.
            Window.Show();
        }

        if (_categories is not null)
        {
            var all = _pages.All.ToList();
            var start = all.FindIndex(p => p.Title == _pages.Start);
            _categories.Select(start >= 0 ? start : Math.Max(0, all.FindIndex(p => p.Tabs.Contains(_pages.OpenForm))), scrolls: _picker?.Visible != true);
            if (_pages.StartField is null)
            {
                FocusCategories();
            }
        }

        if (_pages.StartField is { } field)
        {
            GoTo(field);
        }
        else if (_categories is null)
        {
            FormAt(0, 0).FocusFirst();
        }

        return _answer.Task;
    }

    /// <summary>A category, with its tabs. The forms aren't in them yet.</summary>
    private Page PageAt(int index)
    {
        var page = _views[index];
        var (title, forms) = _pages.All[index];
        if (forms.Count == 1 || page.Tabs is not null)
        {
            return page;
        }

        var tabs = page.Tabs = Gtk.Stack.New();
        foreach (var (at, form) in forms.Index())
        {
            var its = tabs.AddTitled(Widgets.Column(0), Name(at), form.Title);
            form.Retitled += () => its.Title = form.Title;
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
        page.Place.Append(row);
        page.Place.Append(tabs);
        tabs.OnNew("visible-child", FindOpenForm);
        return page;
    }

    /// <summary>The form of a tab, made when it is first opened.</summary>
    private FormView FormAt(int page, int tab)
    {
        var its = PageAt(page);
        if (its.Forms[tab] is not { } form)
        {
            its.Forms[tab] = form = new FormView(_pages.All[page].Tabs[tab], Accept, RunAsync);
            var place = its.Tabs is null ? its.Place : (Gtk.Box)its.Tabs.GetChildByName(Name(tab))!;
            place.Append(form.Widget);
        }

        return form;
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
        if (!_answer.Task.IsCompleted && int.TryParse(_stack.GetVisibleChildName(), out var page))
        {
            var tab = TabOf(page);
            FormAt(page, tab);
            _pages.OpenForm = _pages.All[page].Tabs[tab];
        }
    }

    /// <summary>The number of the tab that a category is at.</summary>
    private int TabOf(int page) => int.TryParse(_views[page].Tabs?.GetVisibleChildName(), out var tab) ? tab : 0;

    private Field? FindFocus() => _views.SelectMany(v => v.Forms).Prepend(_above).Append(_below).Select(f => f?.Focused).FirstOrDefault(f => f is not null);

    private void Open(Form form)
    {
        for (var page = 0; page < _views.Length; page++)
        {
            if (_pages.All[page].Tabs.ToList().IndexOf(form) is >= 0 and var tab)
            {
                Reveal(page, tab);
            }
        }
    }

    private void FocusCategories()
    {
        if (_picker is { Visible: true })
        {
            _picker.GrabFocus();
        }
        else
        {
            _categories?.Focus();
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

                _ = CloseAsync();
                return true;
            case "Ctrl+Tab":
                return MoveTab(1);
            case "Ctrl+Shift+Tab":
                return MoveTab(-1);
            case "Ctrl+Page down":
                return _categories is null ? MoveTab(1) : MovePage(1);
            case "Ctrl+Page up":
                return _categories is null ? MoveTab(-1) : MovePage(-1);
            default:
                return false;
        }
    }

    /// <summary>Goes to the next tab of this category, and from the last to the first.</summary>
    private bool MoveTab(int by)
    {
        var page = Math.Max(0, _categories?.Index ?? 0);
        var count = _views[page].Forms.Length;
        if (count > 1)
        {
            GoTo(page, (TabOf(page) + by + count) % count, isSamePage: true);
        }

        return count > 1 || _categories is not null;
    }

    /// <summary>Goes to the next category, past the other tabs of this one.</summary>
    private bool MovePage(int by)
    {
        GoTo((Math.Max(0, _categories!.Index) + by + _views.Length) % _views.Length, tab: 0, isSamePage: false);
        return true;
    }

    private void GoTo(int page, int tab, bool isSamePage)
    {
        Reveal(page, tab);
        FormAt(page, tab).FocusFirst();
        var (category, title) = (_pages.All[page].Title, _pages.All[page].Tabs[tab].Title);
        _dialogs.Say(title.Length == 0 ? category : isSamePage ? title : $"{category}, {title}");
    }

    /// <summary>Shows a tab, which is made the first time.</summary>
    internal void Reveal(int page, int tab)
    {
        PageAt(page).Tabs?.SetVisibleChildName(Name(tab));
        _categories?.Select(page, scrolls: _picker?.Visible != true);
        _stack.SetVisibleChildName(Name(page));
    }

    /// <summary>Opens the tab that a field is on, and gives it the keyboard.</summary>
    private bool GoTo(Field field)
    {
        for (var page = 0; page < _views.Length; page++)
        {
            var tab = _pages.All[page].Tabs.ToList().FindIndex(t => t.IsMade && t.Fields.Contains(field));
            if (tab >= 0)
            {
                Reveal(page, tab);
                return FormAt(page, tab).Focus(field);
            }
        }

        return _above?.Focus(field) == true || _below?.Focus(field) == true;
    }

    private async void Accept()
    {
        if (_answer.Task.IsCompleted || _pages.IsReading || _isAccepting)
        {
            return;
        }

        if (_pages.Check() is not { } problem)
        {
            if (_pages.MayAccept is { } may)
            {
                var isAgreed = false;
                async Task AskAsync() => isAgreed = await may();
                _isAccepting = true;
                await RunAsync(AskAsync());
                _isAccepting = false;
                if (!isAgreed || _answer.Task.IsCompleted)
                {
                    return;
                }
            }

            _pages.Accept();
            End(true);
            return;
        }

        GoTo(problem.Field);
        await _dialogs.TellAsync(problem.Text);
        GoTo(problem.Field);
    }

    /// <summary>The user closes it. Whatever could be lost is asked about first.</summary>
    private async Task CloseAsync()
    {
        if (_isAsking || _answer.Task.IsCompleted)
        {
            return;
        }

        _isAsking = true;
        try
        {
            if (_pages.MayClose is not { } may || await may())
            {
                End(false);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }

    private void End(bool isAgreed)
    {
        _answer.TrySetResult(isAgreed);
        KeepSizeNow();
        Window.Empty();
        Window.Destroy();
        _pages.OnClosed();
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

    /// <param name="place">What is on the screen while the category is open.</param>
    /// <param name="forms">Those of the tabs that were open so far.</param>
    private sealed class Page(Gtk.Box place, FormView?[] forms)
    {
        public Gtk.Box Place { get; } = place;

        public Gtk.Stack? Tabs { get; set; }

        public FormView?[] Forms { get; } = forms;
    }
}
