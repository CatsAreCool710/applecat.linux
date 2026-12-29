# In the terminal

`applecat-cli` is AppleCat for the terminal, on a text console, in a window of your desktop or over SSH. It has the same commands and settings as the desktop version, and shares them with it.

## What it looks like

It takes the whole screen. The topic is at the top, then the messages of one buffer, a status bar, and the line you type in. When you leave, what was there before comes back.

The line you type in begins with where you are:

    [(status)] /connect Libera.Chat
    [(status)] /join #cats
    [#cats] Hello!

If you would rather have new messages only written above the line you type in, type `/set terminal_layout plain`. Nothing changes afterwards then, and your terminal's own scrollback and search have the messages. `/set terminal_layout windows` goes back.

## The first start

AppleCat asks for your nick, and whether you use a screen reader. If you do, it leaves out the status bar and the topic above the messages, as they would be read each time they change. Escape or a command leaves a question. `/setup` asks again, and `/set screen_reader on` or `off` changes the second answer.

Then connect to a network and join a channel:

- `/connect` takes the name of a network, or an address. `/network` lists the networks you have.
- `/join #cats` joins a channel, and `/list` shows which ones there are.
- `/network add -nick ann Example irc.example.org` adds a network, and `/help network` has the rest.

`/help` lists the commands, and `/help join` explains one. `/set` lists the settings, and `/set NAME VALUE` changes one. `/quit` leaves AppleCat, and `/disconnect` only the network you are in.

## Buffers

What other programs in the terminal call windows are buffers here: the status buffer, and one for each channel and private chat. `/window`, `/w` and `/wc` work as well as `/buffer`.

The status buffer is always number 1. What servers say comes there, and commands that you type there go to the network you used last. Ctrl+X goes to the next network.

You see the open buffer, and what is said about the others: mentions, private messages, and whatever else you choose in the speech settings. When you go to another buffer, it shows what you haven't seen there.

- **Alt+1 to Alt+0** go to the first ten buffers, and `/buffer 12` to any.
- **Alt+Left and Alt+Right,** or Ctrl+P and Ctrl+N, go to the previous and next one.
- **Alt+A** goes to the next one with something unread, and Alt+Z to the one you were in before.
- **Alt+W** lists all buffers, as `/buffer` does. `/buffer move up` changes the order.
- **`/wc`** closes one, and you are back in the one you used last. `/set buffer_after_close neighbor` goes to the next one instead.

Page up and Page down go back and forth in the messages, and load older ones at the beginning. Ctrl+End goes to the newest.

### Several channels in one buffer

`/buffer new pets #cats #dogs` makes a buffer that shows both, and each message says where it is from. What you type goes to one of them, which the start of the line names. Ctrl+X goes to the next, and `/buffer talk #dogs` to one of your choice. `/buffer add #birds` and `/buffer remove #birds` change what is in it, and closing it leaves no channel.

### Splits

You can see several buffers at once.

- `/buffer split` shows another buffer below this one, and `/buffer split right` one beside it. A number after it says which.
- F6 and Shift+F6 go from one to the next.
- `/buffer grow`, `shrink`, `wider` and `narrower` change the size, and `/buffer balance` makes all the same.
- `/buffer zoom` shows only one for a while.
- `/buffer stick` keeps a buffer in its place while you go to others.
- `/buffer unsplit` takes one away, and `/buffer unsplit all` all but one.

The next start has them again. Splits are for the usual layout, not the plain one.

## The status bar

It has where you are, your nick, how slow the connection is, who is typing, and which buffers have something new. A `!` after a buffer there means that someone wants you. Alt+S says all of it, also without a status bar.

Who is typing also comes at the beginning of the line you type in, as in `[#cats] [ann is typing...]`, and goes away when they stop. From three on, it says how many there are, and `/set typing_names` changes that number. With a screen reader the line doesn't change while you write something. `/set typing_place messages` puts it between the messages instead, and `/set speech_typing off` leaves it to the status bar.

`/status_bar` turns it on and off, and `/set status_bar_parts` chooses what is in it. `/set topic_bar off` takes the topic away. `/set nick_list_bar on` shows the nicks beside a channel, which Alt+Page up and Alt+Page down go through.

## Keys

The line you type in works like that of your shell, and also uses what you have in `~/.inputrc`.

- **Tab** finishes a nick, a channel, a command and what comes after it. In an empty line, it goes through the people you wrote with last. After `/topic `, it puts in the topic there is.
- **Up and Down** go through what you sent, and Ctrl+R searches it.
- **Alt+Enter** starts a new line in a message. Pasted lines are only sent when you press Enter.
- **Ctrl+C** empties the line, or leaves a question.
- **Alt+Up and Alt+Down** read message by message, Alt+Home and Alt+End the first and last one, and Alt+Shift+Up and Alt+Shift+Down the mentions of you.
- **Alt+R** replies to the message that was read last.
- **Alt+J** goes to the first unread message, and Alt+O loads older ones.
- **Alt+T** says the topic, and Alt+N who is in the channel.
- **Alt+Q** goes to the last private chat.
- **F12** says the last thing again.
- **Ctrl+L** draws the screen again.
- **Alt+K** lists all keys, as `/shortcuts` does.

`/bind` changes them, and `/bind -list` has everything that can have a key. The keys of the terminal are kept apart from those of the desktop version.

Some terminals and desktops use a few of these keys themselves, and then they don't reach AppleCat. The commands for the same things always work.

## Lists and questions

A search, the channel list or a list from a script is written as numbered lines. Type a number to choose one, or press Enter to close the list. A command closes it too. If you pasted the command, AppleCat asks before it runs.

When a text would make many messages, AppleCat asks what to do with it, and you answer with a word, such as `send`, `line`, `paste` or `no`. Questions where a mistake would matter need the whole word `yes`.

## Colors and signs

Colors follow your settings and your color theme, and are made readable on the background of your terminal. AppleCat finds out by itself what your terminal can do, on the Linux console and in GNU Screen and tmux too. If it is wrong, these set it:

- `/terminal_colors` is `auto`, `all`, `256`, `88`, `16`, `8` or `none`. `NO_COLOR` turns colors off as well.
- `/terminal_encoding` is `auto`, `utf-8`, `ascii`, or another encoding such as `ISO-8859-1`. Letters that it doesn't have are written with the closest ones, and emoji by their names.
- `/terminal_background` is `own`, or `theme` for the background of your color theme while AppleCat runs. That doesn't work in GNU Screen or on the Linux console.
- `/terminal_wide_signs on` is for terminals that show signs such as arrows twice as wide.

Codes for bold, colors and the like are letters in reverse in the line you type in: B for bold, C for a color, I for italic, U for underline, S for strikethrough, M for monospace, V for reversed colors, and O for plain text. While a screen reader runs, they are `^B`, `^C` and so on.

`/set mouse on` lets you click and use the wheel. It is off at first, so that your terminal can select text as usual.

## With a screen reader

Your screen reader reads what comes on the screen by itself, on a text console and in a terminal window. AppleCat leaves that to it, so nothing is read twice.

While AppleCat isn't on the screen, it speaks through the screen reader instead. That is so on another console, on the desktop while AppleCat runs on a console, or in another window of tmux or GNU Screen. **Fenrir,** in its newer version that is written in Go, gets what is said directly, and so do **Orca,** version 49 or later, and **Cthulhu**. What you hear then is up to the settings for speech in the background, such as everything or only mentions and private messages. They are the same as in the desktop version: [Speech, sounds and notifications](speech-sounds) has them.

`/set speech_fallback_voice on` turns on a voice for when none of them is running, or only an older Orca. It comes from **Speech Dispatcher**, and is off at first. It then speaks what is on the screen too.

`/set screen_reader on` leaves out what gets in the way of a screen reader: the status bar, the topic above the messages, and the nicks at the side. Each can be turned on again by itself.

`/set speech_through` chooses one screen reader, with `auto`, `orca`, `cthulhu`, `fenrir` or `none`. If AppleCat doesn't find Fenrir, `/set fenrir_socket` takes the path of its socket.

Alt+S says where you are and what is unread, and F12 says the last thing again.

## In GNU Screen or tmux

AppleCat goes on there when you detach, and is as you left it when you come back. The title of the window says where you are and what is unread.

- `/set away_when_detached on` marks you away while it is detached, and back when you return.
- For 24-bit colors, GNU Screen or tmux has to pass them on. If yours does, type `/terminal_colors all`.
- When AppleCat is in a window that you don't see, it speaks as described above.

Over SSH, all of it works the same. What you copy goes to the computer that you sit at, if its terminal allows that.

## Together with the desktop version

Both versions share your settings, history and passwords, and one of them runs at a time. To go from one to the other, start the other one:

- **`applecat`** opens a window that offers to close AppleCat in the terminal and go on here.
- **`applecat-cli`** asks the same in the terminal. Enter alone means no.
- **`--take-over`** with either version does it without asking, such as over SSH.

The one that was running keeps what you were writing, disconnects and closes. The new one connects to the same networks and opens the same buffer. You are no longer away then, file transfers stop, and Off-the-Record chats have to be started again.

To use both at once, start one of them with `--data FOLDER`. It then has settings, history, passwords and connections of its own.

`applecat-cli --help` lists what can be typed after the name.
