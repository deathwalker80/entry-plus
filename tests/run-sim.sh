#!/bin/sh
# Simulated EntryNav2 for EntryPlus.SimTests (Ubuntu, as root, in a throw-away container ONLY: it changes root's
# password and shell and starts an sshd on 127.0.0.1:22 chrooted in /srv/hu).
# Needs: busybox-static openssh-server dash. The car's old BusyBox "timeout -t", the ARM loader, aa-supervisor --compat,
# df, mount and reboot are simulated by scripts; awk/cut/tr/sed/tail are left out on purpose.
set -e
J=/srv/hu
rm -rf $J
mkdir -p $J/bin $J/usr/local/bin $J/lib $J/etc $J/tmp $J/proc $J/dev $J/opt/hmi/data/ro $J/var/local/data $J/run/system/0 $J/sim
mkdir -p $J/sys/class/net/eth0 $J/sys/class/net/wlan0 $J/root
cp /bin/busybox $J/bin/busybox
for a in $(busybox --list); do [ -e $J/bin/$a ] || ln -s busybox $J/bin/$a; done
for a in awk cut tr sed tail; do rm -f $J/bin/$a; done
rm -f $J/bin/sh; cp /usr/bin/dash $J/bin/sh
for l in $(ldd /usr/bin/dash | grep -o '/[^ ]*'); do mkdir -p $J$(dirname $l); cp -L $l $J$l; done
chmod 1777 $J/tmp
printf '202111011321\nextra line\n' > $J/etc/version
mknod -m 666 $J/dev/null c 1 3
mount --bind /proc $J/proc
cat > $J/lib/ld-linux-armhf.so.3 <<'X'
#!/bin/busybox sh
[ -f /sim/ld.txt ] && cat /sim/ld.txt
exit 0
X
cat > $J/usr/local/bin/busybox <<'X'
#!/bin/sh
if [ "$1" = timeout ] && [ "$2" = "-t" ]; then
  shift 3
  if [ "$2" = "--compat" ]; then
    echo "--compat called env XDG=$XDG_RUNTIME_DIR WAYLAND=$WAYLAND_DISPLAY cwd=$(pwd)" >> /sim/calls.log
    cat /sim/compat.txt; exit 0
  fi
  exec /bin/busybox timeout 60 "$@"
fi
exec /bin/busybox "$@"
X
cat > $J/usr/local/bin/mount <<'X'
#!/bin/sh
echo "mount $*" >> /sim/calls.log
if [ -f /sim/fail-remount ]; then echo "mount: permission denied" >&2; exit 1; fi
case "$*" in *remount,rw*) echo rw > /sim/rootstate;; *remount,ro*) echo ro > /sim/rootstate;; esac
exit 0
X
cat > $J/usr/local/bin/reboot <<'X'
#!/bin/sh
echo "reboot $*" >> /sim/calls.log
X
cat > $J/usr/local/bin/df <<'X'
#!/bin/sh
echo "Filesystem           1K-blocks      Used Available Use% Mounted on"
case "$2" in
  /tmp) echo "tmpfs                   102400       100    102300   0% /tmp";;
  *) echo "/dev/mmcblk0p5          524288    483328     40960  92% /";;
esac
X
chmod 755 $J/lib/ld-linux-armhf.so.3 $J/usr/local/bin/*
printf '@ok|video|1280x480\n@ok|bluetooth|slot free\n@ok|wifi|wlan0\n' > $J/sim/compat.txt
echo ro > $J/sim/rootstate
echo 'root:Entry0?Evo!1' | chpasswd
usermod -s /bin/sh root
mkdir -p /run/sshd
[ -f /tmp/hu_host_rsa ] || ssh-keygen -q -t rsa -b 2048 -N '' -f /tmp/hu_host_rsa
cat > /tmp/sshd_hu.conf <<'X'
Port 22
ListenAddress 127.0.0.1
HostKey /tmp/hu_host_rsa
PermitRootLogin yes
PasswordAuthentication yes
KbdInteractiveAuthentication no
UsePAM yes
ChrootDirectory /srv/hu
PidFile /tmp/sshd_hu.pid
X
/usr/sbin/sshd -f /tmp/sshd_hu.conf
cp /bin/sleep /tmp/HmiMain3D; (setsid /tmp/HmiMain3D 100000 >/dev/null 2>&1 &)
echo "simulated EntryNav2 ready on 127.0.0.1:22"
