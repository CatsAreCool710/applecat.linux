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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Linux;

namespace AppleCat.Desktop;

/// <summary>What the user does in the window.</summary>
internal sealed partial class MainWindow
{
    public WindowTraits Traits => WindowTraits.ThickFocus | WindowTraits.LargeTargets | WindowTraits.Frame | WindowTraits.Card
        | (Theme.HasTitleBar(Main._window) ? WindowTraits.TitleBar : 0) | (_window.GetDisplay().IsComposited() ? WindowTraits.SeeThrough : 0);

    public Func<string?> MissingDevice => _outside.Player.TakeMissingDevice;

    public SettingsHost Host => new(_app, _actions.All)
    {
        Menus = _actions.Menus,
        Play = (sound, files, volume) => _outside.Player.Play(sound, files, volume),
        WhyNotSound = SoundPlayer.WhyNot,
        Devices = () => _outside.Player.KnownDevices,
        MoreDevices = _outside.Player.DevicesAsync,
        Fonts = Fonts,
        HasSpelling = true,
        SpellingProblem = _speller.Problem,
        EmojiProblem = EmojiFont.Problem,
        Tray = Main._tray!.IsThere ? "system tray" : "background",
        Attention = "Have the icon in the _dock or panel ask for attention",
        Waiting = "Show how many wait _on the icon in the dock or panel",
        IconMenu = "the icon",
        Traits = Traits,
        SystemHighContrast = Main._desktop.HasHighContrast,
        Voice = _speaker.Voices,
        SpeechFields =
        [
            new("_Speak through", LinuxSettings.Speech, "The screen reader in use", "Orca", "Cthulhu", "Fenrir", "No screen reader"),
            new("Fen_rir's socket (blank to look for it)", LinuxSettings.FenrirSocket),
            new("While you are elsewhere, speak throu_gh", LinuxSettings.Behind, "The same", "The screen reader in use", "Orca", "Cthulhu", "Fenrir", "The fallback voice", "Nothing"),
            new("Also s_peak messages that became a notification", LinuxSettings.SpeaksToo, "No", "Yes"),
        ],
        NotifyFields =
        [
            .. LinuxSettings.Ways.Select(w => w.Place switch
            {
                Place.Desktop => new SystemField("While _you are in another window of the desktop", w.Setting, ["The same", .. _ways]),
                Place.Console => new SystemField("While you are on a te_xt console", w.Setting, ["The same", .. _ways]),
                _ => new SystemField("Messages for you go t_hrough", w.Setting, _ways),
            }),
            new("Fenrir's list of notifications recei_ves", LinuxSettings.Fenrir, "What is chosen above", "Every message for you", "Nothing"),
            new("The notifications of the desktop receive", LinuxSettings.Desktop, "What is chosen above", "Every message for you", "Nothing"),
        ],
        SoundFields = [new("Play sounds w_ith", LinuxSettings.Sounds, "Whatever works", "PipeWire", "PulseAudio", "ALSA")],
        Switches = [.. Switches.Select(s => s.Id == "open_irc_links" ? s with { Looking = Main.CheckLinksAsync() } : s)],
    };

    /// <summary>What a message for the user can go through, in the order of the setting.</summary>
    private static readonly string[] _ways = ["Whatever suits where you are", "Nothing", "Fenrir", "The desktop", "Fenrir and the desktop"];

    private SystemSwitch[] _switches = [];

    /// <summary>The same ones each time, as the menus ask them often.</summary>
    public IReadOnlyList<SystemSwitch> Switches => _switches.Length > 0 ? _switches : _switches =
    [
        new("start_at_login", "_Start AppleCat when I log in", () => Registration.StartsAtLogin, isOn => Registration.SetStartsAtLogin(isOn, Start.Unusual(_folder))),
        new("open_irc_links", "Open irc: _links in AppleCat", () => Main._opensLinks, Main.OpenLinks),
    ];

    private bool _opensLinks;
    private int _askedLinks;

    private async Task<bool?> CheckLinksAsync()
    {
        var asked = ++_askedLinks;
        if (await Registration.OpensLinksAsync(Start.Unusual(_folder)) is { } answer && asked == _askedLinks)
        {
            _opensLinks = answer;
            return answer;
        }

        return null;
    }

