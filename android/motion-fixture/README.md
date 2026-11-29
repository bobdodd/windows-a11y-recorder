# Android motion fixture

A small installable **Motion Fixture** app for testing screen investigation on a screen that never stops moving, while its controls stay where they are. It contains synthetic data only and is separate from the Android check fixture, its recorded tour and the APK Evidence Fixtures app, so their committed test inputs are unchanged.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
.\scripts\Build-CompanionApp.ps1 -App motion-fixture
```

The output is `artifacts\motion-fixture-app\output\a11yrecorder-motion-fixture.apk`, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\motion-fixture-signing`. The app requests no permissions and makes no network requests.

## Screen

One native Views screen, portrait only, with no scrolling. From top to bottom:

| Item | Accessibility | Motion |
| --- | --- | --- |
| **Motion fixture** heading | Heading text | None |
| Spinning arc beside the heading | Not exposed (decorative) | Turns once every 1.2 seconds. It follows Android's animator duration scale, so it stands still when the phone's animations are turned off. |
| **First motion action**, **Second motion action** | Buttons | None |
| **Fixture setting** | Switch | None |
| **Pause motion** | Button. Its label becomes **Resume motion** while motion is paused. | Pauses and resumes both the arc and the video |
| Status text | Not exposed | Changes only after an activation |
| Empty space | Not exposed | None |
| Video area, the bottom 35% of the display height | **Fixture video, plays automatically**, a non-interactive described view | Plays on its own, muted and looping |
| **Video details**, over the bottom-left corner of the video | Button | The video moves behind it |

Each activation writes to the status text, for example "First motion action activated", "Fixture setting on" or "Video details activated", so a direct tap has a visible result outside the moving area.

The video is `assets/fixture-motion.mp4`: 8 seconds, 480x270, 24 frames per second, H.264 Constrained Baseline, no audio track. It holds four synthetic scenes, each 2 seconds long: a drifting colour gradient, a fractal, a block sliding across a plain background and a second gradient. It therefore has a scene cut every 2 seconds and slow movement between cuts. It was generated with ffmpeg's built-in test sources, with no camera or recorded content. The file sits at the assets root, not in a subfolder, because the build re-compresses assets whose names contain a Windows folder separator, and Android's video player cannot open a compressed asset.

## What it tests

- **Motion is not a stop reason.** The video and arc change pixels throughout discovery and input testing. Screen investigation should report repeated motion over part of the app window and continue input testing, rather than stopping for an unexpected screen change.
- **Stable controls are not reported as moved.** No control changes its bounds. A report that says controls moved is wrong for this screen.
- **A control over motion.** **Video details** sits on the moving video. It still has a unique, fixed Android touch target, so it can be tested. Its status text, outside the video, is the visible response. Pixel change in the video is not a response to a tap.
- **Explore by Touch on native Views.** Every control is a framework View, so the recorder's simulated Explore by Touch should reach TalkBack focus at each control, as it does in the APK Evidence Fixtures app.
- **Paused comparison.** With **Pause motion** activated, the screen is still, so the same investigation can be compared with and without motion.
