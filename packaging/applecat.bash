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

_applecat() {
    local word=${COMP_WORDS[COMP_CWORD]} previous=${COMP_WORDS[COMP_CWORD-1]}
    local prefix= entry
    COMPREPLY=()
    if [[ $word == --data=* || $previous == --data || ( $previous == = && ${COMP_WORDS[COMP_CWORD-2]} == --data ) ]]; then
        if [[ $word == --data=* ]]; then
            prefix=--data=
            word=${word#--data=}
        elif [[ $word == = ]]; then
            word=
        fi
        compopt -o filenames
        while IFS= read -r entry; do
            COMPREPLY+=("$prefix$entry")
        done < <(compgen -d -- "$word")
    elif [[ $word == -* ]]; then
        mapfile -t COMPREPLY < <(compgen -W '--connect --join --nick --command --no-connect --no-scripts --temp --data --take-over --quiet --background --do-not-disturb --quit --help --version -c -n -h -v' -- "$word")
    else
        compopt -o default
    fi
}
complete -F _applecat applecat
