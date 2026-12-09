# Building from source

Needs the .NET 8 SDK.

```
dotnet build
dotnet test
dotnet run --project src/PzMapWizard.Cli -- detect
dotnet run --project src/PzMapWizard.App
```

Screenshots of the window in a few states, for design reviews (no screen needed):

```
dotnet run --project tools/Screenshots -- screenshots
```

This also writes the `guide-*.png` pictures used in the README, with the
throwaway folders shown as ordinary Windows folders. To refresh the README's
pictures after changing the window, copy those files into `docs/images/`.

Single-file Windows builds:

```
dotnet publish src/PzMapWizard.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

## Releasing

Every merge into `main` updates the **development build** (the `latest`
pre-release). Numbered releases are what the README points people to, and what
the wizard's "new version available" check looks at.

To publish one:

1. Bump `<Version>` in `Directory.Build.props` (for example to `1.1.0`) and merge that.
2. Tag the merge commit `v1.1.0` and push the tag
   (`git tag v1.1.0 origin/main && git push origin v1.1.0`).

The *Windows build* workflow then builds both exes with that version, creates the
`v1.1.0` release with notes listing the merged pull requests, and attaches the
exes. It stops if the tag and `Directory.Build.props` disagree, so a release can't
report the wrong version. Edit the release notes on GitHub afterwards if you want
to say more.
