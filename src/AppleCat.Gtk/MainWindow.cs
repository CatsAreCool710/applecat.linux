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
    private readonly Gtk.TextView _topic = Gtk.TextView.New().Named("Topic");
    private readonly Gtk.ScrolledWindow _topicPart;
    private readonly MessageList _messages;
    private readonly MessagePane _pane;
    private readonly Gtk.Box _messageBox;
    private readonly Gtk.Label _typing = Widgets.Text("", wraps: false).Lasting().Styled("dim").Margin(8, 2);
    private readonly Gtk.Label _replyText = Widgets.Text("", wraps: false);
    private readonly Gtk.Box _replyBar;
    private readonly WriteBox _box;
    private readonly Speller _speller;
    private readonly SpellingMarks _marks;
    private readonly FormatBar _formatBar;

    /// <summary>How what is in the message box will look.</summary>
    private readonly Gtk.Label _preview = Widgets.Text("").Styled("messages").Styled("sample").Margin(4, 2);
    private readonly RowsView<Person> _people;
    private readonly Gtk.Box _peopleBox;
    private readonly Gtk.Paned _outer = Gtk.Paned.New(Gtk.Orientation.Horizontal);
    private readonly Gtk.Paned _inner = Gtk.Paned.New(Gtk.Orientation.Horizontal);
    private readonly Gtk.Button _toUnread;
    private readonly Gtk.Button _toLatest;
    private readonly Gtk.Label _status = Widgets.Text("", wraps: false);
    private readonly Gtk.Label _caption = Widgets.Text("", wraps: false);
    private readonly Gtk.Box _bar;
    private readonly HashSet<ChatNetwork> _networks = [];

    private Gtk.PopoverMenuBar? _menuBar;
    private Gtk.Widget? _beforeMenus;
    private Action _updateMenus = static () => { };
    private MessageLook _look;
    private Conversation? _shown;
    private ChatNetwork? _shownNetwork;
    private string? _arriving;
    private long _captionUntil;
    private long _frameAt;
    private KeyChord? _down;
    private bool _isByMouse;
    private bool _isLoadingOlder;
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
        _outside = main?._outside ?? new Outside(_app, where =>
        {
            Present(Front._window, _outside!.TakeToken());
            Go(where, focusesBox: true);
        })
        {
            KeepsSpoken = true,
        };
        _watch = main?._watch ?? new ConnectionWatch(_app);
        _idle = main?._idle ?? new IdleTime(usesX: Widgets.IsX(_window.GetDisplay()));
        if (main is null)
        {
            (_tray, _icon) = (MakeTray(), new LauncherIcon());
            speaker.Window = window;
            speaker.Preferences = () => _app.Preferences;

            // Typing in a dialog is using AppleCat too.
            Widgets.Used += _idle.Used;
        }

        _look = NewLook();
        _conversations = new RowsView<Conversation>("Conversations", _tree.Spoken, () => new ConversationRow(_tree, c => OpenBranch(c, _tree.PlaceOf(c).IsOpen == false)), opensOnClick: true) { PlaceOf = _tree.PlaceOf, NameOf = MorePages.NameOf };
        _tabs = new RowsView<Conversation>("Conversation tabs", c => c.Spoken, () => new ConversationRow(() => _shown), opensOnClick: true, isAcross: true) { NameOf = MorePages.NameOf };
        _messages = new MessageList(() => _look);
        _pane = new MessagePane(_messages, () => _actions!, () => _look, text => _app.Announcer.Answer(text));
        _people = new RowsView<Person>("Nick list", p => p.Spoken, () => new PersonRow(() => _shown), takesSeveral: true) { NameOf = p => p.Nick };
        _speller = main?._speller ?? new Speller();
        _marks = new SpellingMarks(_app, _speller, () => _shown, text => _ = RunAsync(TellAsync(text)));
        _box = new WriteBox(_app, this, RunAsync, Paste, step => _messages.Page(step, _app.Preferences.ScrollsHalfPages), _marks);
        (_conversationBox, _messageBox, _peopleBox) = (Widgets.Column(0, _conversations.Widget).Styled("conversations"), _pane.Widget, Widgets.Column(0, _people.Widget).Styled("nicks"));
        _tabBox = Widgets.Column(0, _tabs.Widget).Styled("conversations").Styled("tabs");
        (_topic.Editable, _topic.WrapMode, _topic.AcceptsTab) = (false, Gtk.WrapMode.WordChar, false);
        _topicPart = Widgets.Scrolled(_topic.Styled("topic"));
        (_topicPart.PropagateNaturalHeight, _topicPart.MaxContentHeight) = (true, 72);
        _replyBar = Widgets.Row(8, _replyText, Widgets.Button("Cancel reply", () => _actions!.CancelReply())).Margin(8, 2);
        _toUnread = Widgets.Button("Jump to first unread", () => _actions!.GoToFirstUnread());
        _toLatest = Widgets.Button("Jump to latest", GoToLatest);
        _bar = Widgets.Row(8, _status, _caption).Styled("status");
        _actions = new ChatActions(_app, this) { IdleTime = () => _idle.Now };
        _formatBar = new FormatBar(_box, _actions);
        BuildLayout();
        BuildMenus();
        Listen();
        UsePreferences();
        FillConversations();
        ShowConversation(conversation, isQuiet: main is not null);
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
        var opened = Start.Open(folder, speaker, static async () => await Task.Yield());
        return new MainWindow(program, Gtk.ApplicationWindow.New(program), speaker, opened, folder, null, opened.App.Current, opened.App.Settings.Window);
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
    public Task BeginAsync(string? link, IReadOnlyList<string> networks, bool isQuiet) => RunAsync(BeginNowAsync(link, networks, isQuiet));

    private async Task BeginNowAsync(string? link, IReadOnlyList<string> networks, bool isQuiet)
    {
        ShowFirst(isQuiet);
        _box.View.GrabFocus();
        _ = _speaker.WatchAsync();
        _ = _tray!.WatchAsync();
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
            ShowPages(MarkdownPages.Of("What's new", news, _actions.OpenFromPage));
        }

        if (_app.History.Problem is { } trouble)
        {
            Say("The history can't be used: " + trouble);
        }

        if (link is not null)
        {
            await OpenLinkAsync(link);
        }
        else if (!_app.Settings.IsSetUp && _app.Networks.All(n => n.Config.Nick.Length == 0))
        {
            await SetUpAsync();
            if (_app.Current is null)
            {
                await _actions.ShowNetworksAsync();
            }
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

    /// <summary>Opens a link or a package that came from outside. While a question is open, it waits for the answer.</summary>
    private async Task OpenLinkAsync(string text)
    {
        if (!IsAsking)
        {
            await _actions.OpenLinkAsync(text);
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
            await _actions.OpenLinkAsync(text);
        }
    }

    public bool IsLeaving => _leaving is not null;

    public IReadOnlyList<string> Networks => Start.NetworksOf(_app);

    /// <summary>Another one takes our place. The main window stays until everything is saved, and says why it goes.</summary>
    public void GoOnIn(AppKind program)
    {
        if (_leaving is not null)
        {
            return;
        }

        _why = program switch
        {
            AppKind.Desktop => "Going on in another window",
            AppKind.Terminal => "Going on in the terminal version",
            _ => "Going on in another AppleCat",
        };
        ShowCaption(_why, seconds: 60);
        Say(_why);
        _ = LeaveAsync();
    }

    /// <summary>The user locked the computer, or came back to it.</summary>
    public void ScreenLocked(bool isLocked) => _app.ComputerLocked(isLocked);

    public void Dispose()
    {
        _pane.Dispose();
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

        _replyText.Ellipsize = Pango.EllipsizeMode.End;
        _replyText.Hexpand = true;
        _status.Hexpand = true;
        _status.Ellipsize = Pango.EllipsizeMode.End;
        _typing.Ellipsize = Pango.EllipsizeMode.End;
        _typing.Hexpand = true;
        (_caption.Ellipsize, _caption.MaxWidthChars) = (Pango.EllipsizeMode.End, 80);
        (_toUnread.Visible, _toLatest.Visible, _conversationBox.Visible) = (false, false, _main is null && _app.Preferences.ShowsConversations);

        // It is in the message box too, where it can be read.
        _preview.AccessibleRole = Gtk.AccessibleRole.Presentation;
        _preview.Visible = false;

        // Below the messages, in a line that is always there, so that these don't jump themselves. The
        // buttons for formatting come after the box, so that they aren't between it and the messages.
        var middle = Widgets.Column(0, _topicPart, _messageBox, Widgets.Row(8, _typing, _toUnread, _toLatest), _replyBar, _preview, _box.Widget, _formatBar.Widget);
        middle.Hexpand = true;
        middle.WidthRequest = 200;
        _inner.SetStartChild(middle);
        _inner.SetEndChild(_peopleBox);
        (_inner.ResizeEndChild, _inner.ShrinkEndChild, _inner.ShrinkStartChild) = (false, false, false);
        _outer.SetStartChild(_conversationBox);
        _outer.SetEndChild(_inner);
        (_outer.ResizeStartChild, _outer.ShrinkStartChild, _outer.ShrinkEndChild) = (false, false, false);
        _conversationBox.WidthRequest = 80;
        _peopleBox.WidthRequest = 60;
        _outer.Position = _app.Preferences.TreeWidth;
        _outer.Vexpand = true;
        _tabBox.Visible = false;
        _whole.Append(_tabBox);
        _whole.Append(_outer);
        _whole.Append(_bar);
        _window.SetChild(_whole);
        Activity.Watch(_window);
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

    private MessageLook NewLook() => new(_app.Preferences, WindowColors.Of(_app.Preferences, _theme.IsSystemDark), line => _shown is null ? null : ChatApp.HomeOf(_shown, line), (target, line) =>
    {
        Widgets.Later(() => _ = RunAsync(_actions.OpenTargetAsync(target, line)));
        return true;
    }, picture => Widgets.Later(() => _actions.Enlarge(picture)), () => _shown?.Found)
    { Width = () => _messages.Rows.View.GetWidth() };

    private void UsePreferences()
    {
        var p = _app.Preferences;
        _app.IsSystemDark = _theme.IsSystemDark;
        _theme.Use(p);
        _speaker.Use(p);
        _look = NewLook();
        Moving.All.Choice = p.Animations;
        EmojiFont.Use(p.ColorsEmoji);
        _pane.UsePreferences(p);
        _messages.Rows.View.ShowSeparators = p.HasDividers;
        _box.Widget.MaxContentHeight = Math.Max(160, (int)(60 * p.TextScale * p.BoxSize / 100));
        foreach (var person in _shown?.People ?? [])
        {
            person.Reword();
        }

        _messages.Rows.Refresh();
        _people.Refresh();
        _conversations.Refresh();
        if (_main is null && _conversationBox.Visible != p.ShowsConversations)
        {
            if (p.ShowsConversations)
            {
                _conversationBox.Visible = true;
            }
            else
            {
                KeepWidths();
                Hide(_conversationBox);
            }
        }

        PlaceTabs();
        if (_main is null)
        {
            _ = RunAsync(UseSpellingAsync());
        }

        _formatBar.Widget.Visible = p.ShowsFormatBar;
        _formatBar.Update();
        ShowPreview();
        ShowPeople();
        ShowTopic();
        ShowState();
        ShowBar();
        _updateMenus();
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

        _whole.ReorderChildAfter(_tabBox, place == TabPlace.Bottom ? _outer : _menuBar);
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
        _app.MayOpen = () => Front._box.Text.Trim().Length == 0;
        _app.IsBeingReadAbove = c => All.Any(w => w._messages.IsReadingAbove(c));
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatApp.Current))
            {
                FollowCurrent();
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
            _app.HasDialog = isAsking;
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
                Front.ShowCaption("♪ " + Sounds.Of(sound).Name, seconds: 5);
            }
        };
        _app.SoundTried += (sound, _) =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowCaption("♪ " + Sounds.Of(sound).Name, seconds: 5);
            }
        };
        _app.FileSounded += (_, about) =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowCaption("♪ " + Wording.Shorten(about, 100), seconds: 5);
            }
        };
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
        _messages.PlaceChanged += ShowJumps;
        _conversations.Chosen += c => Go(c, focusesBox: true);
        _conversations.MiddleClicked += c => Widgets.Later(() => _actions.MiddleClick(c));
        _tabs.Chosen += c => Go(c, focusesBox: true);
        _tabs.MiddleClicked += c => Widgets.Later(() => _actions.MiddleClick(c));
        _tabs.MenuWanted += (x, y) => Menus.Show(_tabBox, x, y, _actions.ConversationMenu(_tabs.Selected));
        _conversations.OpenAsked += OpenBranch;
        foreach (var list in new[] { _conversations.View, _tabs.View })
        {
            // Moving through them only looks. Whoever leaves finds the open one there the next time.
            var focus = Gtk.EventControllerFocus.New();
            focus.OnLeave += (_, _) => Widgets.Later(SelectShown);
            list.AddController(focus);
        }

        _box.Moved += ShowPreview;
        _people.Chosen += p => _actions.ChooseNick(p.Nick);
        _messages.Chosen += _ => _actions.ChooseMessage();
        _messages.OlderWanted += isAsked => _ = RunAsync(LoadOlderAsync(isAsked));
        _box.Writing.Sent += _messages.Answered;
        _conversations.MenuWanted += (x, y) => Menus.Show(_conversationBox, x, y, _actions.ConversationMenu(_conversations.Selected));
        _people.MenuWanted += (x, y) => Menus.Show(_peopleBox, x, y, _actions.PeopleMenu(_shown, [.. _people.AllSelected.Select(p => p.Nick)]));
        _messages.Rows.MenuWanted += (x, y) => Menus.Show(_messageBox, x, y, _actions.MessageMenu(_messages.Rows.Selected));

        var keys = Gtk.EventControllerKey.New();
        keys.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        keys.OnKeyPressed += (_, e) => OnKey(e.Keyval, e.Keycode, e.State);
        keys.OnKeyReleased += (_, _) => _down = null;
        _window.AddController(keys);
        var wheel = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical | Gtk.EventControllerScrollFlags.Discrete);
        wheel.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        wheel.OnScroll += (_, e) => e.Dy != 0 && wheel.GetCurrentEventState().HasFlag(Gdk.ModifierType.ControlMask) && _actions.Zoom(e.Dy < 0);
        _window.AddController(wheel);
        var mouse = Gtk.EventControllerMotion.New();
        mouse.OnMotion += (_, _) => _idle.Used();
        _window.AddController(mouse);
        var click = Gtk.GestureClick.New();
        click.SetButton(0);
        click.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        click.OnPressed += (_, _) =>
        {
            _isByMouse = true;
            if (click.GetCurrentButton() == BackButton && _main is null)
            {
                Go(_app.Previous);
            }
        };
        _window.AddController(click);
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
        _window.AddController(Files.WhenDropped(files => _ = RunAsync(_actions.OfferAsync(files))));
    }

    /// <summary>Shows something at the bottom of the window for a while.</summary>
    private void ShowCaption(string text, int seconds)
    {
        _caption.SetText(text.ReplaceLineEndings(" "));
        _captionUntil = Environment.TickCount64 + (seconds * 1000);
        ShowBar();
    }

    /// <summary>
    /// What a screen reader is told is seen too, or a command that can't be done would seem to do
    /// nothing. Without a status bar, only what answers a command brings it out for a moment.
    /// </summary>
    private void ShowAnswer(string text)
    {
        if (_app.Preferences.ShowsStatusBar || _box.Writing.WasCommanded)
        {
            ShowCaption(Wording.Shorten(text, 300), seconds: 10);
        }
    }

    private void ShowBar()
    {
        _status.Visible = _app.Preferences.ShowsStatusBar;
        _caption.Visible = _caption.GetText().Length > 0;
        _bar.Visible = _status.Visible || _caption.Visible;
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

        _box.Writing.Tick();
        _updateMenus();
        if (_tree.IsOld())
        {
            _conversations.Refresh();
        }

        _messages.CheckPlace();
        if (Front == this)
        {
            Measure();
        }

        if (_captionUntil > 0 && Environment.TickCount64 > _captionUntil)
        {
            _caption.SetText("");
            _captionUntil = 0;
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

    private void OnConversationsChanged(object? sender, NotifyCollectionChangedEventArgs e) => FillSoon();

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
        _formatBar.ShowKeys(_actions);
        PlaceTabs();
    }

    /// <summary>The desktop is dark or light now, or has another accent color.</summary>
    private void UseDesktop()
    {
        _theme.SystemIsDark = _desktop.IsDark;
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
                    window._messages.Rows.Refresh();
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
            _tabs.Select(_shown);
        }

        if (!_conversations.HasFocus && _shown is not null)
        {
            _conversations.Select(_tree.RowOf(_shown));
        }
    }

    private void FillConversations()
    {
        _conversations.Fill(_tree.Rows(_app.Conversations));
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
        if (next is not null)
        {
            next.PropertyChanged += OnConversationChanged;
            next.People.CollectionChanged += OnPeopleChanged;
        }

        FillConversations();
        _tabs.Refresh();
        _box.Writing.Show(next);
        _messages.Show(next);
        _pane.Show(next);
        _people.Swap(next is null ? [] : [.. next.People]);
        ShowPeople();
        ShowTopic();
        ShowTyping();
        ShowReply();
        ShowState();
        _updateMenus();
        if (next is not null && !isQuiet && Activity.IsAny)
        {
            Say(_arriving ?? next.Spoken);
        }

        _arriving = null;
    }

    private void OnConversationChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Conversation.Topic):
                ShowTopic();
                break;
            case nameof(Conversation.TypingText):
                ShowTyping();
                break;
            case nameof(Conversation.ReplyingTo):
                ShowReply();
                break;
            case nameof(Conversation.Network) or nameof(Conversation.Name) or nameof(Conversation.IsIn):
                _shownNetwork = _shown!.Network;
                if (_main is not null)
                {
                    _app.Rename(_place, _shown);
                }

                _messages.ShowName();
                ShowState();
                break;
        }
    }

    private void OnPeopleChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                _people.Replace(e.NewStartingIndex, 0, [.. e.NewItems!.Cast<Person>()]);
                break;
            case NotifyCollectionChangedAction.Remove:
                _people.Replace(e.OldStartingIndex, e.OldItems!.Count, []);
                break;
            default:
                _people.Fill([.. _shown!.People]);
                break;
        }
    }

    private void ShowPeople()
    {
        var isShown = _app.Preferences.ShowsPeople && _shown?.Kind == ConversationKind.Channel;
        if (isShown && !_peopleBox.Visible)
        {
            _peopleBox.Visible = true;
            Widgets.Later(PlacePeople);
        }
        else if (!isShown)
        {
            KeepWidths();
            Hide(_peopleBox);
        }
    }

    /// <summary>The divider is counted from the left, and the width of the nick list from the right.</summary>
    private void PlacePeople()
    {
        if (_inner.GetWidth() is > 0 and var width)
        {
            _inner.Position = Math.Max(200, width - _app.Preferences.NickListWidth);
        }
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
        var buffer = _topic.GetBuffer();
        buffer.SetText(topic, -1);
        buffer.GetStartIter(out var start);
        buffer.PlaceCursor(start);
        if (_app.Preferences.ShowsTopic && topic.Length > 0)
        {
            _topicPart.Visible = true;
        }
        else
        {
            Hide(_topicPart);
        }
    }

    // Its line stays when it is empty, so that the messages don't jump.
    private void ShowTyping() => Widgets.SetLine(_typing, _shown?.TypingText ?? "");

    private void ShowReply()
    {
        var line = _shown?.ReplyingTo;
        _replyText.SetText(line is null ? "" : $"Replying to {line.Sender}: {Wording.Shorten(line.ShownPlainText)}");
        Widgets.SetName(_box.View, line is null ? "Message" : $"Reply to {line.Sender}");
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
        _window.Title = MorePages.TitleOf(_shown);
        _status.SetText(MorePages.StatusOf(_app, _shown));
    }
}
