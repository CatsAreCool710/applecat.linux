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

using System.Text;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Shows the fields of a form under each other.</summary>
internal sealed class FormView
{
    private readonly Dictionary<Field, Gtk.Widget> _controls = [];
    private readonly Dictionary<Field, WebPage> _pages = [];
    private readonly Form _form;
    private readonly Action _accept;
    private readonly Func<Task, Task> _run;
    private readonly Gtk.Box _box = Widgets.Column(8);

    /// <param name="accept">Agrees to the whole window.</param>
    /// <param name="run">Runs what a button does, and says what went wrong.</param>
    public FormView(Form form, Action accept, Func<Task, Task> run)
    {
        (_form, _accept, _run) = (form, accept, run);
        foreach (var field in form.Fields)
        {
            var widget = Make(field);
            void Update()
            {
                var hadFocus = widget.HasFocusWithin();
                (widget.Visible, widget.Sensitive) = (field.IsShown, field.IsEnabled);
                if (hadFocus && !(field.IsShown && field.IsEnabled))
                {
                    MoveOn(field);
                }
            }

            field.Changed += Update;
            Update();
            _box.Append(widget);
        }
    }

    public Gtk.ScrolledWindow Widget => field ??= Scroll();

    private Gtk.ScrolledWindow Scroll()
    {
        var scroll = Widgets.Scrolled(_box.Margin(_form.Fields.All(f => f is WebField) ? 0 : 12));
        scroll.SetPolicy(Gtk.PolicyType.Automatic, Gtk.PolicyType.Automatic);
        scroll.Vexpand = scroll.Hexpand = true;

        // A window is as high as what is in it, up to this, and scrolls the rest.
        (scroll.PropagateNaturalHeight, scroll.MaxContentHeight) = (true, 560);
        return scroll;
    }

    /// <summary>The field that has the keyboard, or null when none of these has it.</summary>
    public Field? Focused => _controls.FirstOrDefault(c => c.Value.HasFocusWithin()).Key;

    /// <summary>Gives a field the keyboard. False when it isn't in this form.</summary>
    public bool Focus(Field field)
    {
        if (_pages.TryGetValue(field, out var page))
        {
            page.Focus();
            return true;
        }

        return _controls.TryGetValue(field, out var control) && (control.GrabFocus() || true);
    }

    /// <summary>
    /// Gives the first field the keyboard. GTK's own way to find it goes by where things are, which isn't
    /// known before a window is on the screen.
    /// </summary>
    public void FocusFirst()
    {
        foreach (var field in _form.Fields)
        {
            if (field.IsShown && field.IsEnabled && Focus(field))
            {
                return;
            }
        }
    }

    /// <summary>What has the keyboard was turned off. GTK leaves it nowhere then, so that a screen reader has nothing to say.</summary>
    private void MoveOn(Field from)
    {
        // Buttons are mostly for the list above them. The others in the row are nearer than what is elsewhere.
        var at = _form.Fields.IndexOf(from);
        var stops = Stops().ConvertAll(s => (s.Widget, Place: _form.Fields.IndexOf(s.Field) - at, IsList: s.Field is ListField));
        if (!stops.OrderBy(s => s is { IsList: true, Place: < 0 } ? 0 : s.Place >= 0 ? 1 : 2).ThenBy(s => Math.Abs(s.Place)).Any(s => s.Widget.GrabFocus()))
        {
            (_box.GetRoot() as Gtk.Window)?.ChildFocus(Gtk.DirectionType.TabForward);
        }
    }

    private static bool CanUse(Field field) => field is { IsShown: true, IsEnabled: true };

