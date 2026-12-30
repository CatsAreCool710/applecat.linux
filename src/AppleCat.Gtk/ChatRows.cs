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

/// <summary>A conversation, in the list at the left below its network, or as a tab.</summary>
internal sealed class ConversationRow : IRow<Conversation>
{
    private readonly Gtk.Label _count = Widgets.Text("", wraps: false).Styled("unread-count");
    private readonly Gtk.Label _name = Widgets.Text("", wraps: false);
    private readonly NetworkMark _mark = new();
    private readonly Avatar _icon = new();
    private readonly IconRow _kind = new();
    private readonly Gtk.Box _row;
    private readonly Func<Conversation?>? _open;

    /// <summary>At a network in the tree: whether its conversations are shown, and what to click on to change that.</summary>
    private readonly Gtk.Image _arrow = Gtk.Image.New();
    private readonly Gtk.Box? _target;
    private readonly ConversationTree? _tree;
    private Conversation? _shown;
    private readonly Gtk.GestureClick? _click;

    /// <param name="tree">The tree that it is in. A click on its arrow is told.</param>
    public ConversationRow(ConversationTree tree, Action<Conversation> turned)
        : this()
    {
        _tree = tree;
        _target = Widgets.Row(0, _arrow);
        _target.AccessibleRole = Gtk.AccessibleRole.Presentation;
        _row.Prepend(_target);
        _arrow.AccessibleRole = Gtk.AccessibleRole.Presentation;
        var click = _click = Gtk.GestureClick.New();
        click.OnPressed += (_, _) =>
        {
            // Or the click would open the network besides.
            if (_shown is { } shown && tree.PlaceOf(shown).IsOpen is not null)
            {
                click.SetState(Gtk.EventSequenceState.Claimed);
                turned(shown);
            }
        };
        _target.AddController(click);
    }

    /// <param name="open">For a tab, the conversation that is in the window.</param>
    public ConversationRow(Func<Conversation?>? open = null)
    {
        _open = open;
        _name.Ellipsize = Pango.EllipsizeMode.End;
        _name.Hexpand = true;
        if (open is not null)
        {
            (_name.WidthChars, _name.MaxWidthChars) = (4, 24);
        }

        // The count goes first, so that no name is too long for it.
        _row = Widgets.Row(6, _mark.Widget, _icon.Widget, _kind.Widget, _count, _name).Margin(6, 3);
        _row.Mark("tab", open is not null);
        _name.HasTooltip = true;
        _name.OnQueryTooltip += static (sender, e) =>
        {
            // The whole name, when there is no room for it.
            if (sender is not Gtk.Label name || !name.GetLayout().IsEllipsized())
            {
                return false;
            }

            e.Tooltip.SetText(name.GetText());
            return true;
        };
    }

    public Gtk.Widget Widget => _row;

    public void End()
    {
        if (_click is not null)
        {
            _target!.RemoveController(_click);
        }

        Widgets.TakeApart(_row);
    }

    public void Show(Conversation c)
    {
        var colors = Theme.RowsOf(c.Network.App.Preferences);
        var news = colors.Of(_tree?.ActivityOf(c) ?? c.Activity);
        _name.SetColored(MorePages.NameOf(c), news);
        var unread = _tree?.UnreadOf(c) ?? MorePages.UnreadOf(c);
        _count.SetColored(unread, news);
        _count.Visible = unread.Length > 0;
        _name.Mark("unread-count", unread.Length > 0);
        _mark.Show(colors.MarkOf(c));
        _icon.Show(c.Kind == ConversationKind.Server ? c.Network.App.Avatars.OfNetwork(c.Network) : default);
        _kind.Show(c.Network.App.Preferences.ShowsIcons && !_icon.Widget.Visible ? [(Icons.Of(c.Kind), Theme.ColorsOf(c.Network.App.Preferences).Dim)] : []);
        if (_tree is not null)
        {
            _shown = c;
            var (level, isOpen) = _tree.PlaceOf(c);
            _name.GetLayout().GetPixelSize(out _, out var height);
            var side = Math.Max(c.Network.App.Preferences.HasLargeTargets ? 44 : 24, (height * 3 + 1) / 2);
            _row.MarginStart = level == 1 ? 6 : side + 12;
            _target!.SetSizeRequest(side, side);
            _target.Visible = isOpen is not null;
            _arrow.SetFromIconName(isOpen == false ? "pan-end-symbolic" : "pan-down-symbolic");
        }
        else if (_open is not null)
        {
            // The one that is open stays marked while the user looks at others.
            _row.Mark("open", c == _open());
        }
    }
}

