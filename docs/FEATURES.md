# What's implemented

## Making a password
- Switch each element on or off: uppercase A–Z, lowercase a–z, digits 0–9 and special characters.
- Special characters are separate: each of the 28 symbols has its own chip, with Select all and Clear.
- Password length from 4 to 64, with a slider and − / + buttons.
- A minimum count for each element (0 to 9). The length grows by itself when the minimums need more room.
- A new password appears as soon as any choice changes. Regenerate makes another one with the same choices.
- Random numbers come from the operating system's cryptographic generator.

## Reading and using it
- Letters, digits and special characters are shown in different colours.
- A strength meter with a label (Weak, Fair, Strong, Very strong) and the figure in bits. It counts the passwords your choices really allow, minimums included.
- Every password that fits your choices is equally likely.
- Copy puts the password on the clipboard.
- Generated passwords are never saved to disk, and no password is ever sent anywhere.

## Changing a password
- A Change a password window opens from the "Change a password…" button ("Change…" in the Fluent Light design), the key icon at the bottom, or Ctrl+K (Command+K on a Mac).
- Paste the password you use now. It is hidden by default, with Show, Paste and Forget it.
- That current password is kept after a restart, stored on this computer only and encrypted: on Windows with your Windows sign-in, on a Mac with a key kept in your login keychain.
- The new password is the one from the generator; New makes another.
- A typing order you build yourself from Current, New, Tab, Enter and Wait 1 s. Add, remove and move the steps; the order is remembered.
- "Type it into that window" switches to the window you used last and types the order into it at once, as KeePass does.
- The window that will receive the typing is named before you press the button.
- Typing stops by itself if another window comes to the front, and Esc stops it too.
- If a different window has come to the front since it was named, nothing is typed and the new window is shown for you to check.
- Two typing delays you set with − and +: the delay between characters (0 to 500 ms) and the delay between tabs, which is the pause after each Tab or Enter (0 to 5000 ms). Both are remembered.
- After typing, the window is ready again and says what was typed. Nothing else changes.
- The current password stays exactly as it is until you change it yourself with Paste, by typing in the box, or with Forget it.
- The new password stays on screen after typing, until you press New or Regenerate.
- Copy, between Show/Hide and New, copies the whole new password, also while it is hidden. The button reads Copied for 2 seconds, and Ctrl+Shift+C does the same (Shift+Command+C on a Mac).
- A copied new password is cleared from the clipboard after 30 seconds, but only if the clipboard still holds it. Off, 10, 30 or 60 seconds is chosen in Settings, and a waiting password is cleared when the app closes.
- On Windows the copied new password is kept out of Win + V clipboard history and cloud clipboard.
- On a Mac the copied new password is marked as a password, so clipboard managers leave it out, and it stays on this Mac: it is not sent to your other Apple devices.
- On a Mac, macOS asks before an app may type into another one. Until Password Generator is allowed under Privacy & Security, Accessibility, the window shows an "Allow typing in System Settings" button and types nothing.

## Designs
- Two-pane Light (the default): choices on the left, password on the right.
- Two-pane Dark: the same layout in dark colours.
- Fluent Light: one column of cards.
- Compact: a small window with element tiles.
- The design is chosen in Settings and changes straight away.

## Window size
- The main window and the Change a password window can be resized by dragging an edge, and maximized.
- When the main window gets wider, the one-column designs stretch across the window, and in the Two-pane designs both sides share the extra room (see the divider below).
- The generated password's text grows with the window (in the Two-pane designs, with its own side), up to one and a half times its size.
- No window can be made smaller than its content needs, so nothing is ever cut off.
- Size, position and the maximized state are remembered after a restart, for each design separately. A window whose remembered place is no longer on any screen opens centred.
- The Info window can be resized and maximized too. Settings and messages keep their size.
- In the Change a password window both sides grow with the window, and the divider between them can be dragged. Neither side gets smaller than it needs. The divider's place is remembered, and a double-click puts it back.
- The main window's Two-pane designs work the same way: both sides grow with the window, and the divider between the choices and the password can be dragged. The password's text follows the width of its own side. Each design remembers its own divider place, and a double-click puts it back.
- A long new password wraps onto more lines instead of being cut off.

## Settings and updates
- Your choices and the design are remembered between runs.
- The app checks GitHub for a newer version at every start.
- An "Update to vx.y.z" button appears at the top right only when an update is found. It opens the Update or downgrade window.
- Settings has "Install updates automatically in the background", "Also offer beta (test) versions at start-up" and Update or downgrade….
- Every download is checked against its SHA-256 before it is installed.

## Updating and downgrading
- Updating and downgrading share one window, "Update or downgrade". It opens from the "Update to vx.y.z" button and from Update or downgrade… in Settings.
- The window shows one list, newest first: the new versions on top, the current version in its place, the old versions below. Nothing folds and there are no headings.
- Every line has two tags: New, Current or Old, and Release or Beta. The newest release also says Latest.
- The current version's line is light yellow. It stays whatever the filter.
- Three filters work on the whole list, each with the number of versions behind it: All, Release and Beta.
- "What's changed" is one button at the bottom left. It opens the release notes of the selected line on GitHub, and the selected version is shown beside it.
- The current version's line can be selected to read its notes; the main button then reads "Current version" and is off.
- A version's line is 36 high, so about nine fit at once; the text keeps its size.
- The latest release is selected when the window opens. An older version is never selected for you.
- One button follows the selected version: "Update to vx.y.z" for a newer one, "Downgrade to vx.y.z" (in a second colour) for an older one.
- A release installs straight away. A beta asks once more first. A downgrade always asks first.
- While it runs, the window shows the steps: download, SHA-256 check, install, restart, with a settings backup first for a downgrade. Cancel stops it until the files are being replaced.
- A copy of the settings file is saved before a downgrade replaces anything. The newest 5 copies are kept in the backups folder next to the settings.
- After a downgrade, updates are paused so the app does not update straight back. The main window shows "Updates paused" next to the version, and the older version says so once when it starts.
- "Resume updates" in Settings ends the pause and puts automatic install back as it was.
- A version without a file for this copy (portable, installed or Mac app) is listed but cannot be chosen.
- Versions older than 1.5.0 do not know the pause. Their lines and the question before downgrading say so: they show the Update button again, but automatic install stays switched off.
- Only one download runs at a time: choosing a version while a background download is running waits for it, and uses its file when it is the same version.

## Info
- The version number is shown at the bottom of the main window.
- The Info button, F1 and Settings open the Info window with four tabs: This build, What's implemented, What's new and Under the hood.
- "Copy build info" copies the build details.

## Windows packages
- A portable version (one file, nothing to install) and an installed version (set-up program, Start menu entry, uninstaller).

## Mac app
- One app for Apple silicon and Intel Macs, downloaded as a disk image (.dmg): open it and drag Password Generator into Applications. It needs macOS 14 or later.
- Everything above works on a Mac as it does on Windows: the four designs, resizing, the Change a password window with typing into another window, the clipboard clearing, and Update or downgrade.
- The Mac app updates and downgrades itself from the disk image of the chosen version, after the same SHA-256 check. The replaced app is removed at the next start.
- If macOS does not let the app replace itself, it opens the checked disk image instead, so the new version can be dragged into Applications by hand.
- The app's own menu has About Password Generator and Settings… (Command+comma).
