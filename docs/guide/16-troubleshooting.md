# Troubleshooting

## Connecting

**It can't connect.** The server's own buffer says why. Check the address and the port in the network's settings: 6697 is usual with TLS, and 6667 without. If other networks work, this one may be down.

**The certificate can't be trusted.** AppleCat says what is wrong with it. If it has expired or the server signed it itself, ask the people who run the network for its fingerprint. When it is the one that AppleCat shows, you can trust that certificate and no other. If you can't ask anyone, don't. Also check the date on your computer: with a wrong one, every certificate looks expired.

**It says that you connect too often, or are throttled.** AppleCat waits longer then. Each new try by hand makes it worse.

**You are banned.** AppleCat stops trying. The message usually says whom to write to. Behind a bouncer, AppleCat stays connected to the bouncer.

**The connection is lost again and again.** AppleCat comes back by itself, more slowly each time. Ctrl+Shift+G says the lag, which shows whether the connection is slow. The status bar has it when it is more than a second.

**It breaks every few minutes, always after the same time.** That is often IPv6: some routers give out addresses that run out too soon. AppleCat goes over to IPv4 by itself after the first time. To begin with IPv4, choose Prefer IPv4 under Connection in Settings, or type `/set ip_version prefer_ipv4`. If the server has only IPv6, look for a newer version of your router's software.

**A quiet connection is cut off.** Some routers forget connections that say nothing. A lower number of seconds between two checks, under Connection, Reconnecting, keeps it going.

## Nick and login

**Your nick is taken.** AppleCat takes one of your alternate nicks, or yours with a number, and goes back to yours when it is free. The alternate nicks are on the General page of Settings, under Program (`/set alternate_nick ann_`), or in the settings of the network. If it is you from a connection that broke, `/ns ghost NICK PASSWORD` or `/ns regain NICK PASSWORD` frees it, depending on the network.

**The login fails.** Check the account name: it can differ from your nick. If the network has no SASL, choose NickServ password as the login method. Some want you to confirm your email address first.

**You can't join a channel.** [IRC basics](irc-basics) has what each reason means. If you have to be logged in, put the login into the network's settings and don't type it each time. With a password (SASL), you are logged in before AppleCat joins anything.

## Messages

**A message wasn't sent.** AppleCat says why. Press Up in the message box to bring the text back, and send it again.

**The times are wrong.** AppleCat shows the server's time, in your time zone. If a server's clock is wrong, type `/set timestamp_own_clock on`.

**Old messages are missing.** What your bouncer or server no longer has can't be brought back. Under History and logs, look whether the history on this computer is on and how long it is kept.

**You don't see someone's messages.** Look at Ignored, friends, relay bots and nick colors in the Tools menu, which has everyone you ignore, and at the filters under Messages in Settings. Someone new may wait under message requests in the Tools menu.

**Joins and quits are missing.** They can be hidden, grouped, or left out for people who haven't said anything lately. The page Joins, quits and away in the channel's settings (Alt+Enter) has what is shown there.

## Speech, sounds and notifications

**Nothing is spoken.** Check these in turn:

1. Is speech on? Ctrl+Shift+S turns it on or off and says which.
2. Is it on here? Shift+F5 does the same for the open buffer.
3. Is AppleCat in the background? Ctrl+F5 is for that.
4. Is Do not disturb on? Ctrl+Shift+D turns it on or off, and it can turn itself on at the hours you chose.

Without a screen reader, nothing is spoken unless the fallback voice is on, under Accessibility, Fallback voice in Settings.

With one, look at Speak through under Speech, How it is spoken. It should be the screen reader in use, and Orca for Linda. AppleCat speaks to Orca directly from version 49 on, and to Fenrir in its newer version that is written in Go.

**The fallback voice says nothing.** It comes from Speech Dispatcher, which has to be installed.

**Too much is spoken.** See [With a screen reader](screen-readers).

**There are no sounds.** Sounds has a switch, a volume and a profile. Many sounds in a short time are held back; Flood protection there says how many. Under When playing, the sounds can go to another device than you hear, and Play sounds with has PipeWire, PulseAudio and ALSA to choose from. Sounds need libsox, which comes with SoX. On Debian and Ubuntu, `libsox-fmt-all` has the parts of it for mp3, flac, ogg and opus files and for PulseAudio. A sound of your own plays for 15 seconds at most.

