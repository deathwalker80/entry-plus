# Entry Plus

One Windows program (a single `.exe`, nothing to install) that installs, updates and manages
[EntryNav2 (EntryEvo) Android Auto](https://github.com/Jiraiya43/EntryNav2-Android-Auto) by **Jiraiya43** and the
**wired CarPlay** of the EntryEvo ([deathwalker80/entry-carplay](https://github.com/deathwalker80/entry-carplay)) on
BMW / MINI **EntryNav2** head units, over the ENET cable: Android Auto, CarPlay or both, with one button. Same look as
NBT Companion and MGU Plus.

**Status: 1.0.7, not tested in a car yet; CarPlay is beta.** Builds up to 1.0.2 were used on a bench EntryEvo (software
`202402191339`, 800x480, no Wi-Fi): the connection, the Android Auto installation and the reboot from page 7 were run
there. The CarPlay that 1.0.5 installs (deathwalker80/entry-carplay 0.1.15) is, file for file, the one Entry CarPlay
Test 0.1.15 installs on that bench (BMW, 6.5", no Wi-Fi), where picture, touch, sound to the speakers and the Media
menu row were seen working with the builds before it; `entry_carplay` was also run in a BMW X1 F48 by a user. Entry
Plus's own CarPlay installation has been run only against the simulated unit. Every head-unit step was run against a simulated EntryNav2 (OpenSSH in a
chroot with BusyBox, Jiraiya43's real release archives; the ARM loader, `aa-supervisor --compat`, `mount` and `reboot`
simulated): 114 checks passed (1.0.7, with CarPlay's real 0.1.15 and 0.1.17 archives and Android Auto 1.0.0; two
comparisons with reference files no longer on this PC were skipped). The SSH page was run against a simulated HSFZ server answering like the bench capture (acks,
responsePending, negative answers): 18 checks passed.

**Any Windows scale.** Every size follows the screen's scale (100%, 125%, 150%, 175%...). At start Entry Plus
measures every page at the window's real width; when the screen is too small for it (a 14" 1920x1080 at 150%, a
1366x768), it maximizes and reduces text and sizes by the ratio that makes everything fit, and the window cannot be made
smaller than that. A change of scale while it is open needs a restart. `tools/Shots` draws every page at other scales.

**SSH is closed on EntryNav2 from the factory.** Pages 1-6 need a unit with port 22 already open; Entry Plus does not
open it for now. Page 7 reads the SSH state and closes SSH.

Entry Plus is for **EntryNav2 / Entry Evo only** (Linux). NBT EVO units (QNX) are refused: use
[NBT Companion](https://github.com/deathwalker80/nbt-companion). First-generation EntryNav units are refused too: Jiraiya43's
programs do not run on them.

## What it does

| Page | |
|---|---|
| 1 Connection | Reads the VIN from the car (HSFZ announcement, UDP 6811), finds SSH on `169.254.1.0` (editable), logs in as `root` (EntryNav2 default password pre-filled and editable; never saved nor written to the logs) and reads the state of the unit: `/etc/version`, Linux, free space, `/` read-only, Wi-Fi interface, installed Android Auto version (read from `entry-aad` itself), running processes, iDrive app loaded by `HmiMain3D`, active preferences, guard. Read only. **Automatic connection** when the cable is plugged in. |
| 2 Install / update | Releases **and pre-releases** of Jiraiya43/EntryNav2-Android-Auto with their notes. Install exactly as its `docs/INSTALLATION.md`: archive checked on the PC (GitHub SHA-256 and the published `.sha256`, one top folder, nothing outside `opt/aa` and `opt/hmi/data/ro/Plugins/EntryAad`, `MD5SUMS`, ARM 32-bit ELF programs), copied to `/tmp` (RAM, md5 checked), `md5sum -c`, the unit's own loader check, `aa-supervisor --compat` (`@info` lines are information; any `@block` line, or no answer, stops everything, except a `@block` on `alps`, `uuid` or `spp` marked `wireless only`: then the unit is USB-only and the app offers to switch USB mode on (`touch /var/local/data/AA/usb`) and runs the check again, as `docs/COMPATIBILITE.md` says; `@warn` asks). Before writing, the files on the unit are copied to the PC (2 copies per car kept, "Restore previous" puts one back through the same checks). Then `/` read-write only during the copy, `md5sum -c` read-back, reboot only if you say yes. Local `.tar` archives are accepted with the same checks. |
| 2 CarPlay (beta) | Page 2 has two columns, Android Auto on the left and CarPlay on the right, each with its box, its list of versions (the notes of the chosen version open with "Version notes") and what the unit has; the blue button says what it installs (Android Auto, CarPlay or both, with the versions) and one reboot is asked at the end. CarPlay's versions are the releases and pre-releases of [deathwalker80/entry-carplay](https://github.com/deathwalker80/entry-carplay) from 0.1.15 (older archives have no Media menu row and are refused): archive checked on the PC (GitHub SHA-256 and the published `.sha256`, one top folder, only its eight files, nine from 0.1.17 with the HUD arrows' program, besides `MD5SUMS`, `VERSION`, licences and notices, `MD5SUMS`, the receiver, the iDrive plugin and the HUD arrows' program ARM 32-bit ELF). **HUD arrows** (from CarPlay 0.1.17, the box "Navigation arrows on the HUD", **off by default**, only for cars with the factory HUD): CarPlay's route guidance drawn on the factory head-up display by a separate program, Stratosphere08's forwarder with zukica's patch (PolyForm Noncommercial, its notices in the archive as `NOTICE-HUD.md`); it is always copied with CarPlay, and the box writes `/var/local/data/EntryCarPlay/hud`, without which it does not run (installing again with the box off, or a CarPlay before 0.1.17, takes the file away; the updates page keeps it as it is on the unit). **Not on units with Wi-Fi** (the box is off there: with Wi-Fi there is the factory CarPlay, enabled with the FSC, and ours is not tried next to it), **nor next to another CarPlay** (oguzkarcan's EntryNav2-CarPlay: refused, his files untouched). Check first, nothing written: free space, the program run from `/tmp`, the Apple authentication chip (i2c-0, 0x10). Then `/` read-write only during the copy: `/opt/entry-carplay` (program and supervisor; from 0.1.17 also the HUD arrows' program), `entry-carplay.service` in `/etc/systemd/system` wanted by `multi-user.target`, `VERSION` next to the program, the "Apple CarPlay" row of the Media menu (iDrive plugin `Plugins/EntryCarPlayDW`, with its own crash guard), its data in `/var/local/data/EntryCarPlay` (pairing, last logs; the brand for the car icon and the screen's coding are read from iDrive's coding by the plugin); md5 read-back of all eight (nine). After the reboot Entry Plus checks that iDrive (HmiMain3D) stays up for 30 s within 2 minutes; if it does not, the Media row is taken away over SSH and the unit rebooted (CarPlay stays). CarPlay starts by itself when an iPhone is plugged in, its sound goes to the car's speakers; the car icon in CarPlay goes back to iDrive, Media > Apple CarPlay goes back to CarPlay (and has Open, Stop and the options). Jiraiya43's Android Auto leaves Apple devices alone and CarPlay takes only them: one phone at a time. |
| 2 Android Auto icon | Optional (on by default): DeathWalkeR's colour Android Auto icon in the Media menu instead of the road. Only the two images of the row (`55001.png` 63x54 and `55002.png` 549x484 in `EntryAad_ALL_Images.zip`) are replaced, when both are there at those sizes; the zip is written as the project's `make_db.py` writes it, every other file of the release is Jiraiya43's, and `MD5SUMS` is rebuilt for the new zip. |
| 3 Preferences | The files of `/var/local/data/AA` (`MAINTENANCE.md`): autostart, usb, entry-direct, kombi-off, kombi-single-maneuver, gps-telephone, maintenance; model and year shown to the phone (`vehicle`, other lines kept); a `usb` file with a port name is left as it is. Re-enable the iDrive app after the guard (`app.disable`, `app-guard`). |
| 4 Diagnostics | Logs on / off and cleared; a read-only ZIP in `Documents\Entry-Plus` with state, listings, md5, `app.log`, `app.old.log`, `entry-aa-service.log`, `app-guard`, `vehicle`, `usb` and this app's complete log. |
| 5 Reboot and removal | `sync` over SSH, then ECUReset `11 01` over diagnostics (port 6801): on the bench a plain `reboot` over SSH stopped the EntryNav2 services without restarting it, `11 01` restarts it. Removal of Android Auto, CarPlay or both: Android Auto as in `INSTALLATION.md` ("Désinstaller"), with a copy on the PC first; the `Plugins` folder is removed only if Entry Plus created it and it is empty; settings kept or removed. CarPlay: its service stopped, its files, its Media menu row and its data removed (`/` writable only meanwhile; the `Plugins` folder only if Entry Plus created it), and what a killed run could leave in RAM (udev rules, the touchscreen's firewall rule). |
| 6 Updates | Entry Plus updates itself from this repository's releases (GitHub SHA-256, version inside the exe). Android Auto on the unit against Jiraiya43's latest release / pre-release; never goes back to an older one from here. CarPlay on the unit against the latest of deathwalker80/entry-carplay ("Update CarPlay"). |
| 7 SSH: state and closing | UDS over HSFZ (TCP 6801, tester `F4`, unit `63`; gateway found on the network first, then the head unit), only the requests seen on an EntryNav2 in a bench capture: `22 F1 90/F1 86/F1 8C/F1 01` (reading), `31 03 A0 FD` (SSH state, `01` seen with SSH open), `31 01 A0 FC` (closing SSH, no security access; the unit restarts by itself), `11 01` (reboot). **Opening SSH: coming.** On EntryNav2 opening is `31 01 A0 B0` after security access `27 15/16` with an RSA signature: Entry Plus has no key, so after closing it cannot open SSH again for now (the closing asks to type `CHIUDI`). No security access, writes nor flashing. |

Android Auto is never stopped by the app: stop it from its iDrive menu (Media > Android Auto > Arrêter / Stop), so
Bluetooth goes back to iDrive as Jiraiya43's programs expect. On the unit only commands that Jiraiya43's own docs use are
needed (head, md5sum, pidof, grep, df, ls, tar, mount, cp, rm, chmod, touch, sync, rmdir, reboot).

Every operation is written to a complete log (`%LOCALAPPDATA%\Entry-Plus\logs`). The password never reaches it.

## Credits

Android Auto for EntryNav2: [Jiraiya43/EntryNav2-Android-Auto](https://github.com/Jiraiya43/EntryNav2-Android-Auto)
(PolyForm Noncommercial 1.0.0), a port of [NBT-AAD](https://github.com/Sq00ky/Supra-iDrive6-Android-Auto) by Sq00ky.
Entry Plus contains none of their code or binaries: it downloads the release archives from GitHub on your PC (with the
icon option, two images of the Media menu row are ours).

Wired CarPlay: [deathwalker80/entry-carplay](https://github.com/deathwalker80/entry-carplay) (`entry_carplay`,
© 2026 DeathWalkeR, GPL-3.0-only, a port of `nbt_carplay` by Valentin Radu to the EntryEvo; its iDrive plugin for the
Media menu row is built on Jiraiya43's framework, PolyForm Noncommercial 1.0.0): Entry Plus downloads its release
archives from GitHub on your PC, like Android Auto's.

## Licence and disclaimer

© 2026 DeathWalkeR, [PolyForm Noncommercial License 1.0.0](LICENSE.md). Experimental software that writes to your
car's head unit, provided as is, without any warranty: car parked, ignition on, never during a drive. BMW, MINI and
iDrive are trademarks of BMW AG; Android Auto is a trademark of Google LLC; CarPlay and iPhone are trademarks of Apple Inc. Not affiliated with any of them.
