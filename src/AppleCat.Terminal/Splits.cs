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

namespace AppleCat.Terminal;

/// <summary>A part of the screen, in cells.</summary>
internal readonly record struct Area(int X, int Y, int Width, int Height)
{
    public bool Has(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>Where one is from another.</summary>
internal enum Side
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>One of the parts that the screen is split in. It shows a window.</summary>
internal sealed class Pane
{
    /// <summary>What it shows, or null as long as that isn't there.</summary>
    public Conversation? Shown { get; set; }

    /// <summary>What it showed the last time, until that is there again.</summary>
    public (string Network, string Name)? Awaited { get; set; }

    /// <summary>Going to another window doesn't change what is in this one.</summary>
    public bool IsStuck { get; set; }

    /// <summary>
    /// The line at the top and how many of its rows are above that, when the user went back. Null at the end,
    /// where new lines come in. What comes before the first line has none.
    /// </summary>
    public (ChatLine? Line, int Row)? Top
    {
        get;
        set
        {
            field = value;
            if (value is null)
            {
                Answer = null;
                Pending = null;
                Notice = "";
                _waiting = 0;
                HintRows = 0;
            }
        }
    }

    /// <summary>The same for what was drawn last, wherever the user is.</summary>
    public (ChatLine? Line, int Row) Drawn { get; set; }

    /// <summary>How many lines there are below those that were drawn.</summary>
    public int Below { get; set; }

    public (ChatLine? Line, int Row)? Pending { get; set; }

    /// <summary>The rows of a long answer in its block, up to but not including End.</summary>
    public (ChatLine? Line, int First, int End)? Answer { get; set; }

    public string Notice { get; set; } = "";

    public int HintRows { get; set; }

    private int _waiting;
    private long _toldAt;

    /// <summary>Keep the row still between reminders. A message for the user comes through at once.</summary>
    public bool Arrived(TimeProvider clock, string urgent = "")
    {
        if (Top is null)
        {
            return false;
        }

        if (++_waiting > 1 && urgent.Length == 0 && clock.GetElapsedTime(_toldAt) < TimeSpan.FromSeconds(10))
        {
            return false;
        }

        _toldAt = clock.GetTimestamp();
        Notice = $"{Wording.Count(_waiting, "new message", "new messages")} below, Ctrl+End goes there"
            + (urgent.Length == 0 ? "" : ". " + urgent);
        return true;
    }

    /// <summary>How many rows of messages were drawn.</summary>
    public int Rows { get; set; } = 1;

    /// <summary>The first nick that is shown at the side.</summary>
    public int FirstNick { get; set; }

    public Area Place { get; set; }
}

/// <summary>What is saved about a pane, or about the two halves of a split.</summary>
internal sealed record SavedSplit
{
    public string Network { get; init; } = "";

    public string Name { get; init; } = "";

    public bool IsStuck { get; init; }

    public bool IsActive { get; init; }

    public bool IsBeside { get; init; }

    public double Part { get; init; }

    public SavedSplit? First { get; init; }

    public SavedSplit? Second { get; init; }
}

/// <summary>How the screen is split. Each part can be split again, into two above each other or beside each other.</summary>
internal sealed class Splits
{
    /// <summary>With less, nothing useful fits in it.</summary>
    public const int LeastHeight = 3;
    public const int LeastWidth = 20;

    private sealed class Node
    {
        public Node? Parent;
        public Pane? Pane;
        public Node First = null!;
        public Node Second = null!;
        public bool IsBeside;
        public double Part = 0.5;

        public IEnumerable<Pane> Panes => Pane is { } one ? [one] : First.Panes.Concat(Second.Panes);

        /// <summary>What this whole part needs, counting the lines between panes beside each other.</summary>
        public int Least(bool beside)
        {
            if (Pane is not null)
            {
                return beside ? LeastWidth : LeastHeight;
            }

            var (first, second) = (First.Least(beside), Second.Least(beside));
            return beside == IsBeside ? first + second + (beside ? 1 : 0) : Math.Max(first, second);
        }

        public int Share(int all, int wanted) => Math.Clamp(wanted, First.Least(IsBeside), all - Second.Least(IsBeside));

        /// <summary>How many share the room that way.</summary>
        public int CountOf(bool isBeside) => Pane is not null || IsBeside != isBeside ? 1 : First.CountOf(isBeside) + Second.CountOf(isBeside);
    }

    private Node _root;

    public Splits()
    {
        Active = new();
        _root = new() { Pane = Active };
    }

    public Pane Active { get; set; }

    public int WidthNeeded => IsZoomed ? LeastWidth : _root.Least(true);

    /// <summary>Only the active one is shown, across all of the screen.</summary>
    public bool IsZoomed { get; set; }

    /// <summary>From the first at the top to the last at the bottom.</summary>
    public IReadOnlyList<Pane> All => [.. _root.Panes];

    /// <summary>The lines between those beside each other, from the last time they were placed.</summary>
    public List<Area> Lines { get; } = [];

    /// <summary>Splits the active one. The new one comes after it and becomes the active one.</summary>
    public Pane Split(bool isBeside)
    {
        var node = NodeOf(Active);
        var pane = new Pane();
        node.First = new() { Pane = Active, Parent = node };
        node.Second = new() { Pane = pane, Parent = node };
        (node.Pane, node.IsBeside, node.Part) = (null, isBeside, 0.5);
        (Active, IsZoomed) = (pane, false);
        return pane;
    }

    /// <summary>Takes one away, and what was beside it gets the room. False for the only one.</summary>
    public bool Remove(Pane pane)
    {
        if (NodeOf(pane) is not { Parent: { } parent } node)
        {
            return false;
        }

        var all = All.ToList();
        var other = parent.First == node ? parent.Second : parent.First;
        (parent.Pane, parent.First, parent.Second, parent.IsBeside, parent.Part) = (other.Pane, other.First, other.Second, other.IsBeside, other.Part);
        if (parent.Pane is null)
        {
            (parent.First.Parent, parent.Second.Parent) = (parent, parent);
        }

        if (Active == pane)
        {
            Active = all[Math.Max(0, all.IndexOf(pane) - 1)] is var before && before != pane ? before : all[1];
        }

        IsZoomed = false;
        return true;
    }

    /// <summary>Only the active one is left.</summary>
    public void RemoveOthers()
    {
        _root = new() { Pane = Active };
        IsZoomed = false;
    }

    /// <summary>Gives each its place. Where not all of them fit, only the active one has one.</summary>
    /// <returns>Whether all fit.</returns>
    public bool Arrange(Area area)
    {
        Lines.Clear();
        foreach (var pane in All)
        {
            pane.Place = default;
        }

        if (!IsZoomed && (_root.Pane is not null || (area.Width >= WidthNeeded && area.Height >= _root.Least(false))) && Place(_root, area))
        {
            return true;
        }

        Lines.Clear();
        foreach (var pane in All)
        {
            pane.Place = default;
        }

        Active.Place = area;
        return IsZoomed || _root.Pane is not null;
    }

    private bool Place(Node node, Area area)
    {
        if (node.Pane is { } pane)
        {
            pane.Place = area;
            return node == _root || area is { Width: >= LeastWidth, Height: >= LeastHeight };
        }

        if (node.IsBeside)
        {
            var width = node.Share(area.Width - 1, (int)Math.Round((area.Width - 1) * node.Part));
            Lines.Add(new(area.X + width, area.Y, 1, area.Height));
            return Place(node.First, area with { Width = width })
                && Place(node.Second, area with { X = area.X + width + 1, Width = area.Width - width - 1 });
        }

        var height = node.Share(area.Height, (int)Math.Round(area.Height * node.Part));
        return Place(node.First, area with { Height = height }) && Place(node.Second, area with { Y = area.Y + height, Height = area.Height - height });
    }

    /// <summary>Makes one so many cells larger, or smaller. False when nothing beside it can give or take them.</summary>
    public bool Grow(Pane pane, int cells, bool isWider)
    {
        var node = NodeOf(pane);
        while (node.Parent is { } parent && parent.IsBeside != isWider)
        {
            node = parent;
        }

        if (node.Parent is not { } split || IsZoomed || All.Any(p => p.Place.Width == 0))
        {
            return false;
        }

        int SizeOf(Node of) => of.Panes.Select(p => isWider ? p.Place.X + p.Place.Width : p.Place.Y + p.Place.Height).Max() - of.Panes.Select(p => isWider ? p.Place.X : p.Place.Y).Min();
        var (first, second) = (SizeOf(split.First), SizeOf(split.Second));
        var all = first + second;
        cells = Math.Clamp(cells, -all, all);
        var wanted = split.Share(all, first + (split.First == node ? cells : -cells));
        if (wanted == first)
        {
            return false;
        }

        split.Part = (double)wanted / all;
        return true;
    }

    /// <summary>
    /// What the mouse takes hold of at a place: the line between two beside each other, or the title of one
    /// that has another below. Gives what moves it to a column or row, or null for no such place.
    /// </summary>
    public Action<int, int>? Grip(int x, int y)
    {
        Action<int, int>? Of(Node node)
        {
            if (node.Pane is not null)
            {
                return null;
            }

            var (first, second) = (RoomOf(node.First), RoomOf(node.Second));
            var isHere = node.IsBeside ? x == first.X + first.Width && y >= first.Y && y < first.Y + first.Height
                : y == first.Y + first.Height - 1 && x >= first.X && x < first.X + first.Width;

            // Below each other, a line further down can be the title of one of several beside each other, or cross a line between those.
            return Of(node.First) ?? Of(node.Second) ?? (!isHere ? null : (toX, toY) =>
                Give(node, node.IsBeside ? toX - first.X : toY - first.Y + 1, first, second));
        }

        var shown = All;
        if (IsZoomed || shown.Any(p => p.Place.Width == 0) || Of(_root) is not { } move)
        {
            return null;
        }

        return (toX, toY) =>
        {
            // A buffer can close while the user has hold of the line.
            if (!IsZoomed && shown.SequenceEqual(All))
            {
                move(toX, toY);
            }
        };
    }

    /// <summary>The first half gets so many cells, as far as there is room.</summary>
    private static void Give(Node split, int cells, Area first, Area second)
    {
        var all = split.IsBeside ? first.Width + second.Width : first.Height + second.Height;
        split.Part = (double)split.Share(all, cells) / all;
    }

    private static Area RoomOf(Node node)
    {
        var places = node.Panes.Select(p => p.Place).ToList();
        var (x, y) = (places.Min(p => p.X), places.Min(p => p.Y));
        return new(x, y, places.Max(p => p.X + p.Width) - x, places.Max(p => p.Y + p.Height) - y);
    }

    /// <summary>All get the same room.</summary>
    public void Balance()
    {
        static void Even(Node node)
        {
            if (node.Pane is null)
            {
                node.Part = (double)node.First.CountOf(node.IsBeside) / node.CountOf(node.IsBeside);
                Even(node.First);
                Even(node.Second);
            }
        }

        Even(_root);
    }

    /// <summary>The one that is next in that direction, or null.</summary>
    public Pane? Neighbor(Side side)
    {
        var here = Active.Place;
        var (x, y) = (here.X + (here.Width / 2), here.Y + (here.Height / 2));
        return All.Where(p => p != Active && p.Place.Width > 0 && side switch
        {
            Side.Up => p.Place.Y + p.Place.Height <= here.Y,
            Side.Down => p.Place.Y >= here.Y + here.Height,
            Side.Left => p.Place.X + p.Place.Width <= here.X,
            _ => p.Place.X >= here.X + here.Width,
        })
            .MinBy(p => (Away(p.Place.X, p.Place.Width, x), Away(p.Place.Y, p.Place.Height, y)) is var (wide, high) && side is Side.Up or Side.Down ? high + (wide * 1000) : wide + (high * 1000));

        static int Away(int start, int length, int from) => from < start ? start - from : from >= start + length ? from - start - length + 1 : 0;
    }

    /// <summary>The next one that counts, or the one before, going round at the ends. The active one when no other does.</summary>
    /// <param name="step">1 or -1.</param>
    public Pane Next(int step, Func<Pane, bool> counts)
    {
        var all = All.ToList();
        var at = all.IndexOf(Active);
        do
        {
            at = (at + step + all.Count) % all.Count;
        }
        while (all[at] != Active && !counts(all[at]));
        return all[at];
    }

    public SavedSplit Save(Func<Pane, (string Network, string Name)> nameOf)
    {
        SavedSplit Of(Node node) => node.Pane is { } pane
            ? nameOf(pane) is var (network, name) ? new() { Network = network, Name = name, IsStuck = pane.IsStuck, IsActive = pane == Active } : new()
            : new() { IsBeside = node.IsBeside, Part = Math.Round(node.Part, 3), First = Of(node.First), Second = Of(node.Second) };
        return Of(_root);
    }

    public static Splits Load(SavedSplit? saved)
    {
        var splits = new Splits();
        if (saved is not null)
        {
            Pane? active = null;
            Node Of(SavedSplit from, Node? parent)
            {
                var node = new Node { Parent = parent };
                if (from is { First: { } first, Second: { } second })
                {
                    (node.IsBeside, node.Part) = (from.IsBeside, double.IsFinite(from.Part) ? Math.Clamp(from.Part, 0.05, 0.95) : 0.5);
                    (node.First, node.Second) = (Of(first, node), Of(second, node));
                }
                else
                {
                    var known = from.Name is { Length: > 0 } && (from.Network is { Length: > 0 } || (from.Network == "" && from.Name == StatusWindow.Name));
                    node.Pane = new() { Awaited = known ? (from.Network, from.Name) : null, IsStuck = from.IsStuck };
                    active = from.IsActive ? node.Pane : active;
                }

                return node;
            }

            splits._root = Of(saved, null);
            splits.Active = active ?? splits._root.Panes.First();
        }

        return splits;
    }

    private Node NodeOf(Pane pane)
    {
        static Node? Find(Node node, Pane pane) => node.Pane is { } one ? one == pane ? node : null : Find(node.First, pane) ?? Find(node.Second, pane);
        return Find(_root, pane) ?? throw new ArgumentException("It isn't on the screen", nameof(pane));
    }
}
