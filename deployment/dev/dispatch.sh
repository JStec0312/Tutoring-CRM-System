#!/usr/bin/env bash
set -euo pipefail

# This is the forced command for the deployment SSH key. No shell is exposed.
read -r action component revision digest migrations compose_checksum extra <<< "${SSH_ORIGINAL_COMMAND:-}"
case "$component" in
    api) controller=/usr/local/sbin/tutoring-dev-release-api ;;
    web) controller=/usr/local/sbin/tutoring-dev-release-client ;;
    *) echo "Expected component api or web." >&2; exit 2 ;;
esac

if [[ "$action" == rollback && -z "$revision$digest$migrations$compose_checksum$extra" ]]; then
    exec sudo -n "$controller" rollback
fi

if [[ "$action" != deploy || ! "$revision" =~ ^[0-9a-f]{40}$ \
   || ! "$digest" =~ ^sha256:[0-9a-f]{64}$ \
   || "$migrations" != skip || -n "$extra" ]]; then
    echo "Expected deploy api REVISION DIGEST skip COMPOSE_CHECKSUM, deploy web REVISION DIGEST skip, or rollback api|web." >&2
    exit 2
fi

if [[ "$component" == api ]]; then
    [[ "$compose_checksum" =~ ^sha256:[0-9a-f]{64}$ ]] || { echo "Missing or invalid Compose checksum." >&2; exit 2; }
    exec sudo -n "$controller" deploy "$revision" "$digest" "$compose_checksum"
fi
[[ -z "$compose_checksum" ]] || { echo "Web deployment does not accept Compose." >&2; exit 2; }
exec sudo -n "$controller" deploy "$revision" "$digest"
