#!/usr/bin/env bash
set -euo pipefail
umask 077

[[ "$EUID" == 0 ]] || { echo "Run with sudo." >&2; exit 1; }
[[ $# == 2 && "$1" =~ ^[a-z0-9._-]+/[a-z0-9._-]+$ ]] || {
    echo "Usage: sudo bash install.sh owner/repository /path/to/ci-public-key.pub" >&2
    exit 2
}
SCRIPT_DIR=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
DEV_DIR=/opt/tutoringcrm/dev
STATE_DIR=/var/lib/tutoringcrm-dev
CONFIG_DIR=/etc/tutoringcrm
KEY_FILE=$(realpath -- "$2")
[[ -f "$KEY_FILE" ]] || { echo "Public key file missing." >&2; exit 1; }
ssh-keygen -lf "$KEY_FILE" > /dev/null
[[ $(wc -l < "$KEY_FILE") == 1 ]] || { echo "Expected one public key." >&2; exit 1; }
[[ ! -e "$STATE_DIR/current.env" ]] || { echo "Already bootstrapped; stop and inspect before reinstalling." >&2; exit 1; }
test -s "$DEV_DIR/web/index.html"
docker network inspect tutoring-dev-edge > /dev/null
exec 9>/run/lock/tutoringcrm-dev-release.lock
flock -n 9 || { echo "Another deployment is in progress." >&2; exit 1; }

install -d -m 700 "$STATE_DIR" "$CONFIG_DIR"
printf 'IMAGE_PREFIX=ghcr.io/%s\nPROBE_IMAGE=curlimages/curl:8.17.0\n' "$1" > "$CONFIG_DIR/dev-release.conf"
install -m 600 "$SCRIPT_DIR/compose.release.yaml" "$CONFIG_DIR/compose.dev-release.yaml"
install -m 755 "$SCRIPT_DIR/release.sh" /usr/local/sbin/tutoring-dev-release
install -m 755 "$SCRIPT_DIR/dispatch.sh" /usr/local/bin/tutoring-dev-dispatch

# Preserve the currently deployed files as a real baseline image for first rollback.
work_dir=$(mktemp -d)
trap 'rm -rf -- "$work_dir"' EXIT
cp -a "$DEV_DIR/web" "$work_dir/dist"
cp "$SCRIPT_DIR/../../mobile/deployment/Caddyfile" "$work_dir/Caddyfile"
revision="bootstrap-$(date -u +%Y%m%dT%H%M%SZ)"
printf '{"revision":"%s"}' "$revision" > "$work_dir/dist/release.json"
printf 'FROM caddy:2-alpine\nCOPY Caddyfile /etc/caddy/Caddyfile\nCOPY dist /srv\n' > "$work_dir/Dockerfile"
docker build -t "tutoring-web:$revision" "$work_dir"
api_container=$(docker compose -f "$DEV_DIR/compose.yaml" ps -q api)
test -n "$api_container"
api_image=$(docker inspect --format '{{.Image}}' "$api_container")
web_image=$(docker image inspect --format '{{.Id}}' "tutoring-web:$revision")
printf 'DEV_API_REVISION=%s\nDEV_WEB_REVISION=%s\nDEV_API_IMAGE=%s\nDEV_WEB_IMAGE=%s\n' \
    "$revision" "$revision" "$api_image" "$web_image" > "$STATE_DIR/current.env"
# shellcheck source=/dev/null
source "$CONFIG_DIR/dev-release.conf"
docker pull "$PROBE_IMAGE"

# Start only the baseline web container; API and its credentials are unchanged.
docker compose --project-name tutoring-dev \
    --env-file "$DEV_DIR/.env" --env-file "$STATE_DIR/current.env" \
    -f "$DEV_DIR/compose.yaml" -f "$CONFIG_DIR/compose.dev-release.yaml" \
    up -d --no-deps --wait --wait-timeout 90 web

# Replace only the DEV static-file handler. Keep IP restrictions, API route and PROD.
python3 - <<'PY'
from pathlib import Path
p = Path('/opt/tutoringcrm/proxy/conf/Caddyfile')
text = p.read_text()
root = text.index('root * /srv/tutoring-dev')
start = text.rfind('handle {', 0, root)
if start < text.index('dev.tutoringcrm.pl {'):
    raise SystemExit('Unexpected Caddyfile; abort before changing routing.')
opening = text.index('{', start)
depth = 0
for end in range(opening, len(text)):
    if text[end] == '{': depth += 1
    elif text[end] == '}':
        depth -= 1
        if depth == 0: break
else:
    raise SystemExit('Unbalanced Caddyfile.')
replacement = 'handle {\n            reverse_proxy tutoring-web-dev:8080\n        }'
p.with_name('Caddyfile.cicd').write_text(text[:start] + replacement + text[end + 1:])
PY
proxy=(docker compose -f /opt/tutoringcrm/proxy/compose.yaml exec -T caddy caddy)
"${proxy[@]}" validate --config /etc/caddy/Caddyfile.cicd
backup="/opt/tutoringcrm/proxy/conf/Caddyfile.bak-cicd-$(date -u +%Y%m%dT%H%M%SZ)"
cp -p /opt/tutoringcrm/proxy/conf/Caddyfile "$backup"
cp /opt/tutoringcrm/proxy/conf/Caddyfile.cicd /opt/tutoringcrm/proxy/conf/Caddyfile
if ! "${proxy[@]}" reload --config /etc/caddy/Caddyfile; then
    cp "$backup" /opt/tutoringcrm/proxy/conf/Caddyfile
    "${proxy[@]}" reload --config /etc/caddy/Caddyfile
    echo "Caddy reload failed; previous routing restored." >&2
    exit 1
fi

# Dedicated deployment user can only invoke the root-owned, validated controller.
if ! id crmdeploy > /dev/null 2>&1; then
    useradd --create-home --shell /bin/bash crmdeploy
fi
[[ -z "$(id -nG crmdeploy | tr ' ' '\n' | grep -E '^(sudo|docker)$' || true)" ]] || {
    echo "crmdeploy must not be in sudo or docker group." >&2; exit 1;
}
install -d -o root -g root -m 755 /home/crmdeploy/.ssh
printf 'restrict,command="/usr/local/bin/tutoring-dev-dispatch" %s\n' "$(cat "$KEY_FILE")" > /home/crmdeploy/.ssh/authorized_keys
chown root:root /home/crmdeploy/.ssh/authorized_keys
chmod 644 /home/crmdeploy/.ssh/authorized_keys
printf 'crmdeploy ALL=(root) NOPASSWD: /usr/local/sbin/tutoring-dev-release *\n' > "$work_dir/sudoers"
visudo -cf "$work_dir/sudoers"
install -m 440 "$work_dir/sudoers" /etc/sudoers.d/tutoring-dev-release

# Release the install lock before calling the controller's checks.
flock -u 9
/usr/local/sbin/tutoring-dev-release bootstrap
# Explicit `-f compose.yaml` commands bypass automatic override discovery. Keep
# their API/migrator on a convenience tag updated ONLY after successful checks.
python3 - <<'PY'
import re, shutil
from pathlib import Path
p = Path('/opt/tutoringcrm/dev/compose.yaml')
text = p.read_text()
shutil.copy2(p, p.with_name('compose.yaml.bak-before-cicd'))
for service in ('api', 'migrations'):
    pattern = r'(^  ' + service + r':\n)(.*?)(?=^  [A-Za-z_]|^\S|\Z)'
    match = re.search(pattern, text, re.M | re.S)
    if not match: raise SystemExit('Missing service: ' + service)
    body, count = re.subn(r'^    image:.*$', '    image: tutoring-api:dev-current', match.group(2), flags=re.M)
    if count != 1: raise SystemExit('Unexpected image configuration: ' + service)
    text = text[:match.start(2)] + body + text[match.end(2):]
p.write_text(text)
PY
echo "DEV bootstrap complete. Configure root's GHCR read-only login and GitHub environment next."
