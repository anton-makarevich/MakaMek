"""Regression tests for the opencode publish/report workflow scripts.

The shell blocks are read straight out of .github/workflows/opencode.yml with
yq and executed against local stubs for git, gh and sleep. No credentials and
no network access are involved.
"""

from __future__ import annotations

import os
import pathlib
import shutil
import subprocess
import tempfile
import unittest

REPO_ROOT = pathlib.Path(__file__).resolve().parents[2]
WORKFLOW = REPO_ROOT / ".github" / "workflows" / "opencode.yml"

SHA = "b" * 40
PR_URL = "https://github.com/owner/repo/pull/42"
PAT = "PAT_TOKEN"
RUN = "RUN_TOKEN"

GIT_STUB = r'''#!/usr/bin/env bash
printf 'git GH_TOKEN=%s %s\n' "${GH_TOKEN:-}" "$*" >> "$STUB_LOG"
if [ "$1" = "rev-parse" ]; then
  printf '%s\n' "${STUB_SHA}"
fi
exit 0
'''

SLEEP_STUB = r'''#!/usr/bin/env bash
printf 'sleep %s\n' "$*" >> "$STUB_LOG"
'''

GH_STUB = r'''#!/usr/bin/env bash
printf 'gh GH_TOKEN=%s %s\n' "${GH_TOKEN:-}" "$*" >> "$STUB_LOG"
case "$1 $2" in
  "api user")
    cat "$STUB_USER_JSON"
    ;;
  "pr create")
    count_file="$STUB_DIR/create_count"
    n=1
    if [ -f "$count_file" ]; then n=$(( $(cat "$count_file") + 1 )); fi
    printf '%s\n' "$n" > "$count_file"
    line="$(sed -n "${n}p" "$STUB_DIR/create_outcomes")"
    action="${line%% *}"
    detail="${line#* }"
    if [ "$action" = "ok" ]; then
      printf '%s\n' "$detail"
      exit 0
    fi
    printf '%b\n' "$detail" >&2
    exit 1
    ;;
  "pr list")
    line="$(cat "$STUB_DIR/lookup")"
    action="${line%% *}"
    detail="${line#* }"
    case "$action" in
      ok) [ -n "$detail" ] && printf '%s\n' "$detail"; exit 0 ;;
      empty) exit 0 ;;
      fail) printf '%b\n' "$detail" >&2; exit 1 ;;
    esac
    ;;
  "api "*)
    for arg in "$@"; do
      case "$arg" in
        @*) cp "${arg#@}" "$STUB_DIR/comment.md" ;;
        body=@*) cp "${arg#body=@}" "$STUB_DIR/comment.md" ;;
      esac
    done
    ;;
esac
exit 0
'''


def yq(expression: str) -> str:
    result = subprocess.run(
        ["yq", expression, str(WORKFLOW)],
        check=True,
        capture_output=True,
        text=True,
    )
    return result.stdout.strip()


class PublishScriptTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        if shutil.which("yq") is None:
            raise unittest.SkipTest("yq is required to extract the workflow scripts")
        cls.publish_script = yq('.jobs.publish.steps[] | select(.id == "publish") | .run')
        cls.report_script = yq('.jobs.publish.steps[] | select(.name == "Report the result") | .run')

    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory(prefix="opencode-publish-")
        self.addCleanup(temp.cleanup)
        self.root = pathlib.Path(temp.name)
        self.runner = self.root / "runner"
        self.result = self.runner / "opencode-result"
        self.result.mkdir(parents=True)
        self.stubs = self.root / "stubs"
        self.stubs.mkdir()
        self.bin = self.root / "bin"
        self.bin.mkdir()
        self.log = self.root / "stub.log"
        self.output = self.root / "github_output"

        for name, body in (("git", GIT_STUB), ("gh", GH_STUB), ("sleep", SLEEP_STUB)):
            path = self.bin / name
            path.write_text(body, encoding="utf-8")
            path.chmod(0o755)

        user_json = self.root / "user.json"
        user_json.write_text(
            '{"login":"tester-name","name":"Test User","email":"",'
            '"id":42,"created_at":"2020-01-01T00:00:00Z"}',
            encoding="utf-8",
        )
        self.user_json = user_json
        (self.result / "changes.patch").write_text("diff --git a/a b/a\n", encoding="utf-8")
        (self.result / "subject.txt").write_text("fix: test change\n", encoding="utf-8")
        (self.result / "summary.md").write_text("Test summary.\n", encoding="utf-8")
        self.configure(["ok " + PR_URL])

    def configure(self, outcomes: list[str], lookup: str = "empty") -> None:
        (self.stubs / "create_outcomes").write_text("\n".join(outcomes) + "\n", encoding="utf-8")
        (self.stubs / "lookup").write_text(lookup + "\n", encoding="utf-8")
        (self.stubs / "create_count").write_text("0\n", encoding="utf-8")

    def run_script(self, script: str, extra_env: dict[str, str] | None = None):
        env = dict(os.environ)
        env.update(
            {
                "PATH": f"{self.bin}{os.pathsep}{env.get('PATH', '')}",
                "HOME": str(self.root),
                "RUNNER_TEMP": str(self.runner),
                "GITHUB_OUTPUT": str(self.output),
                "GITHUB_REPOSITORY": "owner/repo",
                "GH_TOKEN": RUN,
                "PUSH_TOKEN": PAT,
                "HEAD_REF": "opencode/issue-2021",
                "HEAD_BEFORE": "a" * 40,
                "BASE_REF": "main",
                "IS_PR": "false",
                "NUMBER": "2021",
                "COMMENT_AUTHOR": "tester",
                "COMMENT_URL": "https://github.com/owner/repo/issues/2021#issuecomment-1",
                "AGENT_MODEL": "opencode/big-pickle",
                "RUN_URL": "https://github.com/owner/repo/actions/runs/1",
                "STUB_LOG": str(self.log),
                "STUB_DIR": str(self.stubs),
                "STUB_SHA": SHA,
                "STUB_USER_JSON": str(self.user_json),
            }
        )
        env.update(extra_env or {})
        script_path = self.root / "script.sh"
        script_path.write_text(script, encoding="utf-8")
        return subprocess.run(
            ["bash", str(script_path)],
            env=env,
            capture_output=True,
            text=True,
            cwd=self.root,
        )

    def report_env(self, **overrides: str) -> dict[str, str]:
        env = {
            "PUBLISH_OUTCOME": "success",
            "PUSHED_SHA": SHA,
            "PR_URL": "",
            "PR_MISSING": "",
            "PAT_MISSING": "",
            "PR_LOOKUP_FAILED": "",
            "PR_ERROR_FILE": str(self.runner / "opencode-pr-create.err"),
            "WORKFLOW_BLOCKED": "",
            "SUMMARY_FILE": str(self.result / "summary.md"),
        }
        env.update(overrides)
        return env

    def outputs(self) -> dict[str, str]:
        if not self.output.is_file():
            return {}
        return dict(
            line.split("=", 1)
            for line in self.output.read_text(encoding="utf-8").splitlines()
            if "=" in line
        )

    def stub_log(self) -> str:
        return self.log.read_text(encoding="utf-8") if self.log.is_file() else ""

    def comment(self) -> str:
        path = self.stubs / "comment.md"
        return path.read_text(encoding="utf-8") if path.is_file() else ""

    def assert_never_creates_with_run_token(self) -> None:
        for line in self.stub_log().splitlines():
            if "gh pr create" in line and f"GH_TOKEN={RUN}" in line:
                self.fail(f"pr create used the run token: {line}")

    # --- publish behaviour -------------------------------------------------

    def test_first_attempt_success(self) -> None:
        result = self.run_script(self.publish_script)
        self.assertEqual(result.returncode, 0, result.stderr)
        outputs = self.outputs()
        self.assertEqual(outputs["sha"], SHA)
        self.assertEqual(outputs["pr_url"], PR_URL)
        self.assertNotIn("pr_missing", outputs)
        self.assertEqual(self.stub_log().count("gh GH_TOKEN=PAT_TOKEN pr create"), 1)
        self.assertNotIn("gh GH_TOKEN=RUN_TOKEN pr list", self.stub_log())
        self.assert_never_creates_with_run_token()

    def test_transient_failure_then_success(self) -> None:
        self.configure(["fail transient GH error", "ok " + PR_URL])
        result = self.run_script(self.publish_script)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(self.outputs()["pr_url"], PR_URL)
        self.assertIn("PR creation attempt 1/3 failed", result.stdout)
        self.assertIn("transient GH error", result.stderr)
        self.assertIn("sleep 2", self.stub_log())
        self.assertIn("gh GH_TOKEN=RUN_TOKEN pr list", self.stub_log())
        self.assert_never_creates_with_run_token()

    def test_existing_pr_recovery_stops_retrying(self) -> None:
        self.configure(["fail first error", "fail second", "fail third"], "ok " + PR_URL)
        result = self.run_script(self.publish_script)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(self.outputs()["pr_url"], PR_URL)
        self.assertNotIn("pr_missing", self.outputs())
        self.assertEqual(self.stub_log().count("gh GH_TOKEN=PAT_TOKEN pr create"), 1)
        self.assert_never_creates_with_run_token()

    def test_repeated_failures_keep_sha_and_first_error(self) -> None:
        self.configure(["fail error-one", "fail error-two", "fail error-three"])
        result = self.run_script(self.publish_script)
        self.assertEqual(result.returncode, 1)
        outputs = self.outputs()
        self.assertEqual(outputs["sha"], SHA)
        self.assertEqual(outputs["pr_missing"], "true")
        self.assertNotIn("pr_url", outputs)
        for text in ("error-one", "error-two", "error-three"):
            self.assertIn(text, result.stderr)
        self.assertIn("sleep 2", self.stub_log())
        self.assertIn("sleep 4", self.stub_log())
        self.assertEqual(self.stub_log().count("gh GH_TOKEN=PAT_TOKEN pr create"), 3)
        first_error = (self.runner / "opencode-pr-create.err").read_text(encoding="utf-8")
        self.assertIn("error-one", first_error)
        self.assertNotIn("error-two", first_error)
        self.assert_never_creates_with_run_token()

    def test_failed_lookup_is_reported(self) -> None:
        self.configure(["fail create failed"], "fail lookup failed")
        result = self.run_script(self.publish_script)
        self.assertEqual(result.returncode, 1)
        self.assertEqual(self.outputs()["pr_lookup_failed"], "true")
        self.assertIn("lookup failed", result.stderr)
        self.assert_never_creates_with_run_token()

    def test_missing_pat_does_not_create_a_pr(self) -> None:
        self.configure(["ok " + PR_URL])
        result = self.run_script(self.publish_script, {"PUSH_TOKEN": ""})
        self.assertEqual(result.returncode, 1)
        outputs = self.outputs()
        self.assertEqual(outputs["sha"], SHA)
        self.assertEqual(outputs["pat_missing"], "true")
        self.assertEqual(outputs["pr_missing"], "true")
        self.assertNotIn("gh GH_TOKEN=RUN_TOKEN pr create", self.stub_log())
        self.assertNotIn("gh GH_TOKEN=PAT_TOKEN pr create", self.stub_log())

    def test_missing_pat_can_reuse_an_existing_pr(self) -> None:
        self.configure(["ok " + PR_URL], "ok " + PR_URL)
        result = self.run_script(self.publish_script, {"PUSH_TOKEN": ""})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(self.outputs()["pr_url"], PR_URL)
        self.assertNotIn("pr_missing", self.outputs())
        self.assertNotIn("gh GH_TOKEN=RUN_TOKEN pr create", self.stub_log())

    def test_existing_pr_update_creates_nothing(self) -> None:
        result = self.run_script(self.publish_script, {"IS_PR": "true"})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn("pr_url", self.outputs())
        self.assertNotIn("pr create", self.stub_log())
        self.assertNotIn("pr list", self.stub_log())

    # --- report behaviour --------------------------------------------------

    def test_failure_comment_keeps_branch_guidance_and_first_error(self) -> None:
        self.configure(["fail error-one", "fail error-two", "fail error-three"])
        publish = self.run_script(self.publish_script)
        self.assertEqual(publish.returncode, 1)
        report = self.run_script(
            self.report_script,
            self.report_env(
                PUBLISH_OUTCOME="failure",
                PR_MISSING="true",
                PR_URL="",
            ),
        )
        self.assertEqual(report.returncode, 1)
        comment = self.comment()
        self.assertIn("branch and its commits were kept", comment)
        self.assertIn(SHA, comment)
        self.assertIn("Pull requests", comment)
        self.assertIn("error-one", comment)
        self.assertNotIn("error-two", comment)
        self.assertNotIn("__PR_ERROR__", comment)
        self.assertNotIn("Opened ", comment)

    def test_failure_comment_redacts_and_bounds_first_error(self) -> None:
        secret = "ghp_" + "A" * 40
        long_error = "x" * 3000
        self.configure([f"fail token {secret} {PAT} {long_error}", "fail second"])
        publish = self.run_script(self.publish_script)
        self.assertEqual(publish.returncode, 1)
        report = self.run_script(
            self.report_script,
            self.report_env(PUBLISH_OUTCOME="failure", PR_MISSING="true", PR_URL=""),
        )
        self.assertEqual(report.returncode, 1)
        comment = self.comment()
        self.assertIn("[redacted]", comment)
        self.assertNotIn(secret, comment)
        self.assertNotIn(PAT, comment)
        self.assertIn("error output truncated", comment)
        self.assertLess(len(comment), 4000)

    def test_missing_pat_comment_asks_for_a_pat(self) -> None:
        publish = self.run_script(self.publish_script, {"PUSH_TOKEN": ""})
        self.assertEqual(publish.returncode, 1)
        report = self.run_script(
            self.report_script,
            self.report_env(
                PUBLISH_OUTCOME="failure",
                PR_MISSING="true",
                PAT_MISSING="true",
                PR_URL="",
            ),
        )
        self.assertEqual(report.returncode, 1)
        comment = self.comment()
        self.assertIn("No PAT is configured", comment)
        self.assertIn("OPENCODE_BOT_TOKEN", comment)
        self.assertNotIn("First PR creation error", comment)

    def test_success_comment_has_no_failure_guidance(self) -> None:
        result = self.run_script(
            self.report_script,
            self.report_env(PR_URL=PR_URL),
        )
        self.assertEqual(result.returncode, 0)
        comment = self.comment()
        self.assertIn(f"Opened {PR_URL}", comment)
        self.assertIn("Test summary.", comment)
        self.assertNotIn("Run failed", comment)
        self.assertNotIn("First PR creation error", comment)

    # --- structural guards -------------------------------------------------

    def test_creation_never_uses_run_token_and_cleanup_guard_is_intact(self) -> None:
        creations = [
            line.strip()
            for line in self.publish_script.splitlines()
            if "gh pr create" in line
        ]
        self.assertTrue(creations)
        for line in creations:
            self.assertIn('GH_TOKEN="${PUSH_TOKEN}"', line)
        cleanup_step = yq('.jobs.cleanup.steps[] | select(.id == "cleanup")')
        self.assertIn("needs.publish.outputs.sha == ''", cleanup_step)
        self.assertIn("--force-with-lease", cleanup_step)
        report_env = yq('.jobs.publish.steps[] | select(.name == "Report the result") | .env')
        for key in ("PR_ERROR_FILE", "PR_LOOKUP_FAILED", "PAT_MISSING", "PUSH_TOKEN"):
            self.assertIn(f"{key}:", report_env)


if __name__ == "__main__":
    unittest.main()
