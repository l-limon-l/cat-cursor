# Cat Cursor

Your mouse pointer, replaced by a little cat that runs after your mouse. Or a fox. Or a bunny.

![Characters running and talking](docs/demo.gif)

**[Download for Windows](https://github.com/l-limon-l/cat-cursor/releases/latest/download/Cat-Cursor-Windows.zip)** · Windows 10 or 11

## Install on Windows

1. Download the zip, right-click it and choose **Extract All**.
2. Open **Cat Cursor.exe**. From version 1.6.5 the executable requests administrator rights so it can react to clicks in other elevated windows. Windows may show an unsigned-app warning and a User Account Control prompt. Only approve a copy you trust.

There is nothing else to install. The cat's icon sits next to the clock, and Control-Alt-Shift-C turns it on or off. To remove the app, quit it from that icon and delete the extracted folder.

The cat works offline. Quitting restores your normal pointer.

### Updates

The tray menu has **Updates → Automatic updates**, on by default since 1.6.3. The updater runs with the same privileges as the app.

**Moving to 1.6.5 from a non-elevated copy** — the old updater cannot display the administrator prompt. Quit the old copy from the tray, extract the new ZIP to a folder you control and open **Cat Cursor.exe**. Your styles and preferences stay in your Windows profile.

The app checks the latest stable [GitHub release](https://github.com/l-limon-l/cat-cursor/releases/latest) on startup and every 12 hours. It checks the Windows ZIP against the SHA-256 digest from GitHub and verifies the app name and version. It waits for 30 seconds without input, a visible, unlocked pointer and no full-screen app, open settings or tray menu before restarting. If the new process exits during startup, it restores the previous executable. To update on demand, use **Updates → Check for updates** and reopen the menu to install the download.

## What it does

![Every reaction](docs/reactions.png)

Clicks, scrolling, purring and dizzy falls have soft sound effects, and each animal has its own voice. Turn them on or off in the app's icon menu, or set the volume in the **Cursor** tab.

The cat leaves room around the pointer. It reaches for the spot where you pressed the left, right or middle button, even if you move the mouse while it catches up. At the top edge it keeps the same sideways tap, with the click marks by its paw. It keeps following if you hold a button and move away. Its steps follow the distance it travels. It stays inside the edges of the desktop and can cross between adjacent monitors. Scroll either way to see a complete somersault. A continuous scroll plays one soft swish.

In **Cursor**, choose a dot, ring, cross or paw. The marker replaces the normal arrow and the arrow with a spinner. **Dot** stays a simple dot. Windows keeps its own cursors for text, links, resizing and other actions. Apps that provide their own cursors can still show them.

After a few seconds of quiet, the cat can roll onto its back and bat the air, wash its face, knead or wiggle and pounce. Try each move under the preview in **Customize**. These moves also appear in the game corner. After seven seconds, the cat can scoot a short distance on its bottom and look back. Move the mouse to call it back. Disable **Cursor → Wander near an idle pointer** to keep it beside you.

When a menu closes and the app immediately hides or locks the pointer, the cat gets a moment to finish its tap on the menu button. Clicks during play leave the cat in its corner. If Windows skips a mouse notification, the cat can still react when it sees the button go down.

In full-screen menus the cat also checks for short clicks between frames. After trying a menu, open **Full-screen clicks** from the tray to compare left, right and middle presses with actual paw taps. Only counts for the most recent full-screen session are kept in memory. The report disappears when you turn the cat off.

If the cat follows the pointer but ignores clicks, check that the tray shows version 1.6.5 or later. Some games restrict input even when the cat runs as administrator.

In **Cursor → Go to the corner**, choose when the cat moves to the lower right of the display.

- **When an app hides or locks the pointer** is on by default. It works in windowed games and in full screen. It ignores brief cursor changes.
- **After 2 seconds idle in full screen** is off by default. Turn it on to let the cat leave a visible pointer in full-screen apps.

The Windows desktop and taskbar never trigger a trip to the corner. Turn both options off to disable trips altogether. The cat slows down as it arrives, sits for a few seconds, then picks a few things to do before napping. It can stretch, scurry, scoot, play or give a silent meow. It comes back when the hidden pointer reappears and unlocks or the visible pointer moves. You can turn naps off or select no toy.

**Cursor → Hide in screenshots** is optional. It excludes the cat, trails and yarn from compatible screenshots and recordings on Windows 10 version 2004 or newer. Capture software that ignores the Windows setting can still record them.

### If a black rectangle appears

Press **Ctrl + Alt + Shift + L** while the rectangle is visible. You can leave the mouse still. You can also choose **Diagnostics → Mark black background** in the tray. Then choose **Diagnostics → Show log in Explorer** to find `%APPDATA%\Cat Cursor\overlay.log`.

The app records detected rendering failures automatically. A manual report adds up to one minute of recent measurements, including the animation, transparency, window mask and renderer. This also helps when Windows reports success despite a visible glitch. Logs stay on this PC. They contain no screenshots, typed text or window titles. The app keeps the current log and one previous log, up to 512 KiB each.

### OBS Studio and Game Capture

OBS Game Capture normally sees only the game. Add the pet as a transparent layer once per scene.

1. Start Cat Cursor. Right-click its tray icon and choose **OBS Studio → Copy browser source URL**. This also turns on **Send to OBS**.
2. In OBS, add a **Browser** source above **Game Capture** and paste the link into **URL**. Leave **Local file** off.
3. Set the width and height to the game resolution, such as 2560 × 1440. Match the position and size of both sources in the scene. For smoother motion you can set the browser frame rate to 60.

The default is the primary monitor. Choose a different display in **OBS Studio** for a game on another monitor, or **Active window** to align the cat with the client area of a windowed game. Active window follows focus when you switch apps. The source is independent of the game and can stay visible when you switch windows. If OBS starts before the cat, refresh the Browser source after starting the cat.

Only the pet, trails and ball of yarn are drawn. The local link stays the same across restarts. Keep it private. **Send to OBS** is off by default and works independently of **Hide in screenshots**. Turn off **Send to OBS** to stop the source. The Windows overlay also stays above ordinary windows, but exclusive full-screen games can prevent desktop windows from being shown. Use borderless mode to see the cat locally in those games.

### Typing

The cat sits above the top-left corner of the active text field and taps its paws as you type. Its head and eyes follow the insertion point, even when the line wraps. If a chat box grows upward, the cat moves up with its border. When there’s no space above a field, the cat looks for a spot below or beside it. If Windows only reports the caret, the cat keeps its first seat until you stop typing. The app checks focus, editability and screen coordinates without reading text or key codes. Turn off **Watch while I type** to keep the cat by the mouse.

It also has a ball of yarn you can throw around the screen (in the same menu).

## Toys

![Batting yarn, stalking a wind-up mouse, swatting a feather, hugging a plush fish](docs/toys.png)

Leave the mouse alone for a few seconds and your cat starts to play. Pick its toy in the **Cursor** tab: a ball of yarn, a wind-up mouse, a feather, a plush fish, a surprise, or nothing.

## 18 characters

![The built-in characters](docs/characters.png)

Six heroes join the original twelve. Voltpaw leaves lightning, Emberfox fire, Frostbun snowflakes, Bouldor bouncing stones, Duskclaw smoke and Novahound stars. Run or tap to see a power. Pick a hero from **Style**, or give a pet your own combination of powers, colours and a cape in **Customize → Extras**. Select **None** under **Power** to turn off trails.

## Your language

![The language picker, where every language has its own meow](docs/languages.png)

English, 简体中文, Français, 日本語, Español and Русский. The app follows your computer, and the speech bubble at the top of its window changes it.

Yours isn't there? Click the speech bubble, then **Create a language…**. You get a small text file to translate, and **Add a language…** puts it in the app right away. To share it with everyone, see [how to translate](Languages/README.md).

## Make your own

Change the colours, pattern, eyes, ears, tail and accessories, use any emoji or your own picture, or press **Surprise me**. The app's icons change to match.

The settings come in two designs, red yarn and golden cat parts. Switch between them at the top of the window.

![The settings in both designs](docs/make-your-own.png)

## Build it yourself

On Windows, install the .NET SDK and the .NET Framework 4.8 targeting pack. From the project folder, run the following in PowerShell.

```powershell
dotnet build windows -c Release
& '.\windows\bin\Release\net48\Cat Cursor.exe'
```

The app stores settings, styles and custom languages under `%APPDATA%\Cat Cursor`. The executable embeds the 11 mono 48 kHz, 16-bit WAV files from `Sounds/`.

| File in `windows/` | Purpose |
|---|---|
| `Follower.cs`, `CornerRoutine.cs` | Movement, typing and quiet time in the corner |
| `Overlay.cs`, `TextFocus.cs`, `DisplayArea.cs` | Input, editable fields, screen edges and the desktop overlay |
| `Native.cs` | Windows APIs and pointer shapes |
| `Pose.cs`, `Rig.cs` | Animation and skeleton |
| `Renderer.cs`, `cat.hlsl` | GPU rendering |
| `Style.cs`, `Powers.cs`, `Toys.cs` | Characters, effects and toys |
| `TrayMenu.cs`, `Updates.cs`, `ReleaseFeed.cs`, `UpdateInstall.cs` | Tray menu and portable updates |
| `Studio.cs`, `Play.cs` | Settings and controls |
| `Lang.cs` | Translations from `Languages/` |
| `SelfTest.cs` | Logic, rendering and input checks |

Inspired by the "Cat cursor" concept by [bitan paul (@bitan_builds)](https://x.com/bitan_builds/status/2136065279038029899). All code and drawings here were made from scratch.