/// <summary>The color of a network, at the side of each of its conversations. Nothing is there without one.</summary>
internal sealed class NetworkMark
{
    private readonly Gtk.Picture _picture = Gtk.Picture.New();
    private Rgb? _shown;

    public NetworkMark()
    {
        (_picture.ContentFit, _picture.CanShrink, _picture.WidthRequest, _picture.Visible) = (Gtk.ContentFit.Fill, true, 5, false);
        _picture.AccessibleRole = Gtk.AccessibleRole.Presentation;
    }

    public Gtk.Widget Widget => _picture;

    public void Show(Rgb? color)
    {
        if (color != _shown)
        {
            // GTK keeps the shape of a picture, and this one is narrow whatever the height of the row.
            _picture.SetPaintable(color is { } its ? Pictures.Of(its, width: 1, height: 10) : null);
            (_shown, _picture.Visible) = (color, color is not null);
        }
    }
}

/// <summary>Someone in the nick list.</summary>
internal sealed class PersonRow : IRow<Person>
{
    private readonly Gtk.Label _text = Widgets.Text("");
    private readonly Avatar _avatar = new();
    private readonly IconRow _roles = new();
    private readonly Gtk.Box _row;

    /// <summary>The name of a role, above the first who has it. It is only seen, as each person is read with their role.</summary>
    private readonly Gtk.Label _heading = Widgets.Text("", wraps: false).Styled("role-heading").Margin(6, 3);
    private readonly Gtk.Box _all;
    private readonly Func<Conversation?> _where;
    private Person? _person;
    private readonly HoverCard _card;

    /// <param name="where">The conversation whose people the list has.</param>
    public PersonRow(Func<Conversation?> where)
    {
        _where = where;
        _text.Hexpand = true;
        _row = Widgets.Row(6, _avatar.Widget, _roles.Widget, _text).Margin(6, 3);
        (_heading.Visible, _heading.Ellipsize) = (false, Pango.EllipsizeMode.End);
        _all = Widgets.Column(0, _heading, _row);
        _card = NickCards.AddTo(_row, (_, _) => _person is { } person && where() is { } here ? (here, person.Nick) : null);
    }

    public Gtk.Widget Widget => _all;

    public void End()
    {
        _card.End();
        Widgets.TakeApart(_all);
    }

    public void Show(Person person)
    {
        if (_person != person)
        {
            _card.Close();
        }

        _person = person;
        _heading.SetText(person.Heading);
        _heading.Visible = person.Heading.Length > 0;
        if (_where() is not { } here)
        {
            return;
        }

        var preferences = here.Network.App.Preferences;
        if (Theme.RowsOf(preferences).OfNick(here.Network, person.Nick) is { } color)
        {
            var (before, nick, after) = MorePages.PartsOf(person, preferences);
            _text.SetMarkup(Markup.Of([new(before, new()), new(nick, new(color)), new(after, new())]));
        }
        else
        {
            _text.SetText(MorePages.TextOf(person, preferences));
        }

        _roles.Show([.. MorePages.RoleIconsOf(person, preferences).Select(r => (r.Icon, preferences.ColorsRoles ? Theme.Chat(preferences, r.Color) : Theme.ColorsOf(preferences).Text))]);

        // The words after the nick say it too.
        _text.Mark("dim", person.IsAway && preferences.DimsAway);
        _avatar.Show(here.Network.App.Avatars.Of(here.Network, person.Nick));
    }
}
