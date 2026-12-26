#!/bin/bash
# Installs the Debian package for real, checks it, updates it and removes it again (OPS-01, OPS-05). Needs root rights and
# a system with systemd and without AgFieldHub, for example a CI runner:
#   sudo deploy/debian/test-package.sh <package.deb> [newer package.deb]
set -u
package=$(realpath "$1")
update=$(realpath "${2:-$1}")
data=/var/lib/agfieldhub
settings=/etc/agfieldhub/agfieldhub.json
failed=0
export DEBIAN_FRONTEND=noninteractive
cd /

check() {
    local what=$1
    shift
    if "$@" > /tmp/agfieldhub-check.txt 2>&1; then
        echo "ok     $what"
    else
        echo "FAILED $what: $(tail -n 3 /tmp/agfieldhub-check.txt | tr '\n' ' ')"
        failed=$((failed + 1))
    fi
}
is() { [ "$1" = "$2" ] || { echo "\"$1\" instead of \"$2\""; return 1; }; }
not() { ! "$@"; }
answers() { is "$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$1")" 200; }
install_package() { apt-get install -y --allow-downgrades "$@" > /tmp/agfieldhub-install.txt 2>&1; }
says() { grep -q -- "$1" /tmp/agfieldhub-install.txt || { cat /tmp/agfieldhub-install.txt; return 1; }; }
access() { stat -c '%U:%G %a' "$1"; }
as_nobody() { runuser -u nobody -- "$@"; }

if [ "$(id -u)" -ne 0 ] || [ ! -d /run/systemd/system ]; then
    echo "FAILED This test needs root rights and systemd."
    exit 2
fi
if [ -e $data ] || [ -e /etc/agfieldhub ] || [ -e /usr/lib/agfieldhub ] || getent passwd agfieldhub > /dev/null; then
    echo "FAILED AgFieldHub or its data is already on this computer. The test would delete it."
    exit 2
fi

echo "== New installation on $(. /etc/os-release && echo "$PRETTY_NAME") $(uname -m)"
check "the package installs" install_package "$package"
code=$(cat $data/setup-code.txt)
check "the installation says that it is running" says "is running"
check "the installation shows the set-up code" says "Set-up code:  $code"
address=$(hostname -I | cut -d' ' -f1)
check "the installation shows the address" says "http://$address:5080"
check "the service runs" systemctl is-active agfieldhub
check "the service starts with the computer" systemctl is-enabled agfieldhub
check "the log shows the kind of installation" bash -c "journalctl -u agfieldhub -o cat | grep 'Installation: Debian package'"
check "the service has its own account" is "$(ps -o user= -p "$(systemctl show -p MainPID --value agfieldhub)")" agfieldhub
check "the account cannot log in" is "$(getent passwd agfieldhub | cut -d: -f7)" /usr/sbin/nologin
check "AgFieldHub answers on this computer" answers http://localhost:5080/
check "AgFieldHub answers in the network" answers "http://$address:5080/"
check "others cannot enter the data folder" is "$(access $data)" "agfieldhub:agfieldhub 750"
check "others cannot read the database" not as_nobody cat $data/agfieldhub.db
check "others cannot read the settings" is "$(access $settings)" "root:agfieldhub 640"
check "the program belongs to root" is "$(find /usr/lib/agfieldhub ! -user root -o -perm /022 ! -type l | wc -l)" 0
check "a user without sudo is told to use it" not as_nobody agfieldhub backup
check "a backup by command works" agfieldhub backup
check "the backup belongs to the service" is "$(find $data ! -user agfieldhub | wc -l)" 0

mkdir -m 700 /root/agfieldhub-test
check "a backup to a folder closed to the service gives the reason" bash -c \
    "agfieldhub backup --to /root/agfieldhub-test 2>&1 | head -n 1 | grep '^The backup could not be created'"
rmdir /root/agfieldhub-test

echo "== Settings"
check "the address can be changed" agfieldhub configure --address http://localhost:5099
check "the settings stay protected" is "$(access $settings)" "root:agfieldhub 640"
systemctl restart agfieldhub
check "AgFieldHub answers at the new address" answers http://localhost:5099/
check "it no longer answers in the network" not answers "http://$address:5099/"

echo "== With an own certificate"
new_certificate() {
    openssl req -x509 -newkey rsa:2048 -nodes -days 2 -subj /CN=fields.example.com -keyout /etc/agfieldhub/test.key -out /etc/agfieldhub/test.pem 2> /dev/null
}
served() { echo | openssl s_client -connect localhost:5443 2> /dev/null | openssl x509 -noout -serial; }
serves_file() { is "$(served)" "$(openssl x509 -noout -serial -in /etc/agfieldhub/test.pem)"; }
new_certificate
chmod 600 /etc/agfieldhub/test.key
check "an own certificate can be set" agfieldhub configure --address https://localhost:5443 \
    --certificate /etc/agfieldhub/test.pem --certificate-key /etc/agfieldhub/test.key
