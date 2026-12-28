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

/// <summary>The menu bar, and menus that come up where the user is.</summary>
internal static class Menus
{
    /// <summary>Makes the menu bar's entries, and gives what brings them up to date.</summary>
    /// <param name="run">Runs something once the menu is gone.</param>
    public static (Gio.Menu Menu, Action Update) Bar(ChatActions actions, Gio.ActionMap window, Action<Action> run)
    {
        var updates = new List<Action>();
        var bar = Gio.Menu.New();
        var number = 0;
        foreach (var (title, entries) in actions.Menus)
        {
            var menu = Gio.Menu.New();
            var section = Gio.Menu.New();
            var (group, inner) = ("", section);
            foreach (var action in entries)
            {
                if (action is null)
                {
                    menu.AppendSection(null, section);
                    section = Gio.Menu.New();
                    (group, inner) = ("", section);
                    continue;
                }

                if (action.Group != group)
                {
                    (group, inner) = (action.Group, action.Group.Length == 0 ? section : Gio.Menu.New());
                    if (inner != section)
                    {
                        section.AppendSubmenu(group, inner);
                    }
                }

                var name = $"a{number++}";
                var item = Item(action.Title, "win." + name, actions.KeysOf(action));
                if (action.IsAdded)
                {
                    // What a script has for other conversations would only be in the way here.
                    item.SetAttributeValue("hidden-when", GLib.Variant.NewString("action-disabled"));
                }

                inner.AppendItem(item);
                updates.Add(Add(window, name, action.IsOn, () => action.CanRun(), () => run(action.Run)));
            }

            menu.AppendSection(null, section);
            bar.AppendSubmenu(title, menu);
        }

        return (bar, () => updates.ForEach(u => u()));
    }

    /// <summary>Shows a menu at a place in a box.</summary>
    public static void Show(Gtk.Box box, double x, double y, IReadOnlyList<MenuEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var group = Gio.SimpleActionGroup.New();
        Action? chosen = null;
        var popover = Gtk.PopoverMenu.NewFromModelFull(Make(entries, group, run => chosen = run), Gtk.PopoverMenuFlags.Nested);
        popover.HasArrow = false;
        popover.Halign = Gtk.Align.Start;
        popover.InsertActionGroup("menu", group);
        popover.SetParent(box);
        using var place = new Gdk.Rectangle { X = (int)x, Y = (int)y, Width = 1, Height = 1 };
        popover.SetPointingTo(place);

        // What was chosen runs when the menu is gone and the keyboard is back where it was.
        var before = (box.GetRoot() as Gtk.Window)?.GetFocus();
        popover.OnClosed += (_, _) => Widgets.Later(() =>
        {
            popover.Unparent();
            if (before?.GetMapped() == true)
            {
                before.GrabFocus();
            }

            chosen?.Invoke();
        });
        popover.Popup();
    }

    /// <summary>Puts entries in the menu that a text field has of its own, in place of those from before.</summary>
    public static void Extend(Gtk.TextView text, IReadOnlyList<MenuEntry> entries)
    {
        if (entries.Count == 0)
        {
            text.SetExtraMenu(null);
            return;
        }

        // GTK takes the menu away by itself, and needs the text as it is until then.
        var group = Gio.SimpleActionGroup.New();
        text.InsertActionGroup("menu", group);
        text.SetExtraMenu(Make(entries, group, run => Widgets.Later(() => run?.Invoke())));
    }

    /// <param name="choose">Called with what an entry does when it is chosen.</param>
    private static Gio.Menu Make(IReadOnlyList<MenuEntry> entries, Gio.ActionMap group, Action<Action?> choose)
    {
        var number = 0;
        return Part(entries);

        Gio.Menu Part(IReadOnlyList<MenuEntry> all)
        {
            var menu = Gio.Menu.New();
            var section = Gio.Menu.New();
            foreach (var entry in all)
            {
                if (entry == MenuEntry.Line)
                {
                    menu.AppendSection(null, section);
                    section = Gio.Menu.New();
                }
                else if (entry.Entries is { } more)
                {
                    section.AppendSubmenu(entry.Title, Part(more));
                }
                else
                {
                    var name = $"m{number++}";
                    section.Append(entry.Title, "menu." + name);
                    Add(group, name, entry.IsOn is { } isOn ? () => isOn : null, static () => true, () => choose(entry.Run));
                }
            }

            menu.AppendSection(null, section);
            return menu;
        }
    }

    private static Gio.MenuItem Item(string title, string action, KeyChord? keys)
    {
        var item = Gio.MenuItem.New(title, action);
        if (keys is { } chord)
        {
            // Only shown. The window itself looks at the keys, as the user can change them.
            item.SetAttributeValue("accel", GLib.Variant.NewString(KeyNames.ToGtk(chord)));
        }

        return item;
    }

    private static Action Add(Gio.ActionMap to, string name, Func<bool>? isOn, Func<bool> canRun, Action run)
    {
        var action = isOn is null ? Gio.SimpleAction.New(name, null) : Gio.SimpleAction.NewStateful(name, null, GLib.Variant.NewBoolean(isOn()));
        action.OnActivate += (_, _) => run();
        to.AddAction(action);
        void Update()
        {
            action.SetEnabled(canRun());
            if (isOn is not null)
            {
                action.SetState(GLib.Variant.NewBoolean(isOn()));
            }
        }

        Update();
        return Update;
    }
}
