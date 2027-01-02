# Troubleshooting

## The terminal

**A key does nothing, or something else.** Your terminal, your desktop or your screen reader may use it. The commands for the same things always work, `/shortcuts` lists the keys that AppleCat has, and `/bind` changes them.

**Colors or signs are wrong.** AppleCat finds out what your terminal can do. [How it looks](look) has the settings for when it is wrong, such as `/terminal_colors 16` and `/terminal_encoding ascii`.

**The screen is a mess.** Something else wrote on it. Ctrl+L draws it again.

**It says that AppleCat is already running.** One AppleCat runs with a data folder at a time, on the desktop or in a terminal. Type yes to go on here. [Sessions](sessions) has how to run two.

## Connecting

**It can't connect.** The server's own buffer or the status buffer says why. Check the address and the port with `/server list`: 6697 is usual with TLS, and 6667 without. If other networks work, this one may be down.

**The certificate can't be trusted.** AppleCat says what is wrong with it. If it has expired or the server signed it itself, ask the people who run the network for its fingerprint. When it is the one that AppleCat shows, you can trust that certificate and no other. If you can't ask anyone, don't. Also check the date on your computer: with a wrong one, every certificate looks expired.

**It says that you connect too often, or are throttled.** AppleCat waits longer then. Each new try by hand makes it worse.

**You are banned.** AppleCat stops trying. The message usually says whom to write to. Behind a bouncer, AppleCat stays connected to the bouncer.

**The connection is lost again and again.** AppleCat comes back by itself, more slowly each time. `/lag` shows whether the connection is slow.

**It breaks every few minutes, always after the same time.** That is often IPv6: some routers give out addresses that run out too soon. AppleCat goes over to IPv4 by itself after the first time. To begin with IPv4, type `/set ip_version prefer_ipv4`. If the server has only IPv6, look for a newer version of your router's software.

**A quiet connection is cut off.** Some routers forget connections that say nothing. A lower number, such as `/set ping_seconds 30`, keeps it going.

## Nick and login

**Your nick is taken.** AppleCat takes one of your alternate nicks, or yours with a number, and goes back to yours when it is free. If it is you from a connection that broke, `/ns ghost NICK PASSWORD` or `/ns regain NICK PASSWORD` frees it, depending on the network.

**The login fails.** Check the account name: it can differ from your nick. If the network has no SASL, use NickServ, as [Networks](networks) says. Some want you to confirm your email address first.

**You can't join a channel.** [IRC basics](irc-basics) has what each reason means. If you have to be logged in, put the login into the network's settings and don't type it each time. With a password (SASL), you are logged in before AppleCat joins anything.

## Messages

**A message wasn't sent.** AppleCat says why. The text is in the line again, or Up brings it back.

**The times are wrong.** AppleCat shows the server's time, in your time zone. If a server's clock is wrong, type `/set timestamp_own_clock on`.

**Old messages are missing.** What your bouncer or server no longer has can't be brought back. `/set keep_history` says whether the history on this computer is on, and `/set history_days` how long it is kept.

**You don't see someone's messages.** `/ignore` lists everyone you ignore, `/filter` the texts that hide messages, and `/requests` who is waiting to be accepted.

**Joins and quits are missing.** They can be hidden, grouped, or left out for people who haven't said anything lately. `/buffer hidelevel` says what is hidden here, and `/set hide_levels`, `group_traffic` and `smart_filter` are for everywhere.

## Speech, sounds and notifications

**AppleCat isn't heard from another console or window.** Check these in turn:

<!-- linux -->
1. Is speech on? `/ftts` turns it on or off and says which, and `/ftts background` that for the background.
2. Is it on here? `/ftts here` does the same for the open buffer.
3. Is Do not disturb on? `/dnd` turns it on or off.
4. Is `/set speech_through` on `auto`, or on the screen reader in use? AppleCat speaks to Orca directly from version 49 on, to Cthulhu, and to Fenrir in its newer version that is written in Go.

Without a screen reader, nothing is spoken unless you type `/set speech_fallback_voice on`. That voice comes from Speech Dispatcher, which has to be installed.
<!-- /linux -->

<!-- mac
1. Is speech on? `/ftts` turns it on or off and says which, and `/ftts background` that for the background.
2. Is it on here? `/ftts here` does the same for the open buffer.
3. Is Do not disturb on? `/dnd` turns it on or off.
4. Is VoiceOver allowed to read what is new in your terminal? Its own settings decide that.

Without VoiceOver, nothing is spoken unless you type `/set speech_fallback_voice on`.
-->

**Too much is spoken.** See [With a screen reader](screen-readers).

