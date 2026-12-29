# History and logs

## History

AppleCat keeps what was said on this computer, and starts where you left off. Page up loads older messages at the beginning, also from servers and bouncers that keep them, and so do Alt+O and `/history`.

- `/search dinner` lists every message with that word, from all buffers, with numbers. Type the number of one to go there.
- `/find dinner` goes to the last message with it in this buffer. `/find -older` and `/find -newer` go on from there.
- `/lastlog dinner` lists the messages here with it. `-before 2 -after 2` adds those around each.
- `/gsearch -nick ann dinner` searches everything that ann wrote. `-network`, `-channel` and `-server` choose where, the last for what your bouncer keeps.
- `/scrollback goto yesterday` goes to a day, `/scrollback goto 14:05` to a time, and `/scrollback end` back to the newest.
- Alt+J goes to the first message you haven't read.

These settings say what is kept: `keep_history` turns it on or off, `history_days` is how long, `history_size` how much, and `history_fetch` how much to get from the server after you were away. Encrypted buffers are left out unless you type `/set keep_encrypted on`.

When you keep it for less time or in less space than before, AppleCat first says how many older lines that deletes. `/set history_days 30 -yes` then does it.

## Channels and chats that you closed

- `/reopen` opens the last one again and joins its channel, as long as AppleCat hasn't been closed since.
- `/history list -closed` lists those that you closed and whose history is still there. Without `-closed`, the open ones are listed too.
- `/history open #cats` opens one to read it, without joining the channel.
- `/export -buffer #cats` writes it to a file.
- `/deletehistory #cats` says how much there is of one, and with `-yes` deletes it for good.

`/set history_closed` says what becomes of the history when you close a buffer: `keep`, `delete` or `ask`. With `ask`, you type `keep`, `delete` or `export` after closing it. `export` writes it to a text file first and then deletes it.

## Clearing the screen

`/clear` empties the screen of this buffer, and the history stays.

## Text logs

These are plain files for other programs to read. They are off until you type `/set log on`, or `/log on` for one buffer. `/set log_` lists the settings for them: the folder, the names, when a new file starts, and which lines go in.

`/log open mentions.log HILIGHT` also writes every mention from everywhere to one file.

## Exporting

`/export` writes the history of this buffer to a text file and says where it is. `/export cats.txt` puts it in your own folder. Options say what goes in and how it looks, and can be used together:

- **Which buffer:** `-buffer #cats` takes another one, which needn't be open, and `-network Example` says on which network. `-all` takes every buffer of the network, `-closed` with it only those that you closed, and `-network all` those of all networks.
- **Which days:** `-days 7` takes the last week, and `-from 2026-12-01 -to 2026-12-24` these days, both included.
- **Which lines:** `-messages` takes only what people said. `-only messages,joins` chooses among messages, actions, joins, quits and other.
- **Who said it:** `-nohosts` leaves out where people connect from. `-nonicks` writes nick1, nick2 and so on in place of the nicks, for when you want to show a conversation without showing who was in it.
- **Kind of file:** `-format html` makes a web page, `csv` a table for a spreadsheet, and `json` is for other programs.
- **How it looks:** `-time "[HH:mm]"` is the time before each line, also `iso`, `unix` or `none`, and `-utc` writes it in UTC. `-colors` keeps colors and bold, `-header` begins with what it is from, and `-day_lines` marks where a new day starts.
- **Several files:** `-files month` starts a new one each month. `day` and `year` work too.
- **Zip:** `-zip` puts everything in one zip file, and `-password PASSWORD` encrypts it. The names of the files in it can still be seen, and not every program can open one with a password. 7-Zip can.

For example, `/export -all -files month -zip` writes every buffer of the network, with a file for each month, in one zip file.

## Backup

`/backup` puts your settings, scripts and themes in one file. It asks whether the history goes in too, for a password, and where the file goes. Saved passwords and encryption keys are only in it if you type a password. `/restore` asks for the file, says what it would replace, and starts AppleCat again.

Without questions, it is `/backup create cats.zip` and `/backup restore cats.zip`. `/help backup` has the options.
