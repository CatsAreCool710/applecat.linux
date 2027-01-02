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

using GObject;

namespace AppleCat.Desktop;

/// <summary>What the toolkit's own names don't have.</summary>
internal static partial class Widgets
{
    /// <summary>What a screen reader calls it, where there is no label beside it.</summary>
    public static T Named<T>(this T widget, string name)
        where T : Gtk.Widget
    {
        SetName(widget, name);
        return widget;
    }

    public static void SetName(Gtk.Widget widget, string name) => Set(widget, Gtk.AccessibleProperty.Label, new Value(name));

    /// <summary>More about it, which is read after its name.</summary>
    public static void SetDescription(Gtk.Widget widget, string text) => Set(widget, Gtk.AccessibleProperty.Description, new Value(text));

    /// <summary>
    /// For what is on the screen only, because something around it says it already. It has to be said
    /// before the widget is shown.
    /// </summary>
    public static void HideFromScreenReaders(Gtk.Widget widget)
    {
        widget.AccessibleRole = Gtk.AccessibleRole.Presentation;
        for (var inner = widget.GetFirstChild(); inner is not null; inner = inner.GetNextSibling())
        {
            HideFromScreenReaders(inner);
        }
    }

    /// <summary>Which one of how many it is.</summary>
    public static void SetPosition(Gtk.Widget widget, int at, int of)
    {
        using var first = new Value(at);
        using var second = new Value(of);
        using var values = GObject.Internal.ValueArray2OwnedHandle.Create([first, second]);
        Gtk.Internal.Accessible.UpdateRelation(widget.Handle.DangerousGetHandle(), 2, [Gtk.AccessibleRelation.PosInSet, Gtk.AccessibleRelation.SetSize], values);
    }

    /// <summary>The keyboard stays in the message box while the arrows go through these.</summary>
    public static void SetSuggestion(Gtk.TextView view, Gtk.ListBoxRow? row)
    {
        if (row is null)
        {
            view.ResetRelation(Gtk.AccessibleRelation.ActiveDescendant);
            return;
        }

        using var value = new Value(row);
        using var values = GObject.Internal.ValueArray2OwnedHandle.Create([value]);
        Gtk.Internal.Accessible.UpdateRelation(view.Handle.DangerousGetHandle(), 1, [Gtk.AccessibleRelation.ActiveDescendant], values);
    }

    /// <summary>How deep in a tree it is, and whether what belongs to it is shown.</summary>
    public static void SetTreePlace(Gtk.Widget widget, int level, bool? isOpen)
    {
        Set(widget, Gtk.AccessibleProperty.Level, new Value(level));
        if (isOpen is not { } value)
        {
            widget.ResetState(Gtk.AccessibleState.Expanded);
            return;
        }

        Set(widget, Gtk.AccessibleState.Expanded, new Value(value ? 1 : 0));
    }

    /// <summary>
    /// Makes it a line that keeps its place when it has no text. A screen reader would find an empty label
    /// there, so for it there is nothing then. <see cref="SetLine"/> gives it its text.
    /// </summary>
    public static Gtk.Label Lasting(this Gtk.Label label)
    {
        // GTK forgets it when the window comes up, a moment after it says so.
        label.OnMap += (_, _) => Later(() => HideWhenEmpty(label));
        SetLine(label, "");
        return label;
    }

    public static void SetLine(Gtk.Label label, string text)
    {
        // Without a letter in it, it would lose its height.
        label.SetText(text.Length > 0 ? text : " ");
        HideWhenEmpty(label);
    }

    private static void HideWhenEmpty(Gtk.Label label) => Set(label, Gtk.AccessibleState.Hidden, new Value(string.IsNullOrWhiteSpace(label.GetText())));

    private static void Set(Gtk.Widget widget, Gtk.AccessibleState state, Value value)
    {
        using (value)
        {
            using var values = GObject.Internal.ValueArray2OwnedHandle.Create([value]);
            Gtk.Internal.Accessible.UpdateState(widget.Handle.DangerousGetHandle(), 1, [state], values);
        }
    }

    private static void Set(Gtk.Widget widget, Gtk.AccessibleProperty property, Value value)
    {
        using (value)
        {
            using var values = GObject.Internal.ValueArray2OwnedHandle.Create([value]);
            Gtk.Internal.Accessible.UpdateProperty(widget.Handle.DangerousGetHandle(), 1, [property], values);
        }
    }

    public static T Margin<T>(this T widget, int all)
        where T : Gtk.Widget => widget.Margin(all, all);

    public static T Margin<T>(this T widget, int sides, int ends)
        where T : Gtk.Widget
    {
        (widget.MarginStart, widget.MarginEnd, widget.MarginTop, widget.MarginBottom) = (sides, sides, ends, ends);
        return widget;
    }

