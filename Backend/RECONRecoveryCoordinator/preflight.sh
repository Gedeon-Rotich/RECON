#!/bin/sh
set -eu

cd "$(dirname "$0")"
ENV_FILE=".env"

fail() {
  printf '%s\n' "RECON recovery preflight: $1" >&2
  exit 1
}

[ -f "$ENV_FILE" ] || fail "Create .env from .env.example first."
mode=$(stat -c '%a' "$ENV_FILE" 2>/dev/null || stat -f '%Lp' "$ENV_FILE" 2>/dev/null || true)
[ -n "$mode" ] || fail "Could not inspect .env file permissions."
case "$mode" in
  600|400) ;;
  *) fail ".env permissions must be 600 or 400; run chmod 600 .env." ;;
esac

get_value() {
  awk -F= -v key="$1" '
    $1 == key {
      sub(/^[^=]*=/, "")
      gsub(/^["'"'"']|["'"'"']$/, "")
      value = $0
      found = 1
    }
    END {
      if (!found) exit 1
      print value
    }
  ' "$ENV_FILE"
}

required_value() {
  value=$(get_value "$1") || fail "Missing $1 in .env."
  [ -n "$value" ] || fail "$1 is empty."
  case "$value" in
    *replace-with*|*your-edgegap-*|*your-unity-*|*example.com*)
      fail "$1 still contains an example placeholder."
      ;;
  esac
  printf '%s' "$value"
}

check_min_bytes() {
  name="$1"
  minimum="$2"
  value=$(required_value "$name")
  bytes=$(printf '%s' "$value" | wc -c | tr -d ' ')
  [ "$bytes" -ge "$minimum" ] || fail "$name must be at least $minimum bytes."
}

check_min_bytes POSTGRES_PASSWORD 24
check_min_bytes RECON_SERVER_API_TOKEN 32
check_min_bytes RECON_RECOVERY_LOOKUP_API_TOKEN 32
check_min_bytes RECON_MATCHMAKING_API_TOKEN 32
check_min_bytes RECON_MATCHMAKING_RECONCILIATION_TOKEN 32
check_min_bytes RECON_EDGEGAP_JOURNAL_API_TOKEN 32
check_min_bytes RECON_EDGEGAP_RECONCILIATION_TOKEN 32
check_min_bytes RECON_ADMISSION_HMAC_SECRET 32

tokens=""
for name in \
  RECON_SERVER_API_TOKEN \
  RECON_RECOVERY_LOOKUP_API_TOKEN \
  RECON_MATCHMAKING_API_TOKEN \
  RECON_MATCHMAKING_RECONCILIATION_TOKEN \
  RECON_EDGEGAP_JOURNAL_API_TOKEN \
  RECON_EDGEGAP_RECONCILIATION_TOKEN
do
  value=$(required_value "$name")
  case "|$tokens|" in
    *"|$value|"*) fail "Coordinator API tokens must all be different." ;;
  esac
  tokens="${tokens:+$tokens|}$value"
done

url=$(required_value RECON_CHECKPOINT_API_URL)
case "$url" in https://*) ;; *) fail "RECON_CHECKPOINT_API_URL must use HTTPS." ;; esac

required_value EDGEGAP_API_TOKEN >/dev/null
required_value EDGEGAP_APPLICATION >/dev/null
required_value EDGEGAP_VERSION >/dev/null
required_value UNITY_PROJECT_ID >/dev/null
required_value UNITY_SERVICE_ACCOUNT_KEY_ID >/dev/null
required_value UNITY_SERVICE_ACCOUNT_SECRET >/dev/null
required_value EDGEGAP_PORT_NAME >/dev/null

command -v docker >/dev/null 2>&1 || fail "Docker is required for Compose validation."
docker compose config --quiet || fail "Docker Compose configuration is invalid."

printf '%s\n' "RECON recovery preflight passed. Secret values were not printed."
