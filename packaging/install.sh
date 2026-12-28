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
# Only the files that came with the program are replaced or taken away.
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

list=$program/.installed
new=$program/.new
old=$program/.old

# The files of the program that is there, one per line. Whatever else is in its folder belongs to the
# user, such as a data folder. Before there was a list, these were all that came with it.
installed() {
    [ -e "$program/$name" ] || return 0
    if [ -f "$list" ]; then
        cat "$list"
        return 0
    fi
    (
        cd "$program"
        for file in "$name" createdump ./*.dll ./*.so ./*.deps.json ./*.runtimeconfig.json; do
            [ ! -f "$file" ] || echo "${file#./}"
        done
        for folder in Licenses Sounds runtimes; do
            [ ! -d "$folder" ] || find "$folder" ! -type d
        done
    )
}

# Moves each file that is named to it from one folder to another. Those that aren't there are left out.
move() {
    while IFS= read -r file; do
        [ -n "$file" ] || continue
        [ -e "$1/$file" ] || [ -L "$1/$file" ] || continue
        case $file in */*) mkdir -p "$2/${file%/*}" ;; esac
        mv -f "$1/$file" "$2/$file"
    done
}

# Takes away folders that are named to it and have nothing in them any more, and those they are in.
tidy() {
    sed -n 's,/[^/]*$,,p' | sort -ru | while IFS= read -r folder; do
        (cd "$program" && rmdir -p "$folder" 2>/dev/null) || true
    done
}

# An upgrade that didn't get to its end left the earlier files in a folder of their own. They go back.
put_back() {
    [ -d "$old" ] || return 0
    (cd "$old" && find . ! -type d) | sed 's,^\./,,' | move "$old" "$program"
    rm -rf "$old"
}

# Each program that runs from here, by its number.
running() {
    [ -z "${DESTDIR:-}" ] || return 0
    real=$(readlink -f "$program/$name") || return 0
    for process in /proc/[0-9]*; do
        case $(readlink "$process/exe" 2>/dev/null) in
            "$real" | "$real (deleted)") echo "${process#/proc/}" ;;
        esac
    done
}

