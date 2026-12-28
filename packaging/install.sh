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
# Installs the program that this file came with, or takes it away again.
#
#   ./install.sh [PREFIX]               into PREFIX, or ~/.local, or /usr/local for root
#   ./install.sh --uninstall [PREFIX]   settings and history stay
#
# With DESTDIR set, everything goes below that folder, for those who make packages.
set -eu
here=$(cd "$(dirname "$0")" && pwd)
action=install
if [ "${1:-}" = --uninstall ]; then
    action=uninstall
    shift
fi
if [ $# -gt 1 ]; then
    echo "Usage: $0 [--uninstall] [PREFIX]" >&2
    exit 2
fi
if [ "$(id -u)" = 0 ]; then usual=/usr/local; else usual=$HOME/.local; fi
prefix=${1:-$usual}
case $prefix in
    /*) ;;
    *) echo "$prefix has to begin with a /" >&2; exit 2 ;;
esac

name=applecat
[ -e "$here/program/$name" ] || name=applecat-cli
id=io.github.applecat.AppleCat
root=${DESTDIR:-}$prefix
program=$root/lib/$name

# Earlier versions kept settings in a folder named Data in it, so that one stays.
clear_program() {
    [ -e "$program/$name" ] || return 0
    find "$program" -mindepth 1 -maxdepth 1 ! -name Data -exec rm -r {} +
}

# The desktop looks things up in lists of its own. Packages leave them to the system.
refresh() {
    [ -z "${DESTDIR:-}" ] && [ "$name" = applecat ] || return 0
    update-desktop-database -q "$root/share/applications" 2>/dev/null || true
    update-mime-database "$root/share/mime" >/dev/null 2>&1 || true
    gtk-update-icon-cache -q -t -f "$root/share/icons/hicolor" 2>/dev/null || true
}

if [ "$action" = uninstall ]; then
    clear_program
    rmdir "$program" 2>/dev/null || true
    rm -f "$root/bin/$name" "$root/share/licenses/$name"
    rm -f "$root/share/doc/$name/README.md" "$root/share/doc/$name/CHANGELOG.md"
    rmdir "$root/share/doc/$name" 2>/dev/null || true
    if [ "$name" = applecat ]; then
        rm -f "$root/share/applications/$id.desktop" "$root/share/mime/packages/$id.xml" "$root/share/icons/hicolor/"*"/apps/$id.png"
    fi
    refresh
    echo "$name is no longer in $prefix"
    exit 0
fi

clear_program
mkdir -p "$program" "$root/bin" "$root/share/doc/$name" "$root/share/licenses"
cp -R "$here/program/." "$program/"
chmod -R u=rwX,go=rX "$program"
ln -sfn "../lib/$name/$name" "$root/bin/$name"
ln -sfn "../../lib/$name/Licenses" "$root/share/licenses/$name"
install -m 644 "$here/README.md" "$here/CHANGELOG.md" "$root/share/doc/$name/"
if [ "$name" = applecat ]; then
    mkdir -p "$root/share/applications" "$root/share/mime/packages"
    install -m 644 "$here/share/$id.desktop" "$root/share/applications/"
    install -m 644 "$here/share/$id.xml" "$root/share/mime/packages/"
    for icon in "$here"/share/icons/*.png; do
        size=$(basename "$icon" .png)
        mkdir -p "$root/share/icons/hicolor/${size}x$size/apps"
        install -m 644 "$icon" "$root/share/icons/hicolor/${size}x$size/apps/$id.png"
    done
fi
refresh
[ -n "${DESTDIR:-}" ] || echo "$name is in $prefix. To take it away again: $0 --uninstall $prefix"
