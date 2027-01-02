# AppleCat for Linux

An IRC client that works as well with a screen reader as without one, for the desktop and for the terminal. It is written in C#. Everything but what you see is in [AppleCat.Core](https://github.com/CatsAreCool710/applecat.core), which the [Windows version](https://github.com/CatsAreCool710/applecat.windows) uses too, and IRC itself is in [AppleCat.Irc](https://github.com/CatsAreCool710/applecat.irc).

It is made for the screen readers Orca, Cthulhu and Fenrir. There is no release yet, only development builds.

## Installing

It needs 64-bit Linux, on an x86-64 or ARM processor. There are [development builds](https://github.com/CatsAreCool710/applecat.linux/releases), made from every change that passes the tests. They may break. The downloads need glibc 2.34 or later for the copy of SQLite that comes with them. For Alpine Linux or Void Linux with musl, use a build made for musl.

- **On Arch Linux,** build a package from [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds): the desktop version, the terminal version, or both.
- **On a Mac,** the terminal version comes with Homebrew: `brew install catsarecool710/applecat/applecat-cli`. It is made from the source here. The app with windows is in [applecat.mac](https://github.com/CatsAreCool710/applecat.mac), and is a program of its own.
- **Elsewhere,** there is no package yet. [Ask for one](https://github.com/CatsAreCool710/applecat.linux/issues) for your system. Until then, look under **Assets** for `applecat` for the desktop or `applecat-cli` for the terminal. The name ends in `x86_64.tar.gz` for x86-64 or `aarch64.tar.gz` for Arm64. Unpack it and start `usr/bin/applecat` or `usr/bin/applecat-cli` in its folder. .NET is in it. It also needs the libraries ICU and OpenSSL, which nearly every system has.

The package of the desktop version adds it to the menu, and `irc:` links and `.applecat` packages can open in it. [What else each needs](#what-it-uses) is on most systems too.

GitHub signs which repository, workflow, and commit made each download. To check one, with the GitHub CLI:

```sh
gh attestation verify FILE --repo CatsAreCool710/applecat.linux \
    --signer-workflow CatsAreCool710/applecat.linux/.github/workflows/dev.yml \
    --source-ref refs/heads/dev
```

A release is made from `main`: for that, the workflow is `release.yml`, and the ref is `refs/heads/main`.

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

Both versions keep history in SQLite. The downloads and ordinary builds include it. Packages made with `scripts/pack.sh --system` use the system's .NET and SQLite (`libsqlite3.so.0`). Searching the history needs SQLite with FTS5.

The desktop version needs GTK 4.14 or later, and the terminal version GNU Readline, which is on nearly every system. What else is used when it is there: the keyring of your desktop, or systemd, for passwords; libsox, which comes with SoX, for sounds through PipeWire, PulseAudio or ALSA; Speech Dispatcher for the fallback voice; WebKitGTK for the guide and other pages to read; and libotr for Off-the-Record.

On Debian and Ubuntu, the package `libsox-fmt-all` has the parts of SoX for every kind of sound file and for PulseAudio. The packages for Arch Linux bring all that SoX needs.

Settings, history and errors are kept in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat`. To keep them elsewhere, add `-- --data FOLDER`. [Both versions share it](#using-both-versions).

Passwords are encrypted in a file. The key is in your keyring, or is protected by systemd for your user where there is no keyring. `/set secret_storage` can keep the key in AppleCat's folder instead, also locked with a password of your own, so that the folder can be copied to another computer.

## Using both versions

The desktop and the terminal version share networks, history, passwords and most settings, and one of them runs at a time. What you change in the terminal about colors, times, the look of messages, speech and moving around stays in the terminal. To switch, start the other one. It asks whether to close the one that is running, and goes on where you were. With `--take-over`, it doesn't ask.

To use both at once, give one of them a folder of its own with `--data FOLDER` or `--data=FOLDER`. [Sessions](docs/terminal/15-sessions.md) has more about both.

## On the desktop

Buffers are on the left, messages with the message box below them in the middle, and the nick list on the right. F6 goes from one to the next. F1 opens the guide, and Ctrl+/ lists every command.

- Each message is one item of a list, with one sentence for a screen reader.
- With Orca 49 or later, or Cthulhu, what is announced is spoken and shown in braille whatever window is in front. On a text console, Fenrir speaks it, in its newer version that is written in Go. Other screen readers get it from the window.
- It follows the dark or light style of your desktop, unless you choose one in the settings. Color themes, one for day and one for night if you like, an accent color and every single color are on the Colors tab of its Appearance page. Nicks and networks can have colors of your own.
- Below the message box are buttons for formatting, color and emoji, for the mouse. The keyboard has shortcuts and the Edit menu for the same. Buffers can be tabs too, or up to four beside each other, and pictures of people can be shown.
- Spelling is checked where a hunspell dictionary for your language is installed, such as from the package hunspell-en_us, hunspell-en-us or hunspell-en-US. Without one, the Spelling tab of Settings says what is missing.
- It can keep running when its window is closed, with an icon in the tray where the desktop has one. Starting AppleCat again always brings the window back.
- The settings have a page for accessibility, with zoom, high contrast, bold text, shapes before nicks, larger buttons, a frame around the window for mentions, and a fallback voice for when no screen reader runs.

The [guide for the desktop](docs/guide/01-getting-started.md) has more. In AppleCat, F1 opens it.

## In the terminal

AppleCat takes the whole screen: the topic at the top, the messages of one buffer, a status bar, and the line you type in. `/set terminal_layout plain` only writes new messages above that line instead. The first start asks for your nick, and whether you use a screen reader. With one, there is no status bar that would be read all the time, and Alt+S says what is in it.

    [(status)] /connect Libera.Chat
    [(status)] /join #cats
    [#cats] Hello!

`/help` lists the commands, `/set` the settings, and `/shortcuts` the keys. The [guide for the terminal](docs/terminal/01-getting-started.md) has the rest, such as several buffers beside each other, colors, screen readers, tmux and GNU Screen. In AppleCat, `/guide` or F1 opens it.

## Getting help

Report a problem on [GitHub](https://github.com/CatsAreCool710/applecat.linux/issues). You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

## Tests

```sh
scripts/check.sh
```

This runs every check and test, and opens no window. On Windows, the tests run in WSL.

See [CONTRIBUTING.md](CONTRIBUTING.md) for how it is put together, [docs/design.md](docs/design.md) for why, and [CHANGELOG.md](CHANGELOG.md) for what changed.

## Other people's work in it

- [Gir.Core](https://github.com/gircore/gir.core) by Marcel Tiede and contributors, for using GTK and WebKitGTK from .NET: MIT.
- [WeCantSpell.Hunspell](https://github.com/aarondandy/WeCantSpell.Hunspell) by Aaron Dandy, from Hunspell by László Németh, Kevin Hendricks and others, for checking spelling: GPL-2.0 or later.
- [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) by Tom Deseyn, for talking to the desktop and to Orca: MIT.

These are used when they are on the system, and don't come with it: GTK 4 (LGPL 2.1 or later), WebKitGTK (LGPL 2.1 or later, and BSD), GNU Readline (GPL 3 or later), libsecret (LGPL 2.1 or later), libsox of [SoX](https://codeberg.org/sox_ng/sox_ng) (LGPL 2.1 or later), ALSA's library (LGPL 2.1 or later) and Speech Dispatcher's library (LGPL 2.1 or later).

What is in AppleCat.Core is listed [there](applecat.core/README.md).

## How it is made

Much of AppleCat's code and text is written with AI coding tools, mainly Claude, directed by its maintainer, a programmer who uses a screen reader every day and decides what goes in and how it works. Changes are built and tested automatically before they are committed. Encryption uses established libraries, and no ciphers of its own.

Even so, AI can get things wrong in ways that aren't obvious. If software made with AI isn't for you, that's completely fine, and no hard feelings.

## License

Copyright (C) 2026 Jeremiah Ticket.

AppleCat is free software under the [GNU General Public License](LICENSE), version 3 or, at your option, any later version. It comes without any warranty. The libraries and sounds that come with it have licenses of their own, listed above.
