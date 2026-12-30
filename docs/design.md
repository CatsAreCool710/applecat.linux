# Design

Why AppleCat for Linux is built the way it is. The [README](../README.md) says what it does, and [CONTRIBUTING](../CONTRIBUTING.md) how to work on it. What all versions share is described in the core.

Bugs and versions named here were looked up on 26 December 2026.

## Aims

- **As good with a screen reader as without one,** and good to look at too.
- **The same AppleCat as in Windows:** the same commands, settings, words and files. Only what is around them differs.
- **At home on Linux:** its folders, keyring, notifications, sound and voice, and its way of installing and updating.

## The terminal

- **Two layouts.** The usual one takes the whole screen, with bars and one buffer or several, as people know it from IRC in a terminal. All that can distract is off at first: splits, the lists of buffers and nicks at the sides, and the mouse. In the plain one a message is written once and stays, and the terminal's own scrollback, search and copying work on it.
- **Only what changed is drawn.** New messages move the others up with the terminal's own scrolling, and only their rows are sent. So a screen reader finds just those new, and a slow connection has little to do.
- **The line that is typed in stays in the last row.** For a new message, the rows above move up and it is written between. The line itself is only moved, so it isn't read out again.
- **It starts in a buffer of its own,** the status buffer. The first start asks two things there, and a command is an answer too, so nobody has to go through them. The core knows no buffer without a network, so behind that is one that is in no list and never connects. What the servers say is all shown there, so a network has none here, as it does on the desktop.
- **The status is in the title of the terminal** too, which screen readers read when asked. The status bar can be turned off, because NVDA and others read whatever changes on the screen, and can't be told to leave out a row.
- **What Tab finds is written as a whole.** NVDA compares lines, and says only the letters that differ when there are few. So the old word goes away for a tenth of a second before the new one comes. Orca and Cthulhu read that by themselves after Tab, so they aren't told it as well. After Shift+Tab Orca doesn't, and is told. Cthulhu also reads out a word that is away for more than 50 milliseconds, so with those two it is only away for 30. Fenrir always does, so on a console a word that Tab only finishes stays there, and Fenrir reads what was added.
- **GNU Readline does the typing.** It has the keys that people know, their own `~/.inputrc`, and years of work with every kind of terminal and screen reader. Its license, GPL 3 or later, is ours.
- **One row for typing,** which goes sideways when the text is long. A row that grows would have to move everything above it.
- **What the core says is written too,** unless it is about a line that is there already. So the speech settings also decide what is seen of other buffers.
- **In the plain layout, older messages come below,** between two lines that say so, because nothing above can be changed.
- **Everything others write is cleaned** of what a terminal would take as a command.
- **The terminal says whether it is in front,** where it can. Then notifications come only when it isn't.

Orca 51 reads new text of a terminal by itself after a letter, Enter, Tab or the space bar. After other keys, such as an arrow, it only does so when the text ends at the cursor, which ours doesn't. In that case AppleCat hands the line to Orca directly, over D-Bus. This comes from reading Orca's source.

Fenrir reads what changes on the console in front, and nothing of the others. So AppleCat only speaks through Fenrir's socket while its own lines can't be seen:

- On a console, `/sys/class/tty/tty0/active` says which one is in front.
- tmux is asked every two seconds whether someone looks at the window, and on which terminals.
- GNU Screen shows the answer to such a question to the user, and version 5 holds back everything else meanwhile. So AppleCat asks as one asks a terminal, whether the window is an icon: Screen answers that by itself, without showing anything, and says yes for a window that nobody looks at. Whether it is detached, the permissions of its socket say.
- A terminal of a desktop tells by itself whether it is in front. GNU Screen doesn't pass that on. It can be asked around it, but not be told to stop once another window is shown, and then letters that nobody typed would arrive there. So in GNU Screen the desktop is asked instead: X says which window has the keyboard, and the accessibility system which program is active, on Wayland too.
- Where GNU Screen or tmux is attached now counts, and not where AppleCat was started. The programs that run in that terminal say which window it is.
- A key that is typed in AppleCat counts more than what the desktop says.