# A program in a desktop entry, quoted as its specification wants it.
quoted() {
    # shellcheck disable=SC2016 # The signs themselves.
    printf '"%s"' "$(printf %s "$1" | sed -e 's/\\/\\\\\\\\/g' -e 's/["`$]/\\\\&/g' -e 's/%/%%/g')"
}

# The desktop looks things up in lists of its own. Packages leave them to the system.
refresh() {
    [ -z "${DESTDIR:-}" ] && [ "$name" = applecat ] || return 0
    update-desktop-database -q "$root/share/applications" 2>/dev/null || true
    update-mime-database "$root/share/mime" >/dev/null 2>&1 || true
    gtk-update-icon-cache -q -t -f "$root/share/icons/hicolor" 2>/dev/null || true
}

if [ "$action" = uninstall ]; then
    if [ -n "$(running)" ]; then
        echo "$name is running. Close it first, and then uninstall it." >&2
        exit 1
    fi
    put_back
    # AppleCat makes these itself, for the user who asks for it.
    if [ -z "${DESTDIR:-}" ]; then
        for file in "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/$id.desktop" "${XDG_DATA_HOME:-$HOME/.local/share}/applications/$id.links.desktop"; do
            [ ! -f "$file" ] || ! grep -qF "Exec=$(quoted "$program/$name")" "$file" || rm -f "$file"
        done
    fi
    if [ "$(readlink "$root/bin/$name")" = "../lib/$name/$name" ]; then rm -f "$root/bin/$name"; fi
    if [ "$(readlink "$root/share/licenses/$name")" = "../../lib/$name/Licenses" ]; then rm -f "$root/share/licenses/$name"; fi
    files=$(installed)
    printf '%s\n' "$files" | while IFS= read -r file; do
        [ -z "$file" ] || rm -f "${program:?}/$file"
    done
    printf '%s\n' "$files" | tidy
    rm -rf "$new"
    rm -f "$list"
    rmdir "$program" 2>/dev/null || true
    rm -f "$root/share/doc/$name/README.md" "$root/share/doc/$name/CHANGELOG.md"
    rmdir "$root/share/doc/$name" 2>/dev/null || true
    if [ "$name" = applecat ]; then
        rm -f "$root/share/applications/$id.desktop" "$root/share/mime/packages/$id.xml" "$root/share/icons/hicolor/"*"/apps/$id.png"
    fi
    refresh
    echo "$name is no longer in $prefix"
    [ ! -d "$program" ] || echo "What else was in $program is still there."
    exit 0
fi

# The whole new version is copied beside the one that is there. Only then do they change places, which
# needs no more room on the disk. If anything goes wrong, the earlier one stays.
mkdir -p "$program" "$root/bin" "$root/share/doc/$name" "$root/share/licenses"
put_back
rm -rf "$new"
trap 'rm -rf "$new"' EXIT
trap 'exit 1' HUP INT TERM
cp -R "$here/program/." "$new/"
chmod -R u=rwX,go=rX "$new"
files=$(cd "$new" && find . ! -type d | sed 's,^\./,,' | sort)
before=$(installed)
was_running=$(running)

trap 'put_back; rm -rf "$new"' EXIT
mkdir "$old"
printf '%s\n' "$before" .installed "$files" | move "$program" "$old"
printf '%s\n' "$files" | move "$new" "$program"
# Who makes a package has a list already.
if [ -z "${DESTDIR:-}" ]; then
    printf '%s\n' "$files" >"$new/.installed"
    mv "$new/.installed" "$list"
fi
# From here on, it is the new version that stays.
mv "$old" "$new/old"
trap - EXIT
rm -rf "$new"
printf '%s\n' "$before" | tidy
# So that others can use it from a folder that was made with stricter rights.
chmod u=rwx,go=rx "$program"
ln -sfn "../lib/$name/$name" "$root/bin/$name"
ln -sfn "../../lib/$name/Licenses" "$root/share/licenses/$name"
install -m 644 "$here/README.md" "$here/CHANGELOG.md" "$root/share/doc/$name/"
if [ "$name" = applecat ]; then
    mkdir -p "$root/share/applications" "$root/share/mime/packages"
    if [ -n "${DESTDIR:-}" ]; then
        install -m 644 "$here/share/$id.desktop" "$root/share/applications/"
    else
        # The desktop may not look for programs in this folder, so the entry says where it is.
        program_in_entry=$(quoted "$prefix/bin/$name")
        while IFS= read -r line; do
            case $line in
                "Exec=$name") printf 'Exec=%s\n' "$program_in_entry" ;;
                "Exec=$name "*) printf 'Exec=%s %s\n' "$program_in_entry" "${line#"Exec=$name "}" ;;
                "TryExec=$name") printf 'TryExec=%s\n' "$prefix/bin/$name" ;;
                *) printf '%s\n' "$line" ;;
            esac
        done <"$here/share/$id.desktop" >"$root/share/applications/$id.desktop"
        chmod 644 "$root/share/applications/$id.desktop"
    fi
    install -m 644 "$here/share/$id.xml" "$root/share/mime/packages/"
    for icon in "$here"/share/icons/*.png; do
        size=$(basename "$icon" .png)
        mkdir -p "$root/share/icons/hicolor/${size}x$size/apps"
        install -m 644 "$icon" "$root/share/icons/hicolor/${size}x$size/apps/$id.png"
    done
fi
refresh
[ -n "${DESTDIR:-}" ] || echo "$name is in $prefix. To take it away again: $0 --uninstall $prefix"
[ -z "$was_running" ] || echo "$name was running during this. Close it and start it again, so that all of it is the new version."
