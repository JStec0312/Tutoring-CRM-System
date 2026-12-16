#!/usr/bin/env bash
set -euo pipefail

# This is the forced command for the deployment SSH key. No shell is exposed.
read -r action component revision digest migrations extra <<< "${SSH_ORIGINAL_COMMAND:-}"
case "$component" in
    api) controller=/usr/local/sbin/tutoring-dev-release-api ;;
    web) controller=/usr/local/sbin/tutoring-dev-release-client ;;
    *) echo "Expected component api or web." >&2; exit 2 ;;
esac

if [[ "$action" == rollback && -z "$revision$digest$migrations$extra" ]]; then
    exec sudo -n "$controller" rollback
fi

if [[ "$action" != deploy || ! "$revision" =~ ^[0-9a-f]{40}$ \
   || ! "$digest" =~ ^sha256:[0-9a-f]{64}$ \
   || "$migrations" != skip || -n "$extra" ]]; then
    echo "Only deploy api|web REVISION DIGEST skip or rollback api|web is permitted." >&2
    exit 2
fi

# The old SSH format stays compatible; neither controller can run migrations.
exec sudo -n "$controller" deploy "$revision" "$digest"