    private string? OpenLinks(bool on)
    {
        _askedLinks++;
        var folder = Start.Unusual(_folder);
        var result = on ? Registration.OpenLinks(folder) : Registration.CloseLinks(folder);
        if (result is null)
        {
            _opensLinks = on;
        }

        return result;
    }

    public bool IsOwnWindow => _main is not null;

    /// <summary>Not while its keys or its menu are still being looked at.</summary>
    public void CloseWindow() => Widgets.Later(_window.Close);

    public TimeSpan DoubleClickTime => TimeSpan.FromMilliseconds(Gtk.Settings.GetDefault()?.GtkDoubleClickTime ?? 0);

    // ---- Keys.

    private bool OnKey(uint value, uint place, Gdk.ModifierType state)
    {
        _idle.Used();
        _isByMouse = false;
        if (_box.IsComposing && _box.View.HasFocusWithin())
        {
            // On X11 this comes before the input method, which needs Escape and the function keys.
            return false;
        }

        var chord = KeyNames.From(value, place, state);
        if (chord?.ToString() == "Escape" && HoverCard.Escape(_window))
        {
            return true;
        }

        if (_window.GetFocus() is { } focus && IsInPopover(focus))
        {
            if (focus.GetAncestor(Gtk.Popover.GetGType()) is null && chord?.ToString() == "Escape")
            {
                // It is in the menu bar with no menu open, and GTK has no way out of there.
                LeaveMenus();
                return true;
            }

            return false;
        }

        if (chord is not { } keys)
        {
            return GoOnInBox(value, state);
        }

        if (keys.ToString() == "Escape" && (_conversations.CancelDrag() || _tabs.CancelDrag()))
        {
            return true;
        }

        // A key held down comes again and again without being let go.
        var isRepeat = _down == keys;
        _down = keys;
        if (_actions.HasBegun)
        {
            return _actions.Press(keys, isRepeat);
        }

        switch (keys.ToString())
        {
            case "Escape":
                if (_box.View.HasFocusWithin() && _box.Writing.Suggestions.Hide())
                {
                    return true;
                }

                if (_box.View.HasFocusWithin() && _shown?.ReplyingTo is not null)
                {
                    _actions.CancelReply();
                }
                else
                {
                    FocusBox();
                    if (_shown is { } here)
                    {
                        // F3 still goes on from there.
                        Finding.Unmark(here);
                    }
                }

                return true;
            case "Ctrl+C" when _messages is { HasFocus: true, Selected: { } line }:
                _actions.CopySelected(line);
                return true;
            case "Ctrl+A" when _messages.HasFocus:
                // The list does it itself, right after this.
                Widgets.Later(_actions.SaySelected);
                return false;
            case "Up" or "Page up" when _messages is { HasFocus: true, IsAtTop: true }:
                _messages.AskForOlder();
                return true;
            case "Down" or "Page down" when _messages is { HasFocus: true, IsAtNewest: true }:
                // Nothing is newer.
                _app.OwnSound(SoundEvent.Edge);
                return true;
            case "Page up" or "Page down" when _messages.HasFocus && _app.Preferences.ScrollsHalfPages:
                _messages.MoveHalfPage(keys.Key == "Page up" ? -1 : 1);
                return true;
            case "Menu" or "Shift+F10":
                return ShowMenu();
            default:
                return _actions.Press(keys, isRepeat) || GoOnInBox(value, state);
        }
    }

    /// <summary>Gives the keyboard back to what had it before the menus.</summary>
    private void LeaveMenus() => GoBackTo(_beforeMenus);

    private void GoBackTo(Gtk.Widget? before)
    {
        if (before?.GetMapped() != true || !before.GrabFocus())
        {
            FocusBox();
        }
    }

    /// <summary>Does what was chosen in the menu bar, with the keyboard where it was before.</summary>
    private void RunFromMenu(Action action)
    {
        // When the menu closes, GTK gives the keyboard to the first thing in the window.
        var before = _beforeMenus;
        Widgets.Later(() =>
        {
            GoBackTo(before);
            action();
        });
    }

    // ---- The usual editing, from the Edit menu.

