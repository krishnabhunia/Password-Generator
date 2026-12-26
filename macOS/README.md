# macOS

The app itself is shared desktop code in `common/src/PasswordGenerator.App`. This folder holds what only the Mac app needs.

| File | What it is |
|---|---|
| `build.sh` | Builds `Password Generator.app` for Apple silicon and Intel Macs, signs it for local use and packs it into `PasswordGenerator_<version>.dmg` |
| `Info.plist` | What macOS needs to know about the app (name, identifier, icon, smallest macOS version) |
| `PasswordGenerator.icns` | The app icon |
| `make_icon.py` | Draws the icon again (needs Python with Pillow). Run it only when the icon changes |
| `screen.swift` | Used by the pipeline only: gives the build machine a screen big enough for the self-test |

Build it on a Mac with the .NET 10 SDK:

```
macOS/build.sh 0.0.0 out
```

## Installing

Open the `.dmg` and drag Password Generator into Applications. It needs macOS 14 or later.

The app is not signed with an Apple developer certificate, so macOS asks before the first run:

1. Open Password Generator. macOS says it could not verify the app. Press Done.
2. Open System Settings → Privacy & Security, scroll down and press "Open Anyway".

## What is different from Windows

| Feature | Windows | Mac |
|---|---|---|
| Stored current password | Encrypted with Windows data protection (DPAPI) | Encrypted with a random key that is kept in the login keychain |
| Typing into another window | Works at once | macOS asks first: allow Password Generator under Privacy & Security → Accessibility. The Change a password window has a button for it |
| Copied new password | Kept out of Win + V history and cloud clipboard | Marked as a password (clipboard managers leave it out) and not sent to other Apple devices |
| Shortcuts | Ctrl+K, Ctrl+Shift+C | Command+K, Shift+Command+C |
| Packages | Portable file and set-up program | One app in a disk image |
| Updating | The file replaces itself, or the set-up program runs | The app is replaced by the one in the downloaded disk image |

## How the parts work

| Part | Code | How |
|---|---|---|
| Keychain | `Services/KeychainProtector.cs` | The key is written and read with Apple's `security` tool, so macOS does not ask for the login password again after every update. Only the random key goes through the tool, never a password |
| Typing | `Services/MacTyper.cs` | Keyboard events through Core Graphics. Before every character it checks that the chosen window is still in front, and Esc stops it |
| Clipboard | `Services/MacPasswordClipboard.cs` | The pasteboard is written with the "concealed" mark and for this Mac only |
| Updating | `Services/MacInstaller.cs` | Opens the checked disk image, copies the app next to the current one and swaps the two by renaming |

If macOS does not let the app replace itself (Privacy & Security → App Management), the app opens the checked disk image instead, so the new version can be dragged into Applications by hand.
