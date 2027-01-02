# Keyboard shortcuts

These are the usual ones. `/shortcuts` lists those that you have, and `/bind` changes them. [Making it your own](customizing) has how.

<!-- linux -->
The terminal and the desktop keep their shortcuts apart. If you used an earlier version, the first time the terminal starts it copies your shortcuts for commands onto keys that are free here. It leaves your desktop shortcuts as they were.
<!-- /linux -->

Shift+Tab always completes the previous match.

<!-- linux -->
GNOME Terminal can take Alt+1 to Alt+0 for its tabs, Ctrl+Page up and Ctrl+Page down for the previous and next tab, and F11 for full screen. To go to a buffer, press Escape and then the digit, or type its number with a slash, such as `/3`.
<!-- /linux -->

<!-- mac
Some terminals take a few of these for their own tabs. To go to a buffer, press Escape and then the digit, or type its number with a slash, such as `/3`.
-->

<!-- linux -->
On a Linux text console, Alt+Left and Alt+Right can switch consoles, and the console can take Alt+Up too. If these keys don't reach AppleCat, use `/bind` to choose other keys for the previous and next buffer and the previous message.
<!-- /linux -->

<!-- mac
Alt is the Option key of your Mac. If it writes special letters instead, [Getting started](getting-started) says how to change that in your terminal.
-->

Some terminals, desktops and screen readers use a few of these keys themselves, and then they don't reach AppleCat. The commands for the same things always work.

## Buffers

- Alt+1 to Alt+0: The first ten buffers, of which 1 is the status buffer
- Alt+Right: Next buffer
- Ctrl+N: Next buffer
- Alt+Left: Previous buffer
- Ctrl+P: Previous buffer
- Alt+A: Next unread
- Alt+Z: Last viewed buffer
- Alt+Q: Last private chat
- Alt+W: List buffers
- Ctrl+X: The next channel to type to, in a buffer that has several. Elsewhere the next network
- F6: Next part of a split screen
- Shift+F6: Previous part of a split screen

## Messages

- Page up: The page of messages before
- Page down: The page of messages after
- Ctrl+End: Go to the newest message
- Alt+Up: Previous message
- Alt+Down: Next message
- Alt+Home: First message
- Alt+End: Last message
- Alt+Shift+Up: Previous mention
- Alt+Shift+Down: Next mention
- Alt+Shift+Left: Previous message of the same person
- Alt+Shift+Right: Next message of the same person
- Alt+Shift+Page up: Previous message with a link
- Alt+Shift+Page down: Next message with a link
- Alt+R: Reply to the message last read
- Alt+L: Open the link in the message
- Alt+U: Copy the link in the message
- Alt+C: Copy message
- Alt+M: Copy several messages, from this one on
- Alt+J: First unread message
- Alt+O: Older messages

## What there is to know

- Alt+S: Status, which is where you are, how you are connected and what is unread
- Alt+T: Topic
- Alt+N: Nick list
- Alt+Page up: Page up in the nicks at the side
- Alt+Page down: Page down in the nicks at the side
- F12: Repeat last speech
- Shift+F12: Repeat earlier speech
- F1: This guide
- Alt+K: List keyboard shortcuts

## The line you type in

- Enter: Send
- Alt+Enter: Start a new line in the message
- Tab: Finish a nick, a channel, a command or what comes after it
- Shift+Tab: Go back to the one before
- Up and Down: What you sent before
- Ctrl+R: Search what you sent
- Ctrl+C: Empty the line, or leave a question
- Escape: Leave a question
- Ctrl+A and Ctrl+E: The beginning and end of the line
- Alt+B and Alt+F: A word back and forth
- Ctrl+W: Remove the word before the cursor
- Ctrl+U and Ctrl+K: Remove everything before the cursor, or after it

The last few are those of your shell. What you have in `~/.inputrc` counts here too.

You can press Escape and then a letter instead of holding Alt. Press the letter within a second. Escape by itself leaves a question or a search. In vi mode it switches from typing to giving commands.

Left, Right, Backspace and Delete take a whole letter or emoji at a time, even when it has several parts.

## The screen

- Ctrl+L: Draw the screen again. With the plain layout, empty it
- Ctrl+Z: Put AppleCat in the background of your shell. `fg` brings it back

These have no keys at first, and you can give them some with `/bind`: bold, italic and the other styles, the raw log, Do not disturb, the status bar, backing up and more. `/bind -list` has all of them.
