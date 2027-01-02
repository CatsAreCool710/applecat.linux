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

using System.Collections.Specialized;
using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;
using AppleCat.Linux;

namespace AppleCat.Desktop;

/// <summary>
/// The window: conversations on the left, messages with the box to write in below them, and the
/// nick list on the right. The keyboard moves only when the user moves it.
/// </summary>
internal sealed partial class MainWindow : WindowDialogs, IChatWindow, IEditing, ICalled, IDisposable
{
    /// <summary>The button at the side of the mouse that goes back in other programs.</summary>
    private const uint BackButton = 8;

    private readonly Gtk.Application _program;
    private readonly Gtk.ApplicationWindow _window;
    private readonly Opened _opened;
    private readonly ChatApp _app;
    private readonly string _folder;
    private readonly Speaker _speaker;
    private readonly Theme _theme;
    private readonly DesktopLook _desktop = new();
    private readonly Outside _outside;
    private readonly ConnectionWatch _watch;
    private readonly IdleTime _idle;
    private readonly ChatActions _actions;
    private readonly Queue<CertificateQuestion> _certificates = [];

    private readonly Gtk.Box _whole = Widgets.Column(0);
    private readonly ConversationTree _tree = new();

    /// <summary>Links and packages from outside that wait until no question is open.</summary>
    private readonly Queue<string> _toOpen = [];
    private readonly RowsView<Conversation> _conversations;
    private readonly Gtk.Box _conversationBox;

    /// <summary>The conversations beside each other. Only the main window has them.</summary>
    private readonly RowsView<Conversation> _tabs;
    private readonly Gtk.Box _tabBox;
    private readonly Speller _speller;
    private readonly RowsView<Person> _people;
    private readonly Gtk.Box _peopleBox;
    private readonly Gtk.Label _count = Widgets.Text("", wraps: false).Styled("people-count").Margin(8, 4);
    private readonly SideArea _sides;
    private bool _isCounting;
    private readonly Gtk.Label _status = Widgets.Text("", wraps: false);
    private readonly Gtk.Label _caption = Widgets.Text("", wraps: false);
    private readonly Gtk.Label _sound = Widgets.Text("", wraps: false);
    private readonly Gtk.Box _bar;
    private readonly HashSet<ChatNetwork> _networks = [];

    private Gtk.PopoverMenuBar? _menuBar;
    private Gtk.Widget? _beforeMenus;
    private Action _updateMenus = static () => { };
    private string? _arriving;
    private readonly AnswerCaption _answer = new();
    private long _soundUntil;
    private long _frameAt;
    private KeyChord? _down;
    private bool _isByMouse;
    private bool _isAsking;
    private bool _isFillWaiting;
    private bool _arePicturesNew;
    private Task? _leaving;
    private TimeSpan _patience = TimeSpan.FromSeconds(10);
    private (string Text, long At) _survived;
    private string _why = "";
    private uint _awake;

