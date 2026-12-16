#!/bin/sh
# Fake entry_carplay for the simulated head unit: prints what the real one prints, scenario from /sim/scenario.
S=$(cat /sim/scenario 2>/dev/null)
say() { echo "  $(date +%s).000 $*"; }
echo "$*" >> /sim/calls.log
# on TERM a late writer, as the display helper of 0.0.11 (it wrote over the exit line in a log not opened for appending)
trap 'case " $* " in *" --knob "*) say "knob: off (300 vMOST messages, 20 of the controller, 12 events; protocol older CCS)";; esac; say "entry_carplay: stopped by signal"; (sleep 1; say "display: helper: a line after the program ended") & exit 0' TERM INT
say "entry_carplay: 800x480 at 30 fps, state in /tmp/entry-cp/state"
st=/tmp/entry-cp/state; bus=0; prev=""; secs=5
for a in "$@"; do
  [ "$prev" = --state ] && st=$a
  [ "$prev" = --acp-bus ] && bus=$a
  [ "$prev" = --seconds ] && secs=$a
  prev=$a
done
case " $* " in
*" --scan "*)
  say "usb: waiting up to 30 s for an Apple device (nothing will be changed)"
  if [ "$S" = noiphone ]; then say "usb: no Apple device"; exit 1; fi
  say "usb: 05ac:12a8 on bus 3 device 8 (/sys/bus/usb/devices/3-1), 4 configuration(s), active 2"
  say "usb: configuration 2: 0=01/01/00 1=01/02/00 2=03/00/00"
  say "usb: interface 1 of configuration 2: driver usbfs"
  say "usb: no CarPlay configuration offered yet (the vendor request 0x52 would add it)"
  exit 0;;
*" --i2c-probe "*)
  if [ "$S" = nochip ] || [ "$S" = hangchip ]; then
    say "probe: /dev/i2c-0 0x10 no answer (Remote I/O error, slowest read 0 ms)"
    say "probe: /dev/i2c-0 0x11 no answer (Remote I/O error, slowest read 0 ms)"
    say "probe: 0 address(es) answered"; exit 1
  fi
  say "probe: /dev/i2c-0 0x10 no answer (Remote I/O error, slowest read 0 ms)"
  say "probe: /dev/i2c-1 0x11 answers after 2 read(s): 05 00 02 00 = Apple chip version byte (slowest read 1 ms)"
  say "probe: 1 address(es) answered"; exit 0;;
*" --stop-after acp "*)
  say "entry_carplay: random numbers (kernel entropy)"
  say "entry_carplay: random numbers ready"
  say "acp: opening /dev/i2c-$bus"
  if [ "$S" = hangchip ]; then sleep 300; fi
  if [ "$S" = drop ] && [ ! -f /sim/dropped ]; then touch /sim/dropped; touch /sim/kill-sshd; sleep 30; fi
  if [ "$S" = nochip ]; then say "acp: read of register 0x00 (4 bytes) failed: Remote I/O error"; say "entry_carplay: the authentication chip does not answer"; exit 1; fi
  say "acp: version 0x05 (2.0C), protocol 2.0"
  say "acp: certificate 908 bytes"
  say "entry_carplay: --stop-after acp: the chip answers (protocol 2.x)"
  exit 0;;
*" --stop-after usb "*)
  say "entry_carplay: --stop-after usb: the chip is not needed for this step, not opened"
  say "usb: CarPlay configuration 5: multiplexor interface 3, NCM interfaces 4 / 5"
  say "entry_carplay: step reached; ending in 8 s (--stop-after)"
  sleep 1; say "entry_carplay: --stop-after: done"; exit 0;;
*" --audio-test "*)
  say "level: reading ref_signal (16 kHz mono): its level each second while it is not silent"
  say "tone: 440 Hz at -20 dBFS to entertainment for 8 s"
  say "alsa: output entertainment open (48000 Hz, 2 channel(s), s16)"
  sleep 1
  say "level: ref_signal -26.4 dBFS (peak 2900)"
  say "alsa: output entertainment closed (384000 frames written in all, 0 underruns)"
  say "tone: 384000 frames played"
  exit 0;;
*" --input-probe "*)
  say "input probe: touchscreen and iDrive controller for 30 s (read only)"
  say "knob: libvmostclient.so.1 loaded"
  say "touch: listening to UDP port 30567 for 30 s (read only: the head unit keeps its touches)"
  sleep 1
  if [ "$S" = notouch ]; then
    say "touch: no touch in 30 s (0 datagrams)"
    say "knob: off (40 vMOST messages, 0 of the controller, 0 events; protocol none heard)"; exit 0
  fi
  say "knob: turned +2"
  say "knob: push down"
  say "knob: push up"
  say "touch: the touchscreen is 160.48.199.115:30501, on vbr0.73"
  say "touch: finger 2 down at 4,3 (size 5)"
  say "touch: finger 2 down at 1271,477 (size 5)"
  say "touch: panel range x 4..1271, y 3..477 (40 contacts in 40 datagrams, 0 messages without touch data, 0 broken), from 160.48.199.115:30501"
  say "knob: off (120 vMOST messages, 9 of the controller, 3 events; protocol older CCS)"
  exit 0;;
