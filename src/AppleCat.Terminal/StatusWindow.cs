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
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>
/// The first window, which is there before any network is. It shows what AppleCat says and what comes
/// from every server, so a network has no window of its own here.
/// </summary>
/// <remarks>
/// The core knows no conversation without a network. So there is one behind this window that is in no
/// list, isn't saved and is never connected to.
/// </remarks>
internal sealed class StatusWindow
{
    public const string Name = "(status)";

    private readonly ChatApp _app;
    private readonly ConditionalWeakTable<ChatLine, ChatNetwork> _origins = [];
    private readonly Dictionary<ChatNetwork, NotifyCollectionChangedEventHandler> _watched = [];

    public StatusWindow(ChatApp app)
    {
        _app = app;
        var nowhere = app.AddNetwork(new NetworkConfig { Name = Name, ConnectAtStart = false });
        app.Networks.Remove(nowhere);
        app.Settings.Networks.Remove(nowhere.Config);
        Window = nowhere.Server;

        // Those of the core are other ones, as every network has a buffer there.
        app.Numbering = () => Numbered;
        foreach (var network in app.Networks)
        {
            Watch(network);
        }

        app.Networks.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Move)
            {
                return;
            }

            foreach (ChatNetwork network in e.OldItems ?? Array.Empty<ChatNetwork>())
            {
                if (_watched.Remove(network, out var handler))
                {
                    network.Server.Lines.CollectionChanged -= handler;
                }
            }

            foreach (ChatNetwork network in e.NewItems ?? Array.Empty<ChatNetwork>())
            {
                Watch(network);
            }
        };
    }

    public Conversation Window { get; }

    /// <summary>The networks in use, each of which can be the one that commands go to from here.</summary>
    public IReadOnlyList<ChatNetwork> Networks => [.. _app.Networks.Where(n => n.IsShown)];

    /// <summary>The window that a conversation of the core is shown in.</summary>
    public Conversation ViewOf(Conversation? conversation) => conversation is null or { IsStatus: true } ? Window : conversation.Buffer;

    /// <summary>
    /// The windows by number. This one is the first, and the others fill the places after it, except
    /// for those that the user gave a number.
    /// </summary>
    public IReadOnlyList<Conversation?> Numbered
    {
        get
        {
            var all = _app.Conversations.Where(c => !c.IsStatus).ToList();
            var fixedOnes = new Dictionary<int, Conversation>();
            foreach (var one in all.Where(c => c.Number > 1))
            {
                fixedOnes.TryAdd(one.Number, one);
            }

            var rest = new Queue<Conversation>(all.Where(c => !fixedOnes.ContainsValue(c)));
            var numbered = new List<Conversation?> { Window };
            while (rest.Count > 0 || fixedOnes.Count > 0)
            {
                numbered.Add(fixedOnes.Remove(numbered.Count + 1, out var here) ? here : rest.TryDequeue(out var next) ? next : null);
            }

            return numbered;
        }
    }

    /// <summary>The window so many places away, going round at the ends.</summary>
    public Conversation Neighbor(Conversation from, int step)
    {
        var all = Numbered.OfType<Conversation>().ToList();
        return all[(((Math.Max(0, all.IndexOf(from)) + step) % all.Count) + all.Count) % all.Count];
    }

    /// <summary>Moves a window to another number, and those between the two places by one. False when it is there already.</summary>
    public bool Move(Conversation window, int to)
    {
        var all = Numbered.ToList();
        var from = all.IndexOf(window);
        to = Math.Clamp(to - 1, 1, 998);
        if (from < 1 || from == to)
        {
            return false;
        }

        if (to >= all.Count)
        {
            _app.SetNumber(window, to + 1);
            return true;
        }

        all.RemoveAt(from);
        all.Insert(to, window);
        KeepNumbers(all);
        return true;
    }

    /// <summary>Every window keeps the number that it has here, where the networks have none.</summary>
    public void KeepNumbers() => KeepNumbers(Numbered);

    private void KeepNumbers(IReadOnlyList<Conversation?> all)
    {
        foreach (var (index, window) in all.Index())
        {
            if (window is not null && window != Window)
            {
                _app.SetNumber(window, index + 1);
            }
        }
    }

    public int UnreadOf(Conversation window) => window == Window ? Networks.Sum(n => n.Server.Unread) : window.Unread;

    public int MentionsOf(Conversation window) => window == Window ? Networks.Sum(n => n.Server.Mentions) : window.Mentions;

    /// <summary>The other windows with something unread, and those first that want the user.</summary>
    public IReadOnlyList<(int Number, Conversation Window, bool WantsUser)> Unread(Conversation open) => [.. Numbered.Index()
        .Where(w => w.Item is { } one && one != open && UnreadOf(one) + MentionsOf(one) > 0)
        .OrderBy(w => MentionsOf(w.Item!) == 0)
        .Select(w => (w.Index + 1, w.Item!, MentionsOf(w.Item!) > 0))];

    /// <summary>The same as text, such as "4 bob!, 3 #cats". Empty for none.</summary>
    public string Activity(Conversation open) => string.Join(", ", Unread(open).Select(w => $"{w.Number} {w.Window.Title}{(w.WantsUser ? "!" : "")}"));

    /// <summary>The user sees all of it here, whichever network it is from.</summary>
    public void MarkRead()
    {
        foreach (var server in Networks.Select(n => n.Server).Where(s => s.Unread + s.Mentions > 0))
        {
            server.MarkAllRead();
        }
    }

    /// <summary>The network that a line here is from. For one of AppleCat's own, there is none.</summary>
    public ChatNetwork? NetworkOf(ChatLine line) => _origins.TryGetValue(line, out var network) ? network : null;

    /// <summary>The name to put before a line, when it could be from more than one network.</summary>
    public string OriginOf(ChatLine line) =>
        NetworkOf(line) is { } network && (line.Level & Levels.ClientCrap) == Levels.None && Networks.Count > 1 ? network.Title : "";

    /// <summary>Adds a line of AppleCat's own.</summary>
    public void Print(string text) => Window.Network.Print(Window, LineKind.Info, Levels.ClientNotice, text);

    private void Watch(ChatNetwork network)
    {
        void OnLines(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                // The user cleared it.
                Window.Lines.Clear();
                return;
            }

            if (e is { Action: NotifyCollectionChangedAction.Add, NewItems: { } added })
            {
                foreach (ChatLine line in added)
                {
                    Take(line, network);
                }
            }
        }

        network.Server.Lines.CollectionChanged += OnLines;
        _watched[network] = OnLines;
    }

    private void Take(ChatLine line, ChatNetwork network)
    {
        // Each server has its own new days, and one of them is enough.
        if (line.Kind == LineKind.NewMessages
            || (line.Kind == LineKind.Day && Window.Lines.Any(l => l.Kind == LineKind.Day && l.Time.ToLocalTime().Date == line.Time.ToLocalTime().Date)))
        {
            return;
        }

        _origins.AddOrUpdate(line, network);
        Window.Lines.Add(line);
        while (Window.Lines.Count > Math.Max(100, _app.Preferences.ScrollbackLines))
        {
            Window.Lines.RemoveAt(0);
        }
    }
}
