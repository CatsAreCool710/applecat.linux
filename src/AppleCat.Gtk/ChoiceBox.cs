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

using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>GTK's box to choose from a list, with what screen readers need besides.</summary>
internal static class ChoiceBox
{
    /// <summary>
    /// Whether Orca runs. It knows how GTK makes these boxes and finds the choice inside, so it would say it
    /// twice if the box said it too. Others only read what has the keyboard.
    /// </summary>
    public static Func<bool> HasOrca { get; set; } = () => false;

    public static Gtk.DropDown Make(IReadOnlyList<string> choices, int chosen)
    {
        var box = Gtk.DropDown.NewFromStrings([.. choices]);
        box.Selected = (uint)chosen;
        box.ListFactory = Rows(box);
        if (box.GetFirstChild() is Gtk.ToggleButton button)
        {
            if (!HasOrca())
            {
                SayChoice(box, button);
            }

            box.OnKey(keys =>
            {
                if (keys != new KeyChord("Down", KeyModifiers.Alt) && keys != new KeyChord("Up", KeyModifiers.Alt))
                {
                    return false;
                }

                button.Active = !button.Active;
                return true;
            });
        }

        OpenAtChoice(box);
        return box;
    }

    /// <summary>
    /// Makes the button inside the box, which has the keyboard, the box to a screen reader, with the choice as
    /// its description. GTK takes the name and the description of the button from what is around it.
    /// </summary>
    private static void SayChoice(Gtk.DropDown box, Gtk.ToggleButton button)
    {
        (box.AccessibleRole, button.AccessibleRole) = (Gtk.AccessibleRole.Group, Gtk.AccessibleRole.ComboBox);
        void Say() => Widgets.SetDescription(box, box.SelectedItem is Gtk.StringObject chosen ? chosen.GetString() : "");
        box.OnNew("selected-item", Say);
        Say();
    }

    /// <summary>The rows of the open list. GTK's own have no name, so some screen readers only say that one is selected.</summary>
    private static Gtk.SignalListItemFactory Rows(Gtk.DropDown box)
    {
        var rows = new Dictionary<nint, (Gtk.ListItem Item, Gtk.Label Text, Gtk.Image Mark)>();
        void Show(Gtk.ListItem item, Gtk.Image mark) => mark.Opacity = item.GetPosition() == box.Selected ? 1 : 0;
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, e) =>
        {
            var item = (Gtk.ListItem)e.Object;
            var text = Gtk.Label.New(null);
            (text.Xalign, text.Hexpand) = (0, true);
            var mark = Gtk.Image.NewFromIconName("object-select-symbolic");
            var row = Gtk.Box.New(Gtk.Orientation.Horizontal, 6);
            row.Append(text);
            row.Append(mark);

            // The row itself has the name, so its parts aren't read once more.
            Widgets.HideFromScreenReaders(row);
            item.SetChild(row);
            rows[item.Handle.DangerousGetHandle()] = (item, text, mark);
        };
        factory.OnBind += (_, e) =>
        {
            var (item, text, mark) = rows[e.Object.Handle.DangerousGetHandle()];
            var choice = item.GetItem() is Gtk.StringObject value ? value.GetString() : "";
            text.SetText(choice);
            item.SetAccessibleLabel(choice);
            Show(item, mark);
        };
        factory.OnTeardown += (_, e) => rows.Remove(e.Object.Handle.DangerousGetHandle());
        box.OnNew("selected", () =>
        {
            foreach (var (item, _, mark) in rows.Values)
            {
                Show(item, mark);
            }
        });
        return factory;
    }

    /// <summary>GTK opens the list at its first item, whatever is chosen, and loses the first arrow key.</summary>
    private static void OpenAtChoice(Gtk.DropDown box)
    {
        if (Within<Gtk.Popover>(box) is not { } menu)
        {
            return;
        }

        menu.OnMap += static (popover, _) => GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
        {
            if (popover.GetMapped() && popover.GetAncestor(Gtk.DropDown.GetGType()) is Gtk.DropDown box
                && box.Selected != Gtk.Constants.INVALID_LIST_POSITION && Within<Gtk.ListView>(popover) is { } list)
            {
                list.ScrollTo(box.Selected, Gtk.ListScrollFlags.Focus | Gtk.ListScrollFlags.Select, null);
            }

            return false;
        });
    }

    private static T? Within<T>(Gtk.Widget parent)
        where T : Gtk.Widget
    {
        for (var child = parent.GetFirstChild(); child is not null; child = child.GetNextSibling())
        {
            if ((child as T ?? Within<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
