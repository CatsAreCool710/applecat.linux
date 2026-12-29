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
namespace AppleCat.Linux;

/// <summary>Where the user is right now, seen from AppleCat.</summary>
public enum Place
{
    /// <summary>In AppleCat.</summary>
    Here,

    /// <summary>In another window of tmux or GNU Screen, in the terminal that AppleCat is in too.</summary>
    Window,

    /// <summary>In another window of the desktop.</summary>
    Desktop,

    /// <summary>On a console with text, and AppleCat isn't there.</summary>
    Console,

    /// <summary>Somewhere else, while tmux or GNU Screen is on no terminal at all.</summary>
    Detached,
}