*" --show "*)
  if [ "$S" = noscreen ]; then say "display: libraries: libxsvideo missing, libdrm ok, libdrm_omap ok"; exit 1; fi
  say "display: opening (800x480 stream onto the head unit's screen)"
  say "display: the picture is on the screen"
  sleep 3
  say "display: 90 pictures (3 key) shown in 1 pass(es) of the file"
  say "display: closed (90 pictures sent, 90 given back, 0 dropped, 0 buffers taken back by age)"
  exit 0;;
*" --stop-after video "*)
  mkdir -p /tmp/entry-cp "$st"
  say "usb: CarPlay configuration 5: multiplexor interface 3, NCM interfaces 4 / 5"
  if [ -f "$st/pair-record" ]; then
    say "pair: record from the state directory"
  else
    say "pair: making the pair record (two RSA-2048 keys, made once and kept)"
    sleep 2
    say "pair: asking the iPhone (answer \"Trust\" on it, with the passcode if it asks)"
    if [ "$S" = refuse ]; then sleep 2; say "pair: refused: UserDeniedPairing"; exit 1; fi
    if [ "$S" = hang ]; then while :; do sleep 1; done; fi
    sleep 3
    echo "HostPrivateKey fake" > "$st/pair-record"
    say "pair: paired"
  fi
  say "iap2: CarPlayStartSession: [fe80::1]:7000, 02:00:00:00:00:01"
  sleep 1
  say "screen: the iPhone connected"
  case " $* " in *" --display "*) [ "$S" = noscreen ] || say "display: the picture is on the screen";; esac
  i=0; while [ $i -lt 3000 ]; do printf '%0100d' 0; i=$((i+1)); done > /tmp/entry-cp/video.h264
  say "entry_carplay: step reached; ending in $secs s (--stop-after)"
  case " $* " in *" --touch "*)
    if [ "$S" != noscreen ]; then
      say "touch: on (panel 1280x480 to the screen's 800x480)"
      sleep 1
      say "touch: the touchscreen is 160.48.199.115:30501, on vbr0.73"
      say "touch: the touches go to CarPlay only (the head unit's HMI gets them back at the end)"
      say "knob: on (the controller to CarPlay while its picture is on the screen)"
      say "audio routes: connections built (connection/status): 0c0/01 31a/01"
      say "alsa: output entertainment open (48000 Hz, 2 channel(s), s16)"
      say "level: ref_signal -31.5 dBFS (peak 1200)"
      say "mic: ALSA mic1, 16000 Hz 1 ch, 320 frames per packet, gain 1"
      say "mic: level -42.0 dBFS"
      say "airplay: requestUI: the car icon was touched"
      say "screen: hidden: the head unit's own screen, touches and controller (push the controller 2 s for CarPlay)"
      say "knob: push held 2 s: CarPlay back"
      say "screen: CarPlay shown again"
      i=0; while [ $i -lt "$secs" ]; do sleep 1; i=$((i+1)); done
    fi;;
  esac
  sleep 2
  say "entry_carplay: --stop-after: done"
  exit 0;;
*" --vmost-watch "*)
  say "vmost: watching the car's audio routing for $(echo "$*" | grep -o 'vmost-watch [0-9]*' | grep -o '[0-9]*') s (read only)"
  say "vmost: from 0110 03.00 function 0x053 operation 0x6, 4 bytes: 00 01 03 15"
  say "vmost: from 0110 24.82 function 0x100 operation 0x6, 3 bytes: 00 01 02"
  say "vmost: 2 messages, given back"
  exit 0;;
*" --display "*)
  # the installed service (no --stop-after): until the iPhone goes away
  mkdir -p "$st"
  trap 'say "entry_carplay: stopped by signal"; exit 0' TERM INT
  say "usb: CarPlay configuration 5: multiplexor interface 3, NCM interfaces 4 / 5"
  if [ -f "$st/pair-record" ]; then
    say "pair: record from the state directory"
  else
    say "pair: asking the iPhone (answer \"Trust\" on it, with the passcode if it asks)"
    sleep 2
    echo "HostPrivateKey fake" > "$st/pair-record"
    say "pair: paired"
  fi
  say "screen: the iPhone connected"
  say "display: the picture is on the screen"
  while [ -d /sys/bus/usb/devices/3-1 ]; do
    if [ -f /sim/exit ]; then rm -f /sim/exit; say "airplay: requestUI: the car icon was touched"
      say "screen: hidden: the head unit's own screen, touches and controller (push the controller 2 s for CarPlay)"; fi
    if [ -f /sim/back ]; then rm -f /sim/back; say "knob: push held 2 s: CarPlay back"; say "screen: CarPlay shown again"; fi
    sleep 1
  done
  say "usb: the iPhone went away"
  say "entry_carplay: over"
  exit 0;;
esac
say "unknown: $*"; exit 2