    /// <param name="main">The main window, for one that has a conversation of its own.</param>
    private MainWindow(Gtk.Application program, Gtk.ApplicationWindow window, Speaker speaker, Opened opened, string folder, MainWindow? main, Conversation? conversation, WindowPlace place)
        : base(() => FrontOf(window), text => opened.App.Announcer.Answer(text))
    {
        (_program, _window, _speaker, _opened, _app, _folder) = (program, window, speaker, opened, opened.App, folder);
        (_main, _place) = (main, place);
        _theme = main?._theme ?? new Theme(window.GetDisplay());
        _outside = main?._outside ?? new Outside(_app, speaker.Delivery, where =>
        {
            Present(Front._window, _outside!.TakeToken());
            Go(where, focusesBox: true);
        });
        _watch = main?._watch ?? new ConnectionWatch(_app);
        _idle = main?._idle ?? new IdleTime(usesX: Widgets.IsX(_window.GetDisplay()));
        if (main is null)
        {
            (_tray, _icon) = (MakeTray(), new LauncherIcon());
            speaker.Window = window;
            _app.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ChatApp.IsActive))
                {
                    speaker.LookAround();
                }
            };
            DialogSizes.App = _app;

            // Typing in a dialog is using AppleCat too.
            Widgets.Used += _idle.Used;
        }

        _conversations = new RowsView<Conversation>("Buffers", _tree.Spoken, () => new ConversationRow(_tree, c => OpenBranch(c, _tree.PlaceOf(c).IsOpen == false)), opensOnClick: true) { PlaceOf = _tree.PlaceOf, NameOf = MorePages.NameOf };
        _tabs = new RowsView<Conversation>("Buffer tabs", c => c.Spoken, () => new ConversationRow(() => _shown?.Buffer), opensOnClick: true, isAcross: true) { NameOf = MorePages.NameOf };
        _people = new RowsView<Person>("Nick list", p => p.Spoken, () => new PersonRow(() => _shown), takesSeveral: true) { NameOf = p => p.Nick };
        _speller = main?._speller ?? new Speller();
        _panes = [_active = NewPane()];
        _area = new SplitArea(_app);
        (_conversationBox, _peopleBox) = (Widgets.Column(0, _conversations.Widget).Styled("conversations"), Widgets.Column(0, _count, _people.Widget).Styled("nicks"));
        _sides = new SideArea(_app, Say, _area.Widget, (_conversationBox, _conversations.WidestRow), (_peopleBox, _people.WidestRow));
        _tabBox = Widgets.Column(0, _tabs.Widget).Styled("conversations").Styled("tabs");
        _bar = Widgets.Row(8, _status, _caption, _sound).Styled("status");
        _actions = new ChatActions(_app, this) { IdleTime = () => _idle.Now, Notified = () => _speaker.Delivery.Describe(null, Place.Here, Place.Desktop, Place.Console) };
        BuildPane();
        BuildLayout();
        BuildMenus();
        Listen();
        UsePreferences();
        FillConversations();
        ShowConversation(conversation, isQuiet: main is not null);
        ShowSplits();
    }

    /// <summary>What to start with again after ending, when a backup was restored.</summary>
    public bool StartsAgain { get; private set; }

    public Conversation? Shown => _shown;

    public ChatLine? Selected => _messages.Selected;

    public IReadOnlyList<ChatLine> Several => _messages.Several;

    public bool IsInMessages => _messages.HasFocus;

    public string Input
    {
        get => _box.Text;
        set => _box.Writing.Put(value);
    }

    /// <summary>No: that is for the desktop to decide, which has it in the menu of a window's title.</summary>
    public bool CanStayOnTop => false;

    public bool IsFullScreen
    {
        get => _window.Fullscreened;
        set
        {
            if (value)
            {
                _window.Fullscreen();
            }
            else
            {
                _window.Unfullscreen();
            }
        }
    }

    public static MainWindow Open(Gtk.Application program, string folder)
    {
        var speaker = new Speaker();
        var opened = Start.Open(folder, speaker, static async () => await Task.Yield(), "open Bouncer in the AppleCat menu, or ");
        var app = opened.App;
        speaker.Preferences = () => app.Preferences;
        speaker.Hearing = app.Hearing;
        speaker.IsInFront = () => app.IsActive;
        app.Extensions.Trash = new("the trash", Trash);
        return new MainWindow(program, Gtk.ApplicationWindow.New(program), speaker, opened, folder, null, opened.App.Current, opened.App.Settings.Window);
    }

    /// <summary>Puts a file in the trash of the desktop. Some drives have none, and then the file stays.</summary>
    internal static bool Trash(string file)
    {
        try
        {
            return Gio.FileHelper.NewForPath(file).Trash(null) && !File.Exists(file);
        }
        catch (GLib.GException e)
        {
            ErrorLog.Write(e);
            return false;
        }
    }

    /// <summary>Something in a menu or a list of choices that came up has the keyboard.</summary>
    public static bool IsInPopover(Gtk.Widget widget)
    {
        for (var at = widget; at is not null; at = at.GetParent())
        {
            if (at is Gtk.Popover or Gtk.PopoverMenuBar)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Shows the window, and connects to what is connected to at the start.</summary>
    /// <param name="networks">The ids of networks that another one was using, in whose place this goes on.</param>
    /// <param name="isQuiet">It was started with the session, and not by the user.</param>
    public Task BeginAsync(Start start, IReadOnlyList<string> networks) => RunAsync(BeginNowAsync(start, networks));

    private async Task BeginNowAsync(Start start, IReadOnlyList<string> networks)
    {
        _app.Take(start.Options);
        ShowFirst(start.IsQuiet);
        _box.View.GrabFocus();
        _ = _speaker.WatchAsync();
        _ = _tray!.WatchAsync();
        _ = CheckLinksAsync();
        _ = _outside.Player.DevicesAsync();
        ShowWaiting();
        GLib.Functions.TimeoutAddSeconds(GLib.Constants.PRIORITY_DEFAULT, 1, () =>
        {
            try
            {
                Tick();
            }
#pragma warning disable CA1031 // One that got out would end this for good, and with it everything that goes by the time.
            catch (Exception e)
#pragma warning restore CA1031
            {
                Survived(e);
            }

            return _leaving is null;
        });
        OpenAgain();
        _desktop.Changed += () => Widgets.Later(UseDesktop);
        await _desktop.WatchAsync();
        if (_opened.Problem is { } problem && _comes is null)
        {
            await TellAsync(problem);
        }

        await Start.BeginAsync(_app, networks);
        if (_comes is { } waiting)
        {
            // Everything else is for someone who is there.
            await waiting.Task;
            if (_opened.Problem is { } later)
            {
                await TellAsync(later);
            }
        }

        if (MorePages.NewsAfterUpdate(_app) is { } news)
        {
            _actions.ShowNews(news);
        }

        if (_app.History.Problem is { } trouble)
        {
            Say("The history can't be used: " + trouble);
        }

        if (!_app.Settings.IsSetUp && _app.Networks.All(n => n.Config.Nick.Length == 0))
        {
            // Before anything is connected to, because that needs the nick.
            await SetUpAsync();
        }

        if (start.Link is { } link)
        {
            await OpenLinkAsync(link);
        }
        else if (start.Options.HasWishes)
        {
            await _app.FollowAsync(start.Options);
        }
        else if (_app.Current is null)
        {
            await _actions.ShowNetworksAsync();
        }
    }

    /// <summary>AppleCat was started again while it was running.</summary>
    public void Called(string text, string? token)
    {
        if (_leaving is null)
        {
            ComeForward(token);
            if (text.Length > 0)
            {
                _ = RunAsync(OpenLinkAsync(text));
            }
        }
    }

    /// <summary>The user chose Do not disturb in the menu that the desktop has for AppleCat, which doesn't show whether it is on.</summary>
    public void SwitchQuiet()
    {
        if (_leaving is null)
        {
            _app.Quiet.Toggle();
            _outside.Tell(_app.Quiet.Text, "");
        }
    }

    /// <summary>Opens a link or a package that came from outside. While a question is open, it waits for the answer.</summary>
    private async Task OpenLinkAsync(string text)
    {
        if (!IsAsking)
        {
            await OpenNowAsync(text);
        }
        else if (!_toOpen.Contains(text) && _toOpen.Count < 20)
        {
            _toOpen.Enqueue(text);
        }
    }

    private async Task OpenWaitingAsync()
    {
        while (!IsAsking && _toOpen.TryDequeue(out var text))
        {
            await OpenNowAsync(text);
        }
    }

    private Task OpenNowAsync(string text) =>
        StartOptions.FromText(text) is { } wishes ? _app.FollowAsync(wishes, isRunning: true) : _actions.OpenLinkAsync(text);

    public bool IsLeaving => _leaving is not null;

    public IReadOnlyList<string> Networks => Start.NetworksOf(_app);

    /// <summary>Another one takes our place. The main window stays until everything is saved, and says why it goes.</summary>
    public void GoOnIn(AppKind program) => _ = AskToLeaveAsync(next: program);

    private void SayGoodbye(AppKind program)
    {
        _why = program switch
        {
            AppKind.None => "AppleCat was asked to close",
            AppKind.Desktop => "Going on in another window",
            AppKind.Terminal => "Going on in the terminal version",
            _ => "Going on in another AppleCat",
        };
        ShowCaption(_why, seconds: 60);
        Say(_why);
    }

    /// <summary>The user locked the computer, or came back to it.</summary>
    public void ScreenLocked(bool isLocked) => _app.ComputerLocked(isLocked);

    public void Dispose()
    {
        _panes.ForEach(p => p.Dispose());
        _watch.Dispose();
        _outside.Dispose();
        _tray?.Dispose();
        _icon?.Dispose();
        Widgets.Used -= _idle.Used;
        _idle.Dispose();
        _speaker.Dispose();
        _desktop.Dispose();
    }

    // ---- Layout.

    /// <summary>The window that a question belongs to: the one in front.</summary>
    private static Gtk.Window FrontOf(Gtk.Window main) => Activity.Front ?? main;

    private void BuildLayout()
    {
        _window.SetDefaultSize((int)Math.Max(400, _place.Width), (int)Math.Max(300, _place.Height));
        if (_place.IsMaximized)
        {
            _window.Maximize();
        }

        if (_place.IsFullScreen && _main is not null)
        {
            _window.Fullscreen();
        }

        _status.Hexpand = true;
        _status.Ellipsize = Pango.EllipsizeMode.End;
        (_caption.Ellipsize, _caption.MaxWidthChars) = (Pango.EllipsizeMode.End, 80);
        (_sound.Ellipsize, _sound.MaxWidthChars) = (Pango.EllipsizeMode.End, 40);
        _count.Ellipsize = Pango.EllipsizeMode.End;
        _area.Show(_panes, _active);
        _tabBox.Visible = false;
        _whole.Append(_tabBox);
        _whole.Append(_sides.Widget);
        _whole.Append(_bar);
        _window.SetChild(_whole);
        Activity.Watch(_window);
    }

    /// <summary>Puts the parts of a pane under each other, while it is the one that is being made.</summary>
    private void BuildPane()
    {
        var pane = _pane;
        pane.Look = NewLook();
        pane.Surround(_actions, text => _app.Announcer.Answer(text));
        void Use(Action run)
        {
            // A screen reader can press a button without going to it.
            Enter(pane);
            run();
        }

        pane.FormatBar = new FormatBar(_box, _actions, Use);
        pane.ToUnread = Widgets.Button("Jump to first unread", () => Use(_actions.GoToFirstUnread)).Shrinking();
        pane.ToLatest = Widgets.Button("Jump to latest", () => Use(GoToLatest)).Shrinking();
        (_toUnread.Visible, _toLatest.Visible) = (false, false);
        pane.Nick.OnClicked += (_, _) => Use(() => Menus.Show(pane.BoxRow, 4, 0, _actions.OwnNickMenu()));
        _replyBar.Append(_replyText);
        _replyBar.Append(Widgets.Button("Cancel reply", () => Use(_actions.CancelReply)).Shrinking());

        // Below the messages, in a line that is always there, so that these don't jump themselves. The
        // buttons for formatting come after the box, so that they aren't between it and the messages.
        foreach (var part in new Gtk.Widget[] { _topicPart, pane.Around.Widget, Widgets.Row(8, _typing, _toUnread, _toLatest), _replyBar, _preview, pane.BoxRow, _formatBar.Widget })
        {
            pane.Widget.Append(part);
        }

        ListenToPane();
    }

    private void BuildMenus()
    {
        var (menu, update) = Menus.Bar(_actions, _window, RunFromMenu);
        var bar = Gtk.PopoverMenuBar.NewFromModel(menu);
        if (_menuBar is not null)
        {
            _whole.Remove(_menuBar);
        }

        _whole.Prepend(bar);
        (_menuBar, _updateMenus) = (bar, update);
    }

    private MessageLook NewLook()
    {
        var pane = _pane;
        var shown = Theme.Shown(_app.Preferences);
        return new(shown, Theme.ColorsOf(shown), line => pane.Shown is null ? null : ChatApp.HomeOf(pane.Shown, line), (target, line) =>
        {
            var home = pane.Shown is { } shown ? ChatApp.HomeOf(shown, line) : null;
            Widgets.Later(() => _ = RunAsync(_actions.OpenTargetAsync(target, line, home)));
            return true;
        }, picture => Widgets.Later(() => _actions.Enlarge(picture)), () => pane.Shown?.Found)
        { Width = () => pane.Messages.Rows.View.GetWidth() };
    }

    private void UsePreferences()
    {
        var p = _app.Preferences;
        _app.IsSystemDark = _theme.IsSystemDark;
        _theme.Use(p);
        _speaker.Use(p);
        Moving.All.Choice = p.Animations;
        EmojiFont.Use(p.ColorsEmoji);
        _window.Opacity = Theme.OpacityOf(Theme.Shown(p), _window.GetDisplay());
        InEach(UsePanePreferences);
        _area.Lay();
        _people.Refresh();
        _conversations.Refresh();
        FillConversations();
        PlaceTabs();
        if (_main is null)
        {
            _ = RunAsync(UseSpellingAsync());
        }

        ShowPeople();
        ShowState();
        ShowBar();
        _updateMenus();
    }

    private void UsePanePreferences()
    {
        var p = _app.Preferences;
        _pane.Look = NewLook();
        _pane.Around.UsePreferences(p);
        _messages.Rows.View.ShowSeparators = p.HasDividers;

        // Once GTK has the fonts of these settings.
        var pane = _pane;
        Widgets.Later(() =>
        {
            pane.FitTopic(p);
            pane.Box.UseLines(p.BoxLinesAtLeast, p.BoxLines);
        });
        foreach (var person in _shown?.People ?? [])
        {
            person.Reword();
        }

        _messages.Rows.Refresh();
        _formatBar.Widget.Visible = p.ShowsFormatBar;
        _formatBar.Update();
        ShowPreview();
        ShowTopic();
    }

    /// <summary>Someone who has just turned it on, or chosen a language, is told when there is no dictionary.</summary>
    private async Task UseSpellingAsync()
    {
        if (await _speller.UseAsync(_app.Preferences) && _speller.Problem is { } problem)
        {
            Say(problem);
        }
    }

    /// <summary>The tabs above all of the window, or below it.</summary>
    private void PlaceTabs()
    {
        var place = _main is null ? _app.Preferences.ConversationTabs : TabPlace.None;
        if (place == TabPlace.None)
        {
            Hide(_tabBox);
            return;
        }

        _whole.ReorderChildAfter(_tabBox, place == TabPlace.Bottom ? _sides.Widget : _menuBar);
        _tabBox.Visible = true;
        _tabs.Refresh();
        SelectShown();
    }

    /// <summary>
    /// What is written with formatting is shown as it will look. It never has the keyboard and says
    /// nothing, since all of it is in the message box.
    /// </summary>
    private void ShowPreview()
    {
        var pieces = _app.Preferences.ShowsFormatPreview ? _look.Written.Preview(_box.Text) : [];
        if (pieces.Count > 0)
        {
            _preview.SetMarkup(Markup.Of(pieces));
        }

        _preview.Visible = pieces.Count > 0;
    }

    // ---- What happens.

    /// <summary>What happens in the whole program, which is for the main window to pass on.</summary>
    private void ListenToAll()
    {
        _app.Client = _actions;
        _app.Written = () => Front._box.Text;
        _app.MayOpen = () => !IsAsking && Front._box.Text.Trim().Length == 0;
        _app.IsBeingReadAbove = c => All.Any(w => w._panes.Exists(p => p.Messages.IsReadingAbove(c)));
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatApp.Current))
            {
                FollowCurrent();
            }
        };
        _app.Splits.Changed += ShowSplits;
        _window.GetDisplay().OnNotify += (_, e) =>
        {
            if (e.Pspec.GetName() == "composited")
            {
                // The desktop can put windows together from now on, or no longer.
                All.ToList().ForEach(w => w._window.Opacity = Theme.OpacityOf(_app.Preferences, w._window.GetDisplay()));
            }
        };
        _app.Extensions.StatusChanged += () =>
        {
            foreach (var window in All)
            {
                window.ShowState();
            }
        };

        // What is said in a dialog answers no command, so it isn't a line in the messages.
        Asking += isAsking =>
        {
            WindowDialogs.Changed(_app, isAsking);
            if (!isAsking && _toOpen.Count > 0)
            {
                Widgets.Later(() => _ = RunAsync(OpenWaitingAsync()));
            }
        };
        _app.Announcer.Answered += text => Widgets.Later(() => Front.ShowAnswer(text));
        _app.WhoisArrived += (network, whois) => ShowText(whois.User.Nick, string.Join('\n', network.DescribeWhois(whois)));
        _app.WindowAsked += OnWindowAsked;
        _app.LineAsked += (_, line) => GoToLine(line);
        _app.CertificateAsked += question =>
        {
            _certificates.Enqueue(question);
            Widgets.Later(() => _ = AskAboutCertificatesAsync());
        };
        _app.Uploads.Finished += OnUploaded;
        _outside.Alerted += _ =>
        {
            if (_app.Preferences.FlashesTaskbar && !_app.IsActive)
            {
                Want(true);
                ShowWaiting();
            }
        };
        _app.Alerted += alert =>
        {
            // One frame that goes away again. Nothing blinks, which some people can't have.
            if (_app.Preferences.FlashesWindow && alert.Kind is AlertKind.Mention or AlertKind.PrivateMessage)
            {
                foreach (var window in All)
                {
                    window._window.AddCssClass("mentioned");
                    window._frameAt = Environment.TickCount64;
                }
            }
        };
        _app.Sounded += sound =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowSound("♪ " + Sounds.Of(sound).Name);
            }
        };
        _app.SoundTried += (sound, _) =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowSound("♪ " + Sounds.Of(sound).Name);
            }
        };
        _app.FileSounded += (_, about) =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowSound("♪ " + Wording.Shorten(about, 100));
            }
        };
        Copied += () => _app.OwnSound(SoundEvent.Copied);
        _app.Avatars.Came += OnPictureCame;
        _app.ColorsChanged += OnPictureCame;
        _app.Networks.CollectionChanged += OnNetworksChanged;
        _app.Windows.CollectionChanged += OnConversationsChanged;
        _app.Layouts.Starting += OnLayoutStarting;
        _app.Layouts.Used += FillSoon;
        WatchNetworks();
        Activity.Changed += () =>
        {
            _app.IsActive = Activity.IsAny;
            ShowWaiting();
            if (_app.IsActive)
            {
                _ = AskAboutCertificatesAsync();
            }
        };
    }

    private void Listen()
    {
        if (_main is null)
        {
            ListenToAll();
        }

        _app.PreferencesChanged += UsePreferences;
        _actions.Changed += OnActionsChanged;
        _conversations.Chosen += c => Go(c, focusesBox: true);
        var listFocus = Gtk.EventControllerFocus.New();

        // What was read while the user was in the list can go now.
        listFocus.OnLeave += (_, _) =>
        {
            if (_app.Preferences.TreeFilter == TreeFilter.Unread)
            {
                FillSoon();
            }
        };
        _conversationBox.Watch(listFocus);
        _conversations.MiddleClicked += c => Widgets.Later(() => _actions.MiddleClick(c));
        _tabs.Chosen += c => Go(c, focusesBox: true);
        _tabs.MiddleClicked += c => Widgets.Later(() => _actions.MiddleClick(c));
        _tabs.MenuWanted += (x, y) => Menus.Show(_tabBox, x, y, _actions.ConversationMenu(_tabs.Selected));
        _conversations.OpenAsked += OpenBranch;
        _conversations.LetDrag((dragged, over, isAfter) => PlaceAt(dragged, over, isAfter) is var (beside, isBelow) ? (_tree.RowOf(beside), isBelow) : null, Drop);
        _tabs.LetDrag(PlaceAt, Drop);
        foreach (var list in new[] { _conversations.View, _tabs.View })
        {
            // Moving through them only looks. Whoever leaves finds the open one there the next time.
            var focus = Gtk.EventControllerFocus.New();
            focus.OnLeave += (_, _) => Widgets.Later(SelectShown);
            list.Watch(focus);
        }

        _people.Chosen += p => _actions.ChooseNick(p.Nick);
        _conversations.MenuWanted += (x, y) => Menus.Show(_conversationBox, x, y, _actions.ConversationMenu(_conversations.Selected, _tree, OpenBranch));
        _people.MenuWanted += (x, y) => Menus.Show(_peopleBox, x, y, _actions.PeopleMenu(_shown, [.. _people.AllSelected.Select(p => p.Nick)]));

        var keys = Gtk.EventControllerKey.New();
        keys.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        keys.OnKeyPressed += (_, e) => OnKey(e.Keyval, e.Keycode, e.State);
        keys.OnKeyReleased += (_, _) => _down = null;
        _window.Watch(keys);
        var wheel = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical | Gtk.EventControllerScrollFlags.Discrete);
        wheel.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        wheel.OnScroll += (_, e) => e.Dy != 0 && wheel.GetCurrentEventState().HasFlag(Gdk.ModifierType.ControlMask) && _actions.Zoom(e.Dy < 0);
        _window.Watch(wheel);
        var mouse = Gtk.EventControllerMotion.New();
        mouse.OnMotion += (_, _) => _idle.Used();
        _window.Watch(mouse);
        var click = Gtk.GestureClick.New();
        click.SetButton(0);
        click.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        click.OnPressed += (_, _) =>
        {
            _isByMouse = true;
            if (click.GetCurrentButton() == BackButton && _main is null)
            {
                Go(_app.GoingBack());
            }
        };
        _window.Watch(click);
        _window.OnNew("focus-widget", () =>
        {
            if (_window.GetFocus() is { } focus && !IsInPopover(focus))
            {
                _beforeMenus = focus;
            }
        });
        _window.OnCloseRequest += (_, _) =>
        {
            if (_main is not null)
            {
                CloseOwn();
            }
            else if (_app.Preferences.KeepsRunning)
            {
                Widgets.Later(CloseMain);
            }
            else
            {
                _ = RunAsync(ExitAsync());
            }

            return true;
        };
        _window.OnNew("is-active", () =>
        {
            if (_window.GetIsActive())
            {
                OnFront();
            }
            else
            {
                _actions.ForgetKeys();
            }
        });

        // What is dropped on the message box itself comes here too.
        _window.Watch(Files.WhenDropped(files => _ = RunAsync(_actions.OfferAsync(files)), EnterAt));
    }

    /// <summary>What a pane tells of, while it is the one that is being made.</summary>
    private void ListenToPane()
    {
        var pane = _pane;
        _box.Moved += () => In(pane, ShowPreview);
        _messages.PlaceChanged += () => In(pane, ShowJumps);
        _messages.Chosen += line =>
        {
            Enter(pane);
            _actions.ChooseMessage(line);
        };
        _messages.OlderWanted += isAsked => _ = RunAsync(LoadOlderAsync(pane, isAsked));
        _box.Edited += _answer.Typed;
        _box.Writing.Sending += _answer.Typed;
        _box.Writing.Sending += _messages.Answering;
        _box.Writing.Sent += _messages.Answered;
        _messages.Rows.MenuWanted += (x, y) => Menus.Show(pane.Around.Widget, x, y, _actions.MessageMenu(pane.Messages.Rows.Selected));
        WatchPane();
    }

    /// <summary>How long an answer stays at the bottom of a window, in milliseconds.</summary>
    internal sealed class AnswerCaption
    {
        private long _until;
        private bool _mayExpire;

        public void Show(long now, int? seconds = null)
        {
            _until = now + (seconds ?? 10) * 1000L;
            _mayExpire = seconds is not null;
        }

        public void Typed() => _mayExpire = true;

        public void Hide() => _until = 0;

        public bool MayHide(long now) => _mayExpire && _until > 0 && now >= _until;
    }

    /// <summary>Shows something at the bottom of the window for a while.</summary>
    private void ShowCaption(string text, int? seconds = null)
    {
        _caption.SetText(text.ReplaceLineEndings(" "));
        _caption.TooltipText = text;
        _answer.Show(Environment.TickCount64, seconds);
        ShowBar();
    }

    /// <summary>Shows what was played, beside an answer that is still to be read.</summary>
    private void ShowSound(string text)
    {
        _sound.SetText(text.ReplaceLineEndings(" "));
        _soundUntil = Environment.TickCount64 + 5000;
        ShowBar();
    }

    /// <summary>Answers have a place even when the status bar is off.</summary>
    private void ShowAnswer(string text) => ShowCaption(text);

    private void ShowBar()
    {
        _status.Visible = _app.Preferences.ShowsStatusBar;
        _caption.Visible = _caption.GetText().Length > 0;
        _sound.Visible = _sound.GetText().Length > 0;
        _bar.Visible = _status.Visible || _caption.Visible || _sound.Visible;
    }

    /// <summary>The buttons below the messages are only there while they lead somewhere.</summary>
    private void ShowJumps()
    {
        _toUnread.Label = _messages.UnreadText;
        foreach (var (button, isWanted) in new[] { (_toUnread, _messages.IsUnreadAway), (_toLatest, _messages.IsFarBack) })
        {
            if (!isWanted && button.HasFocusWithin())
            {
                // The keyboard would be nowhere.
                _messages.Focus();
            }

            button.Visible = isWanted;
        }
    }

    /// <summary>To the newest message: to read it with the keyboard, or on to writing with the mouse.</summary>
    private void GoToLatest()
    {
        if (_isByMouse)
        {
            FocusBox();
            _messages.GoToEnd();
        }
        else
        {
            _messages.Move(1_000_000);
            _messages.Focus();
        }
    }

    private void Tick()
    {
        if (_leaving is not null)
        {
            return;
        }

        Activity.Look();
        _app.Tick();
        _watch.Tick();
        _ = _idle.TickAsync();
        _ = _tray?.WatchAsync();
        _ = _desktop.WatchAsync();
        _ = _speaker.TickAsync();
        _outside.Clean();
        ShowWaiting();
        StayAwake(Awake.IsWanted(_app));
        foreach (var window in All)
        {
            window.TickHere();
        }
    }

    /// <summary>Asks the desktop not to let the computer go to sleep by itself, or no longer.</summary>
    private void StayAwake(bool isWanted)
    {
        if (isWanted && _awake == 0)
        {
            _awake = _program.Inhibit(_window, Gtk.ApplicationInhibitFlags.Suspend, "Connected to a network");
        }
        else if (!isWanted && _awake != 0)
        {
            _program.Uninhibit(_awake);
            _awake = 0;
        }
    }

    private void TickHere()
    {
        if (_frameAt > 0 && Environment.TickCount64 - _frameAt > 1000)
        {
            _window.RemoveCssClass("mentioned");
            _frameAt = 0;
        }

        _panes.ForEach(p => p.Box.Writing.Tick());
        _updateMenus();
        if (_tree.IsOld())
        {
            _conversations.Refresh();
        }

        _panes.ForEach(p => p.Messages.CheckPlace());
        if (Front == this)
        {
            Measure();
        }

        if (_answer.MayHide(Environment.TickCount64))
        {
            _caption.SetText("");
            _caption.TooltipText = null;
            _answer.Hide();
            ShowBar();
        }

        if (_soundUntil > 0 && Environment.TickCount64 > _soundUntil)
        {
            _sound.SetText("");
            _soundUntil = 0;
            ShowBar();
        }
    }

    /// <summary>Says how many letters fit across the messages, for what is shown in columns.</summary>
    private void Measure()
    {
        using var ten = _messages.Rows.View.CreatePangoLayout("0123456789");
        ten.GetPixelSize(out var width, out _);
        if (width > 0 && _messages.Rows.View.GetWidth() is > 0 and var all)
        {
            _app.ListWidth = Math.Max(20, (all * 10 / width) - _app.Wording.Time(DateTimeOffset.Now).Length - 4);
        }
    }

    private void OnNetworksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        WatchNetworks();
        FillSoon();
    }

    private void OnConversationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _listed!.Look();
        FillSoon();
    }

    private ListWatch? _listed;

    private void WatchNetworks()
    {
        foreach (var gone in _networks.Except(_app.Networks).ToList())
        {
            _networks.Remove(gone);
            gone.PropertyChanged -= OnNetworkChanged;
            gone.Conversations.CollectionChanged -= OnConversationsChanged;
        }

        foreach (var added in _app.Networks.Where(_networks.Add))
        {
            added.PropertyChanged += OnNetworkChanged;
            added.Conversations.CollectionChanged += OnConversationsChanged;
        }

        _listed ??= new ListWatch(_app, FillSoon);
        _listed.Look();
    }

    private void OnNetworkChanged(object? sender, PropertyChangedEventArgs e)
    {
        FillSoon();
        foreach (var window in All)
        {
            window.ShowState();
        }
    }

    /// <summary>Once for however many conversations came or went.</summary>
    private void FillSoon()
    {
        if (!_isFillWaiting)
        {
            _isFillWaiting = true;
            Widgets.Later(() =>
            {
                _isFillWaiting = false;
                FillConversations();
                _conversations.Refresh();
                _tabs.Refresh();
                SettleWindows();
            });
        }
    }

    private void OnActionsChanged()
    {
        BuildMenus();
        _panes.ForEach(p => p.FormatBar.ShowKeys(_actions));
        PlaceTabs();
    }

    /// <summary>The desktop asks for other colors or more contrast.</summary>
    private void UseDesktop()
    {
        _theme.SystemIsDark = _desktop.IsDark;
        _theme.SystemHighContrast = _desktop.HasHighContrast;
        Accents.System = _desktop.Accent;
        foreach (var window in All)
        {
            window.UsePreferences();
        }
    }

    /// <summary>A picture or a color of someone or of a network is another now. Many can come at once.</summary>
    private void OnPictureCame(ChatNetwork network)
    {
        if (!_arePicturesNew)
        {
            _arePicturesNew = true;
            Widgets.Later(() =>
            {
                _arePicturesNew = false;
                foreach (var window in All)
                {
                    window._conversations.Refresh();
                    window._tabs.Refresh();
                    window._people.Refresh();
                    window._panes.ForEach(p => p.Messages.Rows.Refresh());
                }
            });
        }
    }

    /// <summary>
    /// Selects the open conversation in the lists that the keyboard isn't in. Whoever moves through one
    /// keeps their place in it, also while they are in its menu.
    /// </summary>
    private void SelectShown()
    {
        if (_window.GetFocus() is { } focus && IsInPopover(focus))
        {
            return;
        }

        if (!_tabs.HasFocus && _tabBox.Visible)
        {
            _tabs.Select(_shown?.Buffer);
        }

        if (!_conversations.HasFocus && _shown is not null)
        {
            _conversations.Select(_tree.RowOf(_shown.Buffer));
        }
    }

    private void FillConversations()
    {
        // Nothing goes from under the user while they are in the list, or in a menu that they opened there.
        var isIn = _conversations.HasFocus || (_window.GetFocus() is { } focus && IsInPopover(focus));
        _conversations.Fill(_tree.Rows(_app.Conversations, isIn ? _conversations.Items : null));
        if (_main is null)
        {
            _tabs.Fill([.. _app.Conversations]);
        }

        SelectShown();
    }

    /// <summary>Shows the conversations of a network in the list, or puts them away.</summary>
    private void OpenBranch(Conversation network, bool isOpen)
    {
        if (!isOpen && _conversations.Selected is { } selected && selected.Network == network.Network)
        {
            // The one that was selected goes, and its network stands for it.
            _conversations.Select(network, _conversations.HasFocus);
        }

        _tree.Open(network.Network, isOpen);
        FillConversations();
        _conversations.Refresh();
    }

    // ---- What is shown.

    private void ShowConversation(Conversation? next, bool isQuiet = false)
    {
        if (_shown is { } old)
        {
            old.PropertyChanged -= OnConversationChanged;
            old.People.CollectionChanged -= OnPeopleChanged;
        }

        _shown = next;
        _shownNetwork = next?.Network;
        if (_main is null && _pane == _active)
        {
            _app.Splits.Put(next);
        }

        if (next is not null)
        {
            next.PropertyChanged += OnConversationChanged;
            next.People.CollectionChanged += OnPeopleChanged;
        }

        _box.Writing.Show(next);
        if (_messages.Shown != next?.Buffer)
        {
            _messages.Show(next?.Buffer);
            _pane.Around.Show(next?.Buffer);
        }

        ShowTopic();
        ShowTyping();
        ShowReply();
        if (_pane == _active)
        {
            ShowOpen(isQuiet);
        }
    }

    private void OnConversationChanged(object? sender, PropertyChangedEventArgs e) => _panes.FindAll(p => p.Shown == sender).ForEach(p => In(p, () => OnShownChanged(e)));

    private void OnShownChanged(PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Conversation.Topic):
                ShowTopic();
                break;
            case nameof(Conversation.TypingText):
                ShowTyping();
                break;
            case nameof(Conversation.TalkName):
                // What it is in can have another name with it.
                _pane.NameBox();
                _messages.ShowName();
                NamePanes();
                ShowState();
                break;
            case nameof(Conversation.ReplyingTo):
                ShowReply();
                break;
            case nameof(Conversation.Network) or nameof(Conversation.Name) or nameof(Conversation.IsIn):
                _shownNetwork = _shown!.Network;
                if (_main is not null)
                {
                    _app.Rename(_place, _shown.Buffer);
                }

                _messages.ShowName();
                NamePanes();
                ShowState();
                break;
        }
    }

    private void OnPeopleChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender != _active.Shown?.People)
        {
            // The nick list has those of the open conversation only.
            return;
        }

        if (!_isCounting)
        {
            // Many come and go at once in a netsplit.
            _isCounting = true;
            Widgets.Later(() =>
            {
                _isCounting = false;
                CountPeople();
            });
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                _people.Replace(e.NewStartingIndex, 0, [.. e.NewItems!.Cast<Person>()]);
                break;
            case NotifyCollectionChangedAction.Remove:
                _people.Replace(e.OldStartingIndex, e.OldItems!.Count, []);
                break;
            default:
                _people.Fill([.. _active.Shown!.People]);
                break;
        }
    }

    /// <summary>The lists that the user wants here. How wide they are, and whether there is room, is for what they are in.</summary>
    private void ShowPeople()
    {
        var wants = (Tree: _main is null && _app.Preferences.ShowsConversations, People: _app.Preferences.ShowsPeople && _active.Shown?.Kind == ConversationKind.Channel);
        if ((!wants.Tree && _conversationBox.HasFocusWithin()) || (!wants.People && _peopleBox.HasFocusWithin()))
        {
            // Before it goes away, or the keyboard would be nowhere.
            FocusBox();
        }

        CountPeople();
        _sides.Wants = wants;
        _sides.Lay();
    }

    private void CountPeople()
    {
        _count.Visible = _app.Preferences.CountsPeople;
        _count.SetText(_active.Shown?.PeopleCount ?? "");
    }

    /// <summary>Hides a part. The keyboard in one that goes away moves to the message box, or it would be nowhere.</summary>
    private void Hide(Gtk.Widget part)
    {
        var hadFocus = part.HasFocusWithin();
        part.Visible = false;
        if (hadFocus)
        {
            _box.View.GrabFocus();
        }
    }

    private void ShowTopic()
    {
        var topic = FormattedText.Strip(_shown?.Topic ?? "");
        PutTopic(_topic.GetBuffer(), topic);
        if (_app.Preferences.ShowsTopic && topic.Length > 0)
        {
            _topicPart.Visible = true;
        }
        else
        {
            Hide(_topicPart);
        }
    }

    internal static void PutTopic(Gtk.TextBuffer buffer, string topic)
    {
        buffer.GetBounds(out var first, out var last);
        if (buffer.GetText(first, last, true) == topic)
        {
            return;
        }

        buffer.SetText(topic, -1);
        buffer.GetStartIter(out var start);
        buffer.PlaceCursor(start);
    }

    // Its line stays when it is empty, so that the messages don't jump.
    private void ShowTyping() => Widgets.SetLine(_typing, _shown?.TypingText ?? "");

    private void ShowReply()
    {
        var line = _shown?.ReplyingTo;
        _replyText.SetText(line is null ? "" : $"Replying to {line.Sender}: {Wording.Shorten(line.ShownPlainText)}");
        _pane.NameBox();
        if (line is null)
        {
            Hide(_replyBar);
        }
        else
        {
            _replyBar.Visible = true;
        }
    }

    private void ShowState()
    {
        _window.Title = MorePages.TitleOf(_active.Shown);
        _panes.ForEach(p => p.ShowNick());
        var status = MorePages.StatusOf(_app, _active.Shown);
        _status.SetText(status);

        // What plugins and scripts put there can be too long for it.
        _status.TooltipText = _app.Extensions.StatusTexts.Count > 0 ? status : null;
    }
}