    private Gtk.Widget Make(Field field) => field switch
    {
        CheckField check => Make(check),
        ChoiceField choice => Make(choice),
        TextField text => Make(text),
        CodeField code => Make(code),
        HeadingField heading => Heading(heading),
        NoteField note => Note(note),
        ButtonsField buttons => Buttons(buttons),
        ListField list => Make(list),
        PreviewField preview => Preview(preview),
        ThemeField theme => ThemeExample.Make(theme),
        LiveField live => Live(live),
        SampleField sample => Sample(sample),
        PictureField picture => Picture(picture),
        WebField web => Make(web),
        _ => throw new NotSupportedException(field.GetType().Name),
    };

    private Gtk.Widget Make(WebField field)
    {
        var page = _pages[field] = new WebPage(field);
        return _controls[field] = page.Widget;
    }

    private Gtk.CheckButton Make(CheckField field)
    {
        var box = Gtk.CheckButton.NewWithMnemonic(field.Label);
        if (box.GetLastChild() is Gtk.Label label)
        {
            (label.Wrap, label.WrapMode, label.Xalign) = (true, Pango.WrapMode.WordChar, 0);
        }

        box.Active = field.Value;
        box.OnToggled += (_, _) => field.Value = box.Active;
        field.Changed += () =>
        {
            if (box.Active != field.Value)
            {
                box.Active = field.Value;
            }
        };
        _controls[field] = box;
        return box;
    }

    /// <summary>A control with its label above it, which goes to it with its letter.</summary>
    private Gtk.Box Labeled(Field field, Gtk.Widget control, Gtk.Widget? around = null)
    {
        var label = Gtk.Label.NewWithMnemonic(field.Label);
        label.Xalign = 0;
        label.Wrap = true;
        label.WrapMode = Pango.WrapMode.WordChar;
        label.SetMnemonicWidget(control);
        _controls[field] = control;
        return Widgets.Column(3, label, around ?? control);
    }

    private Gtk.Box Make(ChoiceField field)
    {
        var box = ChoiceBox.Make(field.Choices, field.Value);
        var isFilling = false;
        box.OnNew("selected", () =>
        {
            if (!isFilling)
            {
                field.Value = (int)Math.Min(box.Selected, int.MaxValue);
            }
        });
        field.Filled += () =>
        {
            isFilling = true;
            box.Model = Gtk.StringList.New([.. field.Choices]);
            box.Selected = (uint)Math.Min(field.Value, Math.Max(0, field.Choices.Count - 1));
            isFilling = false;
        };
        field.Changed += () =>
        {
            if (box.Selected != field.Value)
            {
                box.Selected = (uint)field.Value;
            }
        };
        box.Halign = Gtk.Align.Start;
        return Labeled(field, box);
    }

    private Gtk.Box Make(TextField field) => field.HasLines ? Lines(field) : field.IsSecret ? Secret(field) : Entry(field);

    private Gtk.Box Entry(TextField field)
    {
        var entry = Gtk.Entry.New();
        entry.InputPurpose = field.Purpose switch
        {
            TextPurpose.UserName or TextPurpose.Name => Gtk.InputPurpose.Name,
            TextPurpose.Email => Gtk.InputPurpose.Email,
            TextPurpose.Number => Gtk.InputPurpose.Number,
            TextPurpose.Url => Gtk.InputPurpose.Url,
            _ => Gtk.InputPurpose.FreeForm,
        };
        entry.SetText(field.Value);
        entry.Editable = !field.IsReadOnly;
        entry.ActivatesDefault = field.Entered is null;
        entry.OnActivate += (_, _) =>
        {
            if (field.Entered is { } entered)
            {
                _ = _run(entered());
            }
        };
        entry.OnKey(keys =>
        {
            if (field.Finds is not { Rows.Count: > 0 } list || keys != new KeyChord("Down", KeyModifiers.None))
            {
                return false;
            }

            list.Focus();
            return true;
        });
        Both(field, entry, () => entry.GetText(), entry.SetText);
        return Labeled(field, entry);
    }

