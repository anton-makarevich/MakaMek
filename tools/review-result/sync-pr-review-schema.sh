#!/usr/bin/env bash
# Syncs or verifies the vendored PR review result schema against the
# Sanet.Forge revision pinned by .github/workflows/pr-review.yml.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
workflow="${root}/.github/workflows/pr-review.yml"
local_schema="${root}/.opencode/skills/code-review/references/result-schema.md"
remote_path=".opencode/skills/code-review/references/result-schema.md"
repo="anton-makarevich/Sanet.Forge"

check_only=false
for arg in "$@"; do
  case "${arg}" in
    --check) check_only=true ;;
    *)
      echo "Usage: $0 [--check]" >&2
      exit 2
      ;;
  esac
done

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

pins="$(tr -d '\r' < "${workflow}" \
  | sed -n 's/^[[:space:]]*uses:[[:space:]]*anton-makarevich\/Sanet\.Forge\/\.github\/workflows\/pr-review\.yml@\([0-9a-f]\{40\}\)[[:space:]]*$/\1/p')"
pin_count="$(printf '%s\n' "${pins}" | sed '/^$/d' | wc -l | tr -d ' ')"
[ "${pin_count}" -eq 1 ] \
  || fail "expected exactly one Sanet.Forge pr-review pin in ${workflow}, found ${pin_count}"
pin="${pins}"

workdir="$(mktemp -d)"
trap 'rm -rf "${workdir}"' EXIT
remote_schema="${workdir}/result-schema.md"

gh api -H "Accept: application/vnd.github.raw" \
  "repos/${repo}/contents/${remote_path}?ref=${pin}" > "${remote_schema}" \
  || fail "could not fetch ${remote_path} from ${repo}@${pin}"

grep -q '^# PR Review Result Schema' "${remote_schema}" \
  || fail "fetched file from ${repo}@${pin} is not the PR review result schema"

normalized() {
  tr -d '\r' < "$1"
}

if [ ! -f "${local_schema}" ]; then
  if [ "${check_only}" = "true" ]; then
    fail "vendored PR review result schema is missing; run 'mise run sync-pr-review-schema'"
  fi
  mkdir -p "$(dirname "${local_schema}")"
  cp "${remote_schema}" "${local_schema}"
  echo "Synced ${local_schema} from ${repo}@${pin}"
  exit 0
fi

if diff -u <(normalized "${local_schema}") <(normalized "${remote_schema}") > /dev/null; then
  echo "PASS: vendored PR review result schema matches ${repo}@${pin}"
  exit 0
fi

if [ "${check_only}" = "true" ]; then
  diff -u <(normalized "${local_schema}") <(normalized "${remote_schema}") >&2 || true
  fail "vendored PR review result schema differs from ${repo}@${pin}; run 'mise run sync-pr-review-schema'"
fi

cp "${remote_schema}" "${local_schema}"
echo "Synced ${local_schema} from ${repo}@${pin}"
