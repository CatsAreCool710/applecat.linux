# Sessions

## Starting it

`applecat-cli` takes these after its name, and `applecat-cli --help` lists them:

- `--connect Libera` connects to that network, or to an address such as `irc.example.org:6697`. `-c` is the same.
- `--join cats` joins #cats there, for this time only.
- `--nick ann` uses that nick, for this time only. In a new data folder, it is kept. `-n` is the same.
- `--command "/away lunch"` runs a command after that. You can give it more than once.
- `--no-connect` doesn't connect to any network by itself, and `--no-scripts` loads no scripts and plugins.
- `--temp` starts with new settings and no history, and deletes them when AppleCat closes.
- `--data FOLDER` or `--data=FOLDER` keeps settings, history and passwords in that folder. Give the folder just once, before any link or package.
- `--take-over` closes an AppleCat that is running with the same folder, and goes on here.
- `--quit` closes the AppleCat that is running.
- `--do-not-disturb` turns Do not disturb on or off in the AppleCat that is running.
- `--version` says which version this is.
- An `irc:` link opens that server or channel, as in `applecat-cli ircs://irc.example.org/cats`.
- The path of an `.applecat` package installs that script or plugin, after a question.

<!-- linux -->
`applecat` starts the same when there is no desktop, or when the desktop version isn't installed. When AppleCat is running already, it can do what the options say.
<!-- /linux -->

<!-- mac
When AppleCat is running already, it can do what the options say.
-->

This has a data folder of its own, and goes to the channel each time:

    applecat-cli --data ~/example-chat --connect irc.example.org --join help

Ctrl+Z puts AppleCat in the background of your shell, and `fg` brings it back. It isn't connected for long there, as it stands still. GNU Screen or tmux keeps it going. Where no shell started AppleCat, as with `ssh -t example.org applecat-cli` or in a window of tmux that has only AppleCat, nothing could bring it back. Ctrl+Z says so there, and AppleCat goes on.

## In GNU Screen or tmux

AppleCat goes on there when you detach, and is as you left it when you come back. The title of the window says where you are and what is unread.

- `/set away_when_detached on` marks you away while it is detached, and back when you return. Behind a bouncer it doesn't, as you may be there from another program.
- When AppleCat is in a window that you don't see, it speaks through your screen reader. [With a screen reader](screen-readers) has more.
- For 24-bit colors, GNU Screen or tmux has to pass them on. If yours does, type `/terminal_colors all`.

In tmux, `/copy` can keep the text in a tmux buffer. Press the tmux prefix (usually Ctrl+B), then `]` to paste it. The tmux option `set-clipboard` controls whether tmux also asks your terminal to put the text on your clipboard. The terminal must allow it too.

## Over SSH

All of it works the same. What you copy goes to the computer that you sit at, if its terminal allows that. In GNU Screen or tmux, it counts where you are now, not where you started AppleCat. Sounds would be heard at the computer that AppleCat runs on, so your terminal's bell rings for mentions and private messages instead. `/set ssh_sounds play` plays them there all the same, such as when the sound of that computer comes to yours, and `off` is silent. Messages for you that come while you are in another window go to your terminal, which makes a notification of them if it can. If the connection is lost, AppleCat closes, unless it runs in GNU Screen or tmux.

<!-- linux -->
## Together with the desktop version

Both versions share your networks, history, passwords and most settings, and one of them runs at a time. What you change in the terminal about colors, times, the look of messages, speech and moving around is only for the terminal. To go from one to the other, start the other one:

- **`applecat`** opens a window that offers to close AppleCat in the terminal and go on there.
- **`applecat-cli`** asks the same in the terminal. Enter alone means no.
- **`--take-over`** with either version does it without asking, such as over SSH.

The one that was running keeps what you were writing, disconnects and closes. The new one connects to the same networks and opens the same buffer. You are no longer away then, file transfers stop, and Off-the-Record chats have to be started again. If the other one doesn't answer or doesn't close, the new one says so and doesn't start.

With an `irc:` link or a package, you can also have the running one open it.
<!-- /linux -->

<!-- mac
## Together with the AppleCat app

The app with windows and the terminal version are two programs, each with settings, history and passwords of its own. Both can run at the same time. With a bouncer, both can be in the same channels under the same nick.

Don't give both the same folder with `--data`. Only one of them can use it at a time, and saved passwords don't go from one to the other. To take everything along, type `/backup create -password PASSWORD` in one of them, and restore that file in the other.
-->

## Two at once

Start one of them with `--data FOLDER`. It then has settings, history, passwords and connections of its own:

    applecat-cli --data ~/applecat-work
