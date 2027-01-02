# Encryption and files

## Off-the-Record

For private chats with someone whose program has it too. `/otr init` starts it, and needs libotr on your system. Only the two of you can read what is said then, not the server or a bouncer.

To be sure who is there, compare a secret that only you both know:

    /otr authq Where did we meet? Paris

- **It is between two programs.** Your other devices on the same bouncer, and theirs, can't read what is said. They show only the encrypted text, or nothing.
- **Another key than before** is told to you. The other person may have a new computer, or it is someone else. Compare a secret again before you say anything important.
- **When someone changes their nick,** the encryption goes along. It ends if the new nick was somebody else's a moment ago. Nothing that you type is sent then until you choose what to do.
- **When it ends,** also because they closed their program, nothing is sent either until you type `/otr finish` to go on without it, or `/otr init` to start again. So nothing goes out unencrypted by accident.
- **After AppleCat was closed during such a chat,** nothing is sent there either until you type one of these two.
- **A message that can't be read** was encrypted for a chat that isn't there any more on your side. AppleCat tells you so. Type `/otr init`, and ask them to say it again.
- **There are no reactions** in encrypted chats, as everybody in between could read them.

## FiSH

One key for everyone in a channel or private chat. `/setkey KEY` sets it for the open buffer, `/delkey` stops encrypting and forgets the key, and `/keys` lists the encrypted buffers. A key of several words needs the name before it, such as `/setkey #cats red green blue`. Tell others the key some other way than IRC. It is older and weaker than Off-the-Record: whoever gets the key can read everything, also what was said before.

## What AppleCat does with it

What is said there stays out of the history, logs, notifications and scripts. `/set keep_encrypted on`, `notify_encrypted` and `scripts_read_encrypted` change that. Only you can do so. No script can.

## Sending files

- **To the server:** `/upload ~/Pictures/cat.jpg` uploads a file and gives you its link, with a server or bouncer that takes files, or with an upload site of your own. `/upload` alone says how far it is. Where and when a photo was taken, and with what, is removed from JPEG, PNG and GIF pictures first, and your own file stays as it is. A name with a date in it becomes `picture`. Other pictures and videos that have such data, or may have it, are held back: `/upload -keep` sends that one as it is. `/upload -keep FILE` does that for any file, and `/set upload_clean_pictures off` sends all of them so.
- **To a person (DCC):** `/dcc send ann ~/Pictures/cat.jpg` offers ann a file, which goes straight to them. Each of you learns the other's address, and one of you must be able to accept connections. It isn't encrypted, unless you type `/set file_encryption on` and their client can do that too.

**Upload sites:** `/set upload_site` says where files go on networks that take none.

- `/set upload_site catbox.moe` takes any file and needs no key. What you send without a key can't be deleted later.
- `/set upload_site imgbb.com` takes only pictures. `/set upload_key KEY` gives it the API key of your account there.
- `/set upload_site zipline https://files.example.org` is for a server of your own that runs Zipline. The other programs are chibisafe, xbackbone, rustypaste, linx and 0x0.
- Many sites give you a ShareX file, which ends in `.sxcu`. `/upload -import ~/Downloads/mysite.sxcu` says where your files will go, and `/upload -import -yes ~/Downloads/mysite.sxcu` uses it.

Your key is kept with your passwords and goes only to that site. `/set upload_prefer_site on` uses the site also where the server takes files. `/help upload_site` has more, also for any other site.

`/dcc get ann` takes the file that ann offers, and `/dcc` lists the transfers. Files go to your folder for downloads, or to what `/set file_folder` says.

When you wait for the other person to connect, AppleCat lets in only the address that the server shows for them. Someone else is turned away, and you hear of it. A person with a bouncer comes from another address than the server shows. Try again then, and the address that was turned away is let in. If the server shows no address, AppleCat takes the first who connects, and tells you from where.

In an encrypted chat, only the link to a file is encrypted. The file isn't, and the site that keeps it can see it. `/upload` says so when it sends one.

AppleCat asks before it takes a file, except from accounts that you trust. `/dcc trust ann` takes files of up to 1 GB from ann's account without asking, and `/dcc trust -remove ann` asks again.

## Direct chats

`/dcc chat ann` asks ann for a chat that goes straight to them and not through the server, or accepts the one that ann asks for. It goes on when the network is lost. You see each other's address.

`/dcc chat -secure ann` encrypts it. Both of you are shown a fingerprint. If it is the same, nobody is in between. `/dcc close chat ann` ends it.
