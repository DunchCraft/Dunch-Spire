# Dunch Spire

A co-op deckbuilding climb for Windows: eleven classes, three acts, online rooms with a code.
Built in Unity 6.7 (URP).

## Play

Open [Nwah Launcher](https://github.com/DunchCraft/Nwah-Launcher/releases/latest), press **Sync**,
pick **Dunch Spire** and press **Install**. The launcher offers each new release as an update.

Without the launcher: download `DunchSpire-Windows.zip` from the
[latest release](https://github.com/DunchCraft/Dunch-Spire/releases/latest), unzip it and run
`DunchSpire.exe`.

To play together, one player presses **Host co-op** and gives the others the room code. Everyone
needs the same version.

## Publish an update

Close the Unity editor, then run this in PowerShell from the project folder:

```powershell
.\Tools\publish.ps1 -Notes "What changed."
```

It runs the tests, builds the game, pushes the project here and creates the release. The version
number goes up by one by itself (`-Version 1.1.0` to choose it). Players get the update the next
time the launcher syncs. `-PackageOnly` builds the zip without publishing anything.

It needs Unity 6000.7.1f1 and the [GitHub CLI](https://cli.github.com), signed in with
`gh auth login`.

Two things the launcher relies on:

- Every release carries `DunchSpire-Windows.zip`. The launcher reads the newest release, so a
  release without that file shows players a sync error.
- The zip stays under 2 GB, GitHub's limit for a release file.

The launcher's pictures and text are in `.launcher/`.

## Project

- [SPIRE_UNITY_PLAN.md](SPIRE_UNITY_PLAN.md): the specification
- [SPIRE_UNITY_STATUS.md](SPIRE_UNITY_STATUS.md): what is built and how it was checked
- `Assets/_Spire/`: the game
- `Tools/`: data extraction, art import and publishing scripts

Saves and settings live outside the game folder, in
`%USERPROFILE%\AppData\LocalLow\DunchCraft\Dunch Spire`, so updates keep them.

Fonts: Cinzel and Alegreya, under the SIL Open Font License (licences ship with the game).
