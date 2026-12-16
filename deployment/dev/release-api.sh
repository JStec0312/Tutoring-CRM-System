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
active_compose="$DEV_DIR/web-api/compose.yaml"

compose() {
    local release_file="$1" compose_file="$2"
    shift 2
    env -u COMPOSE_FILE -u COMPOSE_PROFILES docker compose --project-name tutoring-dev \
        --project-directory "$DEV_DIR/web-api" \
        --env-file "$DEV_DIR/web-api/.env" --env-file "$release_file" \
        -f "$compose_file" "$@"
}

probe() {
    docker run --rm --network tutoring-dev-edge "$PROBE_IMAGE" \
        --silent --show-error --connect-timeout 3 --max-time 10 "$@"
}

check_release() {
    local release_file="$1" status
    compose "$release_file" "$active_compose" exec -T sqlserver bash -c '
        SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd \
            -S localhost -d TutoringDb -U sa -C -b -Q "SELECT 1" > /dev/null
    ' || return 1
    compose "$release_file" "$active_compose" exec -T rabbitmq rabbitmq-diagnostics -q check_running || return 1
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

[[ -s "$STATE_DIR/current.env" && -s "$active_compose" ]] || fail "Bootstrap the initial release first."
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
        [[ -s "$STATE_DIR/previous-api.env" && -s "$STATE_DIR/previous-api-compose.yaml" ]] \
            || fail "No previous paired API image and Compose release."
        ;;
    deploy)
        [[ $# == 4 ]] || fail "Expected deploy revision image-digest compose-checksum."
        revision="$2"
        digest="$3"
        [[ "$revision" =~ ^[0-9a-f]{40}$ && "$digest" =~ ^sha256:[0-9a-f]{64}$ \
            && "$4" =~ ^sha256:[0-9a-f]{64}$ ]] || fail "Invalid release arguments."
        ;;
    *) fail "Expected deploy, rollback or status." ;;
esac

temporary=$(mktemp -d "$STATE_DIR/api-release.XXXXXX")
cleanup() {
    rm -f -- "$STATE_DIR/target.env"
    rm -rf -- "$temporary"
}
trap cleanup EXIT
candidate="$temporary/compose.yaml"
if [[ "$action" == deploy ]]; then
    head -c 262145 > "$candidate"
    [[ -s "$candidate" && $(wc -c < "$candidate") -le 262144 ]] || fail "Invalid Compose size."
    checksum=$(sha256sum "$candidate")
    [[ "sha256:${checksum%% *}" == "$4" ]] || fail "Compose checksum mismatch."
else
    cp "$STATE_DIR/previous-api-compose.yaml" "$candidate"
fi

# Replace only API image metadata, preserving the current web release.
python3 - "$STATE_DIR" "$action" "$IMAGE_PREFIX" "$revision" "$digest" <<'PY'
import sys
from pathlib import Path
folder = Path(sys.argv[1])
action, prefix, revision, digest = sys.argv[2:]

def read_release(path):
    values = dict(line.split('=', 1) for line in path.read_text().splitlines())
    for name in ('API', 'WEB'):
        key = 'DEV_' + name + '_REVISION'
        if key not in values:
            values[key] = values['DEV_REVISION']
    return values

values = read_release(folder / 'current.env')
if action == 'rollback':
    previous = read_release(folder / 'previous-api.env')
    values['DEV_API_IMAGE'] = previous['DEV_API_IMAGE']
    values['DEV_API_REVISION'] = previous['DEV_API_REVISION']
else:
    values['DEV_API_IMAGE'] = prefix + '-api@' + digest
    values['DEV_API_REVISION'] = revision
keys = ('DEV_API_REVISION', 'DEV_WEB_REVISION', 'DEV_API_IMAGE', 'DEV_WEB_IMAGE')
(folder / 'target.env').write_text(''.join(key + '=' + values[key] + '\n' for key in keys))
PY

# Expanded JSON contains secrets and stays in this root-only temporary directory.
compose "$STATE_DIR/current.env" "$active_compose" --profile tools config --format json > "$temporary/active.json"
compose "$STATE_DIR/target.env" "$candidate" --profile tools config --quiet
compose "$STATE_DIR/target.env" "$candidate" --profile tools config --format json > "$temporary/candidate.json"
python3 - "$temporary" "$STATE_DIR/target.env" "$action" <<'PY'
import json
import sys
from pathlib import Path
folder = Path(sys.argv[1])
active = json.loads((folder / 'active.json').read_text())
candidate = json.loads((folder / 'candidate.json').read_text())
release = dict(line.split('=', 1) for line in Path(sys.argv[2]).read_text().splitlines())
rollback = sys.argv[3] == 'rollback'

def require(condition, message):
    if not condition:
        sys.exit(message)

for key in ('volumes', 'networks'):
    for name, definition in active.get(key, {}).items():
        updated = candidate.get(key, {}).get(name)
        if updated is None and rollback:
            continue
        require(updated == definition, 'Existing volume/network definitions must stay unchanged.')
required = {'sqlserver', 'rabbitmq', 'migrations', 'api'}
require(required <= set(candidate['services']), 'Missing required DEV service.')
for name, service in active['services'].items():
    updated = candidate['services'].get(name)
    if updated is None and rollback and name not in required:
        continue
    require(updated is not None, 'Existing services cannot be removed during deployment.')
    require(updated.get('volumes', []) == service.get('volumes', []), 'Existing service storage must stay unchanged.')
    if name in ('sqlserver', 'rabbitmq'):
        require(updated.get('image') == service.get('image'), 'Database/broker image upgrades require maintenance.')
for name in ('api', 'migrations'):
    require(candidate['services'][name].get('image') == release['DEV_API_IMAGE'], 'API and migrator must use the selected release image.')
require(candidate['services']['migrations'].get('profiles') == ['tools'], 'Migrations must remain tools-only.')
for name, service in candidate['services'].items():
    require(not service.get('build') and service.get('image'), 'Services must use prebuilt images.')
    if name != 'migrations':
        require(not service.get('profiles'), 'Runtime services cannot use profiles.')
for filename, model in (('services', candidate), ('old-services', active)):
    (folder / filename).write_text('\n'.join(name for name in model['services'] if name != 'migrations') + '\n')
(folder / 'added').write_text('\n'.join(sorted(set(candidate['services']) - set(active['services']))) + '\n')
(folder / 'removed').write_text('\n'.join(sorted(set(active['services']) - set(candidate['services']))) + '\n')
PY

changed=false
if ! cmp -s "$active_compose" "$candidate"; then
    changed=true
fi
services=(api)
old_services=(api)
if [[ "$changed" == true ]]; then
    mapfile -t services < "$temporary/services"
    mapfile -t old_services < "$temporary/old-services"
fi
# Preserve existing infrastructure images; fetch only missing images.
compose "$STATE_DIR/target.env" "$candidate" pull --policy missing "${services[@]}"

backup=$(mktemp -d "$STATE_DIR/api-backup.XXXXXX")
cp -p "$active_compose" "$backup/compose.yaml"
cp -p "$STATE_DIR/current.env" "$backup/current.env"
cp -p "$DEV_DIR/web-api/.env" "$backup/api.env"
for file in previous-api.env previous-api-compose.yaml; do
    if [[ -f "$STATE_DIR/$file" ]]; then
        cp -p "$STATE_DIR/$file" "$backup/$file"
    fi
done

publish_compose() {
    install -o root -g root -m 600 "$1" "$active_compose.new" || return 1
    mv -f "$active_compose.new" "$active_compose"
}

apply_release() {
    local release_file="$1"
    shift
    compose "$release_file" "$active_compose" up -d --no-deps --no-build --pull never \
        --wait --wait-timeout 180 "$@" || return 1
    check_release "$release_file"
}

restore() {
    trap - HUP INT TERM
    echo "Deployment failed. Restoring API image and Compose. Backup: $backup" >&2
    while IFS= read -r service; do
        if [[ -n "$service" ]]; then
            compose "$STATE_DIR/target.env" "$candidate" stop "$service" || true
        fi
    done < "$temporary/added"
    publish_compose "$backup/compose.yaml" || fail "CRITICAL: cannot restore Compose. Backup: $backup"
    cp -p "$backup/current.env" "$STATE_DIR/current.env"
    cp -p "$backup/api.env" "$DEV_DIR/web-api/.env"
    for file in previous-api.env previous-api-compose.yaml; do
        if [[ -f "$backup/$file" ]]; then
            cp -p "$backup/$file" "$STATE_DIR/$file"
        else
            rm -f -- "$STATE_DIR/$file"
        fi
    done
    apply_release "$STATE_DIR/current.env" "${old_services[@]}" \
        || fail "CRITICAL: recovery failed. Inspect DEV manually. Backup: $backup"
    fail "Previous API image and Compose restored; database schema/data were not reverted."
}

apply_target() {
    if [[ "$changed" == true ]]; then
        publish_compose "$candidate" || return 1
        while IFS= read -r service; do
            if [[ -n "$service" ]]; then
                compose "$backup/current.env" "$backup/compose.yaml" stop "$service" || return 1
            fi
        done < "$temporary/removed"
    fi
    apply_release "$STATE_DIR/target.env" "${services[@]}"
}
trap restore HUP INT TERM
if ! apply_target; then
    restore
fi

# Store a pair only after readiness passes. Identical redeploys keep rollback history.
if [[ "$changed" == true ]] || ! cmp -s "$STATE_DIR/current.env" "$STATE_DIR/target.env"; then
    install -o root -g root -m 600 "$backup/compose.yaml" "$STATE_DIR/previous-api-compose.yaml.new" || restore
    mv -f "$STATE_DIR/previous-api-compose.yaml.new" "$STATE_DIR/previous-api-compose.yaml" || restore
    cp "$backup/current.env" "$STATE_DIR/previous-api.env.new" || restore
    mv -f "$STATE_DIR/previous-api.env.new" "$STATE_DIR/previous-api.env" || restore
fi

# Keep manual Compose commands on the verified API image; runtime secrets are retained.
python3 - "$STATE_DIR/target.env" "$DEV_DIR/web-api/.env" <<'PY' || restore
import os
import sys
from pathlib import Path
release = dict(line.split('=', 1) for line in Path(sys.argv[1]).read_text().splitlines())
output = Path(sys.argv[2])
keys = ('DEV_API_IMAGE', 'DEV_API_REVISION')
lines = [line for line in output.read_text().splitlines() if line.split('=', 1)[0] not in keys]
lines.extend(key + '=' + release[key] for key in keys)
temporary = output.with_name('.env.new')
temporary.write_text('\n'.join(lines) + '\n')
os.chmod(temporary, 0o600)
temporary.replace(output)
PY
mv "$STATE_DIR/target.env" "$STATE_DIR/current.env" || restore
trap - HUP INT TERM
echo "API image and Compose release applied; Compose changed: $changed. Backup: $backup"
cat "$STATE_DIR/current.env"
