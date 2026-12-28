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
# Unpacks and installs what scripts/pack.sh made, in a folder of its own, asks each program for
# its version, and uninstalls it. Opens no window.
set -eu
cd "$(dirname "$0")/.."

scripts/try-install.sh

place=$(mktemp -d)
trap 'rm -rf "$place"' EXIT
for file in artifacts/release/*.tar.gz; do
    tar -xzf "$file" -C "$place"
    folder=$place/$(basename "$file" .tar.gz)
    case $(basename "$file") in
        applecat-cli-*) name=applecat-cli ;;
        *) name=applecat ;;
    esac
    "$folder/install.sh" "$place/there"
    "$place/there/bin/$name" --version
    mkdir -m 700 "$place/there/lib/$name/Data"
    "$folder/install.sh" "$place/there"
    "$folder/install.sh" --uninstall "$place/there"
    # The desktop's own lists stay.
    left=$(find "$place/there" ! -type d \( -ipath '*applecat*' -o -path '*/bin/*' \))
    if [ -n "$left" ] || [ "$(stat -c %a "$place/there/lib/$name/Data")" != 700 ]; then
        echo "After uninstalling $name, these are left, and its Data should be: $left" >&2
        exit 1
    fi
    rm -r "$place/there" "$folder"
done
