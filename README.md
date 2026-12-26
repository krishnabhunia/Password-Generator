# Password Generator

A small app for Windows and macOS that makes strong random passwords. You choose what goes in, it does the rest.

## What it does

- Switch each element on or off: uppercase `A–Z`, lowercase `a–z`, digits `0–9`, special characters.
- Special characters are separate: each of the 28 symbols has its own chip.
- Password length from 4 to 64, and a minimum count for each element.
- Copy, Regenerate, a strength meter, and letters / digits / symbols in different colours.
- Four designs, chosen in Settings: **Two-pane Light** (default), Two-pane Dark, Fluent Light, Compact.
- **Change a password** window: types your current password and the new one into the website or app you used last, in an order you choose, the way KeePass auto-type does.
- Generated passwords are never saved. The current password you paste for a change is kept on your computer only, encrypted with your Windows sign-in (on a Mac: with a key in your login keychain). Nothing is ever sent anywhere.

The full list is in [docs/FEATURES.md](docs/FEATURES.md).

## Download

Go to [Releases](https://github.com/krishnabhunia/password_generator/releases) and download `PasswordGenerator_<version>.zip`. Inside:

| Folder | File | Use it when |
|---|---|---|
| `portable/` | `PasswordGenerator_<version>.exe` | Windows: you want one file to run, with nothing installed |
| `windows-x64/` | `PasswordGenerator_<version>.exe` | Windows: you want it installed, with a Start menu entry and an uninstaller |
| `macOS/` | `PasswordGenerator_<version>.dmg` | Mac (Apple silicon or Intel, macOS 14 or later): open it and drag Password Generator into Applications |

The files are not signed with a paid certificate, so each system asks before the first run:

| System | What you see | What to do |
|---|---|---|
| Windows | SmartScreen: "Windows protected your PC" | "More info" → "Run anyway" |
| macOS | "Apple could not verify Password Generator…" | Press Done, then System Settings → Privacy & Security → scroll down → "Open Anyway" |

More about the Mac app (typing permission, keychain, updates): [macOS/README.md](macOS/README.md).

## Updates

The app checks this repository's Releases at every start. When a newer version exists, an **Update to vx.y.z** button appears at the top right.

Updating and downgrading share one window, **Update or downgrade**, opened from that button or from Settings:

| Part of the window | Shows |
|---|---|
| One list, newest first | new versions on top, the current version in its place (light yellow), old versions below |
| Two tags on every line | New, Current or Old, then Release or Beta |
| Filters | All, Release, Beta (for the whole list; the current version always stays) |
| What's changed | one button at the bottom left: opens the release notes of the selected line on GitHub |

A downgrade always asks first, saves a copy of the settings and pauses updates until **Resume updates** is pressed. Settings also has automatic background updates and an option to be offered beta versions at start-up.

## Folders

| Folder | What is in it |
|---|---|
| `common/src/PasswordGenerator.Core` | The generator, strength estimate, versions, update feed, settings |
| `common/src/PasswordGenerator.App` | The desktop app (C#, .NET 10, Avalonia) |
| `common/tests` | Unit tests for the core |
| `common/scripts` | Version, packaging and release scripts used by the pipeline |
| `windows/` | The Windows set-up program (Inno Setup) |
| `macOS/` | What only the Mac app needs: its build script, `Info.plist` and icon |
| `android/` | Reserved; not built yet |
| `docs/` | Features, changelog, designs, how releases work |

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test common/tests/PasswordGenerator.Core.Tests
dotnet run --project common/src/PasswordGenerator.App
dotnet publish common/src/PasswordGenerator.App -c Release -r win-x64 -o out/portable
```

On a Mac, this builds the app and its disk image into `out/`:

```
macOS/build.sh 0.0.0 out
```

How versions and releases work: [docs/RELEASING.md](docs/RELEASING.md).
