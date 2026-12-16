#!/usr/bin/env bash
set -euo pipefail
umask 077

[[ "$EUID" == 0 ]] || { echo 'Run with sudo.' >&2; exit 1; }
SCRIPT_DIR=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
for file in release-api.sh release-client.sh dispatch.sh; do
    bash -n "$SCRIPT_DIR/$file"
done
test -s /opt/tutoringcrm/dev/web-api/compose.yaml
test -s /opt/tutoringcrm/dev/web-client/compose.yaml
test -s /var/lib/tutoringcrm-dev/current.env
exec 9>/run/lock/tutoringcrm-dev-release.lock
flock -n 9 || { echo 'Another release is running.' >&2; exit 1; }

backup=$(mktemp -d /var/lib/tutoringcrm-dev/split-controllers.XXXXXX)
for path in /usr/local/bin/tutoring-dev-dispatch \
    /usr/local/sbin/tutoring-dev-release-api \
    /usr/local/sbin/tutoring-dev-release-client \
    /etc/sudoers.d/tutoring-dev-release; do
    if [[ -f "$path" ]]; then
        cp -p "$path" "$backup/$(basename "$path")"
    fi
done

cat > "$backup/sudoers.new" <<'SUDOERS'
crmdeploy ALL=(root) NOPASSWD: /usr/local/sbin/tutoring-dev-release-api *, /usr/local/sbin/tutoring-dev-release-client *
SUDOERS
visudo -cf "$backup/sudoers.new"

restore() {
    trap - ERR
    for path in /usr/local/bin/tutoring-dev-dispatch \
        /usr/local/sbin/tutoring-dev-release-api \
        /usr/local/sbin/tutoring-dev-release-client \
        /etc/sudoers.d/tutoring-dev-release; do
        file="$backup/$(basename "$path")"
        if [[ -f "$file" ]]; then
            cp -p "$file" "$path"
        else
            rm -f -- "$path"
        fi
    done
    echo "Installation failed; previous controller setup restored. Backup: $backup" >&2
}
trap restore ERR
install -o root -g root -m 755 "$SCRIPT_DIR/release-api.sh" /usr/local/sbin/tutoring-dev-release-api
install -o root -g root -m 755 "$SCRIPT_DIR/release-client.sh" /usr/local/sbin/tutoring-dev-release-client
install -o root -g root -m 440 "$backup/sudoers.new" /etc/sudoers.d/tutoring-dev-release
visudo -c
# Publish dispatcher last, after its targets and sudo permissions exist.
install -o root -g root -m 755 "$SCRIPT_DIR/dispatch.sh" /usr/local/bin/tutoring-dev-dispatch
trap - ERR
echo "Installed API/client controllers. No containers restarted. Backup: $backup"
echo 'Readiness can be checked with:'
echo 'sudo /usr/local/sbin/tutoring-dev-release-api status'
echo 'sudo /usr/local/sbin/tutoring-dev-release-client status'