    private Gtk.Box Secret(TextField field)
    {
        var entry = Gtk.PasswordEntry.New();

        // It has no such property of its own, but the text in it does.
        if (entry.GetDelegate() is Gtk.Text inside)
        {
            inside.InputPurpose = Gtk.InputPurpose.Password;
        }

        entry.SetText(field.Value);
        entry.ActivatesDefault = true;
        Both(field, entry, () => entry.GetText(), entry.SetText);
        return Labeled(field, entry);
    }

    /// <summary>What is typed goes into the field, and what the program puts there is shown.</summary>
    private static void Both(TextField field, Gtk.Editable entry, Func<string> read, Action<string> write)
    {
        entry.NeverOverwrite();
        entry.OnChanged += (_, _) => field.Value = read();
        field.Changed += () =>
        {
            if (read() != field.Value)
            {
                write(field.Value);
            }
        };
    }

    private Gtk.Box Lines(TextField field)
    {
        var view = Gtk.TextView.New();
        var buffer = view.GetBuffer();
        Write();
        view.Editable = !field.IsReadOnly;
        view.NeverOverwrite();
        view.AcceptsTab = false;
        view.WrapMode = Gtk.WrapMode.WordChar;
        view.Margin(2);

        // What is only read is read from its start.
        void Write()
        {
            buffer.SetText(field.Value, -1);
            if (field.IsReadOnly)
            {
                TextWindow.Format(buffer, field.Parts);
                buffer.GetStartIter(out var start);
                buffer.PlaceCursor(start);
            }
        }

        string Read()
        {
            buffer.GetBounds(out var start, out var end);
            return buffer.GetText(start, end, true);
        }

        buffer.OnChanged += (_, _) => field.Value = Read();
        field.Changed += () =>
        {
            if (Read() != field.Value)
            {
                Write();
            }
        };
        field.Going += place =>
        {
            buffer.GetIterAtOffset(out var at, InView(field.Value, place));
            buffer.PlaceCursor(at);

            // When its form was only just opened, GTK doesn't know yet how high its lines are.
            var frames = 0;
            view.AddTickCallback((_, _) =>
            {
                view.ScrollToMark(buffer.GetInsert(), 0, true, 0, 0);
                return ++frames < 5;
            });
        };
        var frame = Widgets.Scrolled(view, hasFrame: true);
        frame.HeightRequest = field.IsShort ? 64 : 90;
        frame.Vexpand = field.Fills;
        var box = Labeled(field, view, frame);
        box.Vexpand = field.Fills;
        return box;
    }

    private Gtk.Box Make(CodeField field)
    {
        var view = Gtk.TextView.New();
        var buffer = view.GetBuffer();
        (view.AcceptsTab, view.Monospace, view.WrapMode) = (false, true, Gtk.WrapMode.None);
        view.SetDirection(Gtk.TextDirection.Ltr);
        view.Margin(2);
        var isWriting = false;
        void Write()
        {
            isWriting = true;
            buffer.SetText(field.Value, -1);
            buffer.GetStartIter(out var start);
            buffer.PlaceCursor(start);
            isWriting = false;
        }

        // GTK counts whole characters, and the field counts as .NET does, where an emoji is two.
        void Keep()
        {
            if (!isWriting)
            {
                buffer.GetSelectionBounds(out var start, out var end);
                var from = InText(field.Value, start.GetOffset());
                field.Keep(from, InText(field.Value, end.GetOffset()) - from);
            }
        }

        // Undo doesn't go back to an empty field.
        buffer.EnableUndo = false;
        Write();
        buffer.EnableUndo = true;
        buffer.OnChanged += (_, _) =>
        {
            if (!isWriting)
            {
                buffer.GetBounds(out var start, out var end);
                field.Value = buffer.GetText(start, end, true);
                Keep();
            }
        };
        buffer.OnMarkSet += (_, _) => Keep();
        field.Changed += () =>
        {
            buffer.GetBounds(out var start, out var end);
            if (buffer.GetText(start, end, true) != field.Value)
            {
                Write();
            }
        };
        field.Selecting += () =>
        {
            buffer.GetIterAtOffset(out var start, InView(field.Value, field.Start));
            buffer.GetIterAtOffset(out var end, InView(field.Value, field.Start + field.Length));
            buffer.SelectRange(start, end);
            view.GrabFocus();
            view.ScrollToMark(buffer.GetInsert(), 0.1, false, 0, 0);
        };
        view.OnKey(keys =>
        {
            if (keys != new KeyChord("Enter", KeyModifiers.None) || !view.Editable)
            {
                return false;
            }

            var line = field.NewLine;
            buffer.BeginUserAction();
            buffer.DeleteSelection(true, true);
            buffer.InsertAtCursor(line, -1);
            buffer.EndUserAction();
            view.ScrollMarkOnscreen(buffer.GetInsert());
            return true;
        });
        var frame = Widgets.Scrolled(view, hasFrame: true);
        frame.SetPolicy(Gtk.PolicyType.Automatic, Gtk.PolicyType.Automatic);
        (frame.HeightRequest, frame.Vexpand) = (200, true);
        var box = Labeled(field, view, frame);
        box.Vexpand = true;
        return box;
    }

