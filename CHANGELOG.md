# Changelog

What people using AppleCat would notice, in the style of [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [Semantic Versioning](https://semver.org).

## [0.1.0] Unreleased

### Added

- Downloads for the desktop and for the terminal, for x86-64 and ARM, with a script that installs them. For Arch Linux there are packages.
- Packages of scripts and plugins open from the file manager.
- Scripts and plugins can show windows of their own, with lists, texts, buttons, questions and pictures. An Extras menu is there when one of them adds something to it.
- Before a link is opened that looks fake, or goes to a site you want to be asked about, AppleCat says why and asks.
- A picture that a link goes to can be shown in a window, and saved.
- Several joins and quits can be gathered in one line, and long messages folded. `/unfold` shows all of it.
- The settings have new pages for private chats, reading, links, spam and scams, many sounds at once, and privacy.
- The list of conversations can be hidden, and the window made more compact.
- Drawings made of letters stay whole, and are made smaller to fit.
- The number keys can go to conversations or networks, or read messages, and a shortcut can be two keys one after the other.
- What's new is shown once after an update.
- Sounds can go to a device you choose.
- In the terminal, Tab after `/topic` fills in the topic, and another Tab after the only choice goes on with what comes next.
- In the terminal, lists, windows and questions of scripts are written as numbered lines, and answered at the prompt.
- A command that you pasted is run only after a question.
- Tools for channels, server operators, bouncers and timers, and lists of who is ignored, a friend or a relay bot, each in a window.
- File transfers and direct chats in a window. Files can be dropped on a conversation or pasted into the message box.
- Scripts and plugins can be found, installed, updated and set up in one window, which also says what is new in each.
- A conversation can have a window of its own (Ctrl+Shift+W).
- One message, or a report for whoever looks into a fault, opens as text that can be read by letter, word and line (F4).
- Lists of every mention of you and every link, and F3 to find the same words again.
- Buttons to go to the first unread and to the newest message, which are there only while they lead somewhere.
- Networks can be imported from other programs, and accounts registered.
- Encryption, saved history and the raw log each have a window.
- AppleCat for the desktop, with networks, conversations, the nick list, search, backups and every setting.
- AppleCat in a terminal, with every command and setting of the Windows version. It starts in a status window with a prompt, and asks nothing first.
- In the terminal, Tab completes commands and what comes after them, windows have numbers, Page up and Page down go through messages, and a status bar can be turned on.

### Changed

- In the terminal, questions about something risky, such as trusting a certificate or restoring a backup, take the whole word yes. A letter typed by mistake doesn't do it any more.

### Fixed

- You are marked away by yourself after the time you chose, on the desktop too. GNOME and X tell how long the computer wasn't used. On other desktops it is the time since AppleCat was used.
- Shortcuts with Shift and a number work, and so do all shortcuts with a keyboard for another alphabet, such as Russian or Greek.
- Several messages in a row from one person no longer leave notifications behind that stay after you read them. Notifications also name the right program, so its icon and settings are found.
- `irc:` links open with the data folder of the AppleCat that you turned them on in.
- `/input` puts its text where the cursor is.
- In the terminal, pasted lines go to the window that the question named, also when you go to another one before you answer. A pasted command isn't run then.
- In the terminal, pasted lines wait for Enter and are asked about in terminals that don't tell what is pasted, such as the Linux console. They were sent one by one.
- In the terminal, answers and problems are shown with speech off.
- In the terminal, Hindi, Thai, flags and other wide letters no longer break the end of a row.
- The terminal is usable again after a crash. Without GNU Readline, AppleCat says what is missing instead of waiting forever.
