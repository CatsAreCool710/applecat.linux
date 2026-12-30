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
using System.Text;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;

namespace AppleCat.Desktop;

/// <summary>How messages look, by the settings. It is made again when they change.</summary>
/// <param name="Home">Where a line is from. Null in a preview.</param>
/// <param name="Found">What is searched for in the messages now.</param>
internal sealed record MessageLook(Preferences Preferences, WindowColors Colors, Func<ChatLine, Conversation?> Home, Func<string, ChatLine, bool> Open, Action<LinkPreview>? Enlarge = null, Func<FoundWords?>? Found = null)
{
    private readonly LineComposer _usual = Make(Preferences, Colors, Home, Found, isMention: false);
    private readonly LineComposer _mention = Make(Preferences, Colors, Home, Found, isMention: true);

    private static LineComposer Make(Preferences p, WindowColors colors, Func<ChatLine, Conversation?> home, Func<FoundWords?>? found, bool isMention) => new(p, hasColors: true, Theme.Hardest(p, colors, isMention))
    {
        HasIcons = true,
        TakesClicks = true,
        HomeOf = l => home(l)?.Network,
        Found = found is null ? null : new(found, colors.Found, colors.FoundText),
    };

    /// <summary>For what is on the usual background, and isn't in the list.</summary>
    public LineComposer Written { get; } = new(Preferences, hasColors: true, Colors.Back);

    /// <summary>Mentions have another background, which their colors have to be readable on.</summary>
    public LineComposer ComposerFor(ChatLine line) => line.IsMention ? _mention : _usual;

    /// <summary>The color of plain text in a line.</summary>
    public Rgb TextOf(ChatLine line) => ChatColors.Of(Preferences, ChatColors.All[0], Colors.IsDark, Theme.Hardest(Preferences, Colors, line.IsMention));

    public ServerRules Rules(ChatLine line) => Home(line)?.Network.Rules ?? ServerRules.Default;

    /// <summary>How wide the list is, or 0 when that isn't known yet.</summary>
    public Func<int> Width { get; init; } = static () => 0;
}

/// <summary>A message in the list.</summary>
internal sealed class MessageRow : IRow<ChatLine>
{
    private readonly Func<MessageLook> _look;
    private readonly Gtk.Label _time = Widgets.Text("", wraps: false).Styled("time");
    private readonly IconRow _icons = new();
    private readonly Avatar _avatar = new();
    private readonly Gtk.Label _head = Widgets.Text("", wraps: false);
    private readonly Gtk.Label _text = Widgets.Text("");

    /// <summary>All that is about who wrote it. In columns it ends where its column does.</summary>
    private readonly Gtk.Box _who;
    private readonly Gtk.Box _space = Widgets.Row(0);
    private readonly Gtk.Box _first;
    private readonly Gtk.Box _whole;

    /// <summary>The title and the pictures of links, only made for messages that have any.</summary>
    private Gtk.Box? _below;
    private readonly List<MovingPlace> _moving = [];
    private readonly List<HoverCard> _cards = [];
    private bool _isSelected;
    private ChatLine? _line;

    /// <summary>Which label has the nick, and between which bytes of its text.</summary>
    private (Gtk.Label? Label, int Start, int End) _nick;

    public MessageRow(Func<MessageLook> look, bool isExample = false)
    {
        _look = look;
        _time.Valign = Gtk.Align.Start;
        _icons.Widget.Valign = Gtk.Align.Start;
        _head.Valign = Gtk.Align.Start;
        _avatar.Widget.Valign = Gtk.Align.Start;
        _text.Hexpand = true;
        _space.Hexpand = true;
        _who = Widgets.Row(6, _space, _icons.Widget, _avatar.Widget, _head);
        _who.HexpandSet = true;
        _first = Widgets.Row(6, _time, _who, _text);
        _whole = Widgets.Column(0, _first).Styled("message");
        foreach (var label in new[] { _head, _text })
        {
            // Links open with the mouse. By keyboard, Enter opens those of the message, so that Tab doesn't stop at each.
            label.CanFocus = false;
            if (isExample)
            {
                // An example in Settings has no links or people to ask about.
                label.CanTarget = false;
                continue;
            }

            label.OnActivateLink += Open;
            _cards.Add(LinkCards.AddTo(label, () => _line is { } line && _look().Home(line) is { } home ? (home, line) : null));
            _cards.Add(NickCards.AddTo(label, (x, y) => _line is { } line && IsAtNick(label, x, y) && _look().Home(line) is { } home ? (home, line.Sender) : null));
        }
    }