    /// <summary>Where a character of GTK's is in a text, and the other way around.</summary>
    internal static int InText(string text, int characters)
    {
        var at = 0;
        for (; characters > 0 && at < text.Length; characters--)
        {
            at += char.IsHighSurrogate(text[at]) && at + 1 < text.Length ? 2 : 1;
        }

        return at;
    }

    /// <inheritdoc cref="InText"/>
    internal static int InView(string text, int at) => text.Take(at).Count(c => !char.IsLowSurrogate(c));

    private static Gtk.Label Heading(HeadingField field)
    {
        var label = Gtk.Label.NewWithProperties([new("accessible-role", new GObject.Value(Gtk.AccessibleRole.Heading))]);
        label.Xalign = 0;
        label.SetText(field.Name);
        return label.Styled("heading");
    }

    /// <summary>It can be reached with Tab, so that nobody misses it.</summary>
    private Gtk.Label Note(NoteField field)
    {
        var label = Widgets.Text("").Lasting();
        label.Selectable = true;
        string? shown = null;
        void Show()
        {
            if (shown != field.Text)
            {
                // Some are empty until there is something to tell. Nobody should come to one of those.
                shown = field.Text;
                Widgets.SetLine(label, shown);
                label.CanFocus = shown.Length > 0;
            }
        }

        field.Changed += Show;
        Show();
        label.OnKey(keys => keys.Modifiers == KeyModifiers.None && keys.Key is "Up" or "Down" && MoveLine(label, keys.Key == "Up" ? -1 : 1));
        _controls[field] = label;
        return label;
    }

    /// <summary>Goes to another line as it is shown. A label does that only by letter and word, and leaves with these keys.</summary>
    private static bool MoveLine(Gtk.Label label, int by)
    {
        var text = Encoding.UTF8.GetBytes(label.GetText());
        label.GetSelectionBounds(out _, out var caret);
        var layout = label.GetLayout();
        layout.IndexToLineX(label.GetText().EnumerateRunes().Take(caret).Sum(r => r.Utf8SequenceLength), false, out var line, out var x);
        if (line + by >= 0 && line + by < layout.GetLineCount() && layout.GetLineReadonly(line + by) is { } to)
        {
            to.XToIndex(x, out var index, out var trailing);
            var at = Encoding.UTF8.GetString(text, 0, index).EnumerateRunes().Count() + trailing;
            label.SelectRegion(at, at);
        }

        return true;
    }

