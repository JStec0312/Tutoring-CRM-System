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
        --env-file "$DEV_DIR/.env" --env-file "$release_file" \
        -f "$DEV_DIR/compose.yaml" -f "$CONFIG_DIR/compose.dev-release.yaml" "$@"
}

probe() {
    docker run --rm --network tutoring-dev-edge "$PROBE_IMAGE" \
        --silent --show-error --connect-timeout 3 --max-time 10 "$@"
}

check_release() {
    local release_file="$1" component="${2:-all}" web_revision status web_release
    web_revision=$(sed -n 's/^DEV_WEB_REVISION=//p' "$release_file")
    if [[ -z "$web_revision" ]]; then
        web_revision=$(sed -n 's/^DEV_REVISION=//p' "$release_file")
    fi
    if [[ "$component" != web ]]; then
        compose "$release_file" exec -T sqlserver bash -c '
            SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd \
                -S localhost -d TutoringDb -U sa -C -b -Q "SELECT 1" > /dev/null
        ' || return 1
        compose "$release_file" exec -T rabbitmq rabbitmq-diagnostics -q check_running || return 1
    fi
    for _ in {1..12}; do
        if [[ "$component" != web ]]; then
            status=$(probe --output /dev/null --write-out '%{http_code}' \
                http://tutoring-api-dev:8080/api/users/me/profile) || status=000
            if [[ "$status" != 401 ]]; then
                sleep 2
                continue
            fi
        fi
        if [[ "$component" != api ]]; then
            if ! probe --fail http://tutoring-web-dev:8080/ > /dev/null \
                || ! probe --fail http://tutoring-web-dev:8080/sign-in > /dev/null; then
                sleep 2
                continue
            fi
            web_release=$(probe --fail http://tutoring-web-dev:8080/release.json) || web_release=''
            if [[ "$web_release" != "{\"revision\":\"$web_revision\"}" ]]; then
                sleep 2
                continue
            fi
        fi
        return 0
    done
    echo "DEV $component readiness check failed." >&2
    return 1
}

# Keep ordinary `docker compose up -d` on the last verified release too.
write_default_override() {
    local api_image
    api_image=$(sed -n 's/^DEV_API_IMAGE=//p' "$1")
    docker image tag "$api_image" tutoring-api:dev-current || return 1
    python3 - "$1" "$CONFIG_DIR/compose.dev-release.yaml" "$DEV_DIR/compose.override.yaml" <<'PY'
import os, sys
from pathlib import Path
release = dict(line.split('=', 1) for line in Path(sys.argv[1]).read_text().splitlines())
text = Path(sys.argv[2]).read_text()
for key, label in (('DEV_API_IMAGE', 'API'), ('DEV_WEB_IMAGE', 'web')):
    text = text.replace('${' + key + ':?Missing release ' + label + ' image}', release[key])
output = Path(sys.argv[3])
temporary = output.with_name(output.name + '.new')
temporary.write_text(text)
os.chmod(temporary, 0o644)
temporary.replace(output)
PY
}

apply_release() {
    local release_file="$1" component="$2"
    compose "$release_file" config --quiet || return 1
    compose "$release_file" up -d --no-deps --wait --wait-timeout 120 "$component" || return 1
    check_release "$release_file" "$component" || return 1
    write_default_override "$release_file"
}

backup_database() {
    local backup_name
    backup_name="before-deploy-$(date -u +%Y%m%dT%H%M%SZ).bak"
    mkdir -p "$STATE_DIR/backups"
    compose "$STATE_DIR/current.env" exec -T sqlserver bash -c '
        set -euo pipefail
        mkdir -p /var/opt/mssql/backup
        SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd \
            -S localhost -U sa -C -b -Q "$1"
    ' backup "BACKUP DATABASE [TutoringDb] TO DISK = N'/var/opt/mssql/backup/$backup_name' WITH COPY_ONLY, INIT, CHECKSUM;"
    compose "$STATE_DIR/current.env" cp \
        "sqlserver:/var/opt/mssql/backup/$backup_name" "$STATE_DIR/backups/$backup_name"
    chmod 600 "$STATE_DIR/backups/$backup_name"
    compose "$STATE_DIR/current.env" exec -T sqlserver rm -- "/var/opt/mssql/backup/$backup_name"
    echo "Pre-migration backup saved locally: $STATE_DIR/backups/$backup_name"
}

[[ -s "$STATE_DIR/current.env" ]] || fail "Bootstrap the initial release first."
action="${1:-}"
component="${2:-}"
revision=''
digest=''
migrations=skip
case "$action" in
    bootstrap)
        [[ $# == 1 ]] || fail "Unexpected arguments."
        check_release "$STATE_DIR/current.env"
        write_default_override "$STATE_DIR/current.env"
        exit
        ;;
    status)
        [[ $# == 1 ]] || fail "Unexpected arguments."
        check_release "$STATE_DIR/current.env"
        exit
        ;;
    rollback)
        [[ $# == 2 && "$component" =~ ^(api|web)$ ]] || fail "Expected rollback api|web."
        [[ -s "$STATE_DIR/previous-$component.env" ]] || fail "No previous $component release."
        ;;
    deploy)
        [[ $# == 5 && "$component" =~ ^(api|web)$ ]] || fail "Expected deploy component revision digest migrations."
        revision="$3"
        digest="$4"
        migrations="$5"
        [[ "$revision" =~ ^[0-9a-f]{40}$ && "$digest" =~ ^sha256:[0-9a-f]{64}$ \
            && "$migrations" =~ ^(skip|compatible)$ ]] || fail "Invalid release arguments."
        [[ "$component" != web || "$migrations" == skip ]] || fail "Web releases cannot run migrations."
        ;;
    *) fail "Expected deploy, rollback or status." ;;
esac
trap 'rm -f -- "$STATE_DIR/target.env"' EXIT

# Start with the CURRENT pair and replace only the selected component's fields.
python3 - "$STATE_DIR" "$action" "$component" "$IMAGE_PREFIX" "$revision" "$digest" <<'PY'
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
    compose "$STATE_DIR/target.env" pull "$component"
else
    # Bootstrap images may have local IDs. Pull only if the selected image is absent.
    image_key="DEV_${component^^}_IMAGE"
    image=$(sed -n "s/^$image_key=//p" "$STATE_DIR/target.env")
    if ! docker image inspect "$image" > /dev/null 2>&1; then
        docker pull "$image"
    fi
fi
if [[ "$action" == deploy && "$migrations" == compatible ]]; then
    backup_database
    compose "$STATE_DIR/target.env" --profile tools run --rm --no-deps migrations
fi

if ! apply_release "$STATE_DIR/target.env" "$component"; then
    echo "Deployment failed. Restoring $component; DB schema is NOT reverted." >&2
    if ! apply_release "$STATE_DIR/current.env" "$component"; then
        fail "CRITICAL: recovery also failed. State files preserved; inspect containers manually."
    fi
    fail "Deployment failed; previous $component restored."
fi

# Keep independent rollback histories. The other component stays at its current version.
if ! cmp -s "$STATE_DIR/current.env" "$STATE_DIR/target.env"; then
    cp "$STATE_DIR/current.env" "$STATE_DIR/previous-$component.env.new"
    mv "$STATE_DIR/previous-$component.env.new" "$STATE_DIR/previous-$component.env"
fi
mv "$STATE_DIR/target.env" "$STATE_DIR/current.env"
cat "$STATE_DIR/current.env"
