# Updates and privacy

## Updates

AppleCat is updated the way you installed it. It doesn't replace itself.

- **On Arch Linux,** build the package again.
- **Elsewhere,** download the [newest build](https://github.com/CatsAreCool710/applecat.linux/releases), unpack it, and run its `install.sh` as you did the first time. Your settings and history stay as they are.

After an update, AppleCat shows what is new when it starts. What's new, in the Help menu, shows it at any time, and the General page of Settings can turn off that it opens by itself.

Scripts and plugins have a check of their own, on the Updates tab of the General page: never, when AppleCat starts, every day or every week. When some of yours have a newer version, you are told which. Update them in Scripts and plugins, or with `/script update` and `/plugin update`.

Setup in the Help menu has the same check, once a day or never.

## What others can see

- The network sees your address, and on many networks others do too. Some hide it once you are logged in.
- Programs of others can ask which program you use and what time it is there. You choose the answers under Default messages in Settings, or turn them off.
- AppleCat itself sends nothing about you to anyone. It asks the AppleCat website for the list of scripts and plugins.

## What is kept

Settings and history are in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat` if you have set that. To keep them elsewhere, start AppleCat with `--data FOLDER`. The desktop version and the terminal version use the same folder.

Passwords and keys are encrypted in a file there. The key to it is in the keyring of your desktop, or protected by systemd for your user where there is no keyring. Without either, AppleCat forgets passwords when it closes, and says so.

If something goes wrong, `errors.log` in that folder tells what. Debug report, in About AppleCat, puts the latest errors together with versions and changed settings, without names, addresses or messages, so that you can copy it into a report. Nothing is sent by itself.
