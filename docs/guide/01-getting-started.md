# Getting started

## Installing

AppleCat needs 64-bit Linux, on an x86-64 or ARM processor. This guide is about `applecat`, which is for the desktop. `applecat-cli` is AppleCat for the terminal, and has [a guide of its own](https://dev.terrible.fail/applecat/terminal/). You can have either or both.

- **On Arch Linux,** build a package from [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds): the desktop version, the terminal version, or both.
- **Elsewhere,** on the page of the [development builds](https://github.com/CatsAreCool710/applecat.linux/releases), look under **Assets** for `applecat`, without `-cli`. The name ends in `x86_64.tar.gz` for x86-64 or `aarch64.tar.gz` for Arm64. The downloads need glibc 2.34 or later. For Alpine Linux or Void Linux with musl, use a build made for musl. Unpack it and start `usr/bin/applecat` in its folder. If you would like a package for your system, [ask for one](https://github.com/CatsAreCool710/applecat.linux/issues).

Packages built from source for the system's .NET use the system's SQLite. The downloads include SQLite. Searching the history needs SQLite with FTS5.

AppleCat needs GTK 4.14 or later, and the libraries ICU and OpenSSL, which nearly every system has. Some more is used when your system has it: a keyring or systemd for passwords, libsox, which comes with SoX, for sounds through PipeWire, PulseAudio or ALSA, Speech Dispatcher for the fallback voice, WebKitGTK for this guide and other pages, libotr for Off-the-Record, and hunspell dictionaries for spelling. On Debian and Ubuntu, the package `libsox-fmt-all` has the parts of SoX for every kind of sound file and for PulseAudio.

`applecat` opens the window when there is a desktop, and starts AppleCat for the terminal when there is none, as on a text console or over SSH. If only one of them is installed, it starts that one. `applecat-cli` always starts the one for the terminal.

Both versions share settings, history and passwords, and one of them runs at a time. When you start `applecat` while `applecat-cli` runs, it asks whether to close that one and go on here.

If IRC itself is new to you, [IRC basics](irc-basics) explains the words and the few commands that everybody uses.

If you unpack an update, the new folder has a different version in its name. Start `usr/bin/applecat` from the new folder once. AppleCat updates its own entries for starting at login and opening links. If you changed an entry yourself, check where it points.

## Start options

You can tell AppleCat what to do when it starts:

- `--connect Libera` connects to that network, or to an address such as `irc.example.org:6697`. `-c` is the same.
- `--join cats` joins #cats there, for this time only.
- `--nick ann` uses that nick, for this time only. In a new data folder, it is kept. `-n` is the same.
- `--command "/away lunch"` runs a command after that. You can give it more than once.
- `--no-connect` doesn't connect to any network by itself, and `--no-scripts` loads no scripts and plugins.
- `--temp` starts with new settings and no history, and deletes them when AppleCat closes.
- `--data FOLDER` keeps settings, history and passwords in that folder.
- `--quiet` starts minimized, or without a window if AppleCat keeps running when it is closed.
- `--take-over` closes an AppleCat that is running with the same folder without asking, and goes on here.
- `--do-not-disturb` turns Do not disturb on or off in the AppleCat that is running.
- `--quit` closes the AppleCat that is running.
- `--version` says which version it is, and `--help` lists all of these.

For example, this has a data folder of its own, and goes to the channel each time:

    applecat --data ~/example-chat --connect irc.example.org --join help

When AppleCat is running already, it does what the options say.

## Removing AppleCat

In Settings, General, Program, turn off **Start AppleCat when I log in** and **Open irc: links in AppleCat**. If you want another program to open links, choose it in your desktop settings. Close AppleCat, then remove its package or the folder you unpacked.

Removing the program leaves your settings and history in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat` if you set that. If you used `--data FOLDER` or `--data=FOLDER`, they stay in the folder you chose. Text logs usually stay in AppleCat logs in Documents. Files you received usually stay in Downloads. The key to your saved passwords stays in the keyring of your desktop, if you have one. To delete it, open the program for that, such as Passwords and Keys or KWallet Manager, and delete the entry AppleCat. A backup with a password of its own doesn't need it. Check the folders you chose before deleting anything.

## Checking a download

GitHub signs which project, workflow and commit made each download, so you can find out whether a file is really from there before you start it. With the [GitHub CLI](https://cli.github.com), type this in a terminal, with the name of the file in place of `FILE`:

    gh attestation verify FILE --repo CatsAreCool710/applecat.linux --signer-workflow CatsAreCool710/applecat.linux/.github/workflows/dev.yml --source-ref refs/heads/dev

It says that the verification succeeded, or that it failed. When it failed, don't start the file.

That is for development builds. For a release, put `release.yml` in place of `dev.yml`, and `refs/heads/main` in place of `refs/heads/dev`.

The packages for Arch Linux whose names end in `-bin` need none of this. They compare the download with a checksum, which is only put there when the signature is right.

## The first start

Setup asks for your nick, how AppleCat looks, and what it speaks and plays. It also asks whether to keep your messages on this computer, start AppleCat when you log in, and open `irc:` links in it. Nothing in it is final: Setup in the Help menu opens it again, and Settings (Ctrl+Comma) has much more.

If most networks would refuse your nick, Setup asks whether to use it anyway. Changing your nick here changes it for the next connection on every network that used the old one. Networks with a nick of their own keep it.

## Joining a network

Networks (Ctrl+N) lists the well-known ones. Choose one and press Enter to connect. For one that isn't there, choose Add.

When the list of networks is too long for you, Only networks that I use leaves out the rest, and so does `/set networks_used_only on`.

Then join a channel with Ctrl+J, or by typing `/join #channel`. If you don't know any, Channel list in the Buffer menu shows what the network has.

## Finding your way

The main window has the list of buffers, which are the servers, channels and private chats that you have open, the messages, the message box and the nick list. F6 and Shift+F6 go from one to the next. Typing in the message list goes on in the message box, and Escape goes there too. With an empty message box and the usual layout, Tab goes to the nick list, and Shift+Tab goes back to the messages, past any buttons for a reply or a jump.

Alt+1 opens the first buffer, Alt+2 the second and so on. The [keyboard shortcuts](keys) have all of them.

In the list of buffers, each network has its buffers below it. Left puts them away, and Right shows them again. Enter or Space opens one, and typing its first letters finds it.

F1 opens this guide, and Ctrl+F finds a part of it. Ctrl+Slash lists every command, as Commands in the Help menu does.

## Your account

Most networks let you register your nick, so that nobody else can use it. Register account, in the AppleCat menu, does that on the network you are in, and AppleCat logs in by itself from then on. Some networks send you an email that you have to confirm.

If you have an account already, open the network's settings and fill it in under Identity and login. Passwords are kept encrypted. [Updates and privacy](updates-privacy) says how.

## If something doesn't work

[Troubleshooting](troubleshooting) has the usual reasons, and how to report a problem. [With a screen reader](screen-readers) says what AppleCat does with yours.
