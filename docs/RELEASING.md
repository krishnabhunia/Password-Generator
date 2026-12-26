# Versions and releases

Everything here is automatic. Nobody edits a version number by hand.

## Version numbers

Versions are `x.y.z`.

| Part | Goes up when | Decided by |
|---|---|---|
| `x` major | Something changes in a way that breaks what existed | A commit marked `!` (for example `feat!:`) or containing `BREAKING CHANGE` |
| `y` minor | A feature is added | A `feat:` commit, or a pull request titled `Claude : Feature: …` |
| `z` patch | A bug or error is fixed, or anything else changes | Every other commit |

The first release is `1.0.0`.

## Beta and full versions

| Where | Version | What happens |
|---|---|---|
| Pull request | `x.y.z-betaNNN`, for example `1.1.0-beta003` | Published as a pre-release on the Releases page |
| `main` | `x.y.z` | Published as the full release when the pull request is merged |

- `NNN` starts at `001` for each new `x.y.z` and counts up across all pull requests on that version.
- Each new push to a pull request gets the next number. Re-running the same commit keeps its number.
- The number is reserved by creating the tag on the pull request's commit, so a failed build's number is skipped, never reused.
- The app ranks `x.y.z-betaNNN` below `x.y.z`. At start-up, beta versions are only offered to people who switched on "Also offer beta (test) versions at start-up". The Update or downgrade window lists them for everyone, newer and older, under Beta.

## The pipeline

One workflow, `.github/workflows/build.yml`, does all of this on every pull request and on every push to `main`. It has four jobs:

| Job | Runs on | What it does |
|---|---|---|
| Version | Linux | Tests the release scripts, works out the version, checks `docs/FEATURES.md` (a pull request that adds a feature must update it) |
| Windows | Windows | Unit tests, the portable app, the self-test, the set-up program, install and uninstall |
| macOS | macOS (Apple silicon) | Unit tests, the Mac app and its disk image, the self-test, the self-test of the Intel half, install from the disk image |
| Package and release | Linux | Packs one ZIP, uploads it as the run's only artifact, publishes the beta or the full release |

Windows and macOS run side by side. Each hands its files to the last job as a short-lived artifact (`windows-build`, `macos-build`); the last job removes both when it is done.

The self-test starts the app in every design and fails if anything is cut off. On the Mac it also checks:

| Check | How |
|---|---|
| Encrypted store | A sample is saved with a key from the keychain, read back and removed; the key is removed too |
| Clipboard | A sample is copied to the real clipboard with the password marks, and cleared after its time |
| Typing | A sample order is typed into the self-test's own window. macOS must allow typing on the build machine; if it does not, the run shows a warning that this check did not run |
| Update | The finished disk image is installed over a stand-in app, the way an update does, and the result is started and its signature checked |
| Intel half | The whole self-test runs a second time under Rosetta |

## What a run produces

The Artifacts box of a run holds exactly one file, `PasswordGenerator_<version>.zip`:

```
portable/PasswordGenerator_<version>.exe
windows-x64/PasswordGenerator_<version>.exe
macOS/PasswordGenerator_<version>.dmg
Android/PasswordGenerator_<version>.apk    (when an Android version exists)
```

The release page also carries the programs on their own (`…_portable.exe`, `…_setup.exe`, `….dmg`) and `SHA256SUMS.txt`. The app's updater downloads the one for its system and checks the SHA-256 before installing. Beta releases also carry `…_screenshots.zip`, pictures of every design taken during the self-test, in a `windows` and a `macOS` folder.
