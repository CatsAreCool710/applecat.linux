# Changelog

What people using AppleCat would notice, in the style of [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [Semantic Versioning](https://semver.org).

## [0.1.0] Unreleased

### Added

- In the desktop version, the conversation list is a tree. Left puts away the conversations of a network, Right shows them again, and screen readers say the level. What is unread in them is then counted at the network. Space opens a conversation, like Enter.
- The desktop version can keep running when you close its window, with `/set keep_running on` or on the General page of Settings. Where the desktop has a tray, AppleCat's icon is in it, with a menu to open AppleCat or exit. Without one, start AppleCat again to come back to its window.
- On the desktop, the icon in the dock or panel shows how many messages wait and asks for attention when one comes, where the dock or panel can do that. `/set taskbar_count` and `/set flash_taskbar` turn it off.
- The desktop version checks spelling in the message box, with the dictionaries that are installed for all programs, such as those from hunspell packages. What is wrong has a wavy underline, which screen readers tell of too, and the menu has suggestions, ignores a word or adds it to your dictionary. `/set spelling off` turns it off, and `/set spelling_language` chooses the language.
- In the desktop version, typing the first letters goes to a nick or a conversation in its list. The back button of the mouse goes to the last viewed conversation, and pointing at a name that is cut short shows all of it.
- In the desktop version, several messages can be selected, with Shift and the arrows, Ctrl+A or the mouse, and copied together with Ctrl+C. Several nicks can be selected in the same way, to mention, copy, invite, ignore, op or kick them all from their menu.
- In the desktop version, while you type a command, or a word that starts with @, # or a colon, suggestions come up: commands, nicks, channels and emoji. Up and Down choose one, Tab uses it, and Escape puts them away. Focus stays in the message box. The first one is spoken when you pause. The Typing tab of Settings has it all, and `/set suggestions off` turns it off.
- A network can have several servers, each with its own password, port and kind of address. They are tried in turn. The desktop version has them in a list in the network's settings, where you can choose which is the first.
- `/network add -nick ann Example irc.example.org` adds a network with all that goes with it, and `/server` and `/channel` do so for its servers and channels. Add, modify, remove and list work with all three. A server can be typed in any usual way, such as `irc.example.org:+6697`.
- Settings has a Channels page, with when and how channels are joined, what they show, and how bans and the like work for ops. A network can have its own of these.
- A quit, someone who goes away and your own new nick can be shown only once, and not in every channel that you share. Long lists of nicks after a netsplit can be cut short.
- Reset settings, in Settings, puts all of one kind back to how AppleCat came. `/set -default -section NAME` does so too, and `/set -section` lists the kinds.
- Commands can begin with another sign besides the slash, such as a period, with `/set cmdchars`. `/3` goes to window 3, and a ^ as in `/^join #cats` does a command without a word about it.
- `/backup` keeps your settings, scripts and history in a file and takes them back, `/cat` shows a text file, `/resend` sends a message again that didn't go out, `/foreach` does a command in every channel, chat or network, and `/wall` writes to the ops of a channel.
- Friends who go away, and the accounts of people who join, are noticed on servers that don't tell of them too. How often AppleCat asks can be set.
- When a command needs a module that ZNC hasn't loaded, AppleCat says how to load it.
- Channels of a network can have commands to run after joining, only when a certain bot is there if you like, and can be kept without joining them.
- The first start in the terminal asks for your nick, and whether you use a screen reader. `/set screen_reader` changes that later.
- The terminal version takes the whole screen, with the topic, a status bar, and windows that can be split above and beside each other. The nicks at the side, the mouse, and being away while tmux or GNU Screen is detached can be turned on. `/set terminal_layout plain` keeps the plain lines it had before.
- In the terminal, colors go by what it has: 24-bit, 256, 88, 16, 8 or none, also in tmux and GNU Screen, and stay readable in each. `/terminal_colors` sets it.
- In the terminal, color themes work, `/terminal_background theme` gives it the background of the theme, and `/colors` shows each color beside its number.
- In the terminal, the topic has the colors and styles it was written with.
- In the terminal, `/names` shows people who are away fainter, and says who they are.
- In the terminal, codes for bold, colors and so on are letters in reverse while you type them, such as B for bold.
- Terminals and systems without UTF-8 get the closest letters that they have, and emoji by their names. `/terminal_encoding` sets it.
- The desktop version and the terminal version know of each other. Start one while the other runs, and it offers to close that one and go on with the same networks, conversation and unsent text. `--take-over` does it without asking.
- Colors for what you write are all there: the 99 numbered ones by name, any exact color, and a background, with a line that shows how it looks. Ctrl+Shift+J finds an emoji by its name, for the message box and for reactions.
- Color themes can be chosen, saved from the colors you have, added from a file, given to others and removed, on the new Colors page of Settings. There is an accent color, and every color can be changed there, also those of the windows and the 16 that people use in messages. The desktop window follows them, and high contrast, in all its parts.
- How formatted text will look can be shown above the message box, and buttons for formatting, color and emoji below it. Text that people type as \*bold\* or \_underlined\_ is shown that way, with /slashes/ for italics if you like, and with or without the signs.
- Conversations can be tabs in a row above or below the messages, besides the list.
- What happens with a text that is too long for one message can be chosen on the new Writing page of Settings: ask, upload it, join it into one line, send it, or put it on a paste site. `/paste` puts a file or a text there. In the terminal, a word answers the question.
- How fast many lines are sent can be set, whether people who flood you are ignored for a while, and what marks a message that goes on in the next line.
- Pictures of people and of networks can be shown. This is off at first, since the sites they are on see your IP address.
- People who are away are dimmer in the nick list, and pointing at a nick shows what is known about them. Details in the menu of a nick has the same.
- Alt+Shift+Up and Alt+Shift+Down go through the messages that mention you, in the terminal too. On the desktop, Ctrl+Shift+H lists all mentions, Ctrl+Shift+R marks everything as read, Ctrl+Shift+Q goes to the last viewed conversation, and F2 changes the topic.
- Text can be struck through, with Ctrl+Shift+X, in letters of equal width, or with reversed colors, and Ctrl+O goes back to plain text. All of it is under Format in the Edit menu.
- Settings has a Connection page: prefer IPv4 or IPv6, how long to wait and how often to try again, which channels to join then, and one proxy for all networks and the web. Each network can have its own, and `/set` changes all of it.
- Plugins can put something in the status bar, such as what is playing or how busy the computer is, in a format of your own. Status bar in the Extras menu turns each on, and Say status reads it. In the terminal it is in the title too.
- `/exec` runs a program and shows what it writes, or sends it to a conversation or a person. The General page of Settings has a tab for it.
- You choose whether the time of a new message is spoken always, only while AppleCat is in the foreground, or only in the background.
- What AppleCat speaks through and what plays its sounds can be chosen on the Speech and Sounds pages of Settings, or with `/set speech_through`, `/set fenrir_socket` and `/set sound_system`.
- Whoever makes scripts, plugins or sound themes can have them checked for mistakes, and loaded again each time they are saved. `/debug` shows what goes on inside AppleCat, and `/rawlog` writes what the servers send to a file.
- What isn't on the screen is spoken through Fenrir too, besides Orca and Cthulhu. When a desktop and a text console both have a screen reader, the one in front speaks.
- In the terminal, what happens while you are on another console, or in another window of tmux or GNU Screen, is spoken as the speech settings say for the background.
- Bookmarks keep a message for later, with a note. They are in the Go menu, and `/bookmark` adds one.
- Conversations move up and down with Ctrl+Shift+Page up and Page down, and a layout saves the whole order, with pins and windows, to go back to it. In the terminal, `/window move` and `/layout` do that.
- The settings of a conversation have what is spoken there, whether that is everything, only mentions or nothing, your own messages, and whether many at once are summarized. What Settings hides everywhere can still be shown there.
- What you missed can be told when you come back from another program, with who wrote and how many messages mention you. `/missed` does it at any time.
- Someone can have a sound of their own, for all their messages or only for private ones, some channels or a network. The People tab of Sounds in Settings lists them, and Sound in the menu of a nick adds one.
- Sound files, or a zip file with many, can be imported and used for people, with Manage people sounds on the same tab. AppleCat keeps copies, and backups have them too.
- What a server offers and what of it is used is in the Tools menu and with `/cap info`. The settings of a network turn each one on or off.
- You choose what a double click on a nick and a middle click on a conversation do. Page up and Page down in the message box can scroll the messages, or go half a page, and Ctrl with the mouse wheel changes the zoom.
- Messages, the message box and the list of conversations each have a text size of their own, beside the zoom.
- Before a script or plugin is installed, the files that come with it are listed, with where they are from and their license.
- Search history looks in the open conversation, its network or everywhere, for one person or all, and in what the bouncer keeps too.
- Find their messages, in the menu of a message, goes back through what one person said.
- Do not disturb can turn itself on every day, in hours you choose.
- A script or plugin that needs a key for a site has a button to sign in on its page in Settings, and a command of its own for it.
- Downloads for the desktop and for the terminal, for x86-64 and ARM, with a script that installs them. For Arch Linux there are packages.
- Packages of scripts and plugins open from the file manager.
- Scripts and plugins can show windows of their own, with lists, texts, buttons, questions and pictures. An Extras menu is there when one of them adds something to it. In the terminal all of it is text, and what they add to menus is a command, such as `/read_thread 3` for the third last message or `/edit_note bob`.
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

- In the desktop version, the conversation list goes back to the open conversation when you leave it. A click on Jump to latest goes on to the message box, and with the keyboard you stay in the messages.
- AppleCat starts quietly when you log in: minimized, or without a window if it keeps running when closed. `--quiet` does so too.
- In GNOME, messages that a screen reader has read already are in the list of notifications too, also when they don't pop up.
- In the desktop version, day lines and the line for new messages are told as separators, and aren't counted in the position that a screen reader says.
- Keyboard shortcuts in Settings lists only what has one. Add takes an action or a command, typed or chosen from a list of everything, and a shortcut, typed or pressed. `/bind`, and `/shortcuts` in the terminal, list only those too, and `/bind -list` has every action.
- What a command answers is a line in the messages too, and no longer only spoken.
- The time of a new message is spoken before it, unless you turn that off. It was off at first.
- Sounds are played through ALSA itself where neither PipeWire nor PulseAudio runs, such as on a console. It needs no other program. When one of them is installed and doesn't run, the next is used.
- Removing a network asks about its history only when there is some. For one that never connected it is just yes or no.
- AppleCat also asks about one very long line that makes many messages, and about commands such as `/me` with many lines. On the desktop it says how long sending takes and where an upload goes, and doesn't offer to upload what you write in an encrypted chat.
- A connection that breaks every few minutes is retried more slowly each time. Connect works while AppleCat waits, and connects at once.
- What you send from another device, such as your phone, is read in the background too, as are reactions, deleted messages and channels you join or leave.
- The Conversation menu has menus of their own for muting, DCC and the order of windows.
- Shortcuts of your own go before the number keys, so Alt+Q and the like can do something else. Two uses of the number keys can't have the same keys.
- Variables of scripts and plugins start with the name of what they are from, such as `$nowplaying.title`.
- In the terminal, questions about something risky, such as trusting a certificate or restoring a backup, take the whole word yes. A letter typed by mistake doesn't do it any more.

### Removed

- A folder named `Data` beside the program is no longer used, and AppleCat leaves it as it is. If you have one, start AppleCat with `--data` and that folder to go on with it, or move what is in it to `~/.local/share/applecat` while AppleCat is closed.

### Fixed

- The desktop version comes back in full screen when you left it so, as do windows of conversations.
- When you log out, the desktop asks the system to wait until your messages and settings are saved. What was said is saved after a crash too, and why the desktop version can't start is shown in a window.
- Errors in the background that AppleCat gets over are told, and written to `errors.log`.
- A click on a notification brings AppleCat to the front on Wayland, and so does starting it again.
- In the desktop version, what is selected in a list stays so when it moves, such as when someone takes a new nick. When it goes away, the one that takes its place is selected, and the keyboard is there.
- A command to run after joining keeps a semicolon in it, written as `;;`. It was split in two each time you saved the channel.
- A password for NickServ, or in a command on connecting, isn't sent to another server of a network that has no encryption when the first one has.
- When Off-the-Record didn't start because the other person didn't answer, the first message after it is held back.
- Deleting history says that bookmarks aren't deleted either, and removing a script or plugin says that its keys and passwords are kept.
- `/network set` says why it refuses something, as the network's window does.
- Times are right again soon after the computer's time zone changes.
- Your own colors behind messages give way when nobody could read the text on them.
- AppleCat starts faster with a long history.
- When the system refuses to start AppleCat at login or to open links in it, you are told after the settings have closed. The message closed together with them.
- A message with a certain broken character in it no longer keeps the terminal version from drawing the screen.
- Stop in the Timers window stops the timer that is shown there, also when another one has ended since the window was opened.
- In the terminal, a split window whose conversation isn't open yet can't become the active one. What you typed went to the conversation you were in before.
- Channel tools can be used as soon as you become an operator, without opening the window again.
- When something goes wrong in what the desktop version does each second, it says so and goes on. Reconnecting, timers and being away could stop for good.
- Notifications are looked for again when the desktop didn't have them at first.
- A browser or the program for the clipboard that was started from the terminal version is no longer closed or stopped by Ctrl+C, Ctrl+Z or closing the terminal.
- In the terminal, `/names` shows who is away in windows too, and the prompt has the new nick when the person you are chatting with changes theirs.
- In the terminal, lines that you type quickly over a slow connection are no longer taken for pasted text, where the terminal says what is pasted. When the end of a paste gets lost, Ctrl+C ends it.
- In the terminal, a key does again what it did before when you take its shortcut away, without starting AppleCat again.
- Text art with a link in it is made smaller to fit, like other text art.
- A list of choices in the desktop version opens at what is chosen, and the first arrow key works in it. It always opened at the first choice.
- In GNU Screen, the terminal version no longer holds up what is shown, or writes the number of its window at the bottom.
- The terminal version keeps the status bar on or off, as you had it before.
- Looking through the presets of a script's setting, or of a format, no longer loses your own text. Custom brings it back.
- The settings window fits on small screens. It was wider than some, because of its tabs.
- On networks that take IPv6 addresses away every few minutes, AppleCat no longer loses its connections again and again. After it happened once, it connects over IPv4. You can turn that off.
- Sounds over PulseAudio were much too quiet below full volume.
- Notifications, and speech through Orca and Cthulhu, work when the terminal wasn't told where the desktop is, such as over SSH, on a console, or in a terminal multiplexer that was started before it.
- Closed private chats stay closed until someone writes something new there. They could come back after connecting.
- A ban on the network behind your bouncer no longer cuts AppleCat off from the bouncer.
- The message list has a row for the keyboard again after you were in another conversation. Tab went to a row out of sight, and nothing was read.
- Tab goes to the open conversation in the list of conversations, not to the first one.
- Settings, passwords and logs can only be read by you, also those from before.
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
