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

`/history list` lists every buffer with history, also those that are closed, and `/history list -closed` only those. `/history open #cats` opens one to read it, without joining the channel. `/deletehistory #cats` says how much there is of one, and with `-yes` deletes it.

`/clear` empties the screen of this buffer, and the history stays.

## Text logs

These are plain files for other programs to read. They are off until you type `/set log on`, or `/log on` for one buffer. `/set log_` lists the settings for them: the folder, the names, when a new file starts, and which lines go in.

`/log open mentions.log HILIGHT` also writes every mention from everywhere to one file.

## Exporting

`/export` writes the history of a buffer to a text file and says where it is. `/export cats.txt` puts it in your own folder. `-days 7` takes only the last week, `-messages` only what people said, `-nohosts` leaves out where they connect from, and `-all` writes every buffer of the network.

## Backup

`/backup` puts your settings, scripts and themes in one file. It asks whether the history goes in too, for a password, and where the file goes. Saved passwords and encryption keys are only in it if you type a password. `/restore` asks for the file, says what it would replace, and starts AppleCat again.

Without questions, it is `/backup create cats.zip` and `/backup restore cats.zip`. `/help backup` has the options.
