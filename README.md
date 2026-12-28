# AppleCat for Linux

An IRC client that works as well with a screen reader as without one, for the desktop and for the terminal. It is written in C#. Everything but what you see is in [AppleCat.Core](https://github.com/CatsAreCool710/applecat.core), which the [Windows version](https://github.com/CatsAreCool710/applecat.windows) uses too, and IRC itself is in [AppleCat.Irc](https://github.com/CatsAreCool710/applecat.irc).

It is made for the screen readers Orca, Cthulhu and Fenrir. There is no release yet, only development builds.

## Installing

It needs 64-bit Linux, on an x86-64 or ARM processor. There are [development builds](https://github.com/CatsAreCool710/applecat.linux/releases), made from every change that passes the tests. They may break.

- **On Arch Linux,** build a package from [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds): the desktop version, the terminal version, or both.
- **Elsewhere,** there is no package yet. [Ask for one](https://github.com/CatsAreCool710/applecat.linux/issues) for your system. Until then, download `applecat` for the desktop or `applecat-cli` for the terminal, unpack it, and start `usr/bin/applecat` or `usr/bin/applecat-cli` in its folder. .NET is in it. It also needs the libraries ICU and OpenSSL, which nearly every system has.

The package of the desktop version adds it to the menu, and `irc:` links and `.applecat` packages can open in it. [What else each needs](#what-it-uses) is on most systems too.

GitHub signs for each download which commit and workflow made it: `gh attestation verify FILE --repo CatsAreCool710/applecat.linux`.

## Building it

It needs the .NET 11 SDK. Get it with its libraries, which are submodules:

```sh
git clone --recurse-submodules https://github.com/CatsAreCool710/applecat.linux
```

Then, in its folder:

```sh
dotnet run --project src/AppleCat.Gtk
dotnet run --project src/AppleCat.Terminal
```

The first is `applecat`, for the desktop, and the second `applecat-cli`, for the terminal.

## What it uses

The desktop version needs GTK 4.14 or later, and the terminal version GNU Readline, which is on nearly every system. What else is used when it is there: the keyring of your desktop, or systemd, for passwords; PipeWire, PulseAudio or ALSA for sounds; Speech Dispatcher for the system's own voice; WebKitGTK for the guide and other pages to read; and libotr for Off-the-Record.

Settings, history and errors are kept in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat`. To keep them elsewhere, add `-- --data FOLDER`. [Both versions share it](#using-both-versions).

Passwords are encrypted in a file. The key is in your keyring, or is protected by systemd for your user where there is no keyring. Without either, passwords are forgotten when AppleCat closes, and it says so.

## Using both versions

The desktop and the terminal version share settings, history and passwords, and one of them runs at a time. To switch, start the other one:

- **`applecat` while the terminal version runs** opens a window that offers to close it there and go on here.
- **`applecat-cli` while either version runs** asks the same in the terminal. Enter alone means no.
- **`--take-over`** switches without asking, with either version, such as in a script or over SSH.

The one that was running keeps what you were writing, disconnects, says why, and closes. The new one connects to the same networks and opens the same buffer. As with every start, you are no longer away, file transfers stop, and Off-the-Record chats have to be started again. If the running one doesn't answer or doesn't close, the new one says so and doesn't start.

With an `irc:` link or a package, you can also have the running one open it.

To use both at once, give one of them a folder of its own with `--data FOLDER`. It then has its own settings, history and passwords, and its own connections.

## On the desktop

Buffers are on the left, messages with the message box below them in the middle, and the nick list on the right. F6 goes from one to the next. F1 opens the guide, and Ctrl+Shift+/ lists every command.

- Each message is one item of a list, with one sentence for a screen reader.
- With Orca 49 or later, or Cthulhu, what is announced is spoken and shown in braille whatever window is in front. On a text console, Fenrir speaks it, in its newer version that is written in Go. Other screen readers get it from the window.
- It follows the dark or light style of your desktop, unless you choose one in the settings. Color themes, one for day and one for night if you like, an accent color and every single color are on the Colors tab of its Appearance page. Nicks and networks can have colors of your own.
- Below the message box are buttons for formatting, color and emoji, which is one Tab stop with the arrow keys inside. Buffers can be tabs too, or up to four beside each other, and pictures of people can be shown.
- Spelling is checked where a hunspell dictionary for your language is installed, such as from the package hunspell-en_us, hunspell-en-us or hunspell-en-US. Without one, the Spelling tab of Settings says what is missing.
- It can keep running when its window is closed, with an icon in the tray where the desktop has one. Starting AppleCat again always brings the window back.
- The settings have a page for accessibility, with zoom, high contrast, bold text, shapes before nicks, larger buttons, a frame around the window for mentions, and a fallback voice for when no screen reader runs.

A plugin can also be for some systems only, and AppleCat says so.

## In the terminal

AppleCat takes the whole screen: the topic at the top, the messages of one buffer, a status bar, and the line you type in. When you leave, what was there before comes back. `/set terminal_layout plain` only writes new messages above the line you type in instead, where nothing changes afterwards and your terminal's own scrollback and search have them.

The first start asks for your nick, and whether you use a screen reader. With one, there is no status bar that would be read all the time, and Alt+S says what is in it. Escape leaves a question, a command does too, and `/setup` asks again.

It starts in the status buffer, which is there before any network is. What every server says comes there, and commands typed there go to the network you used last; Ctrl+X goes to the next one. Channels and private chats each have a buffer of their own, and `/buffer new pets #cats #dogs` puts several together, where Ctrl+X goes from one to the next. The line you type in begins with where you are, such as `[(status)]` or `[#cats]`.

    [(status)] /connect Libera.Chat
    [(status)] /join #cats
    [#cats] Hello!

You see the open buffer, and what is said about the others: mentions, private messages, and whatever else you choose in the speech settings. Going to another one shows what you haven't seen there.

Your screen reader reads what is on the screen by itself. While AppleCat isn't on it, on another console or in another window of tmux or GNU Screen, it hands what is said to Fenrir, Orca or Cthulhu directly. `/set speech_through` chooses one of them, or none.

- `/connect` takes the name of a network, or an address. `/network` lists those you have, `/network add -nick ann Example irc.example.org` adds one, and `/network set` changes the one that is open. `/server add -network Example irc2.example.org:+6697` gives a network another server, which is tried when the first can't be reached, and `/channel add #cats Example` joins a channel whenever it connects. Modify, remove and list work with all three, and `/help network`, `/help server` and `/help channel` have the options.
- `/nick` changes your nick, also before you connect. It starts as your name on the computer.
- `/help` lists the commands, and `/help join` says how to use one.
- `/set` lists the settings, and `/set NAME VALUE` changes one.
- `/shortcuts` lists the keys, `/bind` changes them, and `/bind -list` has everything that can have one. Alt+1 to Alt+0 go to the first ten buffers, Alt+A to the next unread one, and Alt+Left and Alt+Right, or Ctrl+P and Ctrl+N, to those beside. `/buffer` lists them, and `/buffer 12` goes to one.
- Alt+Up and Alt+Down read message by message, and Alt+J goes to the first unread one. Alt+R replies to the one last read.
- Tab completes nicks, channels, commands, and what comes after a command: networks, settings and their values, files. In an empty line it goes through the people you wrote with last. Up and Down go through what you sent, and Ctrl+R searches it.
- Tab after `/topic` fills in the topic, so that you can change it. After the only choice, another Tab goes on with what comes next.
- Joins and quits that come together are gathered in one line, when you turn that on, and long messages are folded. `/unfold` writes all of it.
- A list or window of a script is written as numbered lines. Type a number to choose one, or press Enter to close it. A command closes it too.
- Page up and Page down go back and forth, and load older messages at the beginning. The status bar says how much is below, and Ctrl+End goes to the newest. In the plain layout, the pages are written below what is there.
- `/status`, or Alt+S, says where you are, how you are connected and what is unread. The title of the terminal always says it too, and so does the status bar. A `!` after a buffer there means that someone wants you. `/status_bar` turns it on and off, and `/set status_bar_parts` chooses what is in it.
- `/buffer split` shows another buffer below this one, and `/buffer split right` one beside it. F6 goes from one to the next. `/buffer grow`, `shrink`, `wider`, `narrower` and `balance` change their sizes, `zoom` shows only one for a while, `stick` keeps a buffer in its place, and `unsplit` takes one away. The next start has them again.
- These are off until you turn them on: `/set nick_list_bar on` for the nicks beside a channel, `/set mouse on` for clicking and the wheel, and `/set away_when_detached on` to be away while tmux or GNU Screen is detached. `/set topic_bar off` takes the topic away.
- `/backup` and `/restore`, `/setup` for those who would rather be asked, and `/quit`.

The line you type in is GNU Readline's, so it has the keys of your shell and those in your `~/.inputrc`. Alt+Enter starts a new line in a message, and pasted lines are sent only when you press Enter.

Colors follow your settings and color theme, and are made readable on your terminal's background. AppleCat finds out what your terminal can do: 24-bit colors, 256, 88, 16, 8 or none, italics, links and so on, also in tmux and GNU Screen, on the Linux console and on old terminals. What one lacks is shown another way or left out. Where it guesses wrong, these commands set it, and `/set` with the same names does too:

- `/terminal_colors` is `auto`, `all`, `256`, `88`, `16`, `8` or `none`. In tmux and GNU Screen, `all` is for those set to pass 24-bit colors on. `NO_COLOR` turns colors off as well.
- `/terminal_encoding` is `auto`, `utf-8`, `ascii`, or the name of another encoding such as `ISO-8859-1`. Letters that it doesn't have are written with the closest ones, and emoji by their names. With `auto` it is what `LC_ALL`, `LC_CTYPE` or `LANG` say, and UTF-8 where nothing was chosen. `LC_ALL=C` means plain letters.
- `/terminal_background` is `own`, or `theme` for the background of your color theme while AppleCat runs. This doesn't work in GNU Screen or on the Linux console.
- `/terminal_wide_signs` is `on` for terminals that show signs such as arrows twice as wide, as some do for Chinese, Japanese and Korean.

Codes for bold, colors and so on are letters in reverse in the line you type in: B for bold, C for a color, I, U, S for strikethrough, M for monospace, V for reversed, and O for plain. While a screen reader runs, they are `^B`, `^C` and so on.

Over SSH all of it works the same, and copying goes to the computer you sit at if its terminal allows that.

## Tests

```sh
scripts/check.sh
```

This runs every check and test, and opens no window. On Windows, the tests run in WSL.

See [CONTRIBUTING.md](CONTRIBUTING.md) for how it is put together, [docs/design.md](docs/design.md) for why, and [CHANGELOG.md](CHANGELOG.md) for what changed.

## Other people's work in it

- [Gir.Core](https://github.com/gircore/gir.core) by Marcel Tiede and contributors, for using GTK and WebKitGTK from .NET: MIT.
- [NAudio](https://github.com/naudio/NAudio) by Mark Heath, for reading sound files: MIT.
- [WeCantSpell.Hunspell](https://github.com/aarondandy/WeCantSpell.Hunspell) by Aaron Dandy, from Hunspell by László Németh, Kevin Hendricks and others, for checking spelling: GPL-2.0 or later.
- [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) by Tom Deseyn, for talking to the desktop and to Orca: MIT.

These are used when they are on the system, and don't come with it: GTK 4 (LGPL 2.1 or later), WebKitGTK (LGPL 2.1 or later, and BSD), GNU Readline (GPL 3 or later), libsecret (LGPL 2.1 or later), ALSA's library (LGPL 2.1 or later) and Speech Dispatcher's library (LGPL 2.1 or later).

What is in AppleCat.Core is listed [there](applecat.core/README.md).

## How it is made

Much of AppleCat's code and text is written with AI coding tools, mainly Claude, directed by its maintainer, a programmer who uses a screen reader every day and decides what goes in and how it works. Changes are built and tested automatically before they are committed. The maintainer has only begun to try this version by hand. Encryption uses established libraries, and no ciphers of its own.

Even so, AI can get things wrong in ways that aren't obvious. If software made with AI isn't for you, that's completely fine, and no hard feelings.

## License

Copyright (C) 2026 Jeremiah Ticket.

AppleCat is free software under the [GNU General Public License](LICENSE), version 3 or, at your option, any later version. It comes without any warranty. The libraries and sounds that come with it have licenses of their own, listed above.
