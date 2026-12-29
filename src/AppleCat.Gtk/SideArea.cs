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
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// The messages with the buffer list and the nick list at their sides, and between them what makes the
/// lists wider. Where there is no room for a list it goes away, until the user goes to it with a key.
/// </summary>
internal sealed class SideArea : OwnLayout
{
    private readonly ChatApp _app;
    private readonly Action<string> _say;
    private readonly Gtk.Widget _area;
    private readonly List _tree;
    private readonly List _people;
    private int _width;

    /// <summary>One that has no room, and that the user goes to anyway. It is there as long as they are in it.</summary>
    private List? _asked;

    /// <param name="widest">How wide the list would have to be for its longest name.</param>
    public SideArea(ChatApp app, Action<string> say, Gtk.Widget area, (Gtk.Widget Box, Func<int> Widest) tree, (Gtk.Widget Box, Func<int> Widest) people)
    {
        (_app, _say, _area) = (app, say, area);
        _tree = new(this, tree.Box, tree.Widest, isTree: true);
        _people = new(this, people.Box, people.Widest, isTree: false);

        foreach (var part in new[] { _tree.Box, area, _people.Box, _tree.Sizer.Widget, _people.Sizer.Widget })
        {
            Widget.Append(part);
        }
    }

    /// <summary>The lists that the user wants to see here, whether there is room for them or not.</summary>
    public (bool Tree, bool People) Wants
    {
        get => (_tree.IsWanted, _people.IsWanted);
        set => (_tree.IsWanted, _people.IsWanted) = value;
    }

    /// <summary>What the lists have of the width now, or 0 for one that isn't seen.</summary>
    public (int Tree, int People) Widths => (_tree.Given, _people.Given);

    private double Scale => SplitArea.ScaleOf(_app.Preferences);

    /// <summary>Goes to a list with a key, also when it has no room. It stays until the user leaves it.</summary>
    public void BringOut(bool isTree, Action focus)
    {
        _asked = isTree ? _tree : _people;
        Lay();
        focus();
        _asked = null;
    }

    /// <summary>Makes the lists that the user wants as wide as their longest name. What to say then, or nothing when there are none.</summary>
    public string FitToNames()
    {
        List<string> said = [];
        foreach (var list in new[] { _tree, _people }.Where(l => l.IsWanted))
        {
            Sides.Keep(_app.Preferences, list.IsTree, WidestOf(list));
            Lay();
            said.Add($"{Sides.NameOf(list.IsTree)}, {Told(list)}");
        }

        _app.SaveSoon();
        return string.Join(". ", said);
    }

    public override void Lay()
    {
        var (tree, people) = Fit();
        _tree.Give(tree);
        _people.Give(people);
        NameSizers();
        Widget.QueueResize();
    }

    protected override (int Least, int Natural) Measure(Gtk.Orientation way, int room)
    {
        var lists = new[] { _tree, _people }.Where(l => l.Box.Visible).ToList();
        if (way == Gtk.Orientation.Horizontal)
        {
            _area.Measure(way, -1, out var its, out var usual, out _, out _);

            // Lists that can go away don't keep the window from getting narrower, or it would never be known.
            var beside = _app.Preferences.HidesListsWhenNarrow ? 0 : lists.Sum(l => LeastOf(l.Box, way) + SplitLook.Between);
            return (its + beside, Math.Max(its, usual) + lists.Sum(l => l.Given + SplitLook.Between));
        }

        var at = room > 0 ? PlacesIn(room) : default;
        var (least, natural) = (0, 0);
        foreach (var (part, across) in lists.Select(l => (l.Box, l.IsTree ? at.Tree : at.People)).Append((_area, at.Area)))
        {
            // GTK asks for less than a part can be, to find out. It must not be passed on.
            part.Measure(way, room > 0 ? Math.Max(across, LeastOf(part, Gtk.Orientation.Horizontal)) : -1, out var its, out var usual, out _, out _);
            (least, natural) = (Math.Max(least, its), Math.Max(natural, usual));
        }

        return (least, natural);
    }

