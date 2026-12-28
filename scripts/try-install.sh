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
# Tries packaging/install.sh with a program made up for it: what belongs to the user stays as it is,
# an upgrade that fails leaves the earlier version, and uninstalling takes away only what was installed.
set -eu
cd "$(dirname "$0")/.."

place=$(mktemp -d)
trap 'chmod -R u+w "$place"; rm -rf "$place"' EXIT
export HOME="$place/home" XDG_CONFIG_HOME="$place/home/.config" XDG_DATA_HOME="$place/home/.local/share"
unset DESTDIR
mkdir "$HOME"
there="$place/a prefix"
program="$there/lib/applecat"
id=io.github.applecat.AppleCat

wrong() { echo "try-install: $1" >&2; exit 1; }
is() { [ "$1" = "$2" ] || wrong "$3: $1, and not $2"; }

# A package with the version in each of its files. The second has a file less, and another one.
package() {
    folder=$place/$1
    mkdir -p "$folder/program/Licenses" "$folder/program/Sounds" "$folder/share/icons"
    printf '#!/bin/sh\necho %s\n' "$1" >"$folder/program/applecat"
    chmod 700 "$folder/program/applecat"
    for file in "$2" "AppleCat.Core.dll" "Licenses/GPL.txt" "Sounds/message.wav"; do echo "$1" >"$folder/program/$file"; done
    for file in README.md CHANGELOG.md; do echo "$1" >"$folder/$file"; done
    cp packaging/install.sh "$folder/"
    cp "packaging/$id.desktop" "packaging/$id.xml" "$folder/share/"
    cp packaging/icons/*.png "$folder/share/icons/"
}
package one "Older.dll"
package two "Newer one.dll"

# As versions before this one left it, with no list, and with a data folder inside.
mkdir -p "$program/Profile" "$program/Licenses" "$program/Data"
for file in applecat Ancient.dll applecat.deps.json Licenses/GPL.txt; do echo zero >"$program/$file"; done
echo mine >"$program/Profile/history.db"
echo mine >"$program/notes.txt"
chmod 700 "$program/Profile"
chmod 600 "$program/Profile/history.db" "$program/notes.txt"
mine() {
    is "$(cat "$program/Profile/history.db" "$program/notes.txt" | tr '\n' ' ')" "mine mine " "What belongs to the user after $1"
    is "$(stat -c %a "$program/Profile" "$program/Profile/history.db" "$program/notes.txt" | tr '\n' ' ')" "700 600 600 " "Its rights after $1"
    [ -d "$program/Data" ] || wrong "The folder Data is gone after $1"
}

"$place/one/install.sh" "$there" >/dev/null
mine "installing"
is "$("$there/bin/applecat")" one "What starts"
is "$(stat -c %a "$program/applecat")" 755 "The rights of the program"
[ ! -e "$program/Ancient.dll" ] || wrong "A file of the earlier version is left"
entry="$there/share/applications/$id.desktop"
grep -qxF "Exec=\"$there/bin/applecat\" %u" "$entry" || wrong "The desktop entry doesn't say where the program is"
grep -qxF "TryExec=$there/bin/applecat" "$entry" || wrong "The desktop entry doesn't say what to look for"
[ -z "$(command -v desktop-file-validate)" ] || desktop-file-validate "$entry"

# The disk is full at any point: while copying, and while the files change places.
before=$(cd "$program" && find . -type f | sort | xargs -d '\n' cat | cksum)
mkdir "$place/bin"
for broken in cp mv; do
    for at in 1 3 6 9; do
        cat >"$place/bin/$broken" <<EOF
#!/bin/sh
n=\$((\$(cat "$place/count" 2>/dev/null || echo 0) + 1))
echo \$n >"$place/count"
[ \$n != $at ] || exit 1
exec $(command -v $broken) "\$@"
EOF
        chmod +x "$place/bin/$broken"
        rm -f "$place/count"
        if PATH="$place/bin:$PATH" "$place/two/install.sh" "$there" >/dev/null 2>&1; then
            [ $broken = cp ] && [ $at != 1 ] || wrong "It went on although $broken failed"
            "$place/one/install.sh" "$there" >/dev/null
            continue
        fi
        is "$("$there/bin/applecat")" one "What starts when $broken fails at $at"
        "$place/one/install.sh" "$there" >/dev/null
        is "$(cd "$program" && find . -type f ! -name 'Newer one.dll' | sort | xargs -d '\n' cat | cksum)" "$before" "What is there when $broken fails at $at"
        mine "a failed upgrade"
    done
    rm "$place/bin/$broken"
done

"$place/two/install.sh" "$there" >/dev/null
mine "the upgrade"
is "$("$there/bin/applecat")" two "What starts after the upgrade"
[ ! -e "$program/Older.dll" ] || wrong "A file that the new version lacks is left"
is "$(find "$program" -name '.new' -o -name '.old')" "" "Folders of the upgrade"

# Stopped between two files, by the computer itself: the next run puts things right.
mkdir "$program/.old"
mv "$program/AppleCat.Core.dll" "$program/.old/"
"$place/two/install.sh" "$there" >/dev/null
is "$(cat "$program/AppleCat.Core.dll")" two "What was put back"

# Entries that AppleCat makes go, and those of another copy stay.
mkdir -p "$XDG_CONFIG_HOME/autostart" "$XDG_DATA_HOME/applications"
printf '[Desktop Entry]\nExec="%s" --quiet\n' "$program/applecat" >"$XDG_CONFIG_HOME/autostart/$id.desktop"
printf '[Desktop Entry]\nExec="/opt/other/applecat" %%u\n' >"$XDG_DATA_HOME/applications/$id.links.desktop"
"$place/two/install.sh" --uninstall "$there" >/dev/null
mine "uninstalling"
[ ! -e "$XDG_CONFIG_HOME/autostart/$id.desktop" ] || wrong "It still starts at login"
[ -e "$XDG_DATA_HOME/applications/$id.links.desktop" ] || wrong "The entry of another copy is gone"
is "$(cd "$there" && find . ! -type d ! -path '*/Profile/*' ! -name '*.cache' ! -path './share/mime/*' | sort | tr '\n' ' ')" "./lib/applecat/notes.txt " "What is left"

# Below another folder, for a package: nothing says where that was.
DESTDIR="$place/root" "$place/two/install.sh" /usr
grep -qx "Exec=applecat %u" "$place/root/usr/share/applications/$id.desktop" || wrong "A package's entry has a path"
is "$(find "$place/root" -name '.*')" "" "What a package has besides"
echo "try-install: all good"
