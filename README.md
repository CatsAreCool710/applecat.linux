# AppleCat for Linux

An IRC client that works as well with a screen reader as without one, for the desktop and for the terminal. It is written in C#. Everything but what you see is in [AppleCat.Core](https://github.com/CatsAreCool710/applecat.core), which the [Windows version](https://github.com/CatsAreCool710/applecat.windows) uses too, and IRC itself is in [AppleCat.Irc](https://github.com/CatsAreCool710/applecat.irc).

Status: written, and not released yet. Both versions were tried automatically, against a real Ergo server on the same computer. The desktop version was tried on a display without a screen, by keyboard, with Orca 51 and GTK 4.24, reading what Orca would say. It is meant to be fully accessible with Orca and Cthulhu, and the terminal version with Fenrir; Cthulhu and Fenrir themselves have not been tried yet. Nobody has used either day to day yet. Not tried: hearing it, braille displays, sounds, notifications, Wayland, and the keyring of a desktop.

## Running it

It needs 64-bit Linux and the .NET 11 SDK. Get it with its libraries, which are submodules:

```sh
git clone --recurse-submodules ADDRESS
```

Then, in its folder:

```sh
dotnet run --project src/AppleCat.Gtk
dotnet run --project src/AppleCat.Terminal
```

The first is `applecat`, for the desktop, and the second `applecat-cli`, for the terminal. The desktop version needs GTK 4.14 or later, and the terminal version GNU Readline, which is on nearly every system. What else is used when it is there: the keyring of your desktop, or systemd, for passwords; PipeWire or PulseAudio for sounds; Speech Dispatcher for the system's own voice; and libotr for Off-the-Record.

Settings, history and errors are kept in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat`. To keep them elsewhere, add `-- --data FOLDER`. A folder named `Data` beside the program makes it portable. Both versions use the same folder, one at a time. An `irc:` link or a package given to a second one is opened by the first.

Passwords are encrypted in a file. The key is in your keyring, or is protected by systemd for your user where there is no keyring. Without either, passwords are forgotten when AppleCat closes, and it says so.

## On the desktop

Conversations are on the left, messages with the message box below them in the middle, and the nick list on the right. F6 goes from one to the next. The commands, shortcuts, menus and settings are those of the Windows version, and F1 lists every command.

- Each message is one item of a list, with one sentence for a screen reader.
- With Orca 49 or later, or Cthulhu, what is announced is spoken and shown in braille whatever window is in front. Other screen readers get it from the window.
- It follows the dark or light style of your desktop, unless you choose one in the settings.
- The settings have a page for accessibility, with zoom, high contrast, bold text, shapes before nicks, larger buttons, a frame around the window for mentions, and the system's own voice.

What the Windows version has and this one doesn't yet: a window of its own for a conversation, the windows for scripts and plugins, file transfers, channel settings, server operators, bouncers and the raw log, dragging and pasting files, spelling, and an icon in the tray. Much of it can be done with commands, which `/help` lists.

## In the terminal

New messages are plain lines above the one you type in, and nothing that was written changes afterwards. So it reads well with a screen reader and in braille, your terminal's own scrollback and search work, and the conversation is still there when AppleCat has ended.

You see the open conversation, and what is said about the others: mentions, private messages, and whatever else you choose in the speech settings. Going to another conversation shows what you haven't seen there.

- `/help` lists the commands, and `/help join` says how to use one.
- `/set` lists the settings, and `/set NAME VALUE` changes one. They are the same as in Windows.
- `/network add NAME ADDRESS`, then `/network connect NAME`. `/network set` changes the network that is open.
- `/shortcuts` lists the keys, and `/bind` changes them. Alt+1 to Alt+0 go to the first ten conversations, Alt+A to the next unread one, and Alt+Left and Alt+Right to those beside.
- Alt+Up and Alt+Down read message by message. Alt+R replies to the one last read.
- Tab completes nicks, channels, commands and more. Up and Down go through what you sent.
- `/history` shows older messages, below what is there.
- `/backup` and `/restore`, `/setup` and `/exit`.

The line you type in is GNU Readline's, so it has the keys of your shell and those in your `~/.inputrc`. Alt+Enter starts a new line in a message, and pasted lines are sent only when you press Enter.

Colors follow your settings and are made readable on your terminal's background. `NO_COLOR` turns them off. Over SSH it works the same, and copying goes to the computer you sit at if its terminal allows that.

## Tests

```sh
scripts/check.sh
```

This runs every check and test, and opens no window. On Windows, the tests run in WSL.

See [CONTRIBUTING.md](CONTRIBUTING.md) for how it is put together, [docs/design.md](docs/design.md) for why, and [CHANGELOG.md](CHANGELOG.md) for what changed.

## Other people's work in it

- [Gir.Core](https://github.com/gircore/gir.core) by Marcel Tiede and contributors, for using GTK from .NET: MIT.
- [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) by Tom Deseyn, for talking to the desktop and to Orca: MIT.

These are used when they are on the system, and don't come with it: GTK 4 (LGPL 2.1 or later), GNU Readline (GPL 3 or later), libsecret (LGPL 2.1 or later) and Speech Dispatcher's library (LGPL 2.1 or later).

What is in AppleCat.Core is listed [there](applecat.core/README.md).

## How it is made

Much of AppleCat's code and text is written with AI coding tools, mainly Claude, directed by its maintainer, a programmer who uses a screen reader every day and decides what goes in and how it works. Changes are built and tested automatically before they are committed. The maintainer hasn't tried this version by hand yet. Encryption uses established libraries, and no ciphers of its own.

Even so, AI can get things wrong in ways that aren't obvious. If software made with AI isn't for you, that's completely fine, and no hard feelings.

## License

Copyright (C) 2026 Jeremiah Ticket.

AppleCat is free software under the [GNU General Public License](LICENSE), version 3 or, at your option, any later version. It comes without any warranty. The libraries and sounds that come with it have licenses of their own, listed above.