**A channel or chat is silent.** `/ftts here` turns its speech on or off. `/chanset` says whether it is muted and what is spoken of it. Messages with a text from `/set speech_filters` aren't spoken anywhere.

**You heard nothing when a message came.** Type `/debug speech`. It says what took the last text, such as your screen reader, and lists the last things that weren't spoken or had no sound, each with the reason.

**There are no sounds.** Type `/debug sounds`: from then on, AppleCat says of each sound whether it played, and if not, why. `/debug sounds off` ends that. These are the usual reasons:

<!-- linux -->
1. Sounds are off, or the volume is low. `/set sounds` and `/set sound_volume` say that, and `/soundprofile` which sounds there are.
2. Do not disturb is on. `/dnd` turns it on or off.
3. The buffer is muted. `/chanset muted off` ends that.
4. There were many in a short time. `/set sound_limit off` lets them all play.
5. They go elsewhere. `/set sound_system` has PipeWire, PulseAudio and ALSA to choose from, and over SSH, `/set ssh_sounds` decides.
6. SoX is missing. Sounds need libsox, which comes with it. On Debian and Ubuntu, `libsox-fmt-all` has the parts of it for mp3, flac, ogg and opus files and for PulseAudio.
<!-- /linux -->

<!-- mac
1. Sounds are off, or the volume is low. `/set sounds` and `/set sound_volume` say that, and `/soundprofile` which sounds there are.
2. Do not disturb is on. `/dnd` turns it on or off.
3. The buffer is muted. `/chanset muted off` ends that.
4. There were many in a short time. `/set sound_limit off` lets them all play.
5. You are connected over SSH. `/set ssh_sounds` decides what you hear then.
6. SoX is missing. Type `brew install sox` in your shell.
-->

A sound of your own plays for 15 seconds at most.

<!-- linux -->
**There are no notifications.** `/notifications status` says what holds them back and where they go, and `/notifications test` sends one. Those of the desktop need one that is running for the same user, and come only while AppleCat isn't in front, unless you type `/set notify_in_front on`. Your desktop may have a Do not disturb of its own.
<!-- /linux -->

<!-- mac
**There are no notifications.** `/notifications status` says what holds them back and where they go, and `/notifications test` sends one. Those of macOS come from Script Editor, so look for that name under Notifications in System Settings. They come only while AppleCat isn't in front, unless you type `/set notify_in_front on`. A Focus of the Mac holds them back too.
-->

## Passwords

<!-- linux -->
**AppleCat forgets passwords.** It keeps the key to them in the keyring of your desktop, or has systemd protect it. When it finds neither, it asks where to save them. If you chose to save none or closed the question, type `/set secret_storage folder` to have them saved in its folder. [Updates and privacy](updates-privacy) has more.

**Your saved passwords can't be reached.** The keyring that has their key is locked or isn't running. Unlock it, and start AppleCat again. Until then, new passwords are forgotten when AppleCat closes, and the saved ones stay as they are.

**The key to your saved passwords isn't on this computer.** AppleCat says so when its data folder was copied from another computer. The key stays in the keyring or with systemd there, so the copied passwords can't be read here. To take them along, type `/set secret_storage folder` or `password` on the other computer, close AppleCat there, and copy the folder again. Or use `/backup create -password PASSWORD` there, and restore that backup here. Or type them again: close AppleCat, take `secrets.key` and `secrets.json` out of the folder, and start it again. AppleCat never deletes the two by itself.
<!-- /linux -->

<!-- mac
**Your saved passwords can't be read.** The file `secrets.key` in AppleCat's folder has the key to them. Without it, type your passwords again. If you copied the folder from Linux, type `/set secret_storage folder` there first, close AppleCat, and copy it again.
-->

**You forgot the password for your saved passwords.** Nobody can open them without it. After a wrong try, you can choose to put them aside and start without them. The files stay in the data folder, with `.locked` at the end of their names, in case you remember it. Then type your passwords again.

## Files

**A file or direct chat over DCC doesn't start.** It goes straight from one computer to the other, so one of the two has to let the other connect. AppleCat says what went wrong, and who tried to connect to which address and port. `/dcc` and the server's buffer have that too.

- **Nobody answered:** the address may be wrong, or a router or firewall is in between. If AppleCat adds that the server shows another address for that person, their client gave a wrong one. They have to correct it, or offer the file as a passive (reverse) DCC.
- **The connection was refused:** the computer is there, but their client isn't waiting any more, or their router doesn't pass the port on. Ask them to offer it again.
- **An address that only works inside the same network:** it starts with 10, 192.168, 172.16 to 172.31 or 100.64 to 100.127. It works only when both of you are in the same home or company. Otherwise the one who gave it has to set the address of their router.
- **They didn't connect:** they may not have accepted, or couldn't reach you. AppleCat says which address and port their client was told.
- **They didn't answer:** they may not have accepted, or their client doesn't know passive offers. Type `/set file_connection listen`, and they connect to you.

