# Updates and privacy

## Updates

AppleCat is updated the way you installed it. It doesn't replace itself.

- **On Arch Linux,** build the package again, from [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds).
- **Elsewhere,** download the [newest build](https://github.com/CatsAreCool710/applecat.linux/releases), and unpack it in place of the one you have. Your settings and history stay as they are.

After an update, AppleCat shows what is new when it starts. What's new, in the Help menu, shows it at any time. Show what's new after an update, on the General page of Settings, turns off that it opens by itself.

Scripts and plugins have a check of their own, on the Updates tab of the General page: never, when AppleCat starts, every day or every week. When some of yours have a newer version, you are told which. Update them in Scripts and plugins, or with `/script update` and `/plugin update`. What you wrote yourself or changed stays as it is, unless you say otherwise for that one.

Setup in the Help menu has the same check, once a day or never.

## What others can see

- The network sees your address, and on many networks others do too. Some hide it once you are logged in.
- Programs of others can ask which program you use and what time it is there. You choose the answers under Default messages in Settings, or turn them off.
- Others see that you are typing, on servers that pass it on. Send typing notifications, under Privacy and security, Privacy in Settings, turns that off.
- When you turn on titles or pictures of links, or pictures of people and networks, the sites that have them see your address, or that of your proxy.
- AppleCat itself sends nothing about you to anyone. It asks the AppleCat website for the list of scripts and plugins.

## What is kept

Settings and history are in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat` if you have set that. To keep them elsewhere, start AppleCat with `--data FOLDER`. `applecat-cli`, AppleCat for the terminal, uses the same folder.

Passwords and keys are encrypted in a file there. The key to it is in the keyring of your desktop, or protected by systemd, version 256 or later, for your user where there is no keyring.

You can choose where the key is. It is on the Encryption tab under Privacy and security in Settings, and `/set password_storage`:

- `keyring`: as above. In a copy of the folder on another computer, you type your passwords again.
- `folder`: in AppleCat's folder, in a file that only your user can read. When you copy the folder to another computer, the passwords go along, and anyone who has a copy can use them.
- `password`: in the folder too, locked with a password of your own. AppleCat asks for it at each start, before it connects. If you forget it, the saved passwords are lost.

When there is neither a keyring nor systemd, AppleCat asks which of the last two you want, or saves no passwords.

## Taking AppleCat to another computer

1. Type `/set password_storage folder` or `/set password_storage password`, if your passwords should come along.
2. Close AppleCat, so that everything is in its files.
3. Copy the whole folder `~/.local/share/applecat` to the same place there. Copy it only to a computer you trust.

`/backup create -password PASSWORD` is another way. It makes one file, which can be restored on Windows and the Mac too.

Open data folder, in About AppleCat, opens that folder. If something goes wrong, `errors.log` in it tells what. Debug report, in About AppleCat, puts the latest errors together with versions and changed settings, without names, addresses or messages, so that you can copy it into a report. Nothing is sent by itself.