    IEditing IChatWindow.Editing => this;

    private Gtk.Widget? Edited => _window.GetFocus() is { } focus && (_menuBar is null || !focus.IsAncestor(_menuBar)) ? focus : _beforeMenus;

    bool IEditing.CanEdit(EditCommand command)
    {
        var (text, field) = (Edited as Gtk.TextView, Edited as Gtk.Text);
        var buffer = text?.GetBuffer();
        var isOpen = text?.Editable ?? field?.Editable ?? false;
        return command switch
        {
            EditCommand.Undo => isOpen && buffer?.GetCanUndo() != false,
            EditCommand.Redo => isOpen && buffer?.GetCanRedo() != false,
            EditCommand.Cut => isOpen && HasSelection(Edited),
            EditCommand.Copy => HasSelection(Edited) || _messages.Selected is not null,
            EditCommand.Paste => true,
            _ => text is not null || field is not null || _messages.Rows.Items.Count > 0,
        };
    }

    private static bool HasSelection(Gtk.Widget? on) => on switch
    {
        Gtk.TextView text => text.GetBuffer().GetHasSelection(),
        Gtk.Text field => field.GetSelectionBounds(out _, out _),
        Gtk.Label label => label.GetSelectionBounds(out _, out _),
        _ => false,
    };

    void IEditing.Edit(EditCommand command)
    {
        var on = _window.GetFocus();
        var isText = on is Gtk.TextView or Gtk.Text;
        switch (command)
        {
            case EditCommand.Copy when !HasSelection(on):
                if (_messages.Selected is { } line)
                {
                    _actions.CopySelected(line);
                }

                break;
            case EditCommand.SelectAll when !isText:
                _messages.Rows.View.ActivateAction("list.select-all", null);
                _actions.SaySelected();
                break;
            case EditCommand.Paste when !isText || on == _box.View:
                // From the message list too, which has nowhere of its own to put it.
                _box.View.GrabFocus();
                if (!Paste())
                {
                    _box.View.ActivateAction("clipboard.paste", null);
                }

                break;
            default:
                on?.ActivateAction(command switch
                {
                    EditCommand.Undo => "text.undo",
                    EditCommand.Redo => "text.redo",
                    EditCommand.Cut => "clipboard.cut",
                    EditCommand.Copy => "clipboard.copy",
                    EditCommand.Paste => "clipboard.paste",
                    _ => "selection.select-all",
                }, null);
                break;
        }
    }