**You are behind a router, and others have to connect to you.** Easiest is to connect to them: leave `/set file_connection` on `automatic`. When someone makes you a passive offer, or their client can't take one, you need three things:

1. Choose a few ports, such as with `/set file_ports 5000-5010`. Each file or chat that waits needs one. If they are all in use, AppleCat says so.
2. In the router, have these ports passed on to this computer.
3. Type `/set file_address 203.0.113.5` with the address that your router has on the internet. Once it is set, `automatic` has others connect to you as well. When the router gets a new address, change it here. If your provider shares one address among several homes, nobody can connect to you, and you have to connect to them.

**You or the other person use a bouncer.** The server shows the bouncer's address and not the person's own. If you use one, AppleCat can't find out your address by itself, so set `file_address` as above. If the other person does, AppleCat turns their first try away: "Someone at 203.0.113.9 connected and was turned away". If it can only be them, send or take the file again within an hour, and that address is let in. When the server or bouncer takes files, uploading is easier.

**You use a proxy.** AppleCat can connect to others through it, but nobody can connect to you. So you can offer files, and take those where you connect to the other person. A passive offer fails with "They want to connect to this computer, which can't be done through a proxy". Ask for a normal one, or for an upload.

**You chose a local address,** such as that of a VPN. Files, direct chats, uploads, link titles and what scripts get from the web leave from it too. If this computer doesn't have it at the moment, or it is IPv4 and the other one IPv6, AppleCat doesn't go another way and says so.

**It still isn't clear.** Type `/rawlog open`, try again, and then `/rawlog close`. The file has the offer as it was sent, where the address is often one long number. It has addresses of you and others in it, so look before you send it to anyone. `/debugreport` has the settings that you changed and the latest errors, without addresses.

**An upload was held back.** The file tells where or when it was made, or with what, and AppleCat can't remove that. [Encryption and files](encryption-files) says what to do.

**A transfer won't continue.** If the sender doesn't answer within 15 seconds, AppleCat keeps the part you have. Ask for another offer. To start over in a separate file, type `/dcc get -new ann cat.jpg` with the sender's nick and the file name.

## Starting

**AppleCat starts slowly.** Once after an update that is usual. If it is slow each time, start it without scripts and plugins: `applecat-cli --no-scripts`. If it is fast then, unload them one by one. If not, tell us, and send the debug report with it.

## Scripts and plugins

If something odd started after you added one, turn it off and try again. `/debug errors` lists their mistakes. One that needs a newer AppleCat says so.

## Off-the-Record

<!-- linux -->
**It isn't there.** It needs libotr, which most distributions have as a package.
<!-- /linux -->

<!-- mac
**It isn't there.** It needs libotr. Type `brew install libotr` in your shell.
-->

<!-- linux -->
**Your key can't be read.** The keyring with your saved passwords is locked. Unlock it, and start AppleCat again. AppleCat doesn't make another key meanwhile, so nobody has to verify you again. If the old key is gone for good, `/otr newkey` makes another one.
<!-- /linux -->

<!-- mac
**Your key can't be read.** It is among your saved passwords. If the key to those is gone for good, `/otr newkey` makes another one, and others have to verify you again.
-->

**A message can't be read.** The other program still has a chat that yours doesn't know any more. Type `/otr init` to start again, and ask them to say it once more.

## Finding out more

- **`/rawlog open`** writes each line to and from the servers to a file, and `/rawlog close` ends it. Passwords are hidden in it. Messages aren't, so look through it before you show it to anyone. `/raw_log` shows the lines here.
- **`/debug speech`** says what took the last spoken text, and why the last things weren't spoken or had no sound.
- **`/debug sounds`** shows each sound, and why it didn't play.
- **`/debug line`** tells all about the newest line, such as its levels and hidden characters.
- **`/cap`** lists what a server can do and what of that is used.
- **`/debugreport`** has versions, the settings that you changed and the latest errors. It leaves out nicks, channels, networks, addresses, messages and passwords.

## Reporting a problem

Open an issue in [AppleCat for Linux](https://github.com/CatsAreCool710/applecat.linux/issues) on GitHub. Issues are public. You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

When you report a problem, include as much of this as you can.

- what you did, what you expected, and what happened
- the version, from `/about`
- your system and its version, and your terminal
- your screen reader and its version, if it is about reading
- the debug report, after you have read it
