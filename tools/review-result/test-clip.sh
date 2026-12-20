#!/usr/bin/env bash
# Regression check for the shared review-result clipping logic used by
# pr-review.yml and bt-rules-review.yml. A reviewer's over-long display string
# must be clipped, not turned into a failed review.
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

python3 - "${workdir}/pr.json" "${workdir}/bt.json" <<'PY'
import json
import sys

pr_result = {
    "schema_version": 1,
    "summary": "No findings.",
    "changes": [{"file": "src/Foo.cs", "description": "Updated the code."}],
    "findings": [],
    "residual_risks": ["risk " * 66 + "xx"],  # 332 characters
}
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
}
assert len(pr_result["residual_risks"][0]) == 332
assert len(bt_result["findings"][0]["rule_reference"]) == 252
for path, data in zip(sys.argv[1:], (pr_result, bt_result)):
    with open(path, "w", encoding="utf-8") as file:
        json.dump(data, file)
PY

pr_result="${workdir}/pr.json"
problems="$(jq -r -f "${root}/pr-review-validate.jq" "${pr_result}")"
[[ "${problems}" == "residual_risks[0]" ]] \
  || fail "expected the 332-character residual risk to fail validation before clipping, got '${problems}'"

clipped="$(clip_result "${root}/pr-review-limits.json" "${pr_result}")"
[[ "${clipped}" == "residual_risks[0] (332>300)" ]] \
  || fail "unexpected clip plan: '${clipped}'"
[[ "$(jq -r '.residual_risks[0] | length' "${pr_result}")" == "300" ]] \
  || fail "residual risk was not clipped to 300 characters"
[[ "$(jq -r '.residual_risks[0] | endswith("…")' "${pr_result}")" == "true" ]] \
  || fail "clipped residual risk is missing the truncation marker"

problems="$(jq -r -f "${root}/pr-review-validate.jq" "${pr_result}")"
blocking="$(jq '[.findings[] | select(.priority == "P0" or .priority == "P1")] | length' "${pr_result}")"
advisory="$(jq '[.findings[] | select(.priority != "P0" and .priority != "P1")] | length' "${pr_result}")"
verdict="error"
if [[ -z "${problems}" ]]; then
  if [[ "${blocking}" -gt 0 ]]; then verdict="blocking"
  elif [[ "${advisory}" -gt 0 ]]; then verdict="advisory"
  else verdict="clean"; fi
fi
[[ "${verdict}" == "clean" ]] \
  || fail "expected a clean verdict after clipping, got '${verdict}' (${problems})"

bt_result="${workdir}/bt.json"
problems="$(jq -r -f "${root}/bt-rules-review-validate.jq" "${bt_result}")"
[[ "${problems}" == "findings[0]" ]] \
  || fail "expected the over-long rule reference to fail validation before clipping, got '${problems}'"

clipped="$(clip_result "${root}/bt-rules-review-limits.json" "${bt_result}")"
[[ "${clipped}" == "findings[0].rule_reference (252>200)" ]] \
  || fail "unexpected bt-rules clip plan: '${clipped}'"
[[ "$(jq -r '.findings[0].rule_reference | length' "${bt_result}")" == "200" ]] \
  || fail "rule reference was not clipped to 200 characters"
problems="$(jq -r -f "${root}/bt-rules-review-validate.jq" "${bt_result}")"
[[ -z "${problems}" ]] || fail "bt-rules result still invalid after clipping: ${problems}"

echo "PASS: over-long review result strings are clipped and the reviews stay valid"