**Your spelling isn't checked.** That needs a hunspell dictionary for your language, such as from the package hunspell-en_us, hunspell-en-us or hunspell-en-US. The Spelling tab of the Writing page in Settings says what is missing.

**This guide is plain text, with its links in a list below it.** Pages like this one are web pages when WebKitGTK for GTK 4 is installed. The package is webkitgtk-6.0 on Arch Linux, libwebkitgtk-6.0-4 on Debian and Ubuntu, and webkitgtk6.0 on Fedora. Start AppleCat again after you install it.

**The window stays empty or black, or flickers.** Turn off "Draw with the graphics card" under Appearance, Window in Settings, or type `/set graphics_acceleration off`. It counts from the next start.

**There are no notifications.** `/notifications status` says what holds them back, and `/notifications test` sends one. They come only while AppleCat isn't in front, unless you change that. Your desktop may have a switch for AppleCat as well, and a Do not disturb of its own.

**The window is gone, but AppleCat still runs.** It keeps running when you close it, if you turned that on under General. Start AppleCat again to bring the window back, or use its icon in the tray where your desktop has one.

## Passwords

**AppleCat forgets passwords.** It keeps the key to them in the keyring of your desktop, or has systemd protect it. When it finds neither, it asks where to save them. If you chose to save none or closed the question, type `/set secret_storage folder` to have them saved in its folder. [Updates and privacy](updates-privacy) has more.

**Your saved passwords can't be reached.** The keyring that has their key is locked or isn't running. Unlock it, and start AppleCat again. Until then, new passwords are forgotten when AppleCat closes, and the saved ones stay as they are.

**The key to your saved passwords isn't on this computer.** AppleCat says so when its data folder was copied from another computer. The key stays in the keyring or with systemd there, so the copied passwords can't be read here. To take them along, type `/set secret_storage folder` or `password` on the other computer, close AppleCat there, and copy the folder again. Or use `/backup create -password PASSWORD` there, and restore that backup here. Or type them again: close AppleCat, take `secrets.key` and `secrets.json` out of the folder, and start it again. AppleCat never deletes the two by itself.

**You forgot the password for your saved passwords.** Nobody can open them without it. Cancel the question, and AppleCat starts without them. To save passwords again, close it, take `secrets.key` and `secrets.json` out of the folder, and start it again.

## Files

**A file offered to you, or by you, doesn't start.** It goes straight from one computer to the other, so one of the two has to accept connections. Under File transfers in Settings, change the DCC send mode so that the other side does that. If you are behind a router, choose a few ports there and open them in the router. When the server or your bouncer takes files, uploading is much easier.

**A transfer won't continue.** If the sender doesn't answer within 15 seconds, AppleCat keeps the part you have. Ask for another offer. To start over in a separate file, type `/dcc get -new ann cat.jpg` with the sender's nick and the file name.

## Scripts and plugins

If something odd started after you added one, unload it in Scripts and plugins and try again. One that needs a newer AppleCat says so.

## Off-the-Record

**It isn't there.** It needs libotr, which most distributions have as a package.

**Your key can't be read.** The keyring with your saved passwords is locked. Unlock it, and start AppleCat again. AppleCat doesn't make another key meanwhile, so nobody has to verify you again. If the old key is gone for good, `/otr newkey` makes another one.

**A message can't be read.** The other program still has a chat that yours doesn't know any more. Type `/otr init` to start again, and ask them to say it once more.

## Finding out more

- **Raw log,** in the Tools menu or with `/rawlog -window`, has each line as it goes to the server and comes back. Passwords are hidden in it. Messages aren't, so look through it before you show it to anyone.
- **`/rawlog open`** writes the same lines to a file, which goes on when the window is closed. `/rawlog close` ends it.
- **`/debug sounds`** shows each sound, and why it didn't play.
- **`/debug line`** tells all about the newest line, such as its levels and hidden characters.
- **`/debug errors`** lists the mistakes of scripts and plugins.
- **`/cap`** lists what a server can do and what of that is used.
- **Debug report,** in About AppleCat or with `/debugreport`, has versions, the settings that you changed and the latest errors. It leaves out nicks, channels, networks, addresses, messages and passwords.

## Reporting a problem

Open an issue in [AppleCat for Linux](https://github.com/CatsAreCool710/applecat.linux/issues) on GitHub. Issues are public. You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

When you report a problem, include as much of this as you can.

- what you did, what you expected, and what happened
- the version, from About AppleCat
- your distribution, and your desktop
- your screen reader and its version, if it is about reading
- the debug report, after you have read it
