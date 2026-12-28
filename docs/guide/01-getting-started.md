# Getting started

## Installing

AppleCat needs 64-bit Linux, on an x86-64 or ARM processor. There are two programs: `applecat` is for the desktop, and `applecat-cli` for the terminal. You can have either or both.

- **On Arch Linux,** build a package from [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds): the desktop version, the terminal version, or both.
- **Elsewhere,** download the one you want from the [development builds](https://github.com/CatsAreCool710/applecat.linux/releases), unpack it, and start `usr/bin/applecat` or `usr/bin/applecat-cli` in its folder. There is no package for other systems yet, but you can [ask for one](https://github.com/CatsAreCool710/applecat.linux/issues).

The desktop version needs GTK 4.14 or later, and the terminal version needs GNU Readline. Some more is used when your system has it: a keyring or systemd for passwords, PipeWire, PulseAudio or ALSA for sounds, Speech Dispatcher for the system's own voice, WebKitGTK for this guide and other pages, libotr for Off-the-Record, and hunspell dictionaries for spelling.

This guide is about the desktop version, and most of it is true in the terminal too. [In the terminal](terminal) has what is different there.

If IRC itself is new to you, [IRC basics](irc-basics) explains the words and the few commands that everybody uses.

## The first start

Setup asks for your nick, how AppleCat looks, and what it speaks and plays. Nothing in it is final: Setup in the Help menu opens it again, and Settings (Ctrl+Comma) has much more.

## Joining a network

Networks (Ctrl+N) lists the well-known ones. Choose one and press Enter to connect. For one that isn't there, choose Add.

When the list of networks is too long for you, Only networks that I use leaves out the rest, and so does `/set networks_used_only on`.

Then join a channel with Ctrl+J, or by typing `/join #channel`. If you don't know any, Channel list in the Buffer menu shows what the network has.

## Finding your way

The main window has the list of buffers, which are the servers, channels and private chats that you have open, the messages, the message box and the nick list. F6 and Shift+F6 go from one to the next. Typing in the message list goes on in the message box, and Escape goes there too.

Alt+1 opens the first buffer, Alt+2 the second and so on. The [keyboard shortcuts](keys) have all of them.

In the list of buffers, each network has its buffers below it. Left puts them away, and Right shows them again. Enter or Space opens one, and typing its first letters finds it.

F1 opens this guide, and Ctrl+F finds a part of it. Ctrl+Shift+Slash lists every command, as Commands in the Help menu does.

## Your account

Most networks let you register your nick, so that nobody else can use it. Register account, in the AppleCat menu, does that on the network you are in, and AppleCat logs in by itself from then on. Some networks send you an email that you have to confirm.

If you have an account already, open the network's settings and fill it in under Identity and login. Passwords are kept encrypted. [Updates and privacy](updates-privacy) says how.

## If something doesn't work

[Troubleshooting](troubleshooting) has the usual reasons, and how to report a problem. [With a screen reader](screen-readers) says what AppleCat does with yours.
