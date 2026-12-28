# LockScreen

[Français](README.md) · **English**

LockScreen temporarily blocks keyboard and mouse input while keeping the display visible. It can also take photos of certain unlock attempts when the corresponding option is enabled.

> **Important:** LockScreen is not a security product and does not lock the operating-system session. Do not rely on it to protect data.

## First-time setup

On first launch, the **Bienvenue dans LockScreen** setup assistant opens automatically. Locking cannot start until setup is complete.

![First-run setup assistant](docs/assets/readme/first-run-assistant-fr.png)

*Real Windows 11 capture. The camera preview is masked in this image for privacy. The application UI is currently in French.*

### 1. Grant permissions

- **macOS:** click **Ouvrir les réglages système** (Open System Settings), allow LockScreen under **Accessibility** and **Input Monitoring**, return to the assistant, then click **Revérifier** (Recheck). Key capture starts only after both permissions and the input hook are confirmed.
- **Windows:** the app checks and starts listening; LockScreen does not require this type of operating-system permission screen.
- **Linux:** locking is currently unavailable; the assistant cannot capture keys.

If macOS still reports denied or unknown permissions, confirm that both permissions are enabled for LockScreen and click **Revérifier** again.

### 2. Check the camera

The assistant shows a preview when a camera is available. A missing camera is a warning, not a setup blocker: you can continue, but photos cannot be taken until a usable camera is available.

### 3. Set an unlock combination

Hold at least **two distinct modifiers**—for example Shift, Ctrl, Alt, or Super—then press a key. Release them and repeat exactly the same combination to confirm it. If the two captures differ, start again. **Escape** cancels the current capture.

Choose a combination you can reproduce while locked and that does not trigger an inconvenient system action.

### 4. Set an unlock code

Press **4 to 32 keys** from the keyboard’s main row, then press **Enter**. Repeat the same code and press Enter again to confirm. Modifiers and keys outside that row are not accepted. **Escape** clears the current entry.

The assistant does not display the code’s keys; it only shows the number of captured keys. Memorize it before continuing.

### 5. Finish

**Terminer la configuration** (Finish setup) becomes available after the combination and code are confirmed. Click it to save. The app then enters its free state and its menu can be used.

## Lock and unlock

- **From the LockScreen menu:** choose **Verrouiller** (Lock). A 3-second countdown runs before locking; **Annuler le compte à rebours** (Cancel countdown) cancels it.
- **With the shortcut:** the initial shortcut is **Shift + Ctrl + Alt + L**. It can be changed in settings.
- After the countdown, LockScreen waits for all held keys to be released before blocking input.
- To unlock, replay the configured combination, or enter the code and press Enter. Typed input is not shown on screen. An incorrect code does not unlock the app.
- The lock has no maximum duration.
- On Windows, lock the session with **Windows + L**; after authenticating and returning to the session, LockScreen releases input automatically. **Ctrl + Alt + Delete** opens the security screen; choose **Lock** for the same effect.
- On macOS, lock the screen from the Apple menu or with **Ctrl + Cmd + Q**; after unlocking and returning to the session, LockScreen releases input automatically. Its own code and combination remain available as direct unlock methods.

The notification-area menu shows the current state and offers **Assistant…**, **Verrouiller** (Lock), **Annuler le compte à rebours** (Cancel countdown), **Réglages…** (Settings), and **Quitter** (Quit). Cancel is enabled only during the countdown.

## All settings

Open **Réglages…** (Settings) from the LockScreen notification-area icon menu. You may need to scroll the window to reach its last options.

| Setting | Initial value |
|---|---|
| Lock shortcut | Shift + Ctrl + Alt + L |
| Camera | Default |
| Attempt photos | Enabled |
| Black background | Disabled |
| Message | Hidden; text “Écran verrouillé” |
| Media | None |
| Launch at startup | Unavailable |
| Code and combination | Set in the assistant |

### Lock shortcut

Shows the current shortcut (default **Shift + Ctrl + Alt + L**). Click **Changer le raccourci…** (Change shortcut), hold at least two modifiers, then press a key. **Escape** cancels the capture. Click **Enregistrer** (Save) to apply the new shortcut.