    /// <summary>As large as there is room for, but never larger than it is.</summary>
    private static Gtk.Widget Picture(PictureField field)
    {
        if (Pictures.Read(field.Image) is not { } texture)
        {
            return Widgets.Text("This picture can't be shown");
        }

        var picture = Gtk.Picture.NewForPaintable(texture);
        picture.AlternativeText = field.Name;
        picture.ContentFit = Gtk.ContentFit.ScaleDown;

        // What it scrolls in would have the keyboard otherwise, and that has no name.
        picture.Focusable = true;

        // In its full size, what doesn't fit is scrolled to.
        var scroll = Gtk.ScrolledWindow.New();
        scroll.SetChild(picture);
        scroll.Vexpand = true;
        void Resize()
        {
            var bars = field.IsFull ? Gtk.PolicyType.Automatic : Gtk.PolicyType.Never;
            picture.CanShrink = !field.IsFull;
            scroll.SetPolicy(bars, bars);
        }

        static bool Move(Gtk.Adjustment? along, int by)
        {
            along?.Value += by * along.PageSize / 10;
            return true;
        }

        picture.OnKey(keys => keys.ToString() switch
        {
            "Up" => Move(scroll.Vadjustment, -1),
            "Down" => Move(scroll.Vadjustment, 1),
            "Left" => Move(scroll.Hadjustment, -1),
            "Right" => Move(scroll.Hadjustment, 1),
            _ => false,
        });
        field.Changed += Resize;
        Resize();
        if (field.CanMove)
        {
            var moving = new MovingPlace(picture);
            moving.Show(field.Image, frame => picture.SetPaintable(frame ?? texture), hasSwitch: true);
            void Play() => moving.Switch(field.Plays);
            field.Changed += Play;
            Play();
        }

        return scroll;
    }

    private Gtk.FlowBox Buttons(ButtonsField field)
    {
        var row = Widgets.Buttons();
        var made = new List<(ButtonAction Action, Gtk.Button Button)>();
        foreach (var action in field.Buttons)
        {
            var button = Widgets.Button(action.Label, () => _ = _run(action.Run()));
            if (action.Spoken is { } spoken)
            {
                Widgets.SetName(button, spoken);
            }

            if (action.Keys is { } keys)
            {
                button.TooltipText = keys.Shown;
            }

            made.Add((action, button));
            row.AddButton(button);
        }

        // All of them before the keyboard goes to one that is on.
        void Update()
        {
            var focused = made.Find(b => b.Button.IsFocus()).Button;
            foreach (var (action, button) in made)
            {
                button.Sensitive = action.CanRun?.Invoke() ?? true;
                if (action.LabelNow?.Invoke() is { } now && now != button.Label)
                {
                    button.Label = now;
                }
            }

            if (focused is { Sensitive: false })
            {
                MoveOn(field);
            }
        }

        field.Changed += Update;
        Update();
        _controls[field] = row;
        return row;
    }

