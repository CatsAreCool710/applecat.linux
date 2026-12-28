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

namespace AppleCat.Terminal;

/// <summary>
/// Which key does what, for the list of shortcuts. It is filled as the keys are bound, so it can't name
/// one that was given to something else: when two want the same key, the last has it.
/// </summary>
internal sealed class WorkingKeys
{
    private const string Window = "conversation_";

    private readonly List<(TerminalKey Key, string Id, string About)> _all = [];

    /// <summary>What a terminal sends, with the place in the list of what it is for.</summary>
    private readonly Dictionary<string, int> _has = [];

    /// <param name="id">The action, or empty for a command.</param>
    public void Add(TerminalKey? key, string id, string about)
    {
        foreach (var sequence in key?.Sequences ?? [])
        {
            _has[sequence] = _all.Count;
        }

        if (key is not null)
        {
            _all.Add((key, id, about));
        }
    }

    /// <summary>Something that isn't in the list has these.</summary>
    public void Take(params ReadOnlySpan<string> sequences)
    {
        foreach (var sequence in sequences)
        {
            _has.Remove(sequence);
        }
    }

    /// <summary>A line for each thing that has a key.</summary>
    public IEnumerable<string> Lines()
    {
        var working = _all.Where((k, at) => k.Key.Sequences.Any(s => _has.GetValueOrDefault(s, -1) == at)).ToList();
        var windows = working.Where(k => k.Id.StartsWith(Window, StringComparison.Ordinal)).ToList();
        if (Enumerable.Range(1, 10).All(i => windows.Exists(k => k.Id == Window + i && k.Key.Name == $"Alt+{i % 10}")))
        {
            yield return "Alt+1 to Alt+0: The first ten windows. The first is the status window";
            windows.Clear();
        }

        foreach (var key in windows)
        {
            yield return $"{key.Key.Name}: {key.About}{(key.Id == Window + "1" ? ", which is the status window" : "")}";
        }

        foreach (var same in working.Where(k => !k.Id.StartsWith(Window, StringComparison.Ordinal)).GroupBy(k => k.Id.Length > 0 ? k.Id : "/" + k.Key.Name))
        {
            yield return $"{string.Join(" or ", same.Select(k => k.Key.Name))}: {same.First().About}";
        }
    }
}
