# What's new

## 1.10.0
- Password Generator now runs on a Mac. It is one app for Apple silicon and Intel Macs, downloaded as a disk image (.dmg): open it and drag the app into Applications.
- The Mac app has what the Windows app has: the four designs, resizable windows with dividers, the Change a password window, and Update or downgrade.
- On a Mac the current password is kept encrypted with a key that is stored in your login keychain.
- Typing into another window works on a Mac too. macOS asks first: until Password Generator is allowed under Privacy & Security, Accessibility, the window shows an "Allow typing in System Settings" button and types nothing.
- On a Mac a copied new password is marked as a password, so clipboard managers leave it out, and it is not sent to your other Apple devices.
- On a Mac the shortcuts use the Command key: Command+K opens Change a password, Shift+Command+C copies the new password.
- The Mac app updates and downgrades itself from the release's disk image, with the same SHA-256 check as on Windows.
- Every release ZIP now also holds macOS/PasswordGenerator_<version>.dmg.
- On Windows nothing changes.

## 1.9.0
- Update or downgrade: the versions are now one list, newest first. New versions are on top, the current version is in its place, old versions are below. Nothing folds any more.
- Every line has two tags: New, Current or Old, and Release or Beta.
- The current version's line is light yellow.
- "What's changed" is one button at the bottom left. It opens the release notes of the selected line; the version is shown beside it.
- The current version's line can be selected to read its notes. The main button then reads "Current version" and is off.
- A version this copy cannot install can be selected to read its notes too. The main button then reads "Not available".
- The filters All, Release and Beta work on the whole list; the current version always stays.

## 1.8.0
- Updating and downgrading are now in one window, "Update or downgrade". The separate Update and Downgrade windows are gone.
- The current version is on top with a "Current version" badge. Newer versions come first, older versions below.
- Three filters for both parts: All, Release and Beta. They replace the six filters of the two windows.
- Every version has a "What's changed" link that opens its release notes on GitHub.
- The lines of the list are smaller (36 high, they were 48), so more versions fit. The text keeps its size.
- One button follows the selected version: "Update to vx.y.z" or "Downgrade to vx.y.z".
- Settings has one button, Update or downgrade…, in place of Update… and Downgrade….
- "What's new in this version" at the bottom of the window is replaced by the link on each version.
- A release still installs straight away, a beta still asks once, and a downgrade still asks, backs up the settings and pauses updates.

## 1.7.0
- Main window, Two-pane Light and Two-pane Dark: the divider between the choices and the password can now be dragged. It shows a grip and lights up when you point at it.
- Both sides of the main window now grow when you make it wider or maximize it. The password's text grows with its own side.
- Neither side gets smaller than it needs, so nothing is cut off.
- Each design remembers its own divider place after a restart. Double-click the divider to put it back.
- Fluent Light and Compact have one column and stay as they are.

## 1.6.0
- Change a password: the divider between the passwords and the typing order can now be dragged. It shows a grip and lights up when you point at it.
- Both sides of that window now grow when you make it wider or maximize it, so a long new password has room.
- Neither side gets smaller than it needs, so nothing is cut off.
- The divider's place is remembered after a restart. Double-click it to put it back.
- A new password longer than its box wraps onto more lines instead of ending in "…".

## 1.5.0
- Updating and downgrading are now two separate windows, each with its own steps.
- Update window: only newer versions, with the filters All, New Release and Beta Updates. The "Update to vx.y.z" button and Update… in Settings open it.
- Downgrade window: only older versions, with the filters All Older Version, Old Beta Version and Old Release Version. Downgrade… in Settings opens it.
- A downgrade always asks first, saves a copy of your settings and pauses updates until you press Resume updates.
- A beta chosen in the Update window asks once more before it installs.
- "Check for updates now" in Settings is replaced by Update…, which checks as it opens and has Check again.
- "Also offer beta (test) versions" is now "Also offer beta (test) versions at start-up": it is for the check at every start, and the Update window always lists both kinds.

## 1.4.0
- The main window and the Change a password window can now be resized and maximized.
- A wider window gives the extra room to the right side: the generated password, or the typing order.
- The generated password's text grows with the window, up to one and a half times its size.
- The smallest size is the size the windows had before, so nothing is cut off.
- Size, position and the maximized state are remembered after a restart.
- The Info window can be resized too.

## 1.3.0
- Change a password: new Copy button for the new password, between Show/Hide and New, so you can paste it into Notepad or anywhere else. Ctrl+Shift+C does the same.
- The button reads Copied for 2 seconds, and a line under the password says when it leaves the clipboard.
- A copied new password is cleared from the clipboard after 30 seconds if it is still there. Choose Off, 10, 30 or 60 seconds under Clipboard in Settings.
- On Windows the copied password is kept out of Win + V clipboard history and cloud clipboard.
- The Change a password window is a little wider to make room for the button.

## 1.2.0
- Change a password: the current password now stays until you change it yourself. The app never replaces it.
- The "Did the change work?" question with Yes and No is gone. After typing, the window is simply ready again.
- New: delay between characters and delay between tabs, each with − and +, remembered between runs.
- The new password stays on screen after typing, so you can copy it.

## 1.1.0
- New Change a password window (button under Copy and Regenerate, key icon at the bottom, Ctrl+K).
- It types your current password and the new one into the website or app you used last, in an order you choose, the way KeePass auto-type does.
- Your current password is kept after a restart, encrypted with your Windows sign-in. Forget it removes it.
- After a successful change, one click makes the new password the current one.
- The line at the bottom now reads "Passwords are never sent anywhere", because the current password is stored on this PC.

## 1.0.0
- First version of Password Generator for Windows.
- Choose the elements to use, pick special characters one by one, set the length and a minimum of each element.
- Four designs to choose from in Settings; Two-pane Light is the default.
- Copy, Regenerate, strength meter and coloured characters.
- Update check at every start, with an "Update to vx.y.z" button when a newer version exists.
- Info window with the build details and the list of features.
