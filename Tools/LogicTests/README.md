# Logic tests

Runs the EditMode tests for pure gameplay logic (rules that need only `Vector3`/`Mathf`) under plain .NET,
without Unity, so CI executes them on every push:

```bash
dotnet run --project Tools/LogicTests -- --noresult
```

`UnityMathPolyfill.cs` re-implements the few `UnityEngine` math members these files use, with Unity's formulas.
The same test files still run in Unity's Test Runner.

To add coverage, list the rule file and its test file in `LogicTests.csproj`. A file qualifies only if it
compiles against the polyfill (no MonoBehaviour, Netcode, scenes or assets); extend the polyfill with
Unity-exact math when needed.
