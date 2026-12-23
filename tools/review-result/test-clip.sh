#!/usr/bin/env bash
# Regression check for the shared review-result clipping logic used by
# bt-rules-review.yml. A reviewer's over-long display string must be clipped,
# not turned into a failed review.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
workdir="$(mktemp -d)"
trap 'rm -rf "${workdir}"' EXIT

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

clip_result() {
  local limits="$1" result="$2" output
  output="$(jq -c --slurpfile limits "${limits}" -f "${root}/clip.jq" "${result}")" \
    || fail "clip filter failed"
  jq -r '.plan | map("\(.label) (\( .length )>\(.max))") | join(", ")' <<<"${output}" \
    || fail "clip plan could not be read"
  jq -r '.result' <<<"${output}" > "${result}.clipped" \
    || fail "clipped result could not be written"
  mv "${result}.clipped" "${result}"
}

python3 - "${workdir}/bt.json" <<'PY'
import json
import sys

bt_result = {
    "schema_version": 1,
    "rules_changes_detected": True,
    "summary": "Reviewed rules changes.",
    "changes": [{
        "file": "docs/rules/movement.md",
        "classification": "tabletop_mechanics",
        "description": "Clarified movement rules.",
    }],
    "findings": [{
        "file": "docs/rules/movement.md",
        "verdict": "compliant",
        "change": "Updated movement text.",
        "expected": "Matches Total Warfare.",
        "rule_reference": "Total Warfare " * 18,  # 252 characters
    }],
    # Extra nested arrays produce integer-only path segments and must not be
    # treated as limit keys or clipped by the clip filter.
    "metadata": [["x" * 350]],
}
assert len(bt_result["findings"][0]["rule_reference"]) == 252
with open(sys.argv[1], "w", encoding="utf-8") as file:
    json.dump(bt_result, file)
PY

bt_result="${workdir}/bt.json"
problems="$(jq -r -f "${root}/bt-rules-review-validate.jq" "${bt_result}")"
[[ "${problems}" == "findings[0]" ]] \
  || fail "expected the over-long rule reference to fail validation before clipping, got '${problems}'"

clipped="$(clip_result "${root}/bt-rules-review-limits.json" "${bt_result}")"
[[ "${clipped}" == "findings[0].rule_reference (252>200)" ]] \
  || fail "unexpected clip plan: '${clipped}'"
[[ "$(jq -r '.findings[0].rule_reference | length' "${bt_result}")" == "200" ]] \
  || fail "rule reference was not clipped to 200 characters"
[[ "$(jq -r '.metadata[0][0] | length' "${bt_result}")" == "350" ]] \
  || fail "numeric-keyed nested path was modified"
problems="$(jq -r -f "${root}/bt-rules-review-validate.jq" "${bt_result}")"
[[ -z "${problems}" ]] || fail "bt-rules result still invalid after clipping: ${problems}"

echo "PASS: over-long review result strings are clipped and the review stays valid"