    /// <summary>What is typed in the messages is meant for the message box.</summary>
    private bool GoOnInBox(uint value, Gdk.ModifierType state)
    {
        var letter = Gdk.Functions.KeyvalToUnicode(value);
        if (!_messages.HasFocus || (KeyNames.Modifiers(state) & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0 || letter <= 0x20 || letter == 0x7F)
        {
            return false;
        }

        _box.View.GrabFocus();
        _box.Writing.GoOnWith(char.ConvertFromUtf32((int)letter));
        return true;
    }

    /// <summary>The menu of what has the keyboard. False where the control has its own.</summary>
    private bool ShowMenu()
    {
        if (_window.GetFocus() is not { } focus)
        {
            return false;
        }

        (Gtk.Box, IReadOnlyList<MenuEntry>)? menu = _messages.HasFocus ? (_pane.Around.Widget, _actions.MessageMenu(_messages.Rows.Selected))
            : _people.HasFocus ? (_peopleBox, _actions.PeopleMenu(_shown, [.. _people.AllSelected.Select(p => p.Nick)]))
            : _tabs.HasFocus ? (_tabBox, _actions.ConversationMenu(_tabs.Selected))
            : _conversations.HasFocus ? (_conversationBox, _actions.ConversationMenu(_conversations.Selected, _tree, OpenBranch)) : null;
        if (menu is not var (box, entries))
        {
            return false;
        }

        focus.TranslateCoordinates(box, 20, focus.GetHeight(), out var x, out var y);
        Menus.Show(box, x, y, entries);
        return true;
    }

    public void ShowMessageMenu()
    {
        if (!_messages.HasFocus)
        {
            _messages.Focus();
        }

        ShowMenu();
    }

    // ---- Moving around.

    public void Go(Conversation? conversation, bool focusesBox = false, string? said = null)
    {
        if (conversation is null)
        {
            return;
        }

        conversation = conversation.Talk;
        if (focusesBox)
        {
            _box.View.GrabFocus();
        }

        if (conversation != _app.Current)
        {
            // Taken before it is opened, which marks it as read.
            Main._arriving = said ?? MorePages.SpokenOf(conversation);
            _app.Current = conversation;
        }

        if (Front != this)
        {
            Front._window.Present();
            Front.FocusBox();
        }
    }

    public string FitLists() => _sides.FitToNames();

    public void FocusBox() => _box.View.GrabFocus();

    public void FocusMessages() => _messages.Focus();

    public void GoToLine(ChatLine line)
    {
        Front._window.Present();
        Front._messages.GoTo(line, focuses: true);
    }

    public ChatLine? MoveMessage(int by) => _messages.Move(by);

    public (ChatLine? Line, string Problem) MoveTo(StepTo kind, bool isBack) => _messages.MoveTo(Shown!, kind, isBack);

    public void MoveArea(int by)
    {
        List<(Gtk.Widget Area, Action Focus)> areas = [];
        if (_sides.Wants.Tree)
        {
            areas.Add((_conversations.View, () => _sides.BringOut(isTree: true, () => _conversations.Focus())));
        }

        if (_tabBox.Visible && _app.Preferences.ConversationTabs == TabPlace.Top)
        {
            areas.Add((_tabs.View, () => _tabs.Focus()));
        }

        foreach (var pane in _area.Seen)
        {
            if (pane.TopicPart.Visible)
            {
                areas.Add((pane.Topic, () => pane.Topic.GrabFocus()));
            }

            areas.Add((pane.Messages.Rows.View, pane.Messages.Focus));
            areas.Add((pane.Box.View, () => pane.Box.View.GrabFocus()));
        }

        if (_sides.Wants.People)
        {
            areas.Add((_people.View, () => _sides.BringOut(isTree: false, () => _people.Focus())));
        }

        if (_tabBox.Visible && _app.Preferences.ConversationTabs == TabPlace.Bottom)
        {
            areas.Add((_tabs.View, () => _tabs.Focus()));
        }

        var at = areas.FindIndex(a => a.Area.HasFocusWithin());
        areas[at < 0 ? areas.FindIndex(a => a.Area == _box.View) : (at + by + areas.Count) % areas.Count].Focus();
    }

    public void LoadOlder() => _messages.AskForOlder();

    private async Task LoadOlderAsync(ChatPane pane, bool isAsked)
    {
        if (pane.IsLoadingOlder || pane.Shown is not { } shown)
        {
            return;
        }

        pane.IsLoadingOlder = true;
        try
        {
            var stay = pane.Messages.Staying();
            await Commands.LoadOlderAsync(_app, shown, says: isAsked);
            stay();
        }
        finally
        {
            pane.IsLoadingOlder = false;
        }
    }

    // ---- The message box.

    public Task SendAsync() => RunAsync(_box.Writing.SendAsync());

    public void Insert(string text) => _box.Writing.InsertName(text);

    public void InsertAsIs(string text) => _box.Writing.GoOnWith(text);

    public void Format(char code, string name, string value = "")
    {
        _box.Writing.Format(code, name, value);
        FocusBox();
    }

    public void SayFormatting() => _box.Writing.SayFormatting();

    /// <summary>Files and pictures that were copied are sent. Text is for the message box itself.</summary>
    private bool Paste()
    {
        var clipboard = _window.GetClipboard();
        if (!Files.AreIn(clipboard))
        {
            return false;
        }

        _ = RunAsync(PasteAsync());
        return true;

        async Task PasteAsync()
        {
            var where = Shown;
            var (paths, picture) = await Files.ReadAsync(clipboard);
            await (picture is null ? _actions.OfferAsync(where, paths) : _actions.OfferPictureAsync(where, picture));
        }
    }

    private void OnUploaded(Conversation where, string link)
    {
        Writing.AddTo(where, link);
        Say($"The link is in the message box{(where == _app.Current ? "" : " of " + where.Title)}");
    }

    // ---- Other windows.

    public void ShowText(string title, string text, bool startsAtEnd = false, IReadOnlyList<AppleCat.Irc.Text.TextSpan>? parts = null)
    {
        var window = new TextWindow(_window, title, text, startsAtEnd, parts).Window;
        if (Activity.IsAny)
        {
            window.Present();
        }
        else
        {
            // Such as who someone is, which can take a while to come. Another program keeps the keyboard.
            window.Show();
        }
    }

    public void ShowPages(Pages pages) => _ = new DialogWindow(_window, Say, _ => pages, isModal: false).ShowAsync();

    public void ShowSearch(Conversation where, string text) => _ = RunAsync(SearchAsync(where, text));

    public void ShowChannels(ChatNetwork network, string text) => _ = RunAsync(MorePages.ListChannelsAsync(this, network, text));

    public Task ShowSettingsAsync(string page = "") => MorePages.ShowSettingsAsync(this, Host, page);

    public Task SetUpAsync() => MorePages.SetUpAsync(this, Host);

    public Task BackUpAsync() => MorePages.BackUpAsync(this, _app);

    public Task InstallAsync(string package) => ExtensionPages.InstallAsync(this, _app, package);

    public async Task RestoreAsync()
    {
        if (await ScriptEditor.MayCloseAllAsync(this, static () => { }, _app) && await MorePages.RestoreAsync(this, _folder, ((MovableSecrets)_app.Secrets).OpenNext, _app.Settings.AgreedLimits))
        {
            Main.StartsAgain = true;
            await LeaveAsync();
        }
    }

    public async Task RestoreAsync(string path, string password)
    {
        await Backup.PrepareAsync(path, _folder, password, ((MovableSecrets)_app.Secrets).OpenNext, _app.Settings.AgreedLimits);
        Main.StartsAgain = true;
        Widgets.Later(() => _ = LeaveAsync());
    }

    public void ShowAbout() => About.Open(this, _app, _folder);

    private async Task SearchAsync(Conversation where, string text)
    {
        if (await MorePages.SearchAsync(this, _app, where, text) is { } line)
        {
            GoToLine(line);
        }
    }

    private void OnWindowAsked(WindowRequest request, Conversation where, string text)
    {
        if (Front != this)
        {
            Front.OnWindowAsked(request, where, text);
            return;
        }

        switch (request)
        {
            case WindowRequest.View:
                if (RecentMessages.At(where, int.Parse(text, CultureInfo.InvariantCulture)) is { } viewed)
                {
                    _actions.View(viewed);
                }

                break;
            case WindowRequest.DebugReport:
                MorePages.ShowDebugReport(this, _app);
                break;
            case WindowRequest.Help:
                _actions.ShowCommands();
                break;
            case WindowRequest.Search:
                ShowSearch(where, text);
                break;
            case WindowRequest.ChannelList:
                ShowChannels(where.Network, text);
                break;
            case WindowRequest.Browse:
                _ = RunAsync(_actions.BrowseAsync(text));
                break;
            case WindowRequest.Copy:
                Copy(text, (text.Split('\n') is { Length: > 1 } lines ? $"Copied {lines.Length} lines" : "Copied " + text) + _app.CopyNotice(text));
                break;
            case WindowRequest.Settings:
                // Not while the command that asked for it is still running.
                Widgets.Later(() => _ = RunAsync(ShowSettingsAsync(text)));
                break;
        }
    }

    private async Task AskAboutCertificatesAsync()
    {
        // Only while the user is here: a question that takes the keyboard must not come out of nowhere.
        if (_isAsking || !Activity.IsAny || _leaving is not null)
        {
            return;
        }

        _isAsking = true;
        try
        {
            while (_certificates.TryDequeue(out var question))
            {
                await MorePages.AskAsync(Front, question);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }

    /// <summary>Something that the user started. When it goes wrong, they are told.</summary>
    private async Task RunAsync(Task task)
    {
        try
        {
            await task;
        }
#pragma warning disable CA1031 // The user is told, and the program goes on.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Failed(e);
        }
    }

    public void Failed(Exception problem)
    {
        ErrorLog.Write(problem);
        Say("Something went wrong: " + problem.Message);
    }

    /// <summary>
    /// Says a mistake that AppleCat got over, and that nobody waits for an answer about. The same one
    /// again and again is said only now and then.
    /// </summary>
    public void Survived(Exception problem)
    {
        ErrorLog.Write(problem);
        if (_leaving is null && (_survived.Text != problem.Message || Environment.TickCount64 - _survived.At > 30_000))
        {
            _survived = (problem.Message, Environment.TickCount64);
            Say("AppleCat error: " + problem.Message.Trim());
        }
    }

    /// <summary>AppleCat crashes, and nothing can stop that. What was said goes to the disk first. Any thread may call it.</summary>
    public void Rescue() => _app.Rescue(TimeSpan.FromSeconds(3));

    private List<string> Fonts()
    {
        var names = new List<string>();
        if (_window.GetPangoContext().GetFontMap() is { } map)
        {
            for (var i = 0u; i < map.GetNItems(); i++)
            {
                if (map.GetObject(i) is Pango.FontFamily family)
                {
                    names.Add(family.GetName());
                }
            }
        }

        return names;
    }

    // ---- Leaving.

    private bool _isExiting;

    public Task ExitAsync() => _main?.ExitAsync() ?? AskToLeaveAsync();

    /// <summary>A session ends only once the editors are safe or the user has agreed to leave.</summary>
    public void LeaveWithSession() => _ = AskToLeaveAsync(endsSession: true);

    private async Task AskToLeaveAsync(bool endsSession = false, AppKind? next = null)
    {
        if (_leaving is not null)
        {
            return;
        }

        if (_isExiting)
        {
            _window.Present();
            return;
        }

        void Present()
        {
            if (!_window.Visible)
            {
                ComeForward(_tray!.TakeToken());
            }
        }

        _isExiting = true;
        uint hold = 0;
        try
        {
            if (endsSession)
            {
                hold = _program.Inhibit(_window, Gtk.ApplicationInhibitFlags.Logout, "Saving your messages and settings");
                if (ScriptEditor.NotKept() is { Count: > 0 } lost)
                {
                    var reason = $"Changes to {Wording.Names(lost)} can't be kept";
                    var longer = _program.Inhibit(_window, Gtk.ApplicationInhibitFlags.Logout, reason);
                    if (longer != 0)
                    {
                        if (hold != 0)
                        {
                            _program.Uninhibit(hold);
                        }

                        hold = longer;
                    }
                }
            }
            else if (next is null && _app.Preferences.AsksBeforeExit && _app.Networks.Any(n => n.IsConnected))
            {
                Present();
                if (!await AgreesAsync("Quit AppleCat?", yes: "Quit"))
                {
                    return;
                }
            }

            if (!await ScriptEditor.MayCloseAllAsync(this, Present, _app))
            {
                return;
            }

            if (endsSession)
            {
                (_app.LeavingLimit, _patience) = (TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4));
            }

            if (next is { } program)
            {
                if (program != AppKind.None)
                {
                    _app.WillGoOn();
                }

                SayGoodbye(program);
            }

            await LeaveAsync();
        }
        finally
        {
            if (hold != 0)
            {
                _program.Uninhibit(hold);
            }

            _isExiting = false;
        }
    }

    public Task LeaveAsync(bool afterSignal = false) => _main?.LeaveAsync(afterSignal) ?? (_leaving ??= LeaveNowAsync(afterSignal));

    private async Task LeaveNowAsync(bool afterSignal)
    {
        try
        {
            foreach (var window in All)
            {
                window.KeepPlace();
            }

            if (ScriptEditor.KeepAll().Count > 0 && afterSignal)
            {
                ScriptEditor.KeepElsewhere();
            }

            _app.SaveSoon();
            foreach (var window in All.Where(w => w != this || _why.Length == 0))
            {
                window._window.Visible = false;
            }

            // Saying goodbye takes a moment, but a server that doesn't answer isn't waited for.
            await _app.DisposeAsync().AsTask().WaitAsync(_patience);
        }
#pragma warning disable CA1031 // Whatever goes wrong, a program without a window must not stay behind.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
        }

        await _outside.Player.FinishAsync();
        _program.Quit();
    }
}
