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
# Runs every test. They need Linux, so on Windows they run in WSL, where nothing has to be installed for it.
# They open no window, make no sound, and use none of the desktop's services.
set -eu
cd "$(dirname "$0")/.."

export MSBUILDDISABLENODEREUSE=1
quiet="-maxcpucount:3 -p:UseSharedCompilation=false -verbosity:quiet -nologo"
apart="env -u DISPLAY -u WAYLAND_DISPLAY PULSE_SERVER=unix:/nonexistent PIPEWIRE_REMOTE=/nonexistent DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent LC_ALL=C.UTF-8"

if [ "$(uname -s)" = Linux ]; then
    # shellcheck disable=SC2086 # Several options.
    dotnet build tests/AppleCat.Tests --configuration Release $quiet
    # shellcheck disable=SC2086 # Several words.
    exec $apart dotnet tests/AppleCat.Tests/bin/Release/net11.0/AppleCat.Tests.dll "$@"
fi

folder=tests/AppleCat.Tests/bin/linux
# shellcheck disable=SC2086 # Several options.
dotnet publish tests/AppleCat.Tests --configuration Release --runtime linux-x64 --self-contained --output "$folder" $quiet
export MSYS_NO_PATHCONV=1
# shellcheck disable=SC2086 # Several words.
exec wsl.exe -e taskset -c 0-2 nice -n 10 $apart "$folder/AppleCat.Tests" "$@"
