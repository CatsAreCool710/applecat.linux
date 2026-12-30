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
/// A conversation in a window: its topic, messages and message box, with what comes and goes around
/// them. The main window has one for each split. The window fills it, and does what is done in it.
/// </summary>
internal sealed class ChatPane : IDisposable
{
    private readonly Gtk.Label _title = Widgets.Text("", wraps: false);
    private readonly Gtk.Box _header;
    private readonly Gtk.Label _nick = Widgets.Text("", wraps: false);

    /// <param name="paste">Pastes files or a picture. False when there are none.</param>
    /// <param name="tell">Says something, and waits until it was read.</param>
    public ChatPane(ChatApp app, IDialogs dialogs, Speller speller, Func<Task, Task> run, Func<bool> paste, Action<string> tell)
    {
        Messages = new MessageList(() => Look);
        Marks = new SpellingMarks(app, speller, () => Shown, tell);
        Box = new WriteBox(app, dialogs, run, paste, step => Messages.Page(step, app.Preferences.ScrollsHalfPages), Marks);
        (Topic.Editable, Topic.WrapMode, Topic.AcceptsTab) = (false, Gtk.WrapMode.WordChar, false);
        TopicPart = Widgets.Scrolled(Topic.Styled("topic")).Styled("topic-part");
        TopicPart.PropagateNaturalHeight = true;
        var reading = Gtk.EventControllerFocus.New();
        reading.OnEnter += (_, _) => FitTopic(app.Preferences);
        reading.OnLeave += (_, _) => FitTopic(app.Preferences);
        Topic.AddController(reading);
        ReplyText.Ellipsize = Pango.EllipsizeMode.End;
        ReplyText.Hexpand = true;
        Typing.Ellipsize = Pango.EllipsizeMode.End;
        Typing.Hexpand = true;

        // It is in the message box too, where it can be read.
        Preview.AccessibleRole = Gtk.AccessibleRole.Presentation;
        Preview.Visible = false;

        // The title is only seen: the parts have it in their names.
        _title.Ellipsize = Pango.EllipsizeMode.End;
        _title.Hexpand = true;
        _title.AccessibleRole = Gtk.AccessibleRole.Presentation;
        // It has nothing that the menus don't have, so it is only for the mouse.
        Nick.Focusable = false;
        Nick.SetChild(_nick);
        (_nick.Ellipsize, _nick.MaxWidthChars) = (Pango.EllipsizeMode.End, 20);
        (Nick.Valign, Nick.MarginStart, Nick.Visible) = (Gtk.Align.Center, 4, false);
        BoxRow = MakeBoxRow(app);

        Closer.Named("Close split").TooltipText = "Close split";
        Closer.Focusable = false;
        _header = Widgets.Row(6, _title, Closer).Styled("pane-title");
        _header.Visible = false;
        Widget.Hexpand = true;
        Widget.WidthRequest = 200;
        Widget.Append(_header);
    }

    public Gtk.Box Widget { get; } = Widgets.Column(0);

    /// <summary>What the core has of it. None in a window for one conversation.</summary>
    public Split? Split { get; set; }

    public Conversation? Shown { get; set; }

    public ChatNetwork? ShownNetwork { get; set; }

    /// <summary>How its messages look. The window gives it, and again when the settings change.</summary>
    public MessageLook Look { get; set; } = null!;

    public Gtk.TextView Topic { get; } = Gtk.TextView.New().Named("Topic");

    public Gtk.ScrolledWindow TopicPart { get; }

    public MessageList Messages { get; }

    /// <summary>The messages with their marks and buttons, and the picture behind them.</summary>
    public MessagePane Around { get; private set; } = null!;

    public Gtk.Label Typing { get; } = Widgets.Text("", wraps: false).Lasting().Styled("dim").Margin(8, 2);

    public Gtk.Label ReplyText { get; } = Widgets.Text("", wraps: false);

    public Gtk.Box ReplyBar { get; } = Widgets.Row(8).Margin(8, 2);

    public WriteBox Box { get; }

    /// <summary>The message box with the own nick before it.</summary>
    public Gtk.Box BoxRow { get; }

    /// <summary>The own nick, with what there is to do about it.</summary>
    public Gtk.Button Nick { get; } = Gtk.Button.New();

