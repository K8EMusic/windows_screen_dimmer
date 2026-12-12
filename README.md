# Screen Dimmer for Windows 10

A small tray app that places a tinted, click-through layer over **all your monitors**. Bright, light-mode apps and websites become easier on your eyes. You can set how dark it is and what color tint it uses, like a warm Night Shift.

## Build (one time, on the Windows PC)

1. Copy this folder to the Windows machine.
2. Double-click **`build.bat`**. It uses the C# compiler that's built into Windows 10, so you don't need to install anything.
3. Double-click the new **`ScreenDimmer.exe`**.

You can move `ScreenDimmer.exe` anywhere you like, for example `C:\Tools\`. It's a single file. If you turn on *Start with Windows*, do that after you move it, because the setting remembers the file's location.

> Windows SmartScreen may warn the first time you run an unsigned exe you built yourself. Click **More info → Run anyway**.

## Use

A moon icon appears in the system tray. Windows 10 often hides new icons behind the **^** arrow. You can drag the icon onto the taskbar to keep it visible.

- **Double-click the moon** to open settings:
  - **Dimming** (0–90%): how dark the screen gets. It stops at 90% so you can never black out the screen completely.
  - **Tint color**: Warm, Amber, Red, or **Custom…** for any color.
  - **Tint amount** (0–100%): 0% gives plain gray dimming, and higher values give a warmer/colored tint.
  - **Start with Windows**
- **Right-click the moon** for quick on/off, preset dim levels, and Exit.
- **Hotkeys** (these work in any app):

  | Keys | Action |
  |---|---|
  | Ctrl + Alt + Page Down | Dimmer |
  | Ctrl + Alt + Page Up | Brighter |
  | Ctrl + Alt + Home | Turn dimming on/off |

Changes apply right away and are saved to `%APPDATA%\ScreenDimmer\settings.ini`.

## Good to know

- The dimming doesn't show up in screenshots or screen sharing (Windows 10 version 2004 and newer), so the people you share with see your screen normally.
- **The mouse pointer isn't dimmed**, because Windows draws it on top of everything. Choose a darker pointer in *Settings → Ease of Access → Mouse pointer* if it's too bright.
- Windows doesn't let any app draw over some screens: the sign-in screen, the UAC "Do you want to allow…" prompt, and Ctrl+Alt+Del. Some exclusive-fullscreen games also show through.
- An overlay can only lower what reaches your eyes from the image. It can't turn down the backlight. For the most comfort, also lower the monitor's own brightness with its buttons, then use this app to fine-tune.
