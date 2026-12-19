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

Run the new test directly, then the full AppTests project when practical:

```bash
dotnet test tests/MakaMek.Avalonia.AppTests/MakaMek.Avalonia.AppTests.csproj \
  --filter "FullyQualifiedName~<TestClass>"
```

Confirm the PNG files exist under `artifacts/app-tests/<feature>/`, are non-empty, and show the
intended UI states. If the frame is blank, check that `AppHarness` still uses `UseSkia()` and
`UseHeadlessDrawing = false`.

When the test verifies a reported UI defect, add a row to
`tests/MakaMek.Avalonia.AppTests/EVIDENCE.md` quoting the reported symptom and what the test
proved.

### 3. Put the screenshots on the PR

Do not commit `artifacts/`. Publish the generated PNGs to the PR with `gh` so they are visible
inline:

```bash
# 1. Upload the screenshots to a (secret) gist and capture its id
gist_url=$(gh gist create -d "UI screenshot evidence: <feature>" artifacts/app-tests/<feature>/*.png)
gist_id=${gist_url##*/}

# 2. Collect raw URLs for markdown image embeds
gh api "gists/${gist_id}" --jq '.files | to_entries[] | "### \(.key)\n\n![\(.key)](\(.value.raw_url))"' > pr-ui-evidence.md

# 3. Post the evidence on the PR (or edit the last evidence comment on re-runs)
pr=$(gh pr view --json number --jq .number)
gh pr comment "$pr" --body-file pr-ui-evidence.md
```

For re-runs, prefer updating your previous evidence comment (`gh pr comment "$pr" --edit-last
--create-if-none --body-file pr-ui-evidence.md`) so the PR does not accumulate duplicate
screenshot comments. Include the test command and a one-line caption per image explaining the
state being proven.

## Checklist before handing back

- [ ] New/updated AppTests test drives the real Avalonia app and relevant controls.
- [ ] Test asserts the rendered/visible outcome, not just that code ran.
- [ ] Screenshots are saved under `artifacts/app-tests/<feature>/` with descriptive names.
- [ ] AppTests test passes (at least the focused test; full project if feasible).
- [ ] Screenshots are posted/updated inline on the PR via `gh`.
