# Entry Plus

One Windows program (a single `.exe`, nothing to install) that installs, updates and manages
[EntryNav2 (EntryEvo) Android Auto](https://github.com/Jiraiya43/EntryNav2-Android-Auto) by **Jiraiya43** on
BMW / MINI **EntryNav2** head units, over the ENET cable. Same look as NBT Companion and MGU Plus.

**Status: 1.0.4, not tested in a car yet.** Builds up to 1.0.2 were used on a bench EntryEvo (software
`202402191339`, 800x480, no Wi-Fi): the connection, the Android Auto installation and the reboot from page 7 were run
there. Every head-unit step was run against a simulated EntryNav2 (OpenSSH in a
chroot with BusyBox, Jiraiya43's real release archives; the ARM loader, `aa-supervisor --compat`, `mount` and `reboot`
simulated): 76 checks passed (1.0.4: Android Auto 1.0.0, whose archive also holds `UPDATE` and `UPDATE.sig`, the files of the update from a USB stick, accepted and not installed). The SSH page was run against a simulated HSFZ server answering like the bench capture (acks,
responsePending, negative answers): 18 checks passed.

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
| 3 Preferences | The files of `/var/local/data/AA` (`MAINTENANCE.md`): autostart, usb, entry-direct, kombi-off, kombi-single-maneuver, gps-telephone, maintenance; model and year shown to the phone (`vehicle`, other lines kept); a `usb` file with a port name is left as it is. Re-enable the iDrive app after the guard (`app.disable`, `app-guard`). |
| 4 Diagnostics | Logs on / off and cleared; a read-only ZIP in `Documents\Entry-Plus` with state, listings, md5, `app.log`, `app.old.log`, `entry-aa-service.log`, `app-guard`, `vehicle`, `usb` and this app's complete log. |
| 5 Reboot and removal | `sync` over SSH, then ECUReset `11 01` over diagnostics (port 6801): on the bench a plain `reboot` over SSH stopped the EntryNav2 services without restarting it, `11 01` restarts it. Removal as in `INSTALLATION.md` ("Désinstaller"), with a copy on the PC first; the `Plugins` folder is removed only if Entry Plus created it and it is empty; settings kept or removed. |
| 6 Updates | Entry Plus updates itself from this repository's releases (GitHub SHA-256, version inside the exe). Android Auto on the unit against Jiraiya43's latest release / pre-release; never goes back to an older one from here. |
| 7 SSH: state and closing | UDS over HSFZ (TCP 6801, tester `F4`, unit `63`; gateway found on the network first, then the head unit), only the requests seen on an EntryNav2 in a bench capture: `22 F1 90/F1 86/F1 8C/F1 01` (reading), `31 03 A0 FD` (SSH state, `01` seen with SSH open), `31 01 A0 FC` (closing SSH, no security access; the unit restarts by itself), `11 01` (reboot). **Opening SSH: coming.** On EntryNav2 opening is `31 01 A0 B0` after security access `27 15/16` with an RSA signature: Entry Plus has no key, so after closing it cannot open SSH again for now (the closing asks to type `CHIUDI`). No security access, writes nor flashing. |

Android Auto is never stopped by the app: stop it from its iDrive menu (Media > Android Auto > Arrêter / Stop), so
Bluetooth goes back to iDrive as Jiraiya43's programs expect. On the unit only commands that Jiraiya43's own docs use are
needed (head, md5sum, pidof, grep, df, ls, tar, mount, cp, rm, chmod, touch, sync, rmdir, reboot).

Every operation is written to a complete log (`%LOCALAPPDATA%\Entry-Plus\logs`). The password never reaches it.

## Credits

Android Auto for EntryNav2: [Jiraiya43/EntryNav2-Android-Auto](https://github.com/Jiraiya43/EntryNav2-Android-Auto)
(PolyForm Noncommercial 1.0.0), a port of [NBT-AAD](https://github.com/Sq00ky/Supra-iDrive6-Android-Auto) by Sq00ky.
Entry Plus contains none of their code or binaries: it downloads the release archives from GitHub on your PC.

## Licence and disclaimer

© 2026 DeathWalkeR, [PolyForm Noncommercial License 1.0.0](LICENSE.md). Experimental software that writes to your
car's head unit, provided as is, without any warranty: car parked, ignition on, never during a drive. BMW, MINI and
iDrive are trademarks of BMW AG; Android Auto is a trademark of Google LLC. Not affiliated with any of them.