    public SpellingMarks Marks { get; }

    public FormatBar FormatBar { get; set; } = null!;

    /// <summary>How what is in the message box will look.</summary>
    public Gtk.Label Preview { get; } = Widgets.Text("").Styled("messages").Styled("sample").Margin(4, 2);

    public Gtk.Button ToUnread { get; set; } = null!;

    public Gtk.Button ToLatest { get; set; } = null!;

    /// <summary>Older messages are on their way.</summary>
    public bool IsLoadingOlder { get; set; }

    /// <summary>Takes it out of the window, for the mouse. Keys and commands do the same, so Tab passes it by.</summary>
    public Gtk.Button Closer { get; } = Gtk.Button.NewFromIconName("window-close-symbolic");

    /// <summary>What it is called while there are others beside it, or empty. Its parts have that in their names.</summary>
    public string Called { get; private set; } = "";

    /// <summary>Puts around the messages what is about them.</summary>
    /// <param name="tell">Tells the user what went wrong.</param>
    public void Surround(ChatActions actions, Action<string> tell) => Around = new MessagePane(Messages, () => actions, () => Look, tell);

    /// <summary>Some lines of the topic, and all of it while the user is in it.</summary>
    public void FitTopic(Preferences preferences)
    {
        var lines = Topic.HasFocus ? Math.Max(preferences.TopicLines, 15) : preferences.TopicLines;
        TopicPart.MaxContentHeight = (lines * Widgets.LineOf(Topic)) + 8;
    }

    public void ShowNick()
    {
        var own = OwnNick.Of(Shown);
        Nick.Visible = own is not null;
        if (own is not null)
        {
            _nick.SetText(own.Text);
            Nick.Named(own.Name).TooltipText = own.Tip;
        }
    }

    /// <summary>The mouse can take the upper edge of the box to make it higher. The settings have its lines too, so nothing else comes to it.</summary>
    private Gtk.Box MakeBoxRow(ChatApp app)
    {
        var edge = Gtk.DrawingArea.New();
        (edge.HeightRequest, edge.AccessibleRole) = (5, Gtk.AccessibleRole.Presentation);
        edge.SetCursorFromName("row-resize");
        var drag = Gtk.GestureDrag.New();
        int? lines = null;
        drag.OnDragUpdate += (_, e) =>
        {
            // It moves along with the box, so this is how far it still has to go.
            var wanted = Box.LinesIn(Box.Widget.GetHeight() - e.OffsetY);
            if (wanted != (lines ?? app.Preferences.BoxLinesAtLeast))
            {
                lines = wanted;
                Box.UseLines(wanted, app.Preferences.BoxLines);
            }
        };
        drag.OnDragEnd += (_, _) =>
        {
            if (lines is { } kept)
            {
                app.Preferences.BoxLinesAtLeast = kept;
                app.Preferences.BoxLines = Math.Max(app.Preferences.BoxLines, kept);
                app.ApplyPreferences();
                app.SaveSoon();
            }

            lines = null;
        };
        edge.AddController(drag);
        Box.Widget.Hexpand = true;
        return Widgets.Column(0, edge, Widgets.Row(0, Nick, Box.Widget));
    }

    /// <summary>Lets go of everything that it listens to.</summary>
    public void Dispose()
    {
        Box.Writing.Stop();
        Around.Dispose();
        Marks.Dispose();
    }

    /// <param name="whole">What the title says, also where the names are shorter.</param>
    /// <param name="isHere">The user is in it.</param>
    public void Call(string called, string whole, bool isHere)
    {
        _header.Visible = called.Length > 0;
        Widget.Mark("split", called.Length > 0);
        _title.SetText(whole);
        _header.Mark("here", isHere);
        if (called != Called)
        {
            Called = called;
            Widgets.SetName(Topic, SplitLook.Name("Topic", called));
            Widgets.SetName(FormatBar.Widget, SplitLook.Name("Formatting", called));
            Messages.Called = called;
        }

        NameBox();
    }

    /// <summary>The message box is called by what is written in it.</summary>
    public void NameBox() => Widgets.SetName(Box.View, SplitLook.BoxName(Shown, Called));
}