check "it does not start if it may not read the key" not systemctl restart agfieldhub
check "the log says so" bash -c "journalctl -u agfieldhub -n 30 -o cat | grep 'did not start.*agfieldhub.*may not read.*test.key'"
chgrp agfieldhub /etc/agfieldhub/test.key
chmod 640 /etc/agfieldhub/test.key
check "it starts once it may" systemctl restart agfieldhub
check "it uses the certificate" serves_file
check "it says that it answers" agfieldhub status
new_certificate
for _ in $(seq 30); do serves_file > /dev/null && break; sleep 1; done
check "it uses a renewed certificate without a restart" serves_file
check "it can go back to HTTP" agfieldhub configure --address http://localhost:5099
check "it starts" systemctl restart agfieldhub
check "it answers" answers http://localhost:5099/
rm /etc/agfieldhub/test.pem /etc/agfieldhub/test.key

echo "== Update"
check "the package installs" install_package "$update"
check "the installation says that it is running" says "is running"
check "AgFieldHub answers at the changed address" answers http://localhost:5099/
check "the data is kept" is "$(cat $data/setup-code.txt)" "$code"
if [ "$update" != "$package" ]; then
    version=$(dpkg-query -W -f '${Version}' agfieldhub)
    check "the older version is refused" not install_package "$package"
    check "the reason is given" says "cannot go back to the older version"
    check "the newer version is still installed" is "$(dpkg-query -W -f '${Version} ${db:Status-Status}' agfieldhub)" "$version installed"
    check "AgFieldHub still answers" answers http://localhost:5099/
else
    echo "SKIPPED the update from an older version: no newer package was given"
fi
systemctl disable --now agfieldhub 2> /dev/null
check "an update of a switched-off service installs" install_package "$update" --reinstall
check "the service stays switched off" is "$(systemctl is-enabled agfieldhub)" disabled
check "and is not started" not systemctl is-active agfieldhub
systemctl enable agfieldhub 2> /dev/null

echo "== An installation that does not start"
cp -p $settings /tmp/agfieldhub-settings.json
echo '{ "Urls": ' > $settings
check "the package still installs" install_package "$update" --reinstall
check "the installation says that it does not answer" says "does not answer"
cp -p /tmp/agfieldhub-settings.json $settings
systemctl reset-failed agfieldhub
check "it starts after the correction" systemctl restart agfieldhub

systemctl stop agfieldhub
python3 -m http.server --bind 127.0.0.1 5099 > /dev/null 2>&1 &
other=$!
sleep 1
check "with the port in use, it does not start" not systemctl start agfieldhub
check "the log says so" bash -c "journalctl -u agfieldhub -n 20 -o cat | grep 'did not start.*already in use'"
kill $other
wait $other 2> /dev/null
check "it starts once the port is free" systemctl restart agfieldhub

echo "== Removing"
check "the package is removed" apt-get remove -y agfieldhub
check "AgFieldHub no longer answers" not answers http://localhost:5099/
check "the program is gone" not test -e /usr/lib/agfieldhub/AgFieldHub.Host
check "the data and settings are kept" test -f $data/agfieldhub.db -a -f $settings
check "installing again works" install_package "$update"
check "it uses the kept data and settings" answers http://localhost:5099/

echo "== Restoring a backup"
mkdir -m 700 /root/agfieldhub-test
cp $data/backups/*.zip /root/agfieldhub-test/backup.zip
systemctl stop agfieldhub
rm -rf ${data:?}/*
check "a backup in a closed folder is restored" agfieldhub restore /root/agfieldhub-test/backup.zip
check "AgFieldHub starts with it" systemctl start agfieldhub
check "no copy of the backup is left" is "$(find /var/tmp -name 'agfieldhub-restore.*' | wc -l)" 0
rm -r /root/agfieldhub-test

echo "== Purging"
check "the package is purged" apt-get purge -y agfieldhub
check "the settings are gone" not test -e /etc/agfieldhub
check "the data is kept" test -f $data/agfieldhub.db
check "nothing of the service is left" is "$(systemctl list-unit-files 'agfieldhub*' --no-legend | wc -l)" 0
rm -rf $data /tmp/agfieldhub-*.txt /tmp/agfieldhub-settings.json
deluser --quiet --system agfieldhub > /dev/null

if [ $failed -gt 0 ]; then
    echo "$failed CHECKS FAILED"
    exit 1
fi
echo "ALL CHECKS PASSED"
