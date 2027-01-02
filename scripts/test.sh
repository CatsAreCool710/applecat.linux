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
# On a Mac, those of what only Linux has are left out.
# They open no window, make no sound, and use none of the desktop's services.
set -eu
cd "$(dirname "$0")/.."

# --system uses the copy of SQLite that comes with Linux.
system=
if [ "${1:-}" = --system ]; then
    system=-p:AppleCatSystemSqlite=tests
    shift
fi

# Leaves nothing running afterwards. To keep some of the computer free, set how many
# things are built at once: git config applecat.jobs 4
export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
quiet="${jobs:+-maxcpucount:$jobs} -p:UseSharedCompilation=false -verbosity:quiet -nologo $system"
apart="env -u DISPLAY -u WAYLAND_DISPLAY -u SSH_CONNECTION -u SSH_CLIENT -u SSH_TTY PULSE_SERVER=unix:/nonexistent PIPEWIRE_REMOTE=/nonexistent DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent LC_ALL=C.UTF-8"

if [ "$(uname -s)" = Linux ] || [ "$(uname -s)" = Darwin ]; then
    # shellcheck disable=SC2086 # Several options.
    dotnet build tests/AppleCat.Tests --configuration Release $quiet
    # shellcheck disable=SC2086 # Several words.
    exec $apart dotnet tests/AppleCat.Tests/bin/Release/net11.0/AppleCat.Tests.dll "$@"
fi

# With lock files of its own, or the ones in git would get this one system added to them.
folder=tests/AppleCat.Tests/bin/linux${system:+-system}
# shellcheck disable=SC2086 # Several options.
dotnet publish tests/AppleCat.Tests --configuration Release --runtime linux-x64 --self-contained --output "$folder" -p:NuGetLockFilePath=obj/linux.lock.json $quiet
export MSYS_NO_PATHCONV=1
cores=$(git config --get applecat.cores || true)
# shellcheck disable=SC2086 # Several words.
exec wsl.exe -e ${cores:+taskset -c $cores} nice -n 19 $apart "$folder/AppleCat.Tests" "$@"