**A message is heard once.** The core has it spoken and then notified of, one right after the other. So the speech is held back for that moment, and dropped when a program that also speaks gets the notification.

This is for the version of Fenrir that is written in Go, the only one that is developed now. Its older versions in Python aren't supported. What matters about its socket:

- It takes one command for each connection, speaks one text after the other, and answers only when it refuses. While the console in front belongs to another user it refuses, so AppleCat tries again a little later.
- The usual socket, `/tmp/fenrirscreenreader-daemon.sock`, only takes programs whose console it can tell, and so none in tmux or on the desktop. AppleCat asks with `ls` which readers run, and uses the own socket of the one that reads its window, or else of the one that reads the console.
- Anyone can put a socket in `/tmp`, so one that belongs neither to root nor to the user gets nothing.

The drawing is our own, as a library for full-screen terminal programs would want the keyboard and the last row too, which are Readline's.

- **Windows of scripts are lines.** A list is written with numbers, the first one last, so that it is nearest to the prompt. A window that changes writes only the part that changed.
- **Joins and quits in one line** can't be added to a line that is written already in the plain layout. The first one is written at once, and those that follow come together a little later, or before the next line.

## The desktop: GTK 4

The choice is GTK 4 with [Gir.Core](https://github.com/gircore/gir.core), its bindings for .NET. GTK's own controls tell Orca what they are, and Orca is tested with them more than with any others.

What speaks for it:

- A row of a list can have one name of its own, so a message with a colored nick and links is one item with one sentence, as in Windows.
- Programs can have text announced, since GTK 4.14 and Orca 45.2, also while another window is in front.
- It works on Wayland, where today's desktops are.

What to look out for:

- Gir.Core is not at 1.0 yet, so it can change, and objects have to be let go of with care ([1228](https://github.com/gircore/gir.core/issues/1228)).
- Items of pop-up menus are reported to have empty names for Orca since GTK 4.18 ([8459](https://gitlab.gnome.org/GNOME/gtk/-/issues/8459)).
- Changing the tab of a notebook is silent ([3552](https://gitlab.gnome.org/GNOME/gtk/-/issues/3552), [5616](https://gitlab.gnome.org/GNOME/gtk/-/issues/5616)), so settings have a list at the side instead.
- Some rows of libadwaita have the wrong role or no name ([1136](https://gitlab.gnome.org/GNOME/libadwaita/-/issues/1136), [803](https://gitlab.gnome.org/GNOME/libadwaita/-/issues/803)), so plain GTK controls are used where that matters.

How it is used here:

- **What is in a window is written once,** in `AppleCat.Forms`, which knows no toolkit: fields, pages, menus and shortcuts. GTK only shows it, and the Mac version shows the same with its own controls.
- **Lists are GTK's list views,** which only have the rows that are in sight, so thousands of messages stay quick.
- **Tabs are a row of buttons** above the page. Tab stops at the open one, Left and Right go along them, and Ctrl+Tab says the name of the tab it goes to.
- **Orca is spoken to directly** over D-Bus, where version 49 or later runs, and so is Cthulhu, which comes from Orca, because an announcement from a window is dropped by some versions while another window is in front. When a text console is in front, Fenrir is spoken to instead, if it runs. Which session is in front comes from systemd-logind. Otherwise GTK announces.
- **A buffer can have a window of its own.** The window in front decides which buffer is the open one, and windows that were open are opened again behind the main one at the next start.
- **Files and pictures from the clipboard** are read with GTK's own functions, as Gir.Core has none for them yet.
- **What is only to read is a web page,** where it has headings and links: the guide, the commands, what is new, pages of scripts. Browse mode is made for that. WebKitGTK shows them without page scripts and without the network, and a link goes to AppleCat, which opens it as any other. Each page has a process of its own, so it is made when it is first seen. Where WebKitGTK isn't installed or doesn't work, `MarkdownPages` and the like show the same as text.
- **Shortcuts are looked at by the window itself,** because the user can change them. The menus only show them.

What trying it with Orca 51.2 and GTK 4.24 on a display without a screen has shown:

- What is announced, messages, lists, menus, settings and questions are each read once and with their names. The empty names of menu items didn't happen.
- What a row shows has the role "presentation". Otherwise Orca reads the parts once more after the row's own name.
- Scrolling a list to a row and focusing it only marks the row. The list has to be given the keyboard too.
- The first field of a window is focused by name, since GTK looks for it by place, which it doesn't have before it is shown.
- Labels are left with Up and Down, and have all their text selected when they get the keyboard. Here the arrows go through their lines instead. Text to read starts at its beginning.
- Tab goes to the row that a list last chose for itself, which can be far out of sight, and doesn't select it. So the newest message is made that row while nobody reads the list, and is selected on the way in.
- A list with nothing in it doesn't take Tab. The scrolling part around it does, without a name, so it hands the keyboard on.
- The text of a box can't be changed while GTK reports a change. It is done right after.
- GTK's own window for emoji gives each of them no name but the character itself, so what is said depends on the voice. AppleCat has a list with names, and Find, instead.
- What has the keyboard is `:focus`. `:focus-visible` alone is also what is around it, up to the window.

What was left out, and why:

- **Avalonia** would have done Linux and the Mac at once. In version 12.2.2, Orca 51 ignores its programs ([22697](https://github.com/AvaloniaUI/Avalonia/issues/22697)), most changes of focus aren't told ([23188](https://github.com/AvaloniaUI/Avalonia/issues/23188)), on Wayland nothing is told at all ([22696](https://github.com/AvaloniaUI/Avalonia/issues/22696)), and in text boxes the cursor is always said to be at the start ([22168](https://github.com/AvaloniaUI/Avalonia/issues/22168)). Worth another look when these are closed.
- **A web view** for the whole program is heavy, and browse mode gets in the way.

## Passwords

They are in a file, encrypted with AES-GCM. The key is somewhere else, in the first of these that works:

1. The keyring of the desktop, through libsecret.
2. systemd, which encrypts it for this user on this computer. That helps on servers without a desktop.

Without either, AppleCat asks. The user can also choose the key to be in the data folder, so that a copy of the folder works on another computer. As it is, it protects nothing from someone who has the folder, and the question says so. Locked with a password of the user's own, it does: the password goes through PBKDF2 with SHA-256, 600,000 times, and what comes out encrypts the key.

## One at a time

Both versions share a data folder, and only one of them can have it open, because each keeps the settings and history in memory. The lock is on a file, so it goes away with the program however that ends.

A second one asks the first over a Unix socket that only the user can open. It can ask four things: who are you, open this, turn Do not disturb on or off, and close for me.

- **Only the user closes it,** by saying yes in the second one or with `--take-over`. The first one says which one it is, by a number that is new at each start. Only a call with that number closes it, so an answer never reaches another one that was started in the meantime.
- **The answer goes first.** Then whoever asked says once more that it goes on. A program that was suspended finds old calls when it goes on, and nothing may come of those.
- **It isn't ended by force.** While it has the lock, nothing else starts.
- **Older versions only know texts.** A call begins with a number that they take for an empty text.

GTK tells screen readers about a program only when its first window gets the keyboard, and Orca ignores what had it at that moment. So the text of the question gets it a little later.

## Updates

The updater of the Windows version isn't used here. On Linux, programs come from the system's package manager or a store, which also updates them, checks signatures and can go back. A program that replaces its own files gets in the way of that. So AppleCat doesn't look for new versions of itself. It does look for those of scripts and plugins, as often as the settings say.
