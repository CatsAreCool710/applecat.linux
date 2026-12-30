# Making it your own

## Settings

`/set` lists every setting with what it does, and the [settings](settings) page has them too.

- `/set speech` lists those with speech in their name, and `/set -section` the sections that there are.
- `/set show_away on` changes one, and `/toggle show_away` turns it on or off.
- `/set -default quit_message` puts one back as it was at first, and `/set -clear quit_message` empties it.
- `/set -add highlight_words kittens` adds one word to a list, and `-remove` takes one out.

Tab finishes the names of settings and what they can be. AppleCat saves by itself, a moment after each change, and `/save` does it now.

`/network set` changes a setting for one network, and `/chanset` for one buffer.

The desktop version shares these settings. What only a program with windows can do isn't in the terminal.

## Keyboard shortcuts

    /bind Ctrl+G /away Lunch
    /bind F8,A /join #cats
    /bind F9 /away Lunch; /disconnect Lunch
    /bind F2 bold

The second has two keys: F8, and then A. The third runs two commands, and the last does an action. `/bind` alone lists all shortcuts, and `/bind -list` every action that can have one. `/bind -delete F9` takes one away, `/bind -reset Alt+A` gives a key back what it usually does, and `/bind -reset -all -yes` does so for all of them.

The keys of the terminal are kept apart from those of the desktop version. Which keys arrive depends on your terminal: AppleCat tells you when it can't have one.

## Aliases

An alias is a name of your own for one or more commands. AppleCat comes with some, such as `/j` for `/join`. `/alias` lists them, and `/alias -brb` removes one.

    /alias brb /away Back soon; /me will be right back

`$*` is all that you type after the name, `$0` the first word, and `$1-` everything from the second on.

## Running programs

`/exec` runs a command of the shell and writes what comes of it in the open buffer. Only you see it.

    /exec ip addr

`/exec -o` sends it to the open channel or chat instead, and `/exec -msg ann` to ann. Mistakes that the program writes stay with you either way.

When the program ends, AppleCat tells you how many lines it left out of the message list.

`/exec -window %0` moves the output of program 0 to your current buffer. If you close the buffer, new lines go to the server buffer.

`/exec` by itself lists what is still running, and `/exec -close %0` ends number 0. All of them end when AppleCat closes. Commands run in your own folder, unless `/set exec_folder` says another one. `/set exec_` lists the other settings.

It can do all that you can do on this computer, and doesn't ask first. Only run what you know. If you use `/exec` in an alias, leave out variables with the words of others, such as `$topic`, as the shell would run what they wrote. `/help exec` has all of its options.

## Timers

`/timer tea 1 240 /speak Tea is ready` runs a command once, in 240 seconds. `/timer` lists the timers, and `/timer tea off` stops one. They end when AppleCat is closed.

## Variables

A [variable](variables) is a name with a `$` in front that AppleCat fills in, such as `$N` for your nick. They work in aliases, shortcuts, default messages, CTCP replies, commands on connecting, and scripts. `/variables` lists them with what they are now.

## Scripts and plugins

`/script find` and `/plugin find` list what you can get, `/script install later` and `/plugin install NowPlaying` install one, and `/script list` and `/plugin list` list yours. Before anything is installed, AppleCat shows who made it, its license and what it does. One that needs windows isn't offered in the terminal.

Some scripts use a library, which is a script with functions for others. It is installed and updated along with them, and AppleCat tells you so. It isn't removed while a script needs it.

- `/script find -category` lists the categories, and `/script find -category games` what is in those for games. `/plugin find` has the same.
- `/script news` says what an update brings, and `/script update` updates all of them. `/plugin` has the same.
- `/script refresh` and `/plugin refresh` look for what is new there right away.
- `/script update` leaves alone what you wrote yourself or changed. `/script update greet` asks whether to replace it, and then your files are kept in the folder `before-update`, among your scripts. Plugins work the same way.
- `/script remove greet` and `/plugin remove Greet` ask what happens to its data: its settings, shortcuts and files. Type `keep` if you want to install it again later, or `delete`. Passwords and keys that it had are always deleted. The script itself goes to the trash of the desktop, if there is one.
- `/script cleanup` and `/plugin cleanup` list what removed ones left behind and how much that is. Type a number, several or `all` to delete it. That can't be undone, but a [backup](history) from before still has it.
- `/set` and the name of one lists its settings.

`/help plugin` and the name of a plugin tells how to use it, and `/help script` does that for a script. All of it can be set by typing:

- `/help plugin NowPlaying`: its commands, settings, texts and variables, with examples
- `/help NowPlaying.format`: one setting. `/set NowPlaying.format` shows what it is now
- `/set -preset NowPlaying.format`: the texts that it offers, with what each would say now. Put a number or name after it to take one
- `/set NowPlaying.format /me is listening to $title[ by $artist]`: a text of your own. What starts with `$` is filled in, and a part in square brackets is left out when there is nothing to fill in
- `/chanset NowPlaying.announce on`: a setting that every channel and private chat has for itself

Some need a key for a site. Each signs in with a command of its own, such as `/roomtemp signin`, and `/roomtemp signout` forgets it. AppleCat keeps the key encrypted. No script or plugin asks for the password of your account.

What a script or plugin shows as a list or a window is written as numbered lines here. Type the number of what you want, or press Enter to close it.

What they add to the [variables](variables) starts with their name or a short one, such as `$np.title` for NowPlaying.

### Writing one

Scripts are written in JavaScript. [How to write one](scripting) has everything they can do, and there are pages about [games](games) and [plugins](plugins).

- `/script new hello` begins one, and says where it is.
- `/script watch hello` loads it again each time that you save it, and says when something is wrong with it.
- `/script check hello` says what to mend before you give it to others.
- `/script test hello` tries it out in a pretend channel, with people, a bot and a lost connection, and says what went wrong. Nothing goes to a real network.
- `/script pack hello` makes the file to give to others.

For plugins, `/plugin new Hello` begins one.
