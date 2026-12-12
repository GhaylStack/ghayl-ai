#!/bin/sh
set -e

# Existing custom containers may still use FSH_* environment names.
check_alias() {
  if [ -n "$2" ] && [ -n "$3" ] && [ "$2" != "$3" ]; then
    printf 'Conflicting settings: GHAYL_%s and FSH_%s\n' "$1" "$1" >&2
    exit 1
  fi
}
check_alias API_URL "${GHAYL_API_URL:-}" "${FSH_API_URL:-}"
check_alias DASHBOARD_URL "${GHAYL_DASHBOARD_URL:-}" "${FSH_DASHBOARD_URL:-}"
check_alias DEFAULT_TENANT "${GHAYL_DEFAULT_TENANT:-}" "${FSH_DEFAULT_TENANT:-}"
check_alias DEFAULT_LANGUAGE "${GHAYL_DEFAULT_LANGUAGE:-}" "${FSH_DEFAULT_LANGUAGE:-}"
check_alias INACTIVITY_IDLE_MS "${GHAYL_INACTIVITY_IDLE_MS:-}" "${FSH_INACTIVITY_IDLE_MS:-}"
check_alias INACTIVITY_WARNING_MS "${GHAYL_INACTIVITY_WARNING_MS:-}" "${FSH_INACTIVITY_WARNING_MS:-}"

: "${GHAYL_API_URL:=${FSH_API_URL:-}}"
: "${GHAYL_DASHBOARD_URL:=${FSH_DASHBOARD_URL:-}}"
: "${GHAYL_DEFAULT_TENANT:=${FSH_DEFAULT_TENANT:-}}"
: "${GHAYL_DEFAULT_LANGUAGE:=${FSH_DEFAULT_LANGUAGE:-}}"
: "${GHAYL_INACTIVITY_IDLE_MS:=${FSH_INACTIVITY_IDLE_MS:-}}"
: "${GHAYL_INACTIVITY_WARNING_MS:=${FSH_INACTIVITY_WARNING_MS:-}}"

# Fail fast on missing required values rather than serve a broken bundle.
: "${GHAYL_API_URL:?GHAYL_API_URL is required (e.g. https://api.example.com)}"
: "${GHAYL_DASHBOARD_URL:?GHAYL_DASHBOARD_URL is required (e.g. https://app.example.com)}"

# Defaults for non-required values. The language default matches the one the bundle falls back to,
# so an unset variable and an absent config.json land on the same UI language.
: "${GHAYL_DEFAULT_TENANT:=root}"
: "${GHAYL_DEFAULT_LANGUAGE:=en-US}"

# The inactivity timings are bare JSON numbers in the template, so each needs a value and it
# must be a positive integer. The defaults mirror DEFAULT_INACTIVITY_* in src/env.ts.
: "${GHAYL_INACTIVITY_IDLE_MS:=600000}"
: "${GHAYL_INACTIVITY_WARNING_MS:=60000}"
require_positive_ms() {
  case "$2" in
    ""|*[!0-9]*|0*) echo "$1 must be a positive integer in milliseconds" >&2; exit 1 ;;
  esac
}
require_positive_ms GHAYL_INACTIVITY_IDLE_MS "$GHAYL_INACTIVITY_IDLE_MS"
require_positive_ms GHAYL_INACTIVITY_WARNING_MS "$GHAYL_INACTIVITY_WARNING_MS"

export GHAYL_API_URL GHAYL_DASHBOARD_URL GHAYL_DEFAULT_TENANT GHAYL_INACTIVITY_IDLE_MS GHAYL_INACTIVITY_WARNING_MS GHAYL_DEFAULT_LANGUAGE

# Keep existing mounted config templates working with their original placeholders.
export FSH_API_URL="$GHAYL_API_URL"
export FSH_DASHBOARD_URL="$GHAYL_DASHBOARD_URL"
export FSH_DEFAULT_TENANT="$GHAYL_DEFAULT_TENANT"
export FSH_INACTIVITY_IDLE_MS="$GHAYL_INACTIVITY_IDLE_MS"
export FSH_INACTIVITY_WARNING_MS="$GHAYL_INACTIVITY_WARNING_MS"
export FSH_DEFAULT_LANGUAGE="$GHAYL_DEFAULT_LANGUAGE"

# Render the runtime config into nginx's web root on every start. The template
# lives outside the web root, so it is never served and survives a restart.
envsubst < /etc/ghayl/config.json.template > /usr/share/nginx/html/config.json

exec nginx -g 'daemon off;'