    public Gtk.Widget Widget => _whole;

    private bool Open(Gtk.Label sender, Gtk.Label.ActivateLinkSignalArgs e) => _line is { } line && _look().Open(e.Uri, line);

    public void End()
    {
        _cards.ForEach(c => c.End());
        _text.OnActivateLink -= Open;
        _head.OnActivateLink -= Open;
        RemovePictures();
        Widgets.TakeApart(_whole);
    }

    public void Select(bool isSelected)
    {
        _isSelected = isSelected;
        _avatar.Select(isSelected);
        _moving.ForEach(m => m.IsSelected = isSelected);
    }

    public void Show(ChatLine line)
    {
        if (_line != line)
        {
            _cards.ForEach(c => c.Close());
        }

        _line = line;
        var look = _look();
        var p = look.Preferences;
        var (time, head, text) = look.ComposerFor(line).Compose(line, look.Rules(line));
        var isGrouped = p.Layout == MessageLayout.Grouped && line.IsChat;
        _whole.Mark("unread", line.Kind == LineKind.NewMessages);
        _whole.Mark("mention", line is { IsMention: true, IsChat: true });
        _whole.Mark("shaded", p.ShadesRows && line.IsShaded);
        _nick = PlaceOf(_head, head) ?? PlaceOf(_text, text) ?? default;
        _avatar.Show(_nick.Label is not null && look.Home(line) is { } home ? home.Network.App.Avatars.Of(home.Network, line.Sender) : default);

        // A text here has no room for pictures, so what stands between the words elsewhere goes before them.
        _icons.Show([.. head.Concat(text).Where(t => t.Icon is not null).Select(t => (t.Icon!, t.Look.Front ?? look.TextOf(line)))]);
        string Spaced(string markup) => p.LineHeight == 100 ? markup : string.Create(CultureInfo.InvariantCulture, $"<span line_height=\"{p.LineHeight / 100d}\">{markup}</span>");
        _time.SetMarkup(Spaced(Markup.Escape(time)));
        _time.TooltipText = time.Length > 0 ? line.Time.ToLocalTime().ToString("F", CultureInfo.CurrentCulture) : null;
        _time.Visible = time.Length > 0;
        _head.SetMarkup(Spaced(Markup.Of(head)));

        // Half of what a higher line has more is above its letters.
        _icons.Widget.MarginTop = _icons.Widget.Visible && p.LineHeight > 100 ? Widgets.LineOf(_time) * (p.LineHeight - 100) / 200 : 0;
        _head.Visible = head.Count > 0 || (p.Layout == MessageLayout.Columns && line.IsChat);
        _space.Visible = p.Layout == MessageLayout.Columns && line.IsChat;

        // With pictures of people, there is room for those as well.
        _who.WidthRequest = _space.Visible ? (int)((p.NickColumnWidth + (p.ShowsAvatars ? 28 : 0)) * p.TextScale * p.MessageSize / 100) : -1;
        _who.Visible = _space.Visible || _head.Visible || _icons.Widget.Visible || _avatar.Widget.Visible;
        _head.Ellipsize = p.Layout == MessageLayout.Columns ? Pango.EllipsizeMode.End : Pango.EllipsizeMode.None;
        var markup = Markup.Of(text);
        var isArt = p.FitsArt && line is { IsChat: true, IsDeleted: false } && TextArt.Is(line.ShownPlainText);
        _text.Wrap = !isArt;
        _text.Ellipsize = isArt ? Pango.EllipsizeMode.End : Pango.EllipsizeMode.None;
        // In a wide window, long lines are hard to follow.
        var ends = p.MessageWidth > 0 && !isArt;
        (_text.Halign, _text.MaxWidthChars) = ends ? (Gtk.Align.Start, p.MessageWidth) : (Gtk.Align.Fill, -1);
        _text.SetMarkup(isArt ? Whole(markup, look.Width() - (isGrouped ? 0 : Beside()) - 24)
            : Spaced(markup));
        PutText(isGrouped);

        // After what is said it is at the edge, as clocks are. After a nick above its text it is beside that.
        _first.ReorderChildAfter(_time, p.ShownTime != TimePlace.After ? null : isGrouped ? _who : _text);
        ShowBelow(line, look);
    }

