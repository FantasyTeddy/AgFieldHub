#!/bin/bash
# Starts the Docker set-ups for real, checks them, and removes them again (OPS-01, OPS-07):
#   deploy/docker/test-image.sh <version> [newer version]
# The images must be in the local Docker (deploy/image.mjs). Uses the port 5080, and the ports 80 and 443 of
# 127.0.0.1.
set -u
cd "$(dirname "$0")" || exit 2
version=$1
update=${2:-$1}
failed=0
temporary=$(mktemp -d)

# Only containers and volumes of this name are touched.
project=agfieldhub-test
plain() { AGFIELDHUB_VERSION=$current docker compose -p $project -f compose.yaml "$@"; }
https() { AGFIELDHUB_VERSION=$current DOMAIN=localhost docker compose -p $project -f compose.https.yaml -f "$local_ports" "$@"; }

# GitHub's computers may run a proxy of their own on 127.0.0.2:443. Docker then cannot use port 443 on all addresses, as
# compose.https.yaml says, but it can on 127.0.0.1 (https://github.com/actions/runner-images/issues/15496).
local_ports=$temporary/local-ports.yaml
cat > "$local_ports" << 'YAML'
services:
  caddy:
    ports: !override
      - "127.0.0.1:80:80"
      - "127.0.0.1:443:443"
      - "127.0.0.1:443:443/udp"
YAML
command -v cygpath > /dev/null && local_ports=$(cygpath -m "$local_ports")
check() {
    local what=$1
    shift
    if "$@" > "$temporary/check.txt" 2>&1; then
        echo "ok     $what"
    else
        echo "FAILED $what: $(tail -n 3 "$temporary/check.txt" | tr '\n' ' ')"
        failed=$((failed + 1))
    fi
}
is() { [ "$1" = "$2" ] || { echo "\"$1\" instead of \"$2\""; return 1; }; }
not() { ! "$@"; }
status_of() { curl -sk -o /dev/null -w '%{http_code}' --max-time 10 "$@"; }
command_in() { MSYS2_ARG_CONV_EXCL='*' "$1" exec -T agfieldhub AgFieldHub.Host "${@:2}"; }
code() { "$1" logs --no-log-prefix agfieldhub 2>&1 | grep -oE '[A-Z2-9]{4}(-[A-Z2-9]{4}){3}' | tail -n 1; }
# Which programs use the ports. Only root sees the names of other users' programs.
port_users() { { sudo -n ss -ltnp || ss -ltnp; } 2> /dev/null | grep -E ':(80|443|5080) '; }
container() { docker inspect -f "$1" "$(plain ps -aq agfieldhub)"; }

if [ -n "$(docker ps -aq --filter label=com.docker.compose.project=$project)" ] || [ -n "$(docker volume ls -q --filter label=com.docker.compose.project=$project)" ]; then
    echo "FAILED There are containers or volumes of the project $project. The test would delete them."
    exit 2
fi
current=$version

echo "== In the own network ($(docker image inspect -f '{{.Architecture}}, {{.Size}} bytes' "ghcr.io/fantasyteddy/agfieldhub:$version"))"
check "it starts and becomes healthy" plain up -d --wait --wait-timeout 120
check "it answers" is "$(status_of http://localhost:5080/)" 200
first=$(code plain)
check "the log shows the set-up code" test -n "$first"
check "the log shows the kind of installation" bash -c "docker logs $(plain ps -q agfieldhub) 2>&1 | grep 'Installation: Docker'"
check "it runs with its own account" is "$(container '{{.Config.User}}')" 1654
check "there is no shell" not plain exec -T agfieldhub sh -c true
check "a backup by command works" command_in plain backup
check "backups can be copied out" env MSYS2_ARG_CONV_EXCL='agfieldhub:' docker compose -p $project -f compose.yaml cp agfieldhub:/data/backups "$temporary/"
started=$SECONDS
check "it stops properly" plain stop
check "stopping takes less than 10 seconds" test $((SECONDS - started)) -lt 10
check "it ended without an error" is "$(container '{{.State.ExitCode}}')" 0

echo "== Update"
current=$update
check "the newer version starts with the data" plain up -d --wait --wait-timeout 120
check "it is the newer version" bash -c "docker inspect -f '{{.Config.Image}}' $(plain ps -q agfieldhub) | grep -F ':$update'"
check "the data is kept" is "$(code plain)" "$first"

echo "== Restoring a backup"
check "everything is removed" plain down -v
backup=$(ls "$temporary"/backups/*.zip)
chmod 644 "$backup"
command -v cygpath > /dev/null && backup=$(cygpath -m "$backup")
check "the backup is restored into a new volume" env MSYS2_ARG_CONV_EXCL='*' AGFIELDHUB_VERSION="$current" \
    docker compose -p $project -f compose.yaml run --rm -T -v "$backup:/backup.zip:ro" agfieldhub restore /backup.zip
check "it starts with the backup" plain up -d --wait --wait-timeout 120
check "it answers" is "$(status_of http://localhost:5080/)" 200
check "everything is removed" plain down -v

echo "== With HTTPS"
check "without a domain, it says what to do" bash -c "AGFIELDHUB_VERSION=$current docker compose -p $project -f compose.https.yaml config 2>&1 | grep 'DOMAIN=<your domain>'"
# The checks below use other addresses, so the ports of the file itself are checked here. An address would appear as host_ip.
check "the ports 80 and 443 are open on all addresses" is \
    "$(AGFIELDHUB_VERSION=$current DOMAIN=localhost docker compose -p $project -f compose.https.yaml config | grep -E 'host_ip|published|protocol' | tr -d ' "\r' | tr '\n' ' ')" \
    "published:80 protocol:tcp published:443 protocol:tcp published:443 protocol:udp "
before=$failed
check "it starts and becomes healthy" https up -d --wait --wait-timeout 120
if [ $failed -gt "$before" ]; then
    echo "The other checks with HTTPS are skipped. Programs that use the ports:"
    port_users
else
    for _ in $(seq 20); do [ "$(status_of https://localhost/)" = 200 ] && break; sleep 0.5; done
    check "it answers with HTTPS" is "$(status_of https://localhost/)" 200
    check "HTTP leads to HTTPS" is "$(curl -s -o /dev/null --max-time 10 -w '%{http_code} %{redirect_url}' http://localhost/)" "308 https://localhost/"
    check "AgFieldHub cannot be reached around Caddy" not curl -s --max-time 5 http://localhost:5080/
    check "AgFieldHub trusts Caddy" not grep -q X-Forwarded-For <(https logs agfieldhub 2>&1)
    check "cookies are sent with HTTPS only" bash -c "curl -sk --max-time 10 -D - -o /dev/null https://localhost/app/api/session | tee /dev/stderr | grep -i '^set-cookie' | grep -qi '; secure'"
    check "both restart" https restart
    for _ in $(seq 60); do [ "$(status_of https://localhost/)" = 200 ] && break; sleep 0.5; done
    check "it answers again" is "$(status_of https://localhost/)" 200
fi
check "everything is removed" https down -v
rm -rf "$temporary"

if [ $failed -gt 0 ]; then
    echo "$failed CHECKS FAILED"
    exit 1
fi
echo "ALL CHECKS PASSED"
