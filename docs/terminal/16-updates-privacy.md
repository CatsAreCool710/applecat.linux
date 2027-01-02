# Updates and privacy

## Updates

AppleCat is updated the way you installed it. It doesn't replace itself.

<!-- linux -->
- **On Arch Linux,** build the package again, from [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds).
- **Elsewhere,** download the [newest build](https://github.com/CatsAreCool710/applecat.linux/releases), and unpack it in place of the one you have. Your settings and history stay as they are.
<!-- /linux -->

<!-- mac
With Homebrew, type this in your shell:

    brew upgrade applecat-cli

If you downloaded the archive from GitHub, download the [newest build](https://github.com/CatsAreCool710/applecat.linux/releases), and unpack it in place of the one you have. Your settings and history stay as they are.
-->

After an update, AppleCat says what is new when it starts. `/whats_new` shows it at any time, and `/set show_whats_new off` turns off that it comes by itself. `/about` says which version you have.

Scripts and plugins have a check of their own: `/set update_scripts` is `never`, `start`, `daily` or `weekly`. When some of yours have a newer version, you are told which. `/script update` and `/plugin update` update them. What you wrote yourself or changed stays as it is, unless you say otherwise for that one.

## What others can see

- The network sees your address, and on many networks others do too. Some hide it once you are logged in.
- Programs of others can ask which program you use and what time it is there. `/ctcpreplies` lists the answers and changes them, and `/ctcpreplies -VERSION` stops answering that one.
- Others see when you are typing. `/typing off` ends that.
- AppleCat itself sends nothing about you to anyone. It asks the AppleCat website for the list of scripts and plugins.

## What is kept

<!-- linux -->
Settings and history are in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat` if you have set that. To keep them elsewhere, start AppleCat with `--data FOLDER`. The desktop version and the terminal version use the same folder.

Passwords and keys are encrypted in a file there. The key to it is in the keyring of your desktop, or protected by systemd, version 256 or later, for your user where there is no keyring.

You can choose where the key is. Type `/set secret_storage` and one of these:

- `keyring`: as above. In a copy of the folder on another computer, you type your passwords again.
- `folder`: in AppleCat's folder, in a file that only your user can read. When you copy the folder to another computer, the passwords go along, and anyone who has a copy can use them.
- `password`: in the folder too, locked with a password of your own. AppleCat asks for it at each start, before it connects. If you forget it, the saved passwords are lost.

When there is neither a keyring nor systemd, AppleCat asks which of the last two you want, or saves no passwords.

## Taking AppleCat to another computer

1. Type `/set secret_storage folder` or `/set secret_storage password`, if your passwords should come along.
2. Close AppleCat, so that everything is in its files.
3. Copy the whole folder `~/.local/share/applecat` to the same place there. Copy it only to a computer you trust.

`/backup create -password PASSWORD` is another way. It makes one file, which can be restored on Windows and the Mac too.
<!-- /linux -->

<!-- mac
Settings and history are in `~/Library/Application Support/applecat-cli`. To keep them elsewhere, start AppleCat with `--data FOLDER`.

Passwords and keys are encrypted in a file there. AppleCat for the terminal doesn't use the keychain of the Mac, since that is usually locked when you come over SSH. `/set secret_storage` says where the key to them is:

- `folder`: in AppleCat's folder, in a file that only your user can read. This is how it is at first. When you copy the folder to another computer, the passwords go along, and anyone who has a copy can use them.
- `password`: in the folder too, locked with a password of your own. AppleCat asks for it at each start, before it connects. If you forget it, the saved passwords are lost.

## Taking AppleCat to another computer

Close AppleCat, and copy the whole folder `~/Library/Application Support/applecat-cli` to the same place on the other Mac. On Linux, it goes to `~/.local/share/applecat`. Copy it only to a computer you trust.

`/backup create -password PASSWORD` is another way. It makes one file, which can be restored in AppleCat for Windows, Linux and the Mac too.
-->

If something goes wrong, `errors.log` in that folder tells what. `/debugreport` puts the latest errors together with versions and changed settings, without names, addresses or messages, so that you can copy it into a report. Nothing is sent by itself.
