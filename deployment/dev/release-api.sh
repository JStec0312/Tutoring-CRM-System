#!/usr/bin/env bash
set -euo pipefail
umask 077

DEV_DIR=/opt/tutoringcrm/dev
STATE_DIR=/var/lib/tutoringcrm-dev
CONFIG_DIR=/etc/tutoringcrm
LOCK_FILE=/run/lock/tutoringcrm-dev-release.lock

fail() { echo "$*" >&2; exit 1; }
[[ "$EUID" == 0 ]] || fail "Run through the restricted sudo command."
exec 9>"$LOCK_FILE"
flock -n 9 || fail "Another DEV deployment is in progress."
# shellcheck source=/dev/null
source "$CONFIG_DIR/dev-release.conf"

compose() {
    local release_file="$1"
    shift
    docker compose --project-name tutoring-dev \
        --env-file "$DEV_DIR/web-api/.env" --env-file "$release_file" \
        -f "$DEV_DIR/web-api/compose.yaml" "$@"
}

probe() {
    docker run --rm --network tutoring-dev-edge "$PROBE_IMAGE" \
        --silent --show-error --connect-timeout 3 --max-time 10 "$@"
}

check_release() {
    local release_file="$1" status
    compose "$release_file" exec -T sqlserver bash -c '
        SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd \
            -S localhost -d TutoringDb -U sa -C -b -Q "SELECT 1" > /dev/null
    ' || return 1
    compose "$release_file" exec -T rabbitmq rabbitmq-diagnostics -q check_running || return 1
    for _ in {1..12}; do
        status=$(probe --output /dev/null --write-out '%{http_code}' \
            http://tutoring-api-dev:8080/api/users/me/profile) || status=000
        if [[ "$status" == 401 ]]; then
            return 0
        fi
        sleep 2
    done
    echo "DEV API readiness check failed." >&2
    return 1
}

# Keep normal manual Compose commands on the verified component image too.
write_component_image() {
    python3 - "$1" "$DEV_DIR" <<'PY'
import os, sys
from pathlib import Path
release = dict(line.split('=', 1) for line in Path(sys.argv[1]).read_text().splitlines())
component = 'api'
folder = 'web-api'
output = Path(sys.argv[2]) / folder / '.env'
keys = ('DEV_' + component.upper() + '_IMAGE', 'DEV_' + component.upper() + '_REVISION')
lines = [line for line in output.read_text().splitlines() if line.split('=', 1)[0] not in keys]
lines.extend(key + '=' + release[key] for key in keys)
temporary = output.with_name('.env.new')
temporary.write_text('\n'.join(lines) + '\n')
os.chmod(temporary, 0o600)
temporary.replace(output)
PY
}

apply_release() {
    local release_file="$1"
    compose "$release_file" config --quiet || return 1
    compose "$release_file" up -d --no-deps --wait --wait-timeout 120 api || return 1
    check_release "$release_file" || return 1
    write_component_image "$release_file"
}

[[ -s "$STATE_DIR/current.env" ]] || fail "Bootstrap the initial release first."
action="${1:-}"
revision=''
digest=''
case "$action" in
    status)
        [[ $# == 1 ]] || fail "Unexpected arguments."
        check_release "$STATE_DIR/current.env"
        exit
        ;;
    rollback)
        [[ $# == 1 ]] || fail "Expected rollback."
        [[ -s "$STATE_DIR/previous-api.env" ]] || fail "No previous api release."
        ;;
    deploy)
        [[ $# == 3 ]] || fail "Expected deploy revision digest."
        revision="$2"
        digest="$3"
        [[ "$revision" =~ ^[0-9a-f]{40}$ && "$digest" =~ ^sha256:[0-9a-f]{64}$ ]] || fail "Invalid release arguments."
        ;;
    *) fail "Expected deploy, rollback or status." ;;
esac
trap 'rm -f -- "$STATE_DIR/target.env"' EXIT

# Start with the CURRENT pair and replace only the selected component's fields.
python3 - "$STATE_DIR" "$action" api "$IMAGE_PREFIX" "$revision" "$digest" <<'PY'
import sys
from pathlib import Path
folder = Path(sys.argv[1])
action, component, prefix, revision, digest = sys.argv[2:]
def read_release(path):
    values = dict(line.split('=', 1) for line in path.read_text().splitlines())
    for name in ('API', 'WEB'):
        key = 'DEV_' + name + '_REVISION'
        if key not in values:
            values[key] = values['DEV_REVISION']
    return values
values = read_release(folder / 'current.env')
image_key = 'DEV_' + component.upper() + '_IMAGE'
revision_key = 'DEV_' + component.upper() + '_REVISION'
if action == 'rollback':
    previous = read_release(folder / ('previous-' + component + '.env'))
    values[image_key] = previous[image_key]
    values[revision_key] = previous[revision_key]
else:
    values[image_key] = prefix + '-' + component + '@' + digest
    values[revision_key] = revision
keys = ('DEV_API_REVISION', 'DEV_WEB_REVISION', 'DEV_API_IMAGE', 'DEV_WEB_IMAGE')
(folder / 'target.env').write_text(''.join(key + '=' + values[key] + '\n' for key in keys))
PY

compose "$STATE_DIR/target.env" config --quiet
if [[ "$action" == deploy ]]; then
    compose "$STATE_DIR/target.env" pull api
else
    # Bootstrap images may have local IDs. Pull only if the selected image is absent.
    image_key="DEV_API_IMAGE"
    image=$(sed -n "s/^$image_key=//p" "$STATE_DIR/target.env")
    if ! docker image inspect "$image" > /dev/null 2>&1; then
        docker pull "$image"
    fi
fi

if ! apply_release "$STATE_DIR/target.env"; then
    echo "Deployment failed. Restoring api; DB schema is NOT reverted." >&2
    if ! apply_release "$STATE_DIR/current.env"; then
        fail "CRITICAL: recovery also failed. State files preserved; inspect containers manually."
    fi
    fail "Deployment failed; previous api restored."
fi

# Keep independent rollback histories. The other component stays at its current version.
if ! cmp -s "$STATE_DIR/current.env" "$STATE_DIR/target.env"; then
    cp "$STATE_DIR/current.env" "$STATE_DIR/previous-api.env.new"
    mv "$STATE_DIR/previous-api.env.new" "$STATE_DIR/previous-api.env"
fi
mv "$STATE_DIR/target.env" "$STATE_DIR/current.env"
cat "$STATE_DIR/current.env"
