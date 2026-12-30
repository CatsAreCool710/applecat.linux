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

using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// The messages with what is around them for the eyes and the mouse: a picture behind them, marks
/// beside the scroll bar, and buttons on the message under the mouse. The keyboard has all of it in
/// the menus, so none of this takes focus.
/// </summary>
internal sealed class MessagePane : IDisposable
{
    private readonly MessageList _list;
    private readonly Func<ChatActions> _actions;
    private readonly Func<MessageLook> _look;
    private readonly Gtk.Picture _picture = Gtk.Picture.New();
    private readonly Gtk.DrawingArea _strip = Gtk.DrawingArea.New();
    private readonly MarkBar _marks;
    private readonly Gtk.Box _buttons = Widgets.Row(0).Styled("message-buttons");
    private readonly Backdrops<Gdk.Texture>.Place _backdrop;
    private Conversation? _shown;

    /// <summary>The message that has the buttons.</summary>
    private ChatLine? _on;

    /// <summary>What the buttons were made for. They stay for the next message, which most often has the same.</summary>
    private (IReadOnlyList<MessageButton> All, double Size, Rgb Color)? _made;

    /// <param name="tell">Tells the user what went wrong.</param>
    public MessagePane(MessageList list, Func<ChatActions> actions, Func<MessageLook> look, Action<string> tell)
    {
        (_list, _actions, _look) = (list, actions, look);
        _marks = new MarkBar((time, action) => GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, (uint)time.TotalMilliseconds, () =>
        {
            action();
            return false;
        }), _strip.QueueDraw);
        _backdrop = new Backdrops<Gdk.Texture>.Place(Pictures.Backdrops, Put, tell);
        var over = Gtk.Overlay.New().Styled("message-pane");
        // Places over a row are measured from the left, whatever direction the row has.
        over.SetDirection(Gtk.TextDirection.Ltr);
        _buttons.SetDirection(Gtk.TextDirection.Ltr);
        (_picture.ContentFit, _picture.CanShrink, _picture.CanTarget) = (Gtk.ContentFit.Cover, true, false);
        over.SetChild(_picture);
        list.Rows.Widget.Hexpand = true;
        var all = Widgets.Row(0, list.Rows.Widget, _strip);
        over.AddOverlay(all);
        over.SetMeasureOverlay(all, true);
        (_buttons.Halign, _buttons.Valign, _buttons.Visible) = (Gtk.Align.Start, Gtk.Align.Start, false);
        over.AddOverlay(_buttons);
        over.Vexpand = true;
        Widget = Widgets.Column(0, over);
        _picture.AccessibleRole = Gtk.AccessibleRole.Presentation;
        _strip.AccessibleRole = Gtk.AccessibleRole.Img;
        _strip.Named("Marks beside the scroll bar");
        Widgets.SetDescription(_strip, "Use First unread message, Mentions of you, Bookmarks, Find older and Find newer to go to the same lines.");

