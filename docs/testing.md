# Testing

Every pull request is tested by GitHub before it is merged. The results are at the bottom of its page; **Details** opens the log.

| Check | What it finds |
|---|---|
| Logic tests (windows, ubuntu) | Wrong grades, wrong students, damaged files: everything in `Speak2Sheet/Assets/Tests` |
| Repository check | Student data, files without `.meta`, merge conflicts, missing translations, very large files |

The logic tests need no Unity, because the code in `Assets/script/Core` does not use the engine. The screens, the speech model and the finished app are **not** covered on GitHub and have to be tried by hand.

## On your own computer
Needs [.NET 10](https://dotnet.microsoft.com/download) and [Node.js](https://nodejs.org).

```powershell
powershell -ExecutionPolicy Bypass -File ci/test.ps1
```

Add `-Unity` to also run the tests inside Unity. Close the project in the editor first.

## Release files
`ci/pack-release.ps1 -Builds <folder>` turns finished builds into the files of a release. All three belong in it: without `Win_Update.zip` the app cannot update itself and only opens the download page.

Try an update by hand before a release: it replaces the files of the app, and the tests on GitHub only cover the steps, not the running program.

## From a bug to a fix
1. Branch off `develop`, for example `fix/lost-decimals`.
2. Write a test that shows the bug, and see it **fail**.
3. Fix the bug, and see the test pass.
4. Open a pull request into `develop`. GitHub only allows merging it when all checks are green. Delete the branch afterwards.
5. For a release, open a pull request from `develop` into `main`. Pushing to these two branches directly is not possible.

The test stays, so the same bug cannot come back unnoticed. That is regression testing.

Most bugs in understanding speech need just one more line in an existing test, such as in `SpokenGradeTests.cs`:

```csharp
[TestCase("επτά κόμμα εικοσιπέντε", "7.25")]
```
