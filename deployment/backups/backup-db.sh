#!/usr/bin/env bash
set -euo pipefail
umask 077
export LC_ALL=C

backup_dir=/var/backups/tutoringcrm
stack_dir=/opt/tutoringcrm/dev/web-api
recipient=/etc/tutoringcrm/backups/recipient.txt
lock_file=/run/lock/tutoringcrm-dev-release.lock

fail() { echo "$*" >&2; exit 1; }
[[ "$EUID" == 0 ]] || fail 'Run as root.'
exec 9>"$lock_file"
flock -w 1800 9 || fail 'Timed out waiting for another backup or deployment.'
[[ -s "$recipient" ]] || fail 'Missing age public recipient.'
command -v age >/dev/null || fail 'age is not installed.'
install -d -m 700 "$backup_dir"
backup_day=$(TZ=Europe/Warsaw date +%F)
backup_file="$backup_dir/TutoringDb-$backup_day.bak.age"
if [[ -s "$backup_file" ]]; then
    echo "Backup already exists for $backup_day."
    exit 0
fi

container=$(env -u COMPOSE_FILE -u COMPOSE_PROFILES docker compose \
    --project-name tutoring-dev --project-directory "$stack_dir" \
    --env-file "$stack_dir/.env" -f "$stack_dir/compose.yaml" ps -q sqlserver)
[[ -n "$container" ]] || fail 'SQL Server is not running.'

run_sql() {
    # Keep the administrator password inside the container, out of CLI arguments.
    docker exec -i "$container" bash -c '
        export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
        exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -r 1 -h -1 -W
    '
}

# Conservatively allow allocated database/log size plus 1 GiB on each filesystem.
database_kb=$(run_sql <<'SQL'
SET NOCOUNT ON;
SELECT SUM(CAST(size AS bigint)) * 8 FROM sys.master_files
WHERE database_id = DB_ID(N'TutoringDb');
GO
SQL
)
database_kb=$(tr -d '[:space:]' <<< "$database_kb")
[[ "$database_kb" =~ ^[0-9]+$ && "$database_kb" -gt 0 ]] || fail 'Cannot determine database size.'
required_kb=$((database_kb + 1048576))
host_free_kb=$(df -Pk "$backup_dir" | awk 'END {print $4}')
sql_free_kb=$(docker exec "$container" df -Pk /var/opt/mssql/data | awk 'END {print $4}')
if (( host_free_kb < required_kb || sql_free_kb < required_kb )); then
    fail 'Not enough free space for a new backup and 1 GiB reserve.'
fi

sql_backup=''
pending=''
cleanup() {
    local result=$?
    trap - EXIT
    if [[ -n "$sql_backup" ]]; then
        docker exec "$container" rm -f -- "$sql_backup" || result=1
    fi
    if [[ -n "$pending" ]]; then
        rm -f -- "$pending" || result=1
    fi
    if (( result != 0 )); then
        echo 'Database backup failed. Check the preceding errors.' >&2
    fi
    exit "$result"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

pending=$(mktemp "$backup_dir/.pending.XXXXXXXX.age")
sql_backup=$(docker exec "$container" bash -c \
    'umask 077; mktemp /var/opt/mssql/data/tutoring-backup.XXXXXXXX.bak')
run_sql <<SQL
BACKUP DATABASE [TutoringDb] TO DISK = N'$sql_backup' WITH COPY_ONLY, INIT, CHECKSUM;
RESTORE VERIFYONLY FROM DISK = N'$sql_backup' WITH CHECKSUM;
GO
SQL
# Stream to age: no unencrypted backup is copied onto the host filesystem.
docker exec "$container" cat "$sql_backup" | age --encrypt -R "$recipient" -o "$pending"
[[ -s "$pending" ]] || fail 'Encrypted backup is empty.'
docker exec "$container" rm -f -- "$sql_backup"
sql_backup=''
mv -- "$pending" "$backup_file"
pending=''

# One copy per Polish calendar date; remove old copies only after success.
mapfile -t backups < <(find "$backup_dir" -maxdepth 1 -type f \
    -name 'TutoringDb-????-??-??.bak.age' -printf '%f\n' | sort -r)
for ((index=2; index<${#backups[@]}; index++)); do
    rm -- "$backup_dir/${backups[$index]}"
done
echo "Database backup completed: $backup_file"