    /// <summary>Shows a text in a color, or in that of the text around it.</summary>
    public static void SetColored(this Gtk.Label label, string text, Core.Rgb? color)
    {
        if (color is { } its)
        {
            label.SetMarkup(Markup.Of([new(text, new(its))]));
        }
        else
        {
            label.SetText(text);
        }
    }

    /// <summary>With a class of the style sheet.</summary>
    public static T Styled<T>(this T widget, string name)
        where T : Gtk.Widget
    {
        widget.AddCssClass(name);
        return widget;
    }

    /// <summary>Has a class of the style sheet, or no longer.</summary>
    public static void Mark(this Gtk.Widget widget, string name, bool isOn)
    {
        if (isOn)
        {
            widget.AddCssClass(name);
        }
        else
        {
            widget.RemoveCssClass(name);
        }
    }

    public static Gtk.Box Row(int space, params Gtk.Widget[] widgets) => Fill(Gtk.Box.New(Gtk.Orientation.Horizontal, space), widgets);

    public static Gtk.Box Column(int space, params Gtk.Widget[] widgets) => Fill(Gtk.Box.New(Gtk.Orientation.Vertical, space), widgets);

    private static Gtk.Box Fill(Gtk.Box box, Gtk.Widget[] widgets)
    {
        Array.ForEach(widgets, box.Append);
        return box;
    }

    /// <summary>With bars to scroll it by when it doesn't fit.</summary>
    public static Gtk.ScrolledWindow Scrolled(Gtk.Widget widget, bool hasFrame = false)
    {
        var scrolled = Gtk.ScrolledWindow.New();
        scrolled.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        scrolled.HasFrame = hasFrame;
        scrolled.SetChild(widget);
        return scrolled;
    }

    /// <summary>How high a line is in the font of a widget.</summary>
    public static int LineOf(Gtk.Widget widget)
    {
        using var line = widget.CreatePangoLayout("X");
        line.GetPixelSize(out _, out var height);
        return Math.Max(1, height);
    }

    public static Gtk.Label Text(string text, bool wraps = true)
    {
        var label = Gtk.Label.New(text);
        label.Xalign = 0;
        if (wraps)
        {
            label.Wrap = true;
            label.WrapMode = Pango.WrapMode.WordChar;
        }

        return label;
    }

    /// <summary>Buttons in Tab order, with another row when they won't fit across.</summary>
    public static Gtk.FlowBox Buttons()
    {
        var row = Gtk.FlowBox.New();
        row.SelectionMode = Gtk.SelectionMode.None;
        row.Homogeneous = true;
        row.AccessibleRole = Gtk.AccessibleRole.Group;
        row.MinChildrenPerLine = 1;
        row.MaxChildrenPerLine = 100;
        row.ColumnSpacing = row.RowSpacing = 6;
        row.Focusable = false;
        return row;
    }

    public static void AddButton(this Gtk.FlowBox row, Gtk.Button button)
    {
        if (button.GetChild() is Gtk.Label label)
        {
            label.Wrap = true;
            label.WrapMode = Pango.WrapMode.WordChar;
        }

        row.Append(button);
        if (button.GetParent() is Gtk.FlowBoxChild place)
        {
            place.Focusable = false;
            place.AccessibleRole = Gtk.AccessibleRole.Presentation;

            // GTK passes by what is off, but here it looks at the place only. At a button that is off in a
            // place that is on, Tab would stay where it is, and never get any further.
            button.BindProperty("sensitive", place, "sensitive", GObject.BindingFlags.SyncCreate);
        }
    }

    public static Gtk.Button Button(string label, Action run)
    {
        var button = Gtk.Button.NewWithMnemonic(label);
        button.OnClicked += (_, _) => run();
        return button;
    }

    /// <summary>Its label is cut short where there is little room, and doesn't keep everything around it wide.</summary>
    public static Gtk.Button Shrinking(this Gtk.Button button)
    {
        if (button.GetChild() is Gtk.Label label)
        {
            label.Ellipsize = Pango.EllipsizeMode.End;
        }

        return button;
    }

    /// <summary>The windows are shown by an X server, and not by Wayland.</summary>
    public static bool IsX(Gdk.Display display) => System.Runtime.InteropServices.Marshal.PtrToStringUTF8(g_type_name_from_instance(display.Handle.DangerousGetHandle())) == "GdkX11Display";

    // The object that GirCore gives is a plain display either way.
    [System.Runtime.InteropServices.LibraryImport("libgobject-2.0.so.0")]
    private static partial nint g_type_name_from_instance(nint instance);

