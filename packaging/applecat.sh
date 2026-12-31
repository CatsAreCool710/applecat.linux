#!/bin/sh
#
# AppleCat, an accessible IRC client for Linux
# Copyright (C) 2026 Jeremiah Ticket
#
# This program is free software: you can redistribute it and/or modify it under
# the terms of the GNU General Public License as published by the Free Software
# Foundation, either version 3 of the License, or (at your option) any later
# version.
#
# This program is distributed in the hope that it will be useful, but WITHOUT ANY
# WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
# PARTICULAR PURPOSE. See the GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License along with
# this program. If not, see <https://www.gnu.org/licenses/>.
#
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Starts AppleCat: its window on a desktop, and AppleCat for the terminal where there is none. When
# only one of the two is installed, it is that one. The window's program finds out by itself whether
# there is a desktop, and goes on in the terminal without one.
here=$(dirname "$(readlink -f "$0")")
desktop=$here/../lib/applecat/applecat
if [ -x "$desktop" ]; then
    exec "$desktop" "$@"
elif [ -x "$here/applecat-cli" ]; then
    exec "$here/applecat-cli" "$@"
fi
echo "AppleCat isn't installed completely. Install applecat for the desktop, or applecat-cli for the terminal." >&2
exit 127