    private Gtk.Box Make(ListField field)
    {
        var rows = new RowsView<Line>(field.Name, r => r.Text, () => field.Signs is null ? new TextRow<Line>(r => r.Text) : new SignedRow(), takesSeveral: field.TakesSeveral) { NameOf = r => r.Text };
        var isFilling = false;
        void Fill(bool focuses)
        {
            isFilling = true;

            // While it was empty, the list itself had the keyboard.
            var goesIn = rows.Items.Count == 0 && rows.HasFocus;
            rows.Fill([.. field.Rows.Select((text, i) => new Line(text, field.Signs?.Invoke(i) ?? []))]);
            rows.Select(field.Selected, focuses || goesIn);
            if (field.TakesSeveral && rows.View.GetModel() is { } model)
            {
                foreach (var at in field.AllSelected.Where(at => at != field.Selected))
                {
                    model.SelectItem((uint)at, false);
                }
            }

            isFilling = false;
        }

        // There is no row to read in an empty list, so the list itself says why, and for the eye it is in the list.
        var why = Widgets.Text("").Styled("dim").Margin(12, 8);
        (why.Halign, why.Valign, why.Justify, why.CanTarget) = (Gtk.Align.Center, Gtk.Align.Center, Gtk.Justification.Center, false);
        Widgets.HideFromScreenReaders(why);
        void TellEmpty()
        {
            var reason = field.Rows.Count == 0 ? field.Empty : "";
            Widgets.SetDescription(rows.View, reason);
            why.SetText(reason);
            why.Visible = reason.Length > 0;
        }

        Fill(focuses: false);
        TellEmpty();
        field.Filled += Fill;
        field.Filled += _ => TellEmpty();
        field.Changed += TellEmpty;
        field.Focusing += () => rows.Focus();
        field.Changed += () =>
        {
            if (!isFilling && rows.Index != field.Selected && field.Selected < rows.Items.Count)
            {
                rows.Select(field.Selected);
            }
        };
        rows.SelectionChanged += () =>
        {
            if (!isFilling && field.TakesSeveral && rows.View.GetModel()?.GetSelection() is { } all)
            {
                field.Select(rows.Index, [.. Enumerable.Range(0, (int)all.GetSize()).Select(i => (int)all.GetNth((uint)i))]);
            }
            else if (!isFilling && rows.Index >= 0)
            {
                field.Selected = rows.Index;
            }
        };
        rows.Chosen += line =>
        {
            if (!field.AllSelected.Contains(rows.Index))
            {
                field.Selected = rows.Index;
            }

            if (field.Chosen is { } chosen)
            {
                _ = _run(chosen());
            }
            else
            {
                _accept();
            }
        };
        rows.View.OnKey(keys =>
        {
            var act = keys == new KeyChord("Space", KeyModifiers.None) ? field.Toggled : keys == new KeyChord("Delete", KeyModifiers.None) ? field.Removed : null;
            act?.Invoke();
            return act is not null;
        });
        rows.Widget.HasFrame = true;
        rows.Widget.HeightRequest = field.IsShort ? 110 : 200;
        rows.Widget.Vexpand = !field.IsShort;
        var place = Gtk.Overlay.New();
        place.SetChild(rows.Widget);
        place.AddOverlay(why);
        var box = Labeled(field, rows.View, place);
        box.Vexpand = !field.IsShort;
        rows.MenuWanted += (x, y) => ShowMenu(box, x, y, field);
        rows.View.OnKey(keys =>
        {
            if (keys.ToString() is not ("Menu" or "Shift+F10") || field.Menu is null || field.Selected < 0)
            {
                return false;
            }

            var from = (rows.View.GetRoot() as Gtk.Window)?.GetFocus() ?? rows.View;
            from.TranslateCoordinates(box, 20, from.GetHeight(), out var x, out var y);
            ShowMenu(box, x, y, field);
            return true;
        });
        return box;
    }

    private static void ShowMenu(Gtk.Box box, double x, double y, ListField field)
    {
        if (field.Menu is { } menu && field.Selected >= 0)
        {
            Menus.Show(box, x, y, menu());
        }
    }

    /// <summary>A form that others take the place of. The keyboard stays on what has the same name, or else in the same place.</summary>
    private Gtk.Box Live(LiveField field)
    {
        var holder = Widgets.Column(0);
        FormView? view = null;
        Form? shown = null;
        void Show()
        {
            if (field.Form == shown)
            {
                return;
            }

            shown = field.Form;
            var old = view;
            var stops = old?.Stops() ?? [];
            var at = stops.FindIndex(s => s.Widget.HasFocusWithin());
            view = new FormView(shown, _accept, _run);
            holder.Append(view._box);
            if (at >= 0 && view.Stops() is { Count: > 0 } now)
            {
                var same = now.FindIndex(s => s.Name == stops[at].Name);
                now[same >= 0 ? same : Math.Min(at, now.Count - 1)].Widget.GrabFocus();
            }

            if (old is not null)
            {
                holder.Remove(old._box);
            }
        }

        field.Changed += Show;
        Show();
        _controls[field] = holder;
        return holder;
    }

