# How it looks

## The whole screen, or line by line

`/set terminal_layout` has two:

- **`windows`** takes the whole screen, with the top line, the messages, the status bar and the line you type in. It can be split to show [several buffers](buffers).
- **`plain`** only writes new messages above the line you type in. Nothing changes afterwards, and your terminal's own scrollback and search have the messages. The pages of Page up are written below what is there.

With `windows`, the messages of a short buffer are right above the status bar, and new ones move the others up. `/set short_buffers top` has them begin at the top instead, under the topic, and new ones come in below them until the screen is full.

## The status bar

It has where you are, your nick, the modes, how slow the connection is, who is typing, and which buffers have something new. A `!` after a buffer there means that someone wants you. The title of the terminal says where you are and what is unread too.

`/status_bar` turns it on and off. `/set status_bar_parts` says what is in it and in which order, from window, network, nick, modes, lag, typing, activity, sound, scripts, more and time:

    /set status_bar_parts time window nick activity

`sound` shows the name of a sound for five seconds when `/set sound_captions on` is in use. `more` says how much is below when you went back in the messages. `/set -default status_bar_parts` goes back to the usual ones.

## Who is typing

It comes at the beginning of the line you type in, as in `[#cats] [ann is typing...]`, and goes away when they stop. From three on, it says how many there are, and `/set typing_names` changes that number. `/set typing_place messages` puts it between the messages instead, and `/set typing_place top` at the beginning of the top line. `/set show_typing off` shows it nowhere.

## The top line

The very top line of the screen is about the buffer you are in. It has the topic of a channel. Where there is none, it has the name, such as that of the person in a private chat. With a split screen, there is still only one.

`/set topic_bar off` takes it away. `/set topic_bar_parts` says what is in it and in which order, from topic and everything that the status bar can have:

    /set topic_bar_parts window topic typing

`/set -default topic_bar_parts` goes back to the topic alone.

## Lists at the sides

`/buffer nicks` shows the nicks at the right side of a channel, and `/buffer buffers` shows your buffers at the left side of the screen. The same command hides them again. Both are off at first.

- `/buffer nicks wider` and `/buffer nicks narrower` change the width by two letters, and `/buffer nicks wider 5` by five. `/buffer nicks 24` makes the list 24 letters wide. All of this works with `buffers` too.
- With the mouse on, you can also drag the line beside a list.
- When the screen is too narrow for a list and at least 30 letters of messages, the list is left out until there is room.

In the list of buffers, a number after a name says how many messages are unread, and `!` that someone wants you. The open buffer is in brackets.

Alt+Page up and Alt+Page down go through the nicks. They are in the order of their roles. `/set nicklist_order name` puts them by name, and `spoke` puts whoever spoke last first.

## Messages

- `/format list` lists presets, and `/format messages 2` takes one. `/set message_layout` has nicks in columns, for example.
- `/set timestamps off` leaves out the time of messages, on the screen and when you read them. `/set timestamp_screen after` puts it at the end of a message. `timestamp_format` says how it is written, `timestamp_seconds` adds seconds, and `timestamp_once` shows it only when it changes. `/set timestamp_skip_answers on` leaves out only the time of what commands answer, and `/set answer_indent on` moves what has no time in by two letters.
- `/set nick_brackets` says what is around a nick.
- `/set group_traffic on` puts joins, parts and quits in a row in one line, and `/set fold_messages 500` shows only the start of longer messages. `/unfold` writes all of the newest one.

## Accessibility

Choose the size of the letters in your terminal. In AppleCat, `/set -section accessibility` lists the settings for making text easier to read.

- `/set high_contrast on` makes colors stand out more from the background.
- `/set nick_shapes on` gives each nick a shape so that you can tell people apart without colors.
- `/set bold_text on` makes messages bold.
- `/set sound_captions on` shows what a sound is for in the status bar when the bar is visible.

If the terminal does not report its background color, AppleCat uses the terminal's text color for nicks, times and events. Colors in messages still work. Use `/set theme light` on a light background or `/set theme dark` on a dark one. To leave out colors, start with `NO_COLOR=1 applecat-cli`.

[With a screen reader](screen-readers) describes the plain layout and what can be left off the screen. [Troubleshooting](troubleshooting) says how to report a problem on GitHub. You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

With nick shapes or without colors, `/names` puts a star after each nick that is away. `/awaylist` says who is away even when there are too many to name at the end of the list.

## Colors

Colors follow your settings and your color theme, and are made readable on the background of your terminal.

- `/colortheme` lists the themes, and `/colortheme Midnight` uses one. `/colortheme show Twilight` shows a few messages in its colors. `/colortheme default` goes back to the usual ones.
- `/set color.link orange` changes one color, and `/set color` lists all of them. `/colors -reset -yes` puts all back.
- `/nick_color ann purple` gives ann a color of your own.
- `/set show_colors off` leaves out the colors that others put in theirs.
- `/colortheme save My colors` keeps the colors you have now as a theme, and `/colortheme export My colors` makes a file of it for others.

## What your terminal can do

AppleCat finds this out by itself, on the Linux console and in GNU Screen and tmux too. If it is wrong, these set it:

- `/terminal_colors` is `auto`, `all`, `256`, `88`, `16`, `8` or `none`. `NO_COLOR` turns colors off as well.
- `/terminal_encoding` is `auto`, `utf-8`, `ascii`, or another encoding such as `ISO-8859-1`. Letters that it doesn't have are written with the closest ones, and emoji by their names. With `auto`, it is what `LC_ALL`, `LC_CTYPE` or `LANG` say.
- `/terminal_background` is `own`, or `theme` for the background of your color theme while AppleCat runs. That doesn't work in GNU Screen or on the Linux console.
- `/terminal_wide_signs on` is for terminals that show signs such as arrows twice as wide, as some do for Chinese, Japanese and Korean.

Ctrl+L draws the screen again.

## The mouse

`/set mouse on` lets you use the mouse where the whole screen is taken:

- Click a buffer in the list to go there, and a nick to open a private chat.
- Click a part of a split screen to go to it.
- Drag the line beside a list, the line between two buffers beside each other, or the title between two below each other, to change their sizes.
- The wheel scrolls what the mouse is over: messages, nicks or buffers.

It is off at first, so that your terminal can select text as usual. With it on, selecting takes Shift in most terminals.
