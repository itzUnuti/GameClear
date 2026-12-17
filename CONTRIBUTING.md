# Contributing

1. Open an issue before a large change.
2. Run `./build.ps1`; all tests must pass.
3. Keep the project free of third-party packages unless there is a strong reason.
4. Never test cleanup on your own running applications; extend `GameClear.TestApp` instead.
5. Changes to the protection rules need a test. Adding protection is easy to accept; removing it needs a clear argument.
6. Add user-visible text to `Strings.cs` in English, French and Spanish.