    /// <summary>What can have the keyboard, in order, with the name to know it again by.</summary>
    private List<(string Name, Gtk.Widget Widget, Field Field)> Stops()
    {
        var stops = new List<(string Name, Gtk.Widget Widget, Field Field)>();
        foreach (var field in _form.Fields.Where(f => CanUse(f) && _controls.ContainsKey(f)))
        {
            if (field is not ButtonsField)
            {
                stops.Add(((field as NoteField)?.Text ?? field.Name, _controls[field], field));
                continue;
            }

            for (var at = _controls[field].GetFirstChild(); at is not null; at = at.GetNextSibling())
            {
                if (at.GetFirstChild() is Gtk.Button { Sensitive: true } button)
                {
                    stops.Add((button.Label ?? "", button, field));
                }
            }
        }

        return stops;
    }

    private static Gtk.Box Preview(PreviewField field)
    {
        MessageLook? look = null;
        MessageRow[] rows = [.. SampleLines.For(field.Look).Select(_ => new MessageRow(() => look!, isExample: true))];
        var box = Widgets.Column(0, [.. rows.Select(r => r.Widget)]).Styled(Theme.PreviewClass);
        void Show()
        {
            var preferences = Theme.Shown(field.Look);
            var theme = Theme.Now!;
            theme.Preview(preferences);
            look = new(preferences, WindowColors.Of(preferences, theme.IsSystemDark), static _ => null, static (_, _) => true);
            foreach (var (row, line) in rows.Zip(SampleLines.For(preferences)))
            {
                row.Show(line);
            }
        }

        field.Changed += Show;
        Show();
        return Widgets.Column(3, Widgets.Text(field.Name).Styled("heading"), box);
    }

    /// <summary>What it shows is said by the fields beside it, so it isn't read once more.</summary>
    private static Gtk.Label Sample(SampleField field)
    {
        var label = Widgets.Text("").Styled("messages").Styled("sample");
        label.Halign = Gtk.Align.Start;
        label.AccessibleRole = Gtk.AccessibleRole.Presentation;
        void Show()
        {
            var preferences = Theme.Shown(field.Look);
            label.SetMarkup(Markup.Of(field.Pieces(new(preferences, hasColors: true, Theme.ColorsOf(preferences).Back))));
        }
        field.Changed += Show;
        Show();
        return label;
    }

    private sealed class Line(string text, IReadOnlyList<RowSign> signs) : IEquatable<Line>
    {
        public string Text => text;

        public IReadOnlyList<RowSign> Signs => signs;

        public bool Equals(Line? other) => other is not null && text == other.Text && signs.SequenceEqual(other.Signs);

        public override bool Equals(object? obj) => Equals(obj as Line);

        public override int GetHashCode() => text.GetHashCode(StringComparison.Ordinal);
    }

    /// <summary>A row with colors or a character before its text.</summary>
    private sealed class SignedRow : IRow<Line>
    {
        private readonly Gtk.Label _sign = Widgets.Text("", wraps: false).Styled("row-sign");
        private readonly Gtk.Image[] _colors = [.. Enumerable.Range(0, 3).Select(_ => Gtk.Image.New().Styled("swatch"))];
        private readonly Gtk.Label _text = Widgets.Text("");

        public SignedRow()
        {
            _text.Hexpand = true;
            Array.ForEach(_colors, c => c.Valign = Gtk.Align.Center);
            Widget = Widgets.Row(6, [_sign, .. _colors, _text]).Margin(6, 3);
        }

        public Gtk.Widget Widget { get; }

        public void Show(Line line)
        {
            _text.SetText(line.Text);
            var sign = string.Concat(line.Signs.Select(s => s.Text));
            _sign.SetText(sign);
            _sign.Visible = sign.Length > 0;
            var colors = line.Signs.Select(s => s.Color).OfType<Rgb>().ToList();
            foreach (var (i, image) in _colors.Index())
            {
                image.Visible = i < colors.Count;
                if (i < colors.Count)
                {
                    image.SetFromPaintable(Pictures.Of(colors[i]));
                }
            }
        }
    }
}