### Camera

**Par défaut** (Default) uses the system camera. LockScreen probes indices 0 to 3; detected cameras appear in the list with an available/unavailable status. A failed probe is omitted, so the list may not show every connected device. Click **Enregistrer** (Save) to apply the selection. If no camera works, locking remains available but photos do not.

### Attempt photos

**Prendre des photos lors des tentatives de déverrouillage** (Take photos during unlock attempts) is enabled by default. Clear this checkbox to disable photos. When it is enabled and a camera works:

- a key press or mouse click while locked can trigger a capture after **3 seconds without another press/click**; simply moving the mouse does not;
- an incorrect code submitted with Enter, or a non-empty code entry abandoned for 5 seconds or cancelled with Escape, can also count as an attempt;
- at most one photo is saved every 10 seconds; a delayed capture is cancelled if unlocking succeeds in the meantime.

Photos are stored locally in the user’s **LockScreen/Photos** folder. It holds up to 200 JPG files; the oldest files are deleted when the limit is exceeded. LockScreen reports the number of photos taken when the lock ends.

### Lock display

These options are independent and can be combined. An overlay is shown on each display:

- **Afficher un écran noir** (Show a black screen): adds a black background (off by default).
- **Afficher un message** (Show a message): makes the entered text visible (off by default). The initial text is **Écran verrouillé**; it remains editable while hidden.
- **Choisir un média…** (Choose media): selects one local **GIF, PNG, JPG, or JPEG** file. GIFs are animated. Media is layered over the background; an enabled message is layered over the media.
- **Retirer le média** (Remove media): clears the selected file.

LockScreen stores the local media path, not a copy of the file. Keep the file at that location. If it is moved or unreadable, the image is omitted; the black background and message remain available.

![Black background and message only](docs/assets/readme/overlay-black-message-fr.png)

*Real overlay capture. The message “ECRAN VERROUILLE - DEMO” is a French demo string.*

![Local animated GIF, black background, and message](docs/assets/readme/overlay-combine-en.png)

*Real capture of a local animated GIF with a message. The color-bar pattern is a synthetic validation asset and is not shipped with the app.*

No Jurassic Park media is included; choose your own file if you want that atmosphere.

### Launch at startup

This option appears in the window, but is **currently unavailable**.

### Change the code

Click **Changer le code…** (Change code), enter the current code first, then press Enter. Enter the new code (4 to 32 main-row keys) and press Enter, then repeat it to confirm. The code is saved automatically after confirmation. Escape clears the current entry.

### Change the combination

Click **Changer la combinaison…** (Change combination), enter a combination of at least two distinct modifiers followed by a key, then repeat it to confirm. It is saved automatically after confirmation. Escape cancels the current capture.

### Save

The **Enregistrer** (Save) button saves the shortcut, camera, photo option, and display options. Code and combination changes are saved immediately after confirmation.

## Troubleshooting

- **Locking does not start on macOS:** grant Accessibility and Input Monitoring to LockScreen, then click **Revérifier** in the assistant.
- **Permissions are granted but listening does not start:** click **Revérifier**; if the status does not change, quit and restart LockScreen. On Windows, the app does not check a hook-permission screen; the status alone does not guarantee that the hook works in every configuration.
- **The camera is unavailable:** choose an available camera in settings or disable photos. Setup and locking remain usable.
- **Media does not appear:** confirm the file still exists at the selected location and is a readable GIF, PNG, JPG, or JPEG.
- **The code is not accepted:** use 4 to 32 main-row keys without modifiers, then press Enter. Start again if the two confirmation entries differ.
- **The shortcut closes or activates something else:** choose another shortcut with at least two modifiers.

## Limitations and validation

LockScreen is under development. Linux locking is unavailable. **Quitter** (Quit) follows the normal shutdown path and attempts to release input; after an abrupt termination, emergency cleanup is a safety net and cannot be guaranteed in every scenario. This app does not replace operating-system session locking or data protection. See the [validation scenarios](docs/tests/phase-2-app.md) for completed and outstanding checks.