    private void RemovePictures()
    {
        _moving.ForEach(m => m.Stop());
        _moving.Clear();
        if (_below is not null)
        {
            _whole.Remove(_below);
            Widgets.TakeApart(_below);
            _below = null;
        }
    }

    private void ShowBelow(ChatLine line, MessageLook look)
    {
        RemovePictures();
        var title = look.ComposerFor(line).TitleBelow(line);
        var most = look.Preferences.LinkPictureWidth;
        var pictures = PicturePages.Below(line).Select(p => (Link: p, Texture: Pictures.ReadBelow(p, most))).Where(p => p.Texture is not null).ToList();
        if (title.Count == 0 && pictures.Count == 0)
        {
            return;
        }

        _below = Widgets.Column(4).Margin(16, 1);
        if (title.Count > 0)
        {
            var text = Widgets.Text("");
            text.SetMarkup(Markup.Of(title));
            _below.Append(text);
        }

        foreach (var (link, texture) in pictures)
        {
            var (width, height) = PicturePages.SizeBelow(texture!.GetWidth(), texture.GetHeight(), most, look.Width() - 44);
            var picture = Gtk.Picture.NewForPaintable(Pictures.Smaller(texture, width, height));
            (picture.Halign, picture.Valign) = (Gtk.Align.Start, Gtk.Align.Start);

            // It takes no more room than there is, but its height has to be asked for.
            picture.HeightRequest = height;
            picture.SetCursorFromName("pointer");
            var click = Gtk.GestureClick.New();
            click.OnReleased += (_, _) => _look().Enlarge?.Invoke(link);
            picture.Watch(click);
            _below.Append(picture);
            var moving = new MovingPlace(picture) { IsSelected = _isSelected };
            var still = picture.GetPaintable();
            moving.Show(link.Image, frame => picture.SetPaintable(frame is null ? still : Pictures.Smaller(frame, width, height)));
            _moving.Add(moving);
        }

        // The row says what the link is and that there is a picture, all at once.
        Widgets.HideFromScreenReaders(_below);
        _whole.Append(_below);
    }

    private static (Gtk.Label Label, int Start, int End)? PlaceOf(Gtk.Label label, IReadOnlyList<Piece> pieces)
    {
        var start = 0;
        foreach (var piece in pieces)
        {
            var end = start + Encoding.UTF8.GetByteCount(piece.Text);
            if (piece.IsNick && piece.Text.Length > 0)
            {
                return (label, start, end);
            }

            start = end;
        }

        return null;
    }

    /// <summary>The mouse is at the nick, and not at what is beside or below it.</summary>
    private bool IsAtNick(Gtk.Label label, int x, int y)
    {
        if (_nick.Label != label)
        {
            return false;
        }

        label.GetLayoutOffsets(out var left, out var top);
        return label.GetLayout().XyToIndex((x - left) * Pango.Constants.SCALE, (y - top) * Pango.Constants.SCALE, out var at, out _) && at >= _nick.Start && at < _nick.End;
    }

    /// <summary>How much of the row the time and the nick take.</summary>
    private int Beside()
    {
        static int WidthOf(Gtk.Widget widget)
        {
            widget.Measure(Gtk.Orientation.Horizontal, -1, out _, out var width, out _, out _);
            return width + 6;
        }

        return (_time.Visible ? WidthOf(_time) : 0) + (_who.Visible ? WidthOf(_who) : 0);
    }

    /// <summary>Letters that are all as wide, and so small that the line fits. Below a third nobody can see what it is.</summary>
    private string Whole(string markup, int room)
    {
        using var layout = _text.CreatePangoLayout("");
        layout.SetMarkup($"<span font_family=\"monospace\">{Markup.WithoutLinks(markup)}</span>", -1);
        layout.GetPixelSize(out var width, out _);
        var percent = room <= 0 || width <= room ? 100 : Math.Max(33, room * 100 / width);
        return string.Create(CultureInfo.InvariantCulture, $"<span font_family=\"monospace\" size=\"{percent}%\">{markup}</span>");
    }

    /// <summary>Beside the nick, or below it.</summary>
    private void PutText(bool isBelow)
    {
        var place = isBelow ? _whole : _first;
        if (_text.GetParent() is Gtk.Box now && now != place)
        {
            now.Remove(_text);
            place.Append(_text);
        }
    }
}
