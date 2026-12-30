# Cat Cursor

Your mouse pointer, replaced by a little cat that runs after your mouse. Or a fox. Or a bunny.

![Characters running and talking](docs/demo.gif)

**[Download for Windows](https://github.com/l-limon-l/cat-cursor/releases/latest/download/Cat-Cursor-Windows.zip)** · Windows 10 or 11

## Install on Windows

1. Download the zip, right-click it and choose **Extract All**.
2. Open **Cat Cursor.exe**. Windows shows a blue warning, because the app isn't signed (that needs a paid certificate). Click **More info > Run anyway**.

There is nothing else to install. The cat's icon sits next to the clock, and Control-Alt-Shift-C turns it on or off. To remove the app, quit it from that icon and delete the extracted folder.

The app works offline. Quitting restores your normal pointer.

## What it does

![Every reaction](docs/reactions.png)

Clicks, scrolling, purring and dizzy falls have soft sound effects, and each animal has its own voice. Turn them on or off in the app's icon menu, or set the volume in the **Cursor** tab.

The cat turns toward its destination, speeds up and slows down as it catches up. Its steps follow the distance it travels. It stays inside the edges of the desktop and can cross between adjacent monitors. Scroll either way to see a complete somersault. A continuous scroll plays one soft swish. In **Cursor**, you can replace the arrow with a dot, ring, cross or paw.

In **Cursor → Go to the corner**, choose when the cat moves to the lower right of the display.

- **When an app hides or locks the pointer** is on by default. It works in windowed games and in full screen. It ignores brief cursor changes.
- **After 2 seconds idle in full screen** is off by default. Turn it on to let the cat leave a visible pointer in full-screen apps.

Turn both off to keep the cat by the pointer. The Windows desktop and taskbar never trigger a trip to the corner. In the corner it naps, stretches, takes a short walk and plays with the selected toy, all silently. It comes back when the hidden pointer reappears or the visible pointer moves. You can turn naps off or select no toy.

The cat taps its paws when Windows identifies a focused, editable text field. For short edits it stays seated and turns its head. As you keep typing, it walks along the line and sits down when you pause. If a field exposes no caret position, it watches above the pointer. The app checks focus, editability and caret coordinates without reading text or key codes. Turn off **Watch while I type** to keep the cat by the mouse.

It also has a ball of yarn you can throw around the screen (in the same menu).

## Toys

![Batting yarn, stalking a wind-up mouse, swatting a feather, hugging a plush fish](docs/toys.png)

Leave the mouse alone for a few seconds and your cat starts to play. Pick its toy in the **Cursor** tab: a ball of yarn, a wind-up mouse, a feather, a plush fish, a surprise, or nothing.

## 12 characters

![The built-in characters](docs/characters.png)

## Your language

![The language picker, where every language has its own meow](docs/languages.png)

English, 简体中文, Français, 日本語 and Español. The app follows your computer, and the speech bubble at the top of its window changes it.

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
| `Follower.cs` | Movement, typing and quiet time in the corner |
| `Overlay.cs`, `TextFocus.cs`, `DisplayArea.cs` | Input, editable fields, screen edges and the desktop overlay |
| `Native.cs` | Windows APIs and pointer shapes |
| `Pose.cs`, `Rig.cs` | Animation and skeleton |
| `Renderer.cs`, `cat.hlsl` | GPU rendering |
| `Style.cs`, `Toys.cs` | Characters and toys |
| `Studio.cs`, `Play.cs` | Settings and controls |
| `Lang.cs` | Translations from `Languages/` |
| `SelfTest.cs` | Logic, rendering and input checks |

Inspired by the "Cat cursor" concept by [bitan paul (@bitan_builds)](https://x.com/bitan_builds/status/2136065279038029899). All code and drawings here were made from scratch.