    protected override void Allocate(int width, int height)
    {
        _width = width;
        var (tree, people) = Fit();
        if ((int)tree != _tree.Given || (int)people != _people.Given)
        {
            LaySoon();
        }

        var at = PlacesIn(width);
        Put(_area, at.AreaAt, at.Area);
        foreach (var (list, x, size, edge) in new[] { (_tree, at.TreeAt, at.Tree, at.TreeSizerAt), (_people, at.PeopleAt, at.People, at.PeopleSizerAt) })
        {
            if (list.Box.Visible)
            {
                Put(list.Box, x, size);

                // Tab goes by where the middle of each is, from the top. A little lower than the others makes these the last ones.
                Place(list.Sizer.Widget, edge, 0, SplitLook.Between, height + 2);
            }
        }

        void Put(Gtk.Widget part, int x, int size) => Place(part, x, 0, size, height);
    }

    private SidePlaces PlacesIn(int width) => Sides.Lay(width, _tree.Given, _people.Given, _app.Preferences.TreeSide, _app.Preferences.NickListSide);

    private (double Tree, double People) Fit()
    {
        double Wanted(List list) => !list.IsWanted ? 0 : list.Dragged ?? (list.IsTree ? _app.Preferences.TreeWidth : _app.Preferences.NickListWidth);
        bool Keeps(List list) => list.IsWanted && (_asked == list || list.Box.HasFocusWithin());
        var middle = Math.Max(SplitLook.LeastWidth * Scale, LeastOf(_area, Gtk.Orientation.Horizontal));
        return Sides.Fit(_width, Wanted(_tree), Wanted(_people), middle, Scale, _app.Preferences.HidesListsWhenNarrow, Keeps(_tree), Keeps(_people));
    }

    /// <summary>Never more than half of the window.</summary>
    private double WidestOf(List list) => Math.Min(list.Widest(), _width > 0 ? _width / 2 : int.MaxValue);

    private static string Told(List list) => list.Given.ToString(CultureInfo.CurrentCulture);

    private void Resize(List list, double width)
    {
        Sides.Keep(_app.Preferences, list.IsTree, width);
        _app.SaveSoon();
        Lay();
        _say(Told(list));
    }

    /// <summary>The width is in the name for whoever comes to them. While one has the keyboard, only what changes is said.</summary>
    private void NameSizers()
    {
        foreach (var list in new[] { _tree, _people }.Where(l => !l.Sizer.Widget.HasFocus))
        {
            Widgets.SetName(list.Sizer.Widget, $"{Sides.NameOf(list.IsTree)}, {Told(list)}");
        }
    }

    /// <summary>A list, and what is between it and the messages.</summary>
    private sealed class List
    {
        private readonly SideArea _owner;

        public List(SideArea owner, Gtk.Widget box, Func<int> widest, bool isTree)
        {
            (_owner, Box, Widest, IsTree) = (owner, box, widest, isTree);
            Box.WidthRequest = isTree ? Sides.LeastTree : Sides.LeastPeople;
            Box.Visible = Sizer.Widget.Visible = false;
            Sizer.Turn(isBelow: false);
            Sizer.Stepped += by => owner.Resize(this, Sides.Step(Given, by, Side));
            Sizer.Entered += () => owner.Resize(this, owner.WidestOf(this));
            Sizer.Left += owner.NameSizers;
            Sizer.Dragged += by =>
            {
                // It can be moved as far as the messages have what they need.
                Dragged = Math.Max(isTree ? Sides.LeastTree : Sides.LeastPeople, Given + (Side == Side.Left ? by.X : -by.X));
                owner.Lay();
            };
            Sizer.DragEnded += () =>
            {
                if (Dragged is not null)
                {
                    Sides.Keep(owner._app.Preferences, isTree, Given);
                    owner._app.SaveSoon();
                }

                Dragged = null;
                owner.Lay();
            };
            var focus = Gtk.EventControllerFocus.New();
            focus.OnLeave += (_, _) => Widgets.Later(owner.Lay);
            Box.AddController(focus);
        }

        public Gtk.Widget Box { get; }

        public SplitSizer Sizer { get; } = new();

        public Func<int> Widest { get; }

        public bool IsTree { get; }

        public bool IsWanted { get; set; }

        public int Given { get; private set; }

        /// <summary>Its width while the mouse moves its edge.</summary>
        public double? Dragged { get; private set; }

        private Side Side => Sides.SideOf(_owner._app.Preferences, IsTree);

        public void Give(double width)
        {
            Given = (int)width;
            Box.Visible = Sizer.Widget.Visible = width > 0;
        }
    }
}
