# PR Review Result Schema

Write exactly one JSON object to `.pr-review/result.json`. This reference is the
canonical result contract; the PR review workflow includes it verbatim in the
reviewer prompt.

```json
{
  "schema_version": 1,
  "summary": "Brief summary of the review (max 300 chars)",
  "changes": [
    {
      "file": "path/to/changed-file",
      "description": "What changed (max 300 chars)"
    }
  ],
  "findings": [
    {
      "file": "path/to/changed-file",
      "line": 123,
      "priority": "P1",
      "category": "correctness",
      "problem": "What is wrong (max 500 chars)",
      "impact": "Why it matters (max 500 chars)",
      "recommendation": "What to do (max 500 chars)",
      "evidence": "Optional: code or behavior supporting the finding (max 300 chars)"
    }
  ],
  "residual_risks": [
    "Risk that remains after the change, including the file or area when useful (max 300 chars)"
  ]
}
```

## Shape rules

- `schema_version` must be the number `1`.
- `changes` is an array of **objects** with required string fields `file` and
  `description`, max 40 entries.
- `findings` is an array of **objects** with required string fields `file`,
  `priority`, `category`, `problem`, `impact`, and `recommendation`; optional
  `line` (number, or omit/null) and `evidence` (string, or omit/null). Max 60
  entries.
- `residual_risks` is an array of **plain strings only**, max 10 entries.
  Never use objects for `residual_risks` entries: no
  `{"file": ..., "risk": ...}`, no `file` field, and no nested arrays. If a risk
  relates to a file, include the path inside the string, for example:
  `"src/Foo.cs: the cache can retain stale entries after a failed refresh."`
- `changes` and `findings` are arrays of objects; `residual_risks` is an array
  of strings. This contrast is intentional.
- String limits: `summary`, `file`, `description`, `evidence`, and each
  `residual_risks` string are max 300 characters; `problem`, `impact`, and
  `recommendation` are max 500 characters. The workflow clips over-long strings,
  which loses detail, so aim well under the limits — keep `summary` at 250
  characters or fewer.
- Allowed `priority` values: `P0`, `P1`, `P2`, `P3`, `P4`.
- Allowed `category` values: `correctness`, `concurrency`,
  `resource_management`, `security`, `api`, `performance`, `tests`,
  `observability`, `maintainability`.
- An empty `findings` array with empty `residual_risks` means the change looks
  clean. Do not invent findings to fill the schema.