    /// <summary>A key was pressed in any of the windows.</summary>
    public static event Action? Used;

    /// <summary>Calls something for every key, before the control itself gets it. True when it is done with.</summary>
    public static void OnKey(this Gtk.Widget widget, Func<Forms.KeyChord, bool> pressed, Action? unknown = null)
    {
        var keys = Gtk.EventControllerKey.New();
        keys.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        keys.OnKeyPressed += (_, e) =>
        {
            Used?.Invoke();
            return KeyNames.From(Gdk.Functions.KeyvalName(e.Keyval), e.Keycode, e.State, unknown) is { } chord && pressed(chord);
        };
        widget.Watch(keys);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Gtk.Widget, List<Gtk.EventController>> _controllers = [];

    /// <summary>An observer that should come away when its window closes.</summary>
    public static void Watch(this Gtk.Widget widget, Gtk.EventController controller)
    {
        _controllers.GetOrCreateValue(widget).Add(controller);
        widget.AddController(controller);
    }

    /// <summary>Let go of our widgets before GTK destroys the window. A child can otherwise
    /// keep its parent alive through a signal as long as the parent holds that child.</summary>
    public static void Empty(this Gtk.Window window)
    {
        Activity.Forget(window);
        window.SetFocus(null);
        window.SetDefaultWidget(null);
        var contents = window.GetChild();
        window.SetChild(null);
        RemoveControllers(window);
        TakeApart(contents);
    }

    private static void RemoveControllers(Gtk.Widget widget)
    {
        if (_controllers.Remove(widget, out var controllers))
        {
            controllers.ForEach(widget.RemoveController);
        }
    }

    public static void TakeApart(Gtk.Widget? widget)
    {
        if (widget is null)
        {
            return;
        }

        RemoveControllers(widget);
        switch (widget)
        {
            case Gtk.Box box:
                while (box.GetFirstChild() is { } part)
                {
                    box.Remove(part);
                    TakeApart(part);
                }

                break;
            case Gtk.FlowBox buttons:
                while (buttons.GetFirstChild() is { } place)
                {
                    TakeApart(place.GetFirstChild());
                    buttons.Remove(place);
                }

                break;
            case Gtk.Stack stack:
                while (stack.GetFirstChild() is { } page)
                {
                    stack.Remove(page);
                    TakeApart(page);
                }

                break;
            case Gtk.Overlay over:
                var under = over.GetChild();
                over.SetChild(null);
                TakeApart(under);
                while (over.GetFirstChild() is { } above)
                {
                    over.RemoveOverlay(above);
                    TakeApart(above);
                }

                break;
            case Gtk.ScrolledWindow scroll:
                var child = scroll.GetChild();
                TakeApart(child);
                scroll.SetChild(null);
                break;
            case Gtk.Viewport port:
                var inside = port.GetChild();
                port.SetChild(null);
                TakeApart(inside);
                break;
            case Gtk.StackSwitcher switcher:
                switcher.SetStack(null);
                break;
            case Gtk.TextView text:
                // Its buffer still knows the field and, through that, the view.
                text.SetBuffer(null);
                break;
            case Gtk.ListView list:
                list.SetModel(null);
                list.SetFactory(null);
                break;
            case Gtk.DropDown choices:
                choices.SetListFactory(null);
                choices.SetFactory(null);
                break;
        }
    }

    /// <summary>
    /// The Insert key has each letter typed replace the next one, in all text fields of GTK. Screen readers use that key, and can
    /// pass it on when it is pressed twice. Nothing tells of it then, so no field here does that.
    /// </summary>
    public static void NeverOverwrite(this Gtk.TextView view) => view.OnNew("overwrite", () =>
    {
        if (view.Overwrite)
        {
            view.Overwrite = false;
        }
    });

    public static void NeverOverwrite(this Gtk.Editable entry)
    {
        if (entry.GetDelegate() is Gtk.Text text)
        {
            text.OnNew("overwrite-mode", () =>
            {
                if (text.OverwriteMode)
                {
                    text.OverwriteMode = false;
                }
            });
        }
    }

    /// <summary>Calls something when a property is new.</summary>
    public static void OnNew(this GObject.Object about, string property, Action changed) => about.OnNotify += (_, e) =>
    {
        if (e.Pspec.GetName() == property)
        {
            changed();
        }
    };

    public static bool HasFocusWithin(this Gtk.Widget widget) =>
        (widget.GetRoot() as Gtk.Window)?.GetFocus() is { } focus && (focus == widget || focus.IsAncestor(widget));

    /// <summary>Does something once what is going on now is done.</summary>
    public static void Later(Action action) => GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
    {
        action();
        return false;
    });
}
