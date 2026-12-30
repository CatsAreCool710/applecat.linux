# Buffers

Everything that you have open is a buffer: the status buffer, each channel and each private chat. `/window` and `/w` work as well as `/buffer`, and `/wc` closes one.

The status buffer is always number 1. What servers say comes there, and commands that you type there go to the network you used last. Ctrl+X goes to the next network, and `/buffer status example` to the one you name. The status buffer never closes.

You see the open buffer, and what is said about the others: mentions, private messages, and whatever else you choose with the [speech settings](speech-sounds). When you go to another buffer, it shows what you haven't seen there.

## Going from one to the next

- **Alt+1 to Alt+0** open the first ten buffers, and `/buffer 12` or `/12` any of them.
- **Alt+Left and Alt+Right,** or Ctrl+P and Ctrl+N, go to the previous and next one.
- **Alt+A** goes to the next one with something unread, mentions and private messages first.
- **Alt+Z** goes back to the one you were in before, and Alt+Q to the last private chat. Pressed again, it goes to the one before, and after all of them back to where you were, so with one private chat it goes there and back.
- **Alt+W** lists all buffers with their numbers, as `/buffer` does.
- **`/goto cats`** opens the one with cats in its name.

## Reading back

Page up and Page down go back and forth in the messages, and load older ones at the beginning. Ctrl+End goes to the newest. Alt+J goes to the first message you haven't read. `/set scroll_half_pages on` makes a page half as long.

In the layout with windows, new messages stay unread while you look back. The first one brings a count below the messages. As more come, the count changes at most once every ten seconds. Mentions and private messages come through in full. Alt+S tells you when there is more below. Page down to the end or press Ctrl+End to catch up. Sending a message takes you there too.

A long answer starts at the top. The last row tells you how much is left. Use Page down to read on.

To go message by message, use Alt+Up and Alt+Down, and Alt+Home and Alt+End for the first and last one. [History and logs](history) has searching.

`/unread` says which buffers have something new, `/catchup` reads what you haven't read here, and `/markread` marks it as read. `/markread -all` does so everywhere.

## Closing

`/close` closes the open buffer and leaves the channel. You are back in the one you used last. `/set buffer_after_close neighbor` goes to the next one instead. `/part -keep` leaves the channel, and its messages stay open to read.

`/buffer close 5 10` closes the buffers from 5 to 10. `/buffer protect` keeps the open one from being closed until you type `/buffer protect off`.

`/reopen` opens the last one that you closed again, and joins the channel if you were in it. Typed again, it is the one that you closed before. That goes back to when AppleCat started, and [History and logs](history) has the older ones.

## Their order and numbers

`/buffer move up` moves the open buffer one number up, and `/buffer move 5` to the fifth place. `/pin` keeps it above the others. `/layout save` has every buffer keep its number, also after a restart, and `/layout save evening` and `/layout load evening` keep several such orders.

## Settings of one buffer

`/chanset` lists what can be different in the open buffer, and `/chanset muted on` changes one. `/chanset muted off` turns muting off.

## Several channels in one buffer

`/buffer new pets #cats #dogs` makes a buffer that shows both, and each message says where it is from. What you type goes to one of them, which the start of the line names.

- Ctrl+X goes to the next one to type to, and `/buffer talk #dogs` to one of your choice. When two names are the same, the prompt gives the network too. `/buffer talk #dogs on Example` chooses the one on Example.
- `/buffer add #birds` and `/buffer remove #birds` change what is in it. If several networks have a #birds, `/buffer add -network Example #birds` chooses the one on Example. Put quotes around a network name with spaces. Without `-network`, AppleCat looks first for a channel outside this buffer. It tries the network you type to, then the one you were on before.
- `/buffer name animals` gives it another name.
- `/buffer close` closes it. Its channels stay joined, and have places of their own again.

Any channel or private chat can take others into its buffer in the same way: `/buffer add #dogs` in #cats puts both in one. Such a buffer is called after what is in it, and when only one is left, that has its own buffer again.

- `/join -window #dogs` and `/query -window ann` open one in the buffer where you are.
- `/buffer item move 3` moves the channel you type to into buffer 3.
- `/set autoclose_windows on` closes a buffer that you made with the last channel in it.
- `/set print_active_channel off` leaves out the name of the channel at messages of the one you type to.

When someone who is in several channels of a buffer quits or takes a new nick, that is one line there, with the names of the channels. `/set show_joins_once on` does the same for joining and leaving.

A buffer can also take lines of some kinds from everywhere. `/buffer new notices NOTICES` makes one that has all notices. `/help own_buffers` and `/help levels` have more.

## Splits

You can see several buffers at once, below or beside each other.

- `/buffer split` shows another buffer below this one, and `/buffer split right` one beside it. A number or name after it says which, as in `/buffer split right 3` or `/buffer split #dogs`.
- F6 and Shift+F6 go from one to the next. So do `/buffer up`, `down`, `left` and `right`.
- `/buffer grow` and `shrink` change the height, and `wider` and `narrower` the width. A number after them says by how much. `/buffer balance` makes all the same size.
- `/buffer zoom` shows only this one, until you type it again.
- `/buffer stick` keeps a buffer in its place while you open others.
- `/buffer unsplit` takes this one away, and `/buffer unsplit all` all the others.

With the mouse on, click a line between buffers or beside a list, then click where you want the line to go. Between buffers one above the other, click the title of the upper one. You can also drag the line. On the line, one step of the wheel moves it one column or row. Scroll up to move left or up, down to move right or down.

The next start has them again. Splits are for the layout that takes the whole screen, so `/buffer split` turns that on when you use the plain one.
