---
name: avalonia-screenshot-evidence
description: "Produce rendered screenshot evidence for any MakaMek Avalonia UI change and publish it to the PR. Use this skill whenever a task touches what the player sees — Avalonia views, AXAML, custom controls, styles, themes, converters, dialogs, navigation, view-model-driven UI state, map previews, or any UI bug report — even if the user did not ask for screenshots. Do not finish an Avalonia UI task without an AppTests screenshot test saved under artifacts/app-tests/ and a screenshot comment/evidence on the PR."
metadata:
  author: MakaMek project conventions
  version: "1.0"
  project: MakaMek.Avalonia.AppTests
---

# Avalonia Screenshot Evidence

Every Avalonia UI task should leave behind a screenshot that a reviewer can look at on the PR.
Rendered pixels catch defects that mocked view-model tests and headless no-op drawing miss —
visible color changes, missing previews, wrong layout, blank frames, and interactions that never
reach the real control tree.

The real renderer harness lives in `tests/MakaMek.Avalonia.AppTests`. It boots the real `App`
service graph with Skia drawing enabled (`UseHeadlessDrawing = false`), local unit/terrain
fixtures (`LocalGameFixture`), and per-test `TestDispatcherService`. Use it instead of hand-rolling
an empty headless window or a mocked renderer.

## Workflow

### 1. Write a focused AppTests screenshot test

Add a test under `tests/MakaMek.Avalonia.AppTests/` that exercises the user-visible path with the
assembled app:

- Wrap the body in `HarnessSession.Run(async () => { ... })`; returning a value keeps failures
  from being swallowed by the async-void overload.
- Resolve services from `((App)Application.Current!).ServiceProvider!`. When creating a view model
  inside a test, pass `new TestDispatcherService()` through `ActivatorUtilities.CreateInstance` so
  dispatcher-bound subscriptions stay on the current headless dispatcher.
- Use the real view/control (`MapConfigFragment`, `BattleMapView`, etc.), show it in a `Window`
  sized so the affected UI is visible, and drive the actual controls where the interaction matters
  (`CheckBox.IsChecked`, `ComboBox.SelectedItem`, `TabControl.SelectedIndex`, pointer events).
- Prefer bounded polling over fixed sleeps. Pump the dispatcher while waiting:

```csharp
private static async Task WaitUntilAsync(Window window, Func<bool> condition, string message)
{
    for (var attempt = 0; attempt < 300; attempt++)
    {
        Dispatcher.UIThread.RunJobs();
        if (condition()) return;
        await Task.Delay(20);
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
    condition().ShouldBeTrue(message);
}
```

- Capture the full window with `using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();`
  and capture a control/bitmap directly when the evidence is easier to read at native resolution.
- Save PNGs with the non-obsolete API:

```csharp
using var stream = File.Create(path);
bitmap.Save(stream, PngBitmapEncoderOptions.Default);
```

- Write screenshots to `artifacts/app-tests/<feature>/NN-state-name.png` (the `artifacts/` folder
  is gitignored). Use numbered, self-describing names for before/after, tab states, interaction
  steps, and regenerated states.
- Assert the user-visible result in the test too: non-blank/distinct pixels, expected colors or
  layout, changed preview after an interaction, preserved state after regeneration. Saving a file
  alone is not an assertion; a reviewer must be able to trust the images came from a green test.

Good references to copy from:
- `tests/MakaMek.Avalonia.AppTests/MapConfigPreviewOverrideTests.cs` — real controls, rendered
  bitmap pixel checks, saved full-window and preview screenshots.
- `tests/MakaMek.Avalonia.AppTests/BannerRenderingTests.cs` — real `BattleMapView` + generated VM.
- `tests/MakaMek.Avalonia.AppTests/ColorPickerDialogTests.cs` — real theme/localization rendering.
- `LocalGameFixture.cs` for the repository's local unit and terrain packs.

### 2. Run and inspect

Clear stale screenshots from earlier runs, then run the new test directly and the full AppTests
project when practical:

```bash
rm -rf "artifacts/app-tests/<feature>"
dotnet test tests/MakaMek.Avalonia.AppTests/MakaMek.Avalonia.AppTests.csproj \
  --filter "FullyQualifiedName~<TestClass>"
```

Confirm the PNG files exist under `artifacts/app-tests/<feature>/`, are non-empty, and show the
intended UI states. If the frame is blank, check that `AppHarness` still uses `UseSkia()` and
`UseHeadlessDrawing = false`.

Every AppTests use adds a row to `tests/MakaMek.Avalonia.AppTests/EVIDENCE.md`, including
new-feature tests and tests that find no defect. Record what the existing tests said, what the test
checked, and what it proved, following that file's format and rules.

### 3. Put the screenshots on the PR

Do not commit `artifacts/`. Publish the generated PNGs to the PR with `gh pr comment --attach`
(requires gh 2.99+) so GitHub hosts the images and keeps them inline:

```bash
feature="<feature>"
feature_dir="artifacts/app-tests/$feature"
marker="<!-- avalonia-screenshot-evidence:$feature -->"
pr=$(gh pr view --json number --jq .number)

# 1. Build the evidence body referencing the local PNGs; --attach rewrites these paths to URLs.
{
  echo "$marker"
  echo 'Test command: `dotnet test tests/MakaMek.Avalonia.AppTests/MakaMek.Avalonia.AppTests.csproj --filter ...`'
  for png in "$feature_dir"/*.png; do
    echo
    echo "### $(basename "$png")"
    echo "Caption explaining the state being proven."
    echo "![$(basename "$png")]($png)"
  done
} > pr-ui-evidence.md

# 2. Attach every PNG.
attach_args=()
for png in "$feature_dir"/*.png; do
  attach_args+=(--attach "$png")
done

# 3. Post the replacement evidence, then remove this feature's previous comment.
repo=$(gh repo view --json nameWithOwner --jq .nameWithOwner)
comment_id=$(gh api "repos/$repo/issues/$pr/comments" --paginate \
  --jq ".[] | select(.body | contains(\"$marker\")) | .id" | head -n 1)
if gh pr comment "$pr" --body-file pr-ui-evidence.md "${attach_args[@]}"; then
  if [ -n "$comment_id" ]; then
    gh api --method DELETE "repos/$repo/issues/comments/$comment_id"
  fi
fi
```

Each run posts its replacement comment and deletes the previous comment for the same feature only
after the post succeeds, so each feature keeps a single screenshot comment on the PR without
relying on `--edit-last`, and a failed post keeps the earlier evidence. Include the test command
and a one-line caption per image explaining the state being proven.

## Checklist before handing back

- [ ] New/updated AppTests test drives the real Avalonia app and relevant controls.
- [ ] Test asserts the rendered/visible outcome, not just that code ran.
- [ ] Screenshots are saved under `artifacts/app-tests/<feature>/` with descriptive names.
- [ ] AppTests test passes (at least the focused test; full project if feasible).
- [ ] Screenshots are posted/updated inline on the PR via `gh`.
