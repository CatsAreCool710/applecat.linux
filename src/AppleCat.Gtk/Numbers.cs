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

namespace AppleCat.Desktop;

/// <summary>Which one of how many each row is, as a screen reader says it.</summary>
internal sealed class Numbers(Func<IReadOnlyList<int>> read)
{
    private IReadOnlyList<(int At, int Of)>? _current;

    public IReadOnlyList<(int At, int Of)> Current => _current ??= Of(read());

    public void Changed() => _current = null;

    /// <summary>Counts each row among those that belong to the same one.</summary>
    /// <param name="levels">How deep each is, with 1 for the top, or 0 for one that only divides the others and isn't counted.</param>
    public static IReadOnlyList<(int At, int Of)> Of(IReadOnlyList<int> levels)
    {
        // Under -1 are those at the top.
        var above = new List<int> { -1 };
        var counts = new Dictionary<int, int>();
        var all = new (int At, int Under)[levels.Count];
        for (var i = 0; i < levels.Count; i++)
        {
            if (levels[i] == 0)
            {
                continue;
            }

            var level = Math.Min(levels[i], above.Count);
            above.RemoveRange(level, above.Count - level);
            var under = above[^1];
            all[i] = (counts[under] = counts.GetValueOrDefault(under) + 1, under);
            above.Add(i);
        }

        return [.. all.Select(a => a.At == 0 ? (0, 0) : (a.At, counts[a.Under]))];
    }
}
