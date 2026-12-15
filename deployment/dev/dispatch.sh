#!/usr/bin/env bash
set -euo pipefail
# SSH key is forced to this command. No shell, file transfer or forwarding.
read -r action component revision digest migrations extra <<< "${SSH_ORIGINAL_COMMAND:-}"
if [[ ! "$component" =~ ^(api|web)$ ]]; then
    echo "Expected component api or web." >&2
    exit 2
fi
if [[ "$action" == rollback && -z "${revision:-}" ]]; then
    exec sudo -n /usr/local/sbin/tutoring-dev-release rollback "$component"
fi
if [[ "$action" != deploy || ! "$revision" =~ ^[0-9a-f]{40}$ \
   || ! "$digest" =~ ^sha256:[0-9a-f]{64}$ \
   || ! "$migrations" =~ ^(skip|compatible)$ || -n "${extra:-}" ]]; then
    echo "Only a validated component deploy or rollback is permitted." >&2
    exit 2
fi
if [[ "$component" == web && "$migrations" != skip ]]; then
    echo "Web releases cannot run migrations." >&2
    exit 2
fi
exec sudo -n /usr/local/sbin/tutoring-dev-release deploy "$component" "$revision" "$digest" "$migrations"
