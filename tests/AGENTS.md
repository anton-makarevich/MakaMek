# tests/AGENTS.md

Guidance for writing and updating tests in MakaMek.

## Testing conventions

- Use xUnit with Shouldly assertions and NSubstitute for mocks, following the
  patterns of the surrounding tests.
- Tests live in the matching test project under `tests/` (for example,
  `src/MakaMek.Core` maps to `tests/MakaMek.Core.Tests`).
- UI (Avalonia) is intentionally excluded from coverage. Presentation logic
  lives in `src/MakaMek.Presentation` (ViewModels/UIStates) specifically so it
  can be unit-tested without the UI; prefer adding tests for that logic there
  rather than adding Avalonia UI tests.
- New test classes use the existing `<ClassName>Tests.cs` naming and live in
  the appropriate test project and namespace.
- Cover meaningful behavior and edge cases; do not add tests that only execute
  lines or assert implementation details.
- Only edit test source files under `tests/**/*.cs`; never modify production
  code, test project files, docs, or existing assertions to make tests pass.
- Run the focused tests for the affected project, for example:
  `dotnet test tests/MakaMek.Core.Tests/MakaMek.Core.Tests.csproj --filter "FullyQualifiedName~<TestClass>"`