        DrawMarks();
        var mouse = Gtk.EventControllerMotion.New();
        mouse.OnMotion += (_, e) => Point(e.Y);
        mouse.OnLeave += (_, _) => HideButtons();
        over.AddController(mouse);
        var bar = list.Rows.Widget.GetVadjustment()!;
        bar.OnValueChanged += (_, _) => HideButtons();
        bar.OnChanged += (_, _) =>
        {
            HideButtons();
            _strip.QueueDraw();
        };
        list.Rows.Redrawn += line =>
        {
            if (_on == line)
            {
                HideButtons();
            }
        };
        PassWheel();
    }

    public Gtk.Box Widget { get; }

    /// <summary>The conversation in the list is another one now, or none.</summary>
    public void Show(Conversation? shown)
    {
        HideButtons();
        _shown?.PropertyChanged -= OnChanged;
        _shown = shown;
        _shown?.PropertyChanged += OnChanged;
        _marks.Show(shown);
        ShowPicture();
    }

    /// <summary>Lets go of everything that it listens to.</summary>
    public void Dispose()
    {
        Show(null);
        _marks.Dispose();
    }

    public void UsePreferences(Preferences p)
    {
        HideButtons();
        _strip.Visible = _marks.IsOn = p.ShowsScrollMarks;
        _strip.QueueDraw();
        ShowPicture();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Conversation.BackgroundPicture))
        {
            ShowPicture();
        }
        else if (e.PropertyName == nameof(Conversation.Found))
        {
            _list.Rows.Refresh();
        }
    }

    // ---- The picture behind the messages.

    private void ShowPicture()
    {
        var look = _look();
        _backdrop.Show(_shown?.BackgroundPicture ?? "", look.Preferences, look.Colors);
    }

    private void Put(Gdk.Texture? picture)
    {
        _picture.SetPaintable(picture);

        // The list covers what is behind it otherwise.
        Widget.Mark("pictured", picture is not null);
    }

    // ---- The marks beside the scroll bar.

    private void DrawMarks()
    {
        _strip.ContentWidth = MarkBar.Width;
        _strip.HasTooltip = true;
        _strip.SetDrawFunc((_, ink, _, height) =>
        {
            if (!HasBar)
            {
                return;
            }

            var look = _look();
            foreach (var (kind, y) in _marks.Drawn(0, height))
            {
                var color = MarkBar.ColorOf(kind, look.Preferences, look.Colors);
                ink.SetSourceRgb(color.R / 255.0, color.G / 255.0, color.B / 255.0);
                switch (kind)
                {
                    case ScrollMarkKind.Unread:
                        ink.Rectangle(0, y - 1, MarkBar.Width, 2);
                        break;
                    case ScrollMarkKind.Mention:
                        ink.Arc(8, y, 2.5, 0, Math.Tau);
                        break;
                    case ScrollMarkKind.Bookmark:
                        foreach (var (i, (x, down)) in MarkBar.Ribbon.Index())
                        {
                            if (i == 0)
                            {
                                ink.MoveTo(x, y + down);
                            }
                            else
                            {
                                ink.LineTo(x, y + down);
                            }
                        }

                        ink.ClosePath();
                        break;
                    default:
                        ink.Rectangle(0, y - 1.5, 4, 3);
                        break;
                }

                ink.Fill();
            }
        });
        _strip.OnQueryTooltip += (_, e) =>
        {
            if (!HasBar || MarkBar.TipOf(_marks.At(e.Y, 0, _strip.GetHeight())) is not { } tip)
            {
                return false;
            }

            e.Tooltip.SetText(tip);
            return true;
        };
        var mouse = Gtk.EventControllerMotion.New();
        mouse.OnMotion += (_, e) => _strip.SetCursorFromName(HasBar && _marks.At(e.Y, 0, _strip.GetHeight()).Count > 0 ? "pointer" : null);
        _strip.AddController(mouse);
        var click = Gtk.GestureClick.New();
        click.OnReleased += (_, e) =>
        {
            if (HasBar && _marks.ToGoTo(e.Y, 0, _strip.GetHeight()) is { } line)
            {
                _list.GoTo(line, focuses: true);
            }
        };
        _strip.AddController(click);
    }

    /// <summary>There is more than fits, and so something to scroll.</summary>
    private bool HasBar => _list.Rows.Widget.GetVadjustment() is { } bar && bar.GetUpper() > bar.GetPageSize() + 1;

    // ---- The buttons on the message under the mouse.

    private void Point(double y)
    {
        var look = _look();
        if (!look.Preferences.HasMessageButtons || _shown is not { } shown || _list.Rows.RowAt(y) is not var (line, row, top, height))
        {
            HideButtons();
            return;
        }

        if (_on == line)
        {
            return;
        }

        var place = ButtonPlaces.Find(MessageButtons.For(shown, line), new(0, top, _list.Rows.View.GetWidth(), height), [.. Words(row)]);
        if (place is not var (all, size, x, up))
        {
            HideButtons();
            return;
        }

        var color = look.Colors.Text;
        if (_made is not { } made || !made.All.SequenceEqual(all) || made.Size != size || made.Color != color)
        {
            Make(all, size, color);
            _made = (all, size, color);
        }

        _on = line;
        (_buttons.MarginStart, _buttons.MarginTop, _buttons.Visible) = ((int)x, (int)up, true);
    }

    private void HideButtons()
    {
        _buttons.Visible = false;
        _on = null;
    }

    internal void Make(IReadOnlyList<MessageButton> all, double size, Rgb color)
    {
        while (_buttons.GetFirstChild() is { } old)
        {
            _buttons.Remove(old);
        }

        foreach (var button in all)
        {
            var image = Gtk.Image.NewFromPaintable(Pictures.OfIcon(ButtonPlaces.IconOf(button), color));
            image.AccessibleRole = Gtk.AccessibleRole.Presentation;
            image.PixelSize = (int)(size * 0.62);
            var name = MessageButtons.NameOf(button);
            var action = Gtk.Button.New().Styled("message-button").Named(name);
            action.SetChild(image);
            action.SetSizeRequest((int)size, (int)size);
            action.TooltipText = name;
            action.SetCursorFromName("pointer");
            action.Focusable = false;
            void Use(MessageButton which)
            {
                if (_on is { } line)
                {
                    action.TranslateCoordinates(Widget, size / 2, size / 2, out var x, out var y);
                    Press(which, line, x, y);
                }
            }

            action.OnClicked += (_, _) => Use(button);
            var click = Gtk.GestureClick.New();
            click.SetButton(3);
            click.OnReleased += (_, _) => Use(MessageButton.More);
            action.AddController(click);
            _buttons.Append(action);
        }
    }

    private void Press(MessageButton button, ChatLine line, double x, double y)
    {
        HideButtons();
        if (button == MessageButton.More && !_list.Rows.AllSelected.Contains(line))
        {
            // The same as a right click on the message, which its menu is about.
            _list.Rows.Select(line);
        }

        // Something that asks a question waits until the click is over.
        Widgets.Later(() => Menus.Show(Widget, x, y, _actions().Press(button, line)));
    }

    /// <summary>The wheel scrolls the messages, also with the mouse on a button.</summary>
    private void PassWheel()
    {
        var wheel = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical);
        wheel.OnScroll += (_, e) =>
        {
            var bar = _list.Rows.Widget.GetVadjustment()!;

            // As far as GTK itself goes with each step.
            bar.SetValue(bar.GetValue() + (e.Dy * Math.Pow(bar.GetPageSize(), 2 / 3.0)));
            return true;
        };
        _buttons.AddController(wheel);
    }

    /// <summary>Where a row has words or pictures. A label is as wide as the row, and its words often aren't.</summary>
    private IEnumerable<RowPart> Words(Gtk.Widget part)
    {
        if (!part.GetVisible())
        {
            yield break;
        }

        if (part is Gtk.Label label)
        {
            if (label.GetText().Length == 0 || !label.TranslateCoordinates(Widget, 0, 0, out var x, out var y))
            {
                yield break;
            }

            label.GetLayoutOffsets(out var left, out var top);
            using var lines = label.GetLayout().GetIter();
            do
            {
                lines.GetLineExtents(out _, out var line);
                const double Unit = Pango.Constants.SCALE;
                yield return new(x + left + (line.X / Unit), y + top + (line.Y / Unit), line.Width / Unit, line.Height / Unit);
            }
            while (lines.NextLine());
        }
        else if (part is Gtk.Image or Gtk.Picture)
        {
            if (part.TranslateCoordinates(Widget, 0, 0, out var x, out var y))
            {
                yield return new(x, y, part.GetWidth(), part.GetHeight());
            }
        }
        else
        {
            for (var inner = part.GetFirstChild(); inner is not null; inner = inner.GetNextSibling())
            {
                foreach (var area in Words(inner))
                {
                    yield return area;
                }
            }
        }
    }

    /// <summary>What the style sheet says about all this.</summary>
    /// <param name="rule">Adds a rule: what it is about, and what it says.</param>
    /// <param name="hex">A color as the style sheet has it.</param>
    public static void AddStyle(Action<string, string> rule, WindowColors colors, Func<Rgb, string> hex)
    {
        rule(".message-pane", $"background-color: {hex(colors.Back)};");
        rule(".pictured .messages, .pictured .messages listview", "background-color: transparent; background-image: none;");
        rule(".message-buttons", $"background-color: {hex(colors.Back)}; box-shadow: 0 0 0 1px {hex(colors.Line)};");
        rule(".message-buttons button.message-button", "padding: 0; min-width: 0; min-height: 0; margin: 0; border: none; box-shadow: none; background: transparent;");
        rule(".message-buttons button.message-button:hover", $"background-color: {hex(colors.Selected)};");
    }
}
