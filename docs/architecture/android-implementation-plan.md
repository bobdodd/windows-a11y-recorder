# Recording an Android device: implementation plan

Written 2026-11-07 for the first version agreed in
[Recording an Android device](android-recording.md): the phone connected
to the PC by USB, recorded with the PC's microphone. Slices 0 and 1 are
built and tested; slice 2 is built and passed its tests on the Pixel;
the others are not built. The owner answered its three questions on 2026-11-08;
see [Decisions of 2026-11-08](#decisions-of-2026-11-08).

Each part below is marked as one of:

- **Checked**: seen on the owner's PC or Pixel, or read in the source
  named.
- **Inference**: expected from what was checked, and confirmed by the test
  named with it.
- **Not checked**: an open point, with the slice that settles it.

## What the first version records

| Source | How | Clock on the phone | Stored as |
|---|---|---|---|
| Screen | scrcpy 5.0.1 server, video socket, H.264 | encoder time stamps (inference: CLOCK_MONOTONIC) | the encoded stream as received, one event per packet, and PNG frames taken from it |
| Phone sound | scrcpy server, audio socket, `output`, raw 16-bit PCM | Android's audio time stamp, CLOCK_MONOTONIC (checked in source) | `audio/device.wav`, one event per buffer |
| PC microphone | as now (`AudioCollector`) | session clock | `audio/microphone.wav`, as now |
| Touches and hardware keys | `adb shell -tt getevent -lt` | CLOCK_MONOTONIC (checked in documentation) | raw lines, and touch contacts in screen pixels |
| What TalkBack said | `adb logcat -v monotonic`, TalkBack's lines | CLOCK_MONOTONIC (checked on the Pixel, same scale as touches) | raw lines, and utterances parsed from them by a versioned parser |
| Accessibility events and tree | companion app's accessibility service | event time from `SystemClock.uptimeMillis()` (checked in source), and the app's own receipt time | events and tree snapshots |
| Settings | `adb shell settings list` at start, companion app's observers after | receipt time in the app | settings records |
| Phone clock | companion app answers clock requests over an adb socket | `System.nanoTime()` | mapping samples |

Not in the first version: Chrome's DevTools Protocol (decided 2026-11-08), the
PC's desktop in the same recording (decided 2026-11-07), wireless
debugging (decided 2026-11-07), the phone's microphone, and analysis of
phone recordings (decided 2026-11-08).

## How the recorder is built today

The plan follows the recorder's existing structure, read from the source
on 2026-11-07 (commit `1f42a04`):

- A recording is run by `SessionCoordinator`, which takes a factory of
  collectors (`WindowsCollectorFactory.Create`) and `RecordingOptions`.
  Each collector implements `ICaptureCollector`: it declares its channels,
  reports its capability, and writes `RecorderEvent`s to the session's
  event sink.
- `RecorderEvent` already has a `NativeTimestamp` (domain, value, unit), a
  `ClockMappingId` and a `TimestampUncertaintyNanoseconds`, which the
  collector contracts require of a collector with its own clock
  ([collector contracts](collector-contracts.md), "Timestamp contract").
  The instrumented Chromium's `BrowserClockMapper` already maps another
  clock to the session clock from request and reply times, taking the
  midpoint and half the round trip.
- Events go into one MCAP recording file per recording, with PostgreSQL
  holding the catalog and the file's index
  ([Change-Driven Browser Capture and Recording Files](change-driven-recording.md),
  "Recording file"). Each built-in channel's payloads are checked by
  `EventPayloadValidator` before they are written.
- The desktop picture is PNG files, `frames/desktop/<sequence>.png`, with a
  `desktop-frame` event on `graphics.desktop.frames` for each. Sound is
  WAV files with an `audio-buffer` event per buffer. The player
  (`PlaybackIndex`, `SessionTimelineControl`) and the MP4 export
  (`Recorder.Export`) read those.
- The installer is built on the development PC by
  `scripts\Build-Installer.ps1`, which fetches pinned components and
  checks their hashes ([Windows installer](windows-installer.md)).

## New parts

- **`src/Recorder.Collectors.Android`**: the adb runner, phone discovery
  and checks, the scrcpy client, the `getevent` and `logcat` readers, the
  companion app's connection, the phone clock mapper, and the collectors.
  An `AndroidCollectorFactory` sits beside `WindowsCollectorFactory`.
- **`android/companion`**: the companion app, in Java, built from the SDK
  tools by `scripts/Build-CompanionApp.ps1` (slice 0).
  Package `io.github.bobdodd.a11yrecorder.companion`, named after the
  repository's GitHub owner as Android package names usually are.
- **Recorder, player, export and installer** changes, listed in each
  slice.

## Time

All the phone's sources are put on the session clock through one phone
clock domain, `android-monotonic`, for CLOCK_MONOTONIC:

- `getevent` gives times "in the CLOCK_MONOTONIC timebase"
  ([Android, getevent](https://source.android.com/docs/core/interaction/input/getevent)).
  Checked.
- The scrcpy server takes sound times from
  `AudioRecord.getTimestamp(..., AudioTimestamp.TIMEBASE_MONOTONIC)`
  ([scrcpy 5.0.1, AudioRecordReader.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/audio/AudioRecordReader.java)).
  Checked in source.
- `logcat -v monotonic` times were on the same scale as the touch times
  in checks 3 and 4. Inference that they are CLOCK_MONOTONIC.
- Video packet times are the encoder's presentation times, sent unchanged
  ([scrcpy 5.0.1, Streamer.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/device/Streamer.java)).
  Which clock the display's frames are stamped with is not stated there.
  Inference that it is CLOCK_MONOTONIC.
- Android sets an accessibility event's time with
  `event.setEventTime(SystemClock.uptimeMillis())` when it is sent
  ([AOSP, AccessibilityManager.java line 699](https://github.com/aosp-mirror/platform_frameworks_base/blob/1cdfff555f4a21f71ccc978290e2e212e2f8b168/core/java/android/view/accessibility/AccessibilityManager.java#L699)).
  That this is the same clock as CLOCK_MONOTONIC, in milliseconds, is
  inference. The app also stamps each event with `System.nanoTime()` when
  it receives it.

Mapping:

- The recorder asks the companion app for `System.nanoTime()` several
  times a second over the app's socket. Each exchange gives a sample: the
  midpoint of the recorder's send and receive times against the phone's
  time, with half the round trip as its error bound, as
  `BrowserClockMapper` does. Samples are recorded on their own channel.
- Each phone event keeps its phone time as its `NativeTimestamp`. Its
  session time comes from a straight line fitted to the samples so far,
  which follows drift; its uncertainty is the error bound of the nearest
  samples.
- If the phone sleeps, CLOCK_MONOTONIC stops. A jump between phone time
  and session time in the samples is recorded as a discontinuity, as the
  contracts require, and the line is fitted again after it.
- Before the companion app is connected, or if it cannot be, events are
  stamped with the session clock when the recorder receives them, with
  the receipt-time quality flag.

The one-timeline check (slice 8) shows whether the inferences hold.

## Slices

Each slice is built, tested in the Linux build environment, and then run
on the PC and Pixel with a target test of at most five steps and on-screen
checks, before the next starts. The tests below are outlines; each
slice's full test goes into a validation plan,
`docs/validation/android-recording-plan.md`, when the slice is built.

### Slice 0: tools

- **adb.** Not bundled. The Android SDK licence says "you may not copy
  (except for backup purposes), modify, adapt, redistribute ... the SDK or
  any part of the SDK", except where an open source licence of a
  component applies
  ([Android, SDK terms 3.4 and 3.5](https://developer.android.com/studio/terms)).
  An "Android setup" window in the recorder, like model setup, downloads
  SDK Platform-Tools r37.0.1, the current stable release in Google's
  repository list
  ([Google, repository2-3.xml](https://dl.google.com/android/repository/repository2-3.xml)),
  after showing the licence and a link to it, into
  `%LOCALAPPDATA%\Windows A11y Recorder\android\platform-tools`. The
  recorder checks the download against values fixed in its source: 8,044,989
  bytes, SHA-1 `e03e78b1d80b396f1c3358e31251cb31740e1110` as Google's list
  gives, and SHA-256
  `45f4d63113e895ebde0c90f194099a4676b6ac653bd28d54314a9e022bbc1a99`,
  computed from that download on 2026-11-07. The proposal said the
  installer would download it; doing it in the app instead puts the
  licence in front of the person at the point of download, as model setup
  does for models.
- **USB driver.** Not needed on the owner's PC: Windows' own WinUSB
  driver served the phone's ADB interface (feasibility checks, 2026-11-07).
  The checks panel (slice 1) says what to do if the phone is not seen.
- **scrcpy server.** Bundled. `scrcpy-server-v5.0.1` is 733,930 bytes with
  SHA-256 `764eb6f79811d5211fe9df341120882ba9994c7a61b897d7bf3fb662e53bc536`,
  as the release lists
  ([scrcpy v5.0.1](https://github.com/Genymobile/scrcpy/releases/tag/v5.0.1)).
  It is Apache 2.0
  ([scrcpy, LICENSE](https://github.com/Genymobile/scrcpy/blob/master/LICENSE)),
  so it goes into `android\` in the install folder with its licence, and
  into `THIRD-PARTY-NOTICES.txt`.
- **Companion app build.** By `Build-Installer.ps1` on the development
  PC (decided 2026-11-08), which runs `scripts\Build-CompanionApp.ps1`.
  The script fetches a pinned Java development kit, the SDK Build-Tools
  37.0.0 and the Android 17 SDK platform on first use, and the owner
  accepts the Android SDK licence there once. It builds the app straight
  from those tools (`aapt2`, `javac`, `d8`, `zipalign`, `apksigner`), not
  with Gradle, and the app is written in Java, not Kotlin, so the build
  downloads only those three pinned files and nothing from Maven
  repositories (decided while building part 0; see
  [Windows installer, "Android files"](windows-installer.md#android-files)). The Linux build environment
  builds the app too, to test changes before they reach the PC. The app
  is signed with a key kept on the build machine outside the repository,
  so a new version installs over the old one. If the key ever changes, the
  recorder removes the old app and installs the new one, and turns the
  service on again (slice 2).
- **Target test.** Open Android setup, accept the licence, download; the
  window shows "Platform-Tools 37.0.1 installed" and the folder.
- **Built (2026-11-08).** `Recorder.Collectors.Android` holds the pinned
  values (`AndroidTools`), the checked unpacking of Platform-Tools
  (`PlatformToolsInstaller`) and the status of each program
  (`AndroidToolsStatus`). The Android menu's "Set up Android recording..."
  opens `AndroidSetupWindow`. `android/companion` is the app's skeleton:
  the accessibility service is declared, with `isAccessibilityTool`, and
  receives nothing yet. The validation steps are in
  [the Android recording validation plan](../validation/android-recording-plan.md).

### Slice 1: the phone, found and checked

- **Recorder.** A recording target, "Android device", beside the
  desktop's options. Choosing it shows a checks panel:
  - adb ready, and its version;
  - the phone found, with its state (`device`, `unauthorized`, `offline`,
    or not seen), model, Android version, build and security patch,
    screen size;
  - TalkBack running or not, read from the enabled services;
  - the companion app installed and on (filled in by slice 2);
  - "Display speech output" on or off, if it can be read (not checked
    whether it can; otherwise the panel reminds the tester to check it,
    as check 2 found it off at first).
  For a phone not seen, the panel gives the steps the feasibility checks
  needed: USB debugging on, the cable's mode set to File transfer, and
  the "Allow USB debugging?" prompt accepted.
- **adb server.** The recorder runs its own adb. Another tool, such as
  Android Studio, may already be running an adb server of another
  version, so before starting one the recorder checks for one and, if it
  finds one, says so rather than replacing it without warning.
- **Code.** An `IAdb` interface over the adb process, with a fake for
  tests, as the PowerShell checks were tested against a fake adb.
- **Target test.** With the phone connected and TalkBack on, choose
  "Android device"; the panel shows "Pixel 10 Pro XL", "Android 17",
  "1080 by 2404" and "TalkBack: on". Unplug the cable; within a few
  seconds the panel shows "Phone: not found" and the steps.
- **Passed (2026-11-08).** Tests 5 to 9 of
  [the validation plan](../validation/android-recording-plan.md) on the
  development PC and the Pixel.
- **Built (2026-11-08).** The side panel's new "Recording target" group
  offers "This PC's desktop" and "Android device" (Alt+V). Choosing the
  Android device hides the capture channels and the Chromium settings
  and shows "Android device checks", which `AndroidDeviceChecks` in
  `Recorder.Collectors.Android` fills in every 2 seconds. A change of the
  phone's state, such as unplugging it, is also spoken. "Start
  recording" with the Android device chosen says the recording is not
  built yet.
  - Each check is one adb command through `IAdb`: `adb version` once,
    `adb devices -l`, and for a connected phone one `adb -s <serial>
    shell` command that prints the model, Android version, build,
    security patch, `wm size` and the enabled accessibility services,
    each after a marker. Tests run them against a fake that answers with
    what the Pixel printed in the feasibility checks.
  - The adb server: before starting one, the recorder asks port 5037 for
    a running server's version, with the request adb's own client sends
    ([adb, overview](https://android.googlesource.com/platform/packages/modules/adb/+/refs/heads/main/docs/dev/overview.md)),
    and lists the adb programs running. adb's client stops a server whose
    version differs from its own and starts its own
    ([adb, adb_client.cpp](https://android.googlesource.com/platform/packages/modules/adb/+/refs/heads/main/client/adb_client.cpp)).
    So a server from another program is used if its version matches
    the recorder's (41 for Platform-Tools 37.0.1); otherwise the panel
    names its program and version and stops there, leaving it running.
    The recorder's own server is left running when the recorder closes,
    as adb's servers are.
  - "Display speech output": not read, so the panel always reminds the
    tester where to turn it on. It is set in TalkBack's own settings
    screens, and the inference is that TalkBack keeps it in its own
    storage, which adb cannot read on a phone that is not rooted. Not
    checked: whether `adb shell settings list secure` on the Pixel shows
    it.
  - TalkBack is reported as on or off, and off is not treated as a
    problem: the owner tests magnification, visual layout and colour
    without it (owner, 2026-11-08). The "Display speech output" reminder
    shows only while TalkBack is on.
  - The companion app line waits for slice 2.
  - Access keys: "Desktop frames" is now Alt+T, so Alt+D opens the
    Android menu (validation plan, part 0 results). Alt+T is also "Stop
    recording", which is never available while the channels can be
    changed.

### Slice 2: the companion app and the phone clock

- **App.** One accessibility service and no launcher icon. Its service
  configuration: all event types, `canRetrieveWindowContent`,
  `flagRetrieveInteractiveWindows`, `flagReportViewIds`,
  `flagIncludeNotImportantViews` (each node records whether it is
  important for accessibility, so the player can show TalkBack's view of
  the tree), `isAccessibilityTool="true"` (decided 2026-11-07), and no
  request for explore by touch. Capture is passive; the explicitly
  started live TalkBack exploration below can send navigation swipes.
  It has no internet permission and stores nothing on the phone.
- **Connection.** The service opens a local socket in Android's abstract
  namespace, `a11yrecorder_companion`, which the recorder reaches with
  `adb forward tcp:0 localabstract:a11yrecorder_companion`, as Chrome's
  DevTools socket is reached
  ([Chrome, remote debugging](https://developer.chrome.com/docs/devtools/remote-debugging)).
  Any app on the phone could connect to such a socket, so the service
  accepts only a peer whose user is adb's shell, checked with
  `LocalSocket.getPeerCredentials()`
  ([Android, LocalSocket](https://developer.android.com/reference/android/net/LocalSocket)).
  Messages are lines of JSON with a protocol version.
- **This slice's messages.** Hello (app version, protocol version,
  Android version), clock requests and replies, and the display's
  rotation and size when they change.
- **Install and turn on.** From the checks panel: `adb install -r` with
  the APK from the install folder, then add the service to
  `enabled_accessibility_services` with `adb shell settings put secure`,
  keeping every service already listed so TalkBack stays on. That
  `adb install` avoids Android's restricted settings block is reported by
  developers, not checked
  ([android-recording.md](android-recording.md), "Accessibility tree and
  events"); this slice checks it on the Pixel.
- **Recorder.** The phone clock mapper (see "Time"), a generalised form
  of `BrowserClockMapper`, and a `clock.android` channel for the samples.
- **Target test.** In the checks panel choose "Install companion app";
  the panel shows "Companion app: installed, on". On the phone, Settings,
  Accessibility shows the service and TalkBack both on. Start and stop a
  recording of 30 seconds; the recording's details show clock samples
  with a largest error bound in milliseconds.
- **Passed (2026-11-08).** Tests 10 to 14 of
  [the validation plan](../validation/android-recording-plan.md) on the
  development PC and the Pixel: install and turn on, a recording's
  clock samples (median error bound 2.4 ms), rotation, and the cable
  unplugged during a recording.
- **Built (2026-11-08).**
  - **App.** `RecorderAccessibilityService` starts `RecorderLink` when
    Android connects the service and stops it when the service is turned
    off. The service configuration is as above, with
    `notificationTimeout` 0. The service receives events but does nothing
    with them yet; slice 7 records them.
  - **Socket.** `RecorderLink` listens on `a11yrecorder_companion` and
    keeps a connection only if `getPeerCredentials()` gives adb's shell
    user, or root on a phone where adb runs as root; any other is closed
    at once.
  - **Protocol 1.** Lines of JSON, each with a `type`. On connecting, the
    app writes `hello` (protocol, app version name and code, Android
    release and SDK level) and then `display` together, so nothing comes
    between them. It answers each `clock` request with the request's `id`
    and its `System.nanoTime()` when it read the request (`received`) and
    when it wrote the reply (`sent`). It writes `display` again (rotation
    in degrees, display mode width and height) when the rotation or size
    changes. `CompanionProtocol.cs` in the recorder and `RecorderLink.java`
    must agree; a hello of another protocol is refused with a message to
    install the recorder's own app.
  - **The checks panel.** The companion line reads the installed version
    code with `pm list packages --show-versioncode` in the same shell
    command as the other checks, and whether the service is in
    `enabled_accessibility_services`. If the app is missing or older than
    the recorder's copy, the panel offers "Install companion app"; if it
    is installed but off, "Turn on companion app". When it is on, the
    recorder connects through `adb forward` and reads the greeting,
    showing "installed, on, and answering" with its version and protocol.
    That answer is kept while the version stays the same; a failure is
    tried again after 6 seconds.
  - **Install and turn on.** `adb install -r` with the APK in the install
    folder. If Android refuses it because the installed app is signed
    with another key, the recorder removes the installed app and installs
    its own. It then reads `enabled_accessibility_services`, adds the
    companion's service to the services already listed, writes the list
    back with `settings put secure enabled_accessibility_services` and
    `accessibility_enabled 1`, and reads it again to check the phone kept
    it. A list holding characters other than those of component names is
    left alone, and the panel asks the tester to turn the app on in
    Settings.
  - **Recording.** "Start recording" with the Android device chosen
    needs the phone connected, and records with one collector,
    `android.companion`; the desktop's capture and the instrumented
    Chromium are not started. The collector opens the forward and the
    connection, records `companion-connected` on `android.companion`, and
    asks for the phone's clock every 250 milliseconds, waiting at most 1
    second for each answer. Each answer is recorded as `clock-sample` on
    `clock.android`, with the four times, its error bound, its segment
    and whether it began a new one. Display messages are recorded as
    `display-state` on `android.display`, with the phone time as
    `NativeTimestamp` and the session time from the fit.
  - **Not reaching the phone does not stop the recording.** If the
    companion cannot be reached at the start, or the connection ends
    during the recording, the collector records `companion-unavailable`
    with the reason, reports itself Degraded with that reason, and the
    recording goes on. adb's forward closes the connection in the same
    way whether the cable was unplugged, adb stopped or the app was
    turned off, so a lost connection's reason names all three. This slice does not connect again after a lost
    connection.
  - **The fit.** `PhoneClockMapper` fits session midpoint on phone
    midpoint by least squares within each segment, each sample weighted
    by the inverse square of its error bound plus 100 microseconds, so a
    slow answer moves the line less than a quick one. A sample begins a
    new segment when the time since the segment's last sample differs
    between the two clocks by more than 20 milliseconds plus both
    samples' error bounds. That is judged from the last sample, not from
    the line: two running clocks differ in rate by parts per million,
    microseconds over a quarter second, while a line fitted to a few
    close samples can be steeper or shallower than that. A phone time
    takes the larger error bound of the samples either side of it as its
    uncertainty, or the last sample's bound beyond the last sample. A
    display message that arrives before the first sample is stamped with
    the time the recorder read it, with the `receipt-time-stamp` flag.
  - **Status.** The "Current session" list shows, for the collector,
    the companion's version, the number of clock samples, the largest
    error bound, the latest rotation and size, and any discontinuities or
    unanswered requests.
  - **Storage.** Migration 0038 adds `android_companion_connections`,
    `android_companion_unavailabilities`, `android_clock_samples` and
    `android_display_states`, and the payload validator checks that each
    sample's error bound agrees with its four times and that rotation is
    0, 90, 180 or 270.
  - **Checked (test 11).** Android 17 on the Pixel accepted the
    `settings put` for the app installed with `adb install`, with
    TalkBack off. Keeping TalkBack on through it is checked only by the
    build environment's tests, until the first screen reader recording.
  - **Checked (test 13).** The display mode's width and height stay in
    the phone's natural orientation when it rotates: on the Pixel,
    rotation went 0, 270, 0, 90, 0, 270 and the size stayed 1080 by
    2404. The reference describes the mode's physical width and height
    without saying whether they follow rotation
    ([Android, Display.Mode](https://developer.android.com/reference/android/view/Display.Mode)).

### Slice 3: the screen

- **Steps.** The slice is built in three steps, each tested on the Pixel
  before the next: 3a stores the stream and an event per packet; 3b
  decodes it to frames; 3c shows the frames in the player and the MP4
  export. Until slice 4 the server was started with `audio=false`.
- **Server.** The recorder pushes the bundled server to
  `/data/local/tmp/a11yrecorder-scrcpy-server.jar`, sets up
  `adb reverse localabstract:scrcpy_<scid>` to a loopback port it listens
  on, and starts the server with matching version `5.0.1`,
  `video_codec=h264`, `video_bit_rate=8000000`, `control=false`,
  `send_device_meta=false`, `cleanup=false`, and nothing that changes the
  phone (no `show_touches`, no `stay_awake`, no `power_on`). Slice 4 adds
  `audio_source=output` and `audio_codec=raw`. The socket order, codec
  id, session packets and 12-byte packet headers are as scrcpy documents
  ([scrcpy, develop.md](https://github.com/Genymobile/scrcpy/blob/master/doc/develop.md),
  "Protocol"). That page warns the protocol "may (and will) change at any
  time", so the client is written against the 5.0.1 source and tested
  with bytes written out by hand from it
  ([scrcpy 5.0.1, Streamer.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/device/Streamer.java)).
- **Stored.** `android/screen.h264`, the stream as received, with an event
  per packet on `graphics.android.video`: byte offset, size, phone time,
  key frame and configuration flags, and the capture session (width and
  height, a new one on each rotation). This is the complete record of the
  picture.
- **Frames.** Windows' Media Foundation H.264 decoder decodes the stream
  during the recording. Microsoft gives its largest size as 4096 by 2304
  ([Microsoft, H.264 video decoder](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-decoder)),
  and the phone's picture is 2404 high. Checked on the development PC on
  2026-11-07: Windows decoded a frame of check 2's recording (H.264 High
  profile, 1080 by 2404) through `Windows.Media.Editing`. Each decoded
  frame whose pixels differ from the frame before is written as PNG,
  `frames/android/<sequence>.png`, with a `device-frame` event on
  `graphics.android.frames` giving the frame's phone time, session time
  and the packet it came from, and a quality flag saying the picture was
  compressed on the phone. The server repeats the last frame after
  100 ms without change
  ([scrcpy 5.0.1, SurfaceEncoder.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/video/SurfaceEncoder.java)),
  and a picture the same in every byte as the one before is not
  written. On the Pixel such repeats are not copies (step 3b). Every
  changed frame
  becomes a PNG, with no rate limit, so nothing brief is missed. Disk
  use and processor load are measured on the Pixel in this slice before
  any limit is considered. If decoding falls behind, the stream is still
  complete, and the frames it did not reach are taken from it after
  Stop, before the recording is completed.
- **Live Android preview.** During an Android recording, the recording
  controls and Android menu open one resizable, view-only window on the
  PC. It shows the phone's picture fitted to the window without changing
  its shape. `PhoneFrames` publishes the RGB buffer before PNG encoding
  to an in-memory slot shared with the preview. Only the newest decoded
  frame of the current scrcpy capture session is kept. An older PNG
  worker cannot replace that frame or display a picture from before
  rotation. The window checks for an update at most about 30 times per
  second, skips unchanged frames, and can lag if decoding falls behind.
  Neither its display rate nor its open/closed state limits archived PNGs.
  A stream or frame failure clears the picture and reports the reason
  category. Closing the window leaves capture running; stopping capture
  closes the window. There is no extra stream, phone configuration or
  input from the preview picture itself, audio playback path, or change
  to the companion's separate screenshots. The owner confirmed the live
  playout on Windows.
  See [target validation](../validation/android-recording-plan.md#live-android-preview).
- **Live accessibility tree.** The preview's **Accessibility tree...**
  button opens a separate inspector with a phone-window picker, a
  hierarchical node list, and copyable reported properties. It uses
  only the existing companion tree snapshots (slice 7). The collector
  keeps only the latest list of reported windows and the last node list
  for each still-reported window. Partial updates can reuse a window's
  last node list, with its original snapshot index and receipt time; a
  missing or unreadable update invalidates reuse on the next update.
  Removed windows and replaced node lists are discarded. At most four
  UI refreshes per second show live updates, and **Pause updates** holds
  the displayed tree without pausing capture or video. On companion
  loss the inspector clears, even when paused. Closing the preview or
  stopping the recording closes the inspector. Node indices only refer
  to one window in one snapshot. The inspector neither requests fresh
  phone data nor sends actions, and its snapshots are not synchronized
  to individual video frames. Password text is not displayed in the
  inspector; opening the inspector does not change what is archived.
- **Phone focus in the live tree.** In the selected phone window, a
  filled circle identifies accessibility focus and an outlined square
  identifies input focus. Both have text labels and are explained in
  the legend. A node with both has both markers. The inspector expands
  the ancestors of a focused node
  in a fresh snapshot, without selecting it, moving PC keyboard focus
  to it, or forcing a scroll. On carried nodes, matching window-level
  focus can keep a **Last observed** marker, but does not verify that
  the same node is still focused. Unreadable snapshots suppress the
  markers. Pausing freezes the view and its markers. This uses Android’s
  reported node flags, not text or coordinates.
- **Live TalkBack exploration.** During recording the preview's **Explore
  with TalkBack...** opens a separate window. Opening it sends no input.
  The operator confirms the default left/right gestures and chooses a
  one-swipe verification or a next/previous pass scoped to the current
  active application on the default display. The app must already have
  TalkBack accessibility focus. No settings, taps, typing or direct node
  focus actions are sent. A swipe can still scroll or change app state;
  the recorder does not try to undo it or restore the original focus.
  Protocol 10 adds only scoped direction requests on the existing companion
  connection. The companion checks active app/window/bounds, an unobstructed
  route, and TalkBack with touch exploration and no other enabled
  accessibility service except itself before dispatching. It rejects stale
  or overlapping requests and does not queue a next swipe. Scrcpy control
  stays off; ordinary shell input is not used.
  The recorder waits for an accessibility focus event after each dispatch
  and matches its source to one visible focused node in a fresh snapshot.
  It does not match on cross-snapshot indices, bounds alone or input focus.
  Readable evidence, stable app tree geometry/identity and physical input
  monitoring are required. App/viewport change, scrolling, concurrent
  physical input, ambiguity, missing feeds, cancellation or limits stop
  the pass. A silent or repeated step can end a direction without proving
  a traversal boundary. The pass sends at most 60 swipes and stops issuing
  them after 45 seconds. Stop or close prevents further swipes; a pending
  swipe may finish. Copyable results show observed order, event/tree indices,
  starting-tree candidates and uncertainty. Recording markers bracket
  the automation; they do not label each accessibility event individually.
  The result does not establish activation, grouping speech, visual-only
  elements or reachability by other navigation modes. No model is used.
- **Live screen investigation.** The preview's **Investigate this screen**
  command sends one full recorded phone frame from the live preview.
  The test-data diagnostic does not crop or mask it or send tree data.
  The explicitly selected complex vision model is told this is an Android
  phone app and asked to propose
  likely touch targets: one box per distinct apparent action rather than
  per visual part. Fully or mostly enclosed regions and boundary badges
  are separate proposals only when each has an independent visible cue
  and a distinct likely touch location. The model reads visible labels
  itself. The recorder does not run OCR or shape-based discovery. It validates the structured
  answer of at most the project's target cap of proposals (default 40),
  and of at most its answer cap in characters (default 12,000), both set
  in Project settings; then it displays the exact input PNG, every
  returned label and normalized box in its original order, and an outlined
  close-up for each proposal. Overlapping and identical proposals are not
  suppressed.
  After a valid model answer, the recorder compares the proposed boxes
  with visible nodes and located inline links in the active app window on
  the default display. It compares bounds and, when they agree spatially,
  labels. It uses the already available tree held at invocation, not an
  update received while the model was running. The reported display
  geometry must agree at the frame and tree times. If the tree was taken
  more than 500 ms after the frame, the app window transitioned after
  either capture, or coordinates cannot be aligned, matching is
  unavailable. Event-driven snapshots can be older than the frame; the
  report shows the node snapshot, timing, carried-forward or incomplete
  evidence. It does not assert frame-exact synchronization.
  The original proposal remains separate from a clear match, plausible
  alternatives, or a lack of a clear match in the captured app tree.
  A small box can match a larger node in two narrow cases: a glyph centred
  in its declared hit area, or the on/off indicator of a checkable node
  (such as a Switch track or a check box) that sits vertically centred at
  the start or end of that node's own row. A box in the middle of a row,
  or at the end of a row that is not checkable, does not match this way.
  Clear matches add a dashed outline to the original solid model box
  and report the Android label, class, declared actions and enabled
  state. Tree-only items do not become proposals.
  The separate live tree inspector is unchanged. A proposal, outline or
  declared action does not establish activation. The report is live and
  copyable; paired markers record its frame reference, not labels or images.
  The selected model follows the project's normal local, LAN, or opt-in
  Anthropic route and uses the provider's response format. A managed local
  model can start cold if the analysis worker does not hold the server;
  the live scan does not evict an analysis model. The model stage is limited
  to 55 seconds. With no usable screenshot or model response, visual
  discovery is unassessed. There is no inherited simple-model or tree
  fallback.
- **Live input evidence after discovery.** The same command proceeds without
  further prompts after the model and tree matching. It runs only with
  nonempty proposals and an aligned, still-current starting viewport under
  protocol 12. It does not substitute a later starting snapshot. Stationary
  Explore by Touch requires a verified TalkBack mode, exploration boundaries
  and scoped accessibility-focus evidence in a fresh tree. When there is a
  single starting TalkBack focus, a bounded right/left swipe pass separately
  requires a fresh accessibility-focus event on a different item. Tab sends
  a real ADB key to the focused app on the default display with TalkBack
  off; it requires an input-focus event and fresh tree. Initial focus is not
  a verified stop. A focus stop is only attributed to the matching starting
  Android node, never a nearby box or an inline link's host. Unproposed
  stops do not become report entries.
  The live guard does not require identical tree order, indexes, or wrapper
  depth. It checks the original app window and display and major pixel drift
  outside detected motion. Failing to reverify a starting node match is not
  evidence of movement. The control movement guard requires at least two
  comparable controls, and a majority must be uniquely identifiable away
  from their original points with corroborating pixel changes near those
  points. Points in detected motion do not count toward that decision.
  An exploration or tap point can be skipped independently if its original
  matched Android node, touch declarations, link boxes or local picture no
  longer agree, or a live overlay covers it. The local picture check leaves out
  focus highlights Android reports in the starting or current tree: the
  focus band around a TalkBack-focused node, and the whole area of a node
  with input focus, which apps commonly shade. The finding for that point
  says when focus highlighting was left out. A motion fixture phone run on
  the f3ca934 build validated this with the Switch track match and the
  relabelled-click attribution: 5 of 5 proposals matched, every method
  reached all 5, and all 5 taps produced clicks on the matched nodes, with
  no point skipped. Unmatched targets still need
  stable point evidence. Swipe and Tab still require fresh focus evidence
  to report reachability.
  Layer and accessibility-focus flags alone do not mean the app navigated.
  During the requested TalkBack mode switch, recognized overlay lifecycle
  events can settle without treating them as app navigation. App window
  transitions, bounds changes, and scroll events still stop tests. The
  copyable report places the stop reason next to the four method summaries.
  Motion is assessed deterministically from a short, bounded history of
  sampled pixels from the same preview stream. Repeated local changes with
  reversals identify moving regions. A single cut or one-way transition
  alone does not establish motion. Ongoing change is also recorded per tile
  from the starting frame through discovery, up to the first TalkBack mode
  change, comparing each tile with its last accepted state so gradual
  movement accumulates. A tile that changed at least three times over at
  least one second is ongoing, and each connected ongoing area is widened
  to its bounding rectangle, as for a player in a feed card. An ongoing
  area covering more than half the picture is not used. This covers video with
  cuts and slow movement during a long model call. Learning continues after
  discovery, because a fast model call can end before a video has cut three
  times, but never in a tile touched by the focus band of a node focused at a
  check or by a tapped target (plus 8 pixels). So TalkBack focus outlines,
  keyboard focus indicators and tap responses never become motion. If the
  later area would exceed half the picture, only the discovery area is used.
  The screen-change check also leaves out two kinds of area that are not app
  content. The first is each system window above the app in the Android
  window list, such as the status and navigation bars. The second is the
  focus band, about 2.5% of the shorter picture side (at least 16 pixels) on
  either side of the bounds of each node focused now or at the previous check.
  The inside of the band stays checked, except for a node with input focus
  that covers at most half the app window, which is left out whole. Android
  shades a focused view with no focus drawable of its own, such as a
  transparent clickable layer, grey across its whole area. A larger focused
  node keeps the band only, so a whole-screen change still stops input. TalkBack's optional on-screen speech
  caption is not in the window list. Over the navigation bar it is left out
  with that window. Any part over app content still counts, but it is small
  next to the 6% threshold. A one-time replacement or short fade does not qualify. The stop
  reason reports the changed share and area outside motion, and the motion
  notice reports the excluded share. When a substantial change first appears
  ambiguous, input waits once briefly while more frames can arrive. The
  guard then rechecks the app, window, events, physical input and static
  regions. Only confirmed moving pixels and the immediate area of a sent
  tap can update the guard's comparison reference. The model screenshot,
  matched tree and locations stay frozen. A point under motion requires a
  unique, fixed Android touch target and the ordinary point safeguards.
  Motion can block visual tap evidence in that region but never supplies
  it. A scoped Android click can still corroborate a response, and motion
  away from a static target does not suppress a local before/after image.
  The separate motion fixture app (`android/motion-fixture/README.md`)
  checks this on a known screen: still native controls, a spinning arc, a
  looping video in the bottom 35% with a cut every 2 seconds, and a button
  over the video.
  The separate failure fixture app (`android/failure-fixture/README.md`)
  is the matching negative case: a still screen whose controls each fail
  one method in a known way, so every Needs manual review group and each
  outcome word (not reached, no tree match, picture change only, click on
  another control, no response, skipped) has a known cause. Its README
  gives the expected row for each control, read from the matching and
  outcome rules. Four look-alikes below the controls (text with a button
  background, underlined text with no link, an unlabelled icon in a round
  outline and a text row with a chevron) have no handler, so the report
  shows what the model proposed that Android declares no click for and
  that does nothing when touched. The first phone run (recording
  20261130-012736-78fc5787ffd144d082a1a3b32236cb7a, before the look-alikes)
  matched the expected rows except Add item, which matched its 48 dp
  container, and Zoom in and Zoom out, which Explore by Touch reported as
  not reached. Input stopped at Tab 3, when Android shaded the focused
  transparent card layer grey across about 9% of the app, which led to the
  whole-area exclusion for small input-focused nodes above. A second run
  with the 260aeef build, on the same fixture build, finished: 5 Tab keys
  reached CARD DETAILS and Continue past the card layer, and the
  look-alike group listed only the plus icon, as expected. The model also
  proposed the card itself, which matched the card container; its tap was
  skipped because it overlaps CARD DETAILS. A third run, on the fixture
  build with the look-alikes, finished and matched every expected row. The
  model proposed all four look-alikes; each matched its own Android node,
  got no response to its tap and was listed in the look-alike group with
  Add item, and nothing else was.
  A stop reason ends with the last action sent: a Tab key, an Explore by
  Touch point, a TalkBack swipe, a direct tap or a TalkBack mode switch. A
  scroll stop reports the event number and whether the scrolled view covers
  the whole app window. It reports a direction only when Android gives a
  scroll range on one axis, because the reported delta is often -1
  (unknown). A Tab that moves focus into off-screen pager content therefore
  reads as a sideways scroll after that Tab. When an observed exploration
  verifies no focus, the point note distinguishes a missing TalkBack
  accessibility focus event from a hover reported only on a view covering
  the whole app window. Only Android events are used for this, not
  TalkBack's internal log. The Explore by Touch summary is recomputed after
  skipped points, so trailing skips are counted as skipped.
  The input phase has no time limit. It samples every planned exploration
  point, sends TalkBack swipes and Tabs until they wrap or end, and tries
  every direct-tap point. Direct taps can activate
  the app. The planner keeps the original proposals visible while avoiding
  ambiguous or duplicate tap locations and checking overlapping proposal
  labels and actionable Android nodes for disabled or consequential actions.
  Clicks from the matched node, clicks with another or unknown source,
  local pixel changes without a matched click, and no corroborated response
  are distinct. A control can relabel itself before Android reports the
  click (Pause becoming Resume). Such a click is still attributed to the
  starting node when exactly one visible starting node has the same window,
  package, class, identifiers and bounds, and the report gives the old and
  new label. Any other difference leaves the source not uniquely
  identified. The direct-touch summary counts "picture-only responses (no
  Android click)", so a click that also changed the picture is not counted
  there. Bounded before/after crops may illustrate a local change.
  When a direct tap takes the phone away from the screen under test,
  because another app or another window comes to the front, the tap's
  touch outcome is "opened another screen or app", with what came to the
  front (the other app's package is named in the report, never in a
  recording marker). It is never "no response" and never in the look-alike
  group. A matched click stays a click, with the same note. The recorder
  then opens the app again from its launcher entry, as the apps display
  does: it resolves the app's launcher activity with `cmd package
  resolve-activity` and sends `am start` with the main action, the
  launcher category and the flags a launcher uses, so Android brings the
  app's existing task to the front in the state it was last in. Back is
  never used, because Back can end an app, and the app is never
  force-stopped. Testing continues only when the same window id, bounds,
  title, tree structure and picture are confirmed; the window's new
  transition time is accepted, and no new motion is learned from then on,
  so the frames of leaving and returning are not taken for video. A tap
  that opens another screen inside the app leaves that screen on top of
  the app's task, so the app comes back in a different window and the run
  stops there. Each step (tap left the screen, app opened again, what
  Android reported, screen confirmed or not) is a recording marker, and
  the report notes it per target and in the direct-touch line. When a
  return is not confirmed, the direct-touch line counts that tap as well,
  says after how many taps the starting screen was confirmed and that
  testing stopped, and the target's touch details say so; a failed return
  is never reported as confirmed.
  The separate navigation fixture app
  (`android/navigation-fixture/README.md`) checks this on a known screen:
  a button that opens Android Settings in its own task, a raw-touch view
  that does the same with no Android click, a button that stays on the
  screen and counts taps, and, last, a button that opens a second screen
  in the app's own task, where the run is expected to stop. Its README
  gives the expected row for each control and what each tap should do.
  App exploration builds on this. The app's navigation is a directed
  graph: each node is a screen, dialog or other app, and each edge is an
  action that left the phone on a node, so an action that stays on its
  screen is an edge from and to the same node. The screen the
  investigation starts on is taken as home; getting there, including any
  login, is the tester's task. Exploration is breadth first. Each tap
  that reaches a new screen adds a node, the recorder goes back to the
  screen it came from and finishes it, and then it moves to the nearest
  screen not yet investigated, the first found on a tie, and investigates
  that. A screen is matched across visits by its window's kind, type and
  title and the shape of its Android tree (each item's class, resource
  name and heading, editable and list marks, and how the items nest),
  with runs of same-shaped items in a list counted once. Text, states,
  bounds and Android's window number are left out, because Android gives a
  screen a new window number each time it opens; the match is inference
  and the report says so. A window over another window of the same app,
  or narrower than the display, is a dialog node: dialogs, menus and
  bottom sheets hold focus, and Back usually closes only them. Another app
  is one node that is never explored; the recorder returns from it by the
  launcher entry, as now. On screens other than home the recorder goes
  back with Android Back, never on home, and checks every Back as it
  checks a reopen. A Back that arrives elsewhere is recorded as its own
  edge, with the screen expected, and the recorder then asks the tester
  to put the app back on home. It never restarts the app's task, because
  that may log the tester out. Each input method that takes an action is
  a separate edge (direct touch, TalkBack activation and keyboard
  activation), so the report can say, per screen and method, whether the
  screen was reached from home, not reached although every action on the
  way was tried, or not tested. Stage 1 is the graph model, the
  screen-matching rule and a larger navigation fixture, whose README
  gives the expected graph. The fixture's Overlays and Tabs screens
  (2026-12-03) hold stage 2 of the screen-understanding plan's in-window
  modals and tabs. Stage 2 is the exploration loop, started by
  **Explore app** in the live preview with no further input. Each screen
  gets one model read and every investigation pass on its first visit. A
  tap that opens a new app screen adds a node and the recorder returns
  with Back; a tap that goes to a screen lower on the route, such as
  home, marks the screen partly investigated, and its remaining taps are
  sent on a later, touch-only visit that matches the first visit's
  proposals to the fresh tree (at most 6 visits per screen). Route steps
  turn TalkBack off and tap the single Android node that matches the
  recorded control's class, resource name, text, description and bounds;
  with none or several the step fails, and after 2 failures the screen is
  marked not explored. Every arrival is checked. A Back that arrives
  elsewhere is recorded as its own edge, and that screen's Back is never
  sent again to go back. A screen or dialog it opened is investigated
  where it is, and otherwise the tester is asked, in the window, to
  return the app to home and select Continue; home is checked, with at
  most 3 requests. The
  run has no limit on screens, visits or time; Stop exploration ends it
  with a report marked as stopped manually. The report has
  a per-screen summary, the navigation from the graph, and one section per
  screen with headings a level lower than a single investigation. The
  first phone run walked the navigation fixture as its README expects and
  asked the tester for home after the caught Back. It also showed two
  false stops, now fixed. A scroll event with both distances exactly 0,
  from a list showing every item, whose items the tree shows unmoved, is
  let through and noted as inference. The areas focused in the starting
  tree stay out of the picture check for the whole investigation, because
  the starting picture holds their focus shading. Two later runs showed
  that a still screen could never be confirmed after a window slid into
  place: the phone sends a picture only on change and then repeats it,
  the recorder drops identical repeats, and the window's last move was
  reported just after the last new picture. The live preview now keeps
  the latest repeat time of its current picture, and the screen checks
  and tree alignment use it. A run started on a screen above the app's
  first screen showed that Back can close the app; exploration then opens
  the app once from its launcher entry, records where it opened, and asks
  the tester only if that is not home. A run started while a dialog that
  appears by itself was in front showed that a dialog cannot be home: its
  button closed it, and the tester was asked to bring back a dialog that
  could not come back. When exploration starts on a dialog, the first
  screen of the app it closes onto becomes home
  (`AndroidNavigationGraph.Rehome`), with no Back sent there. The dialog
  stays the first node, its
  untested taps are not sent, and screens reached only through it are
  marked not explored. While home is still the dialog, the tester is
  asked for any screen of the app, which then becomes home. A run at
  3a8445f showed a dialog that appeared by itself closing onto a screen
  that was not matched to the one below it, and Back there ended the
  app. Once the window of a dialog that appeared without input is gone,
  Back is never sent (`AndroidNavigationGraph.Closed`), and the report
  says how the closed-onto screen's tree differed from the screen
  below. Back, Tab and the launcher reopen verify the active Android
  user themselves, because the exploration's phone controls are
  separate from each investigation's. That run's recording showed three
  more general faults, since fixed: a modal window that does not cover
  the display shows the screen beneath wherever it has no node, even
  with no window listed behind it; moving items whose changed tiles
  touch and that change together are one area for matching a screen
  again (`AndroidQuietWatchReport.MovingAreas`); and a focused node that
  moved between the focus event and the tree read is the same stop when
  its identity apart from position is unique (`VerifiedFocus`,
  `StopKey`). The ff7d842 run's recording showed two more: trees read
  through Android's node cache kept a pager page where it was before a
  view animation moved it, so the companion now reads each snapshot past
  that cache, and a proposal whose words the tree gives only to a node
  off the screen is ambiguous rather than matched by place
  (`AndroidProposalTreeMatching.Disagreement`); and a focused node whose
  words changed between the focus event and the tree read is the same
  stop when its identity apart from its words is unique
  (`FocusMatch.Reworded`). The c5381e0 run's recording showed two more:
  a focus outline along two rows of sampled points changed half a
  pager's tiles and was taken for a new slide, so a tile now counts as
  repainted only when its changed points span more than one row and
  column (`AndroidSlideTracker.Repainted`); and Explore by Touch and the
  tap skipped targets on a slide that was not shown at that moment, so
  each now waits, with no input, for the slide to be shown again
  (`SlideBackAsync`), ahead of stage 2's slide child screens.
  The second c5381e0 run showed three more: a pager that turned its
  page while TalkBack's focus was on it left the focus off the screen,
  so the swipe pass now puts it back on the latest stop still shown, by
  Explore by Touch, and goes on (`RecoverFocusAsync`); a screen matched
  again after an interruption while its pager showed another page lost
  a proposal, so matching by place no longer takes another item when
  the earlier words are off the screen, and the recorder waits for the
  proposal's page (`RematchShownAsync`,
  `AndroidProposalTreeMatching.NotShown`); and a dialog's transparent
  edge thinner than half a picture tile was not counted as the screen
  beneath, so the strips round a modal window's content are left out of
  its picture checks (`AndroidQuietWatch.Margins`).
  The rerun at 04e99dc showed four more: Tab ended when a slide took
  the focused button away and Android put input focus back on an
  earlier item, so the keys now go on when the stop the key before
  reached is no longer shown; a pager page sliding in a column of
  tiles at a time was taken into the slide shown, so a frame is now
  taken in only while it stays close to the slide as first taken
  (`AndroidSlideTracker.Frame`); a button only drawn on one slide was
  tapped on another, so a target with no node now waits for its slide
  when the picture there no longer looks as the model saw it
  (`PictureAway`, `AndroidScreenDiscovery.Frame`); and the swipes went
  by a pager page not shown, so targets on a slide or page not reached
  are swiped to again once shown (`SwipeToShownAsync`).
  The run at 3fc99ab showed two more: a Tab stop whose slide took it
  away before the tree was read could not be verified, so the stop
  before stayed the latest and the pass ended, and such a node is now
  the latest stop, unverified (`GoneFocus`); and a target matched while
  its pager page slid never matched its settled self, so on moving
  content the only node with its identity apart from position is taken
  as it (`VisibleTree.Find`, `HitKey`).
  The run at 49d9bf5 stopped on its first input: a pager's page text
  took the picture tiles round it in the quiet watch, but only its box
  was left out of the picture check, so each watched item is now left
  out with the tiles it changed in (`AndroidQuietWatch.PictureArea`).
  The runs at ccdc63b and e37fbe7 lost the home screen in two ways. A
  dialog that came while Android listed no app window as active, or
  two, stopped a check other than the new-window check; any scope
  check that stops for a cause inside the app with no input in flight
  now looks for a window of the app that came by itself
  (`WindowWithoutInputAsync`, from a `ScopeStop`). A dialog that closed
  onto home's own window showing another slide was taken for a new
  screen; a dialog that closes onto the window the screen below was
  last read from is now that screen
  (`AndroidNavigationGraph.ArriveAfterDialog`). A matrix test over the
  phases, Android's listings and the content closed onto failed alike
  at 3fc99ab and each later commit and passes with both rules
  (`AWindowThatAppearsWithoutInputIsItsOwnNode...`); e37fbe7's
  `WatchUntilAppeared` changed no case and was removed. The run at
  d8beb2a showed the swipe pass putting TalkBack's focus back twice on
  the stop its left run began from, after a pager took it off the
  screen, so the items above the pager were never swiped to. Putting
  the focus back now ends the run instead when it would gain nothing
  new, and the pass then sweeps toward the moving content from the
  other end of the screen, from the first item of the tree it did not
  reach, until it meets a stop already reached
  (`SweepFromOtherEndAsync`). An item counts as moving only when at
  least half of it lies in a watched area (`MostlyInside`). When the
  swipes still did not cover the screen, a target they did not reach
  is not tested by swipe (`SwipeGapReason`), not not reached. The run
  at 0d34ea0 showed TalkBack going on to the other end of its order
  when swiped past an end it has just reported, so the sweep's leg
  away from the moving content now ends at a stop already reached and
  starts again from the item touched; the touched item counts as
  reached when a swipe went to it. The same run matched a waited-for
  button from a read that caught it sliding in, so the wait for an
  item shown again ends only when it is at the same place in two reads
  in a row (`AndroidProposalTreeMatching.ShownPlaces`). The
  run at aa515b3 showed the check by swipe after the pass reading the
  tree after a fixed settle, when the page had turned and its text
  was hidden. The check now reads each input when its focus event
  arrives (`QuickSettleAsync`), starts when the page is still, waits
  for it to come round when too little time is left (`PageTime`), and
  is tried once more; a page that moves on again gives not tested by
  swipe (`PageMovedOnReason`, `PageTooShortReason`). A target that
  swipe or Tab reaches only while Android reports it as not visible
  gets the result `ReachedHidden`, shown as "Reached only while not
  shown", with the input, event and tree (`CreditHidden`). The
  run at e51b415 confirmed the check on the phone; `HiddenStop` now
  says when Android's bounds for a stop have no area. The
  tester's request names home by
  title and number and says where the phone is now. The next run walked
  the whole fixture graph. It showed that a click which closes a dialog
  arrives with no source node, so such a click is tied to a node only by
  its window, class and text matching one starting node that covers the
  point, and the report says so. It also showed that Android's lists keep
  input focus and move their selection with Tab, so the Tab pass counts
  an item selected inside the list that has input focus, reported as
  selection, not input focus. Because the companion reads a tree for
  focus but not for selection, the item also counts when the tree read
  before its selection event already shows it selected. The run after
  that showed the swipe pass could not reach the control it started on
  when that was the last stop, so the pass swipes right again after the
  left swipes until it returns to the starting focus. The next run
  showed a click whose source Android read while the screen slid away,
  with bounds below the display; it is matched the same way, by window,
  class and text, when the source's other fields agree with the node.
  The run at cdb5136 on the fixture's Overlays and Tabs screens showed
  that leaving a screen was checked only by window and package, so a
  panel or tab drawn in the same window was recorded as staying: the
  reachable panel stopped testing at the picture check, and the Details
  tab's change left the walk on a screen it could not name, so the
  tester was asked for home. A tap that keeps the window now compares
  the tree's shape, outside areas that move by themselves and controls
  that only expand in place, and treats the change as a new screen when
  it is an overlay or a tab, or did not just grow in place
  (`AndroidInWindow.Changed`, `Classify`). An overlay is a node named
  "Overlay N" under the screen it opened over; targets outside its panel
  are not tapped there, its passes record stops that reach the screen
  behind, and one tap is tried outside the panel. A tab is a node beside
  the tab selected before it, and the walk returns to that by tapping
  it, not by Back. The report adds a "Screen hierarchy" list.
  The run at 6adbd9b (2026-12-04) ended after 12 investigations that
  counted return visits, before the tabs and the bottom sheet. All
  content and time limits are removed; only guards against a run making
  no progress remain, and a screen's return visits end when one sends
  none of its remaining taps. Stop exploration reports what was tested,
  marked as stopped manually. The same run showed three faults, now
  fixed: the modal and reachable panels had one shape, so a screen's
  shape now marks nodes Android reports as not important for
  accessibility; the darkening measurement counted points under the
  status and navigation bars, which are now left out; and Close panel,
  whose tap removed it before Android could send its click, is now
  credited as closing its panel, observed from the tree.
  The run at 226348b (2026-12-04) made the modal panel and the bottom
  sheet overlays of their own and showed three general faults, now
  fixed. Android sends any state change of a view with a pane title,
  such as the panel's card losing input focus on Tab 2, as a window
  state change from that view
  (`View.notifyViewAccessibilityStateChangedIfNeeded` in the Android
  source), and the Tab pass stopped there. Such an event
  from the screen's own window, with no pane opened, closed or renamed
  in its change types and a source that is a pane of both the starting
  and current trees by class, bounds and pane title, is no longer a
  window change (`PaneStateChange`). The modal darkening layer, an
  unnamed full-window layer, had the key of the window's own
  containers, so every Explore by Touch point it covered was skipped
  and the swipe pass had no starting focus. A node whose key is not
  unique is now matched by its key and its place in the tree, the class
  and child position of it and each ancestor (`VisibleTree.Find`,
  `Places`). Back on the caught Back screen opened **Leave this
  screen?**, which was then never investigated, and the tester was
  asked for home. A Back on an app screen other than home that opens an
  app screen or dialog other than the one expected is now how that
  screen was found, so routes take the same Back again; an app screen
  or dialog not yet investigated that the phone lands on, with a route
  from home, is investigated where it is before the tester is asked
  (`PlaceAsync`); and a return where Back has gone elsewhere uses a
  control on the screen known to reach the screen below, when there is
  one.
  The run at eb1a9c9 (2026-12-04) walked every screen and dialog
  without the tester and showed two general faults, now fixed. Date
  and time was skipped as covered by motion: the first screen had slid
  back after Settings, the phone then only repeated its still picture,
  and recency of motion was measured from the picture's own time.
  Motion recency is now measured from the latest time the picture was
  shown, repeats included (`AndroidPreviewMotion.Detect`), and short
  term motion uses only pictures shown since a confirmed return
  (`InvestigationViewport.Returned`). Close panel on the reachable and
  modal panels was not credited, because text of the screen behind
  whose middle lies under the panel stayed after closing and was taken
  for a panel item. When the tree holds a node with the panel's
  bounds, the panel's items are the nodes below it (`PanelClosed`).
  The run at adb5190 (2026-12-04) credited Date and time and every
  panel's Close control and showed two faults with panels, now fixed.
  The tap outside the bottom sheet landed on the app bar, drawn above
  the darkening layer, and left the sheet open; the point is no longer
  on a later-drawn sibling of any node from the panel up to the root
  (`AndroidInWindow.DrawnAbove`). A vision target matched to the
  darkening layer was listed as on the screen behind and not tapped; a
  target whose node is the panel's own node or one of its ancestors is
  the panel's own (`AndroidInWindow.Holds`, `OnPanel`).
  The run at 5c36cdf (2026-12-04) held both fixes and listed one swipe
  stop as reached while not shown: its focus event had the button on
  screen, but the one tree read after it reported every node but the
  window's root as not visible, below the screen. A read that shows
  nothing of the window but its root (`BlankRead`) is no evidence of a
  stop off the screen when the focus event's source was visible inside
  the window; the stop is the event's, at its place
  (`FocusMatch.ReadUnshown`), for swipe and Tab alike.
  The same run reported repeated visual motion over 1 to 5% of every
  screen. It was TalkBack's speech output box, shown over the bottom
  of the screen with no window or event, changing within 0.3 s after
  each speech line began. Motion tiles now keep their change times
  (`AndroidPreviewMotion.ChangesAtSample`, from the short history or,
  for ongoing change, the activity record), and the picture check
  (`AndroidInvestigationPicture.Check`) takes TalkBack's speech start
  times: a tile whose every change came within 0.6 s
  (`SpeechLead`) after one is in step with the speech. It is left out
  of the check as before but reported in `SpeechOutputNotice`, not
  `MotionNotice`.
  The next run showed the speech output box sits over the navigation
  bar, which the check leaves out, and that most of the remaining
  notices were responses to the recorder's own input: press feedback,
  selection highlights, a panel's darkening layer fading and screens
  changing after a tap. The investigation now notes the phone time of
  each input it sends (`Sending`, `InputTimes`): the phone's start
  time for taps, Explore by Touch points, Tab requests and swipes, and
  the latest shown picture time for a Tab key, mode changes, returns
  and reopening. A motion tile whose every change came within 1 s
  (`InputLead`) after an input, and which never changed for longer than
  1 s without a pause (`InResponse`), is reported in
  `InputResponseNotice`, not `MotionNotice`. Speech is tried first.
  Every slide of a slide show is now a child screen of the screen it
  is shown on (`AndroidSlideChildren.cs`), named "Screen N, slide show
  S, slide K". Slides keep the parent's number and signature and are
  not counted as screens. After the parent's own investigation, a show
  stopped by its pause control is stopped again, and each slide is
  shown, by a control the parent's direct tap was seen to step it with
  (a slide change starting within 1 s), or by waiting for it, told by
  the picture (`AndroidSlideShow.ShownSlide`). The model's proposals
  inside the show's area only are then investigated by every pass. A
  screen a slide opens is the slide's child; its route shows the slide
  first. The show is started again at the end and checked to move. A
  slide seen again within 1 s of the recorder's input no longer closes
  the slide cycle. There is no swipe or scroll-action stepping, as the
  companion has no such input.
  Six general fixes followed a Dynamic Fixture run. A show control's
  tap counts only when Android's click is the control's
  (`IsControl`: its box in the window, or its text, description or
  label, as a toggle's words change); otherwise `OtherClickNote` is
  reported and the tap or step is dropped. A tap with no click and
  the app's toast within 4 s is `AppMessage`. Slides inherit the
  parent's quiet watch (`InheritedWatch`), with areas at least half
  inside the held show area (`HeldInside`) left out; their pause
  check and restart are skipped. `StartFocusAsync` gives the swipe
  pass a starting focus by Explore by Touch on up to 3 targets.
  `AndroidTabRecheck.cs` retries an unreached slide target from the
  stop before it once its slide shows. `AndroidReopenResult.Same`
  restores a tap's result when the screen is found again by
  signature.
  Two more general fixes followed the next run.
  `AndroidScreenSignature.Kept` also leaves out whole any container
  below the root that holds a node inside a moving area and a node
  Android reports as not visible, with no visible leaf outside the
  areas, so a pager's hidden pages at its edges do not change the
  shape as it turns; `AndroidInWindow.Changed`, `ReturnMismatch` and
  `AndroidNavigationGraph.Find` all use it. `AndroidQuietWatch
  .StoppedSentence` takes the away spans from `Left` and `Returned`:
  time away is not quiet, and an away span still open at the end of
  testing is reported as changes not watched after that tap.
  Seven more followed run 115204. `IsControl` also takes a click
  whose source's window-clipped bounds hold the control with a
  matching class; `ShowControlTapAsync` returns `ShowTap`, and a tap
  tied to another view still pauses when `HeldAsync` sees the area
  held; `LocateShowControl` takes the innermost unique node of the
  control's class and view id that holds its box.
  `AndroidSlideTracker` records `Starts` (motion after 300 ms still)
  and `Inputs`; `AndroidSlideShow.Rhythm` learns `AndroidSlideRhythm`
  from gaps with no input near them, and `InputCaused` and
  `MovedAgain` use it for step controls, slide showing
  (`run.LastMove`, `run.Unclear`) and the restart line.
  `AndroidFreshTrees.cs` asks the companion to read every window
  again (`RequestAccessibilityTreesAsync`) before a slide's discovery
  and before input inside a watched area, and takes a read that
  started after the picture with the area still until a later
  picture; no companion change is needed.
  Four more followed run 130522. `StartFocusAsync` takes the
  progress reporter, and when no target is shown it calls
  `SlideBackAsync` for the first target under a followed slide show
  before touching, with a reason when the slide is not shown again.
  `Inherit` calls `InvestigationViewport.FollowedFrom` with the
  slide's start and the held area, and `SlideBackAsync` counts quiet
  from `QuietSince`, the later of the item's `LastChange` and that
  start, unless the item lies in the held area. Each item's
  `LastChange` goes to the slide tracker as seen: set to the slide's
  start, it counted the still time before the first change seen as a
  gap inside a transition, so a show turning every 2 s never settled
  again. `SlideBackAsync` also returns when the followed item has been
  still for `StopAfter(period)` from `QuietSince`. The Explore pass uses `QuickSettleAsync` inside
  an area where `MostlyMoving` holds, finishing when a verified focus
  holds the touched point. `TabToShownAsync` sends `TabKeyAsync` one
  key at a time until `Focused` is the stop before the target, up to
  twice the order's length, counting stops not in the order.
  Three more followed run 211916. `AndroidSlideTracker` holds a
  counted motion as `RunPending` and `EndRun` adds its start only when
  the area's picture after it is not `Same` as before it, so a
  highlight, a press or its clearing is not in `Starts` and not in the
  rhythm. `ShowSlidePictureAsync` watches the area from the tap's
  start for `StepResponse` (`AndroidInvestigationPicture.InputLead`,
  1 s), before the settle wait; a change with `run.LastMove` still
  zero on a show free to move is unclear and the control is tried
  again; a change is a step only when `StillSlideAsync` then shows a
  kept slide other than the one before the tap, and one that shows
  the same slide drops the control. `RewriteSlideShowNotes` writes
  each parent's `SlideShowNotes` again from `_noted` when the
  exploration ends, and `ShowNotes` says which suggested controls the
  slide run confirmed, dropped or did not try.
  Stage 3 is activation by TalkBack and keyboard as edges of their own.
  The next work on complete screens, changes without input, modals,
  Android widgets and selectors, screens, states, overlays and
  recovery, screen understanding and form fields is planned in
  [Live Android investigation: complete screens and screen understanding](android-screen-understanding-plan.md).
  Its stage 1 fixture is the separate dynamic fixture app
  (`android/dynamic-fixture/README.md`), whose one screen changes without
  input in known ways. Stage 1 is built: a 5 second quiet watch before
  the first input on each screen keeps the nodes and picture regions
  that change by themselves out of attribution and the picture check,
  reports their live region, TalkBack speech and announcement events,
  and makes a window that appears without input its own exploration
  node, with the interrupted screen investigated again once
  (`AndroidQuietWatch.cs`). Its first phone run, on 2026-12-01, found
  four faults, since fixed: a proposal whose words changed is matched
  again by its place, TalkBack reading text on focus is not speech of a
  change, the interrupting window is listed for review on the second
  investigation, and a last tap that goes back up finishes the screen.
  A second phone run is still to come. The stage 1 extension for slide
  shows is built and unit tested: each moving item is followed for the
  rest of the screen's testing, its slides are taken after a settle time
  of 1 to 3 seconds and compared by picture until the cycle closes, a
  matched pause control is checked by its effect and tapped again, the
  focus hold under Explore by Touch says whether it moves on while
  TalkBack's focus is on it, and slides whose words are not in the tree
  are listed for review (`AndroidSlideTracker.cs`,
  `AndroidSlideShow.cs`, `AndroidSlideShowInvestigation.cs`).
  Stage 2 of that plan makes every slide a child screen of the screen it
  is on, investigated with the model first, whether or not its part of
  the tree has nodes, because a slide built as a picture can still show
  a call to action. The Dynamic Fixture's screens for it are built: a
  carousel that can be paused and stepped, with a real button on one
  slide and a drawn button with no node on another, and a pager that can
  only be stepped and keeps its hidden pages in the tree.
  A screen that comes back showing another slide is found again: when
  its signature matches no screen exactly, it is matched in the same
  window with the nodes inside the areas its quiet watch found moving
  left out (`AndroidNavigationGraph.cs`, `AndroidScreenSignature.cs`).
  A slide show's comparison leaves out picture points on or near nodes
  beside it, takes a change in at most a tenth of the area while a
  slide is settled as an outline or ripple, takes pictures differing in
  at most half the area as one slide, counts a slide first seen after
  the cycle closed, and counts for the pause check only a transition
  that started more than 0.3 seconds after the tap
  (`AndroidQuietWatch.SlideItems`, `AndroidSlideTracker.cs`,
  `AndroidSlideShow.cs`, `AndroidSlideShowInvestigation.cs`).
  Each slide's text is the last tree read while it was shown; an item is
  followed only with at least 4 comparable tiles inside it; changes in
  a window behind the one under test, outside its nodes, are taken as
  the screen below showing through and left out; a tap that leaves the
  screen pauses the slide show until the return; and swipe and Tab
  stops on nodes Android reports as not visible on screen count as
  stops and are listed for review (`AndroidQuietWatch.cs`,
  `AndroidSwipeInvestigation.cs`, `AndroidInvestigationSummary.cs`).
  Stage 3 of that plan, scrolling, has its fixture built ahead of any
  recorder code: the separate long screen fixture app
  (`android/long-screen-fixture/README.md`), a page several screens
  long under fixed bars with a sideways row of cards and a slide show
  cut by the first screen, and screens with a recycling list, a feed
  that loads more without end and a list that comes round.
  Its first recorder slice adds companion protocol 13, one accessibility
  scroll action or Show on screen sent to a node named by its child
  positions, class, view id and bounds, and one slow drag held before
  lifting, with the recorder's search for scrolling containers and its
  check, from the trees, that a step moved the content
  (`AndroidScrollContainers.cs`).
  Its second slice maps each screen on Explore app's first visit before
  any testing input: the main container is stepped back to its start,
  forward until a step does not move it or brings nothing new, and back
  to the start, with the slow drag tried when the action is not seen to
  move it, and the screen is then tested from its start
  (`AndroidScreenMapping.cs`). Mapping input is setup, not test
  evidence; only the first segment is tested so far.
  Its third slice tells endless lists apart by what keeps arriving, not
  by length: each step's items are compared by shape and words with
  those mapped already, growth is read from the tree and Android's
  scroll events, a list whose items come again in the same order has
  come round, and the complex vision model is asked about the segment
  pictures only when the tree shows more of the same kinds and growth,
  or the items have no words (`AndroidEndlessLists.cs`,
  `AndroidListVision.cs`).
  Its fourth slice lets TalkBack swipes and Tabs scroll the mapped list
  without stopping testing, steps the list back to its start before
  each touch method and at the end, ends a forward pass on a list that
  keeps loading at the first item mapping never saw, and finds a
  screen again with its list scrolled when the list shows an item
  mapping saw there (`AndroidScreenInvestigation.cs`,
  `AndroidNavigationGraph.cs`).
  After phone run 092252, mapping reads a step that pulls the list past
  its edge from Android's scroll positions and re-reads the tree once
  it settles, stops a way back that moves the list the other way, and
  watches the end of a list with no input for growth; testing re-reads
  a tree taken while the list still scrolls, lists for review an input
  after which the list moves on, and scrolls the list back when testing
  stops (`AndroidListMotion.cs`, `AndroidScreenMapping.cs`,
  `AndroidEndlessLists.cs`, `AndroidScreenInvestigation.cs`).
  After phone run 111207, a step counts as a pull only when the list was
  in range before it, the start is the tree read once the motion
  settled, the map says how far the items shifted when the way back
  ends at the edge, and a toast shown less than 4 seconds after another
  from the app is reported without being tied to the tap
  (`AndroidScreenMapping.cs`, `AndroidQuietWatch.cs`).
  After phone run 115300, a thin strip along a list's edge that changes
  only after the list scrolled is taken as its scrollbar, not a moving
  item; a moving area's change that comes with a TalkBack focus move or
  a list scroll after input is the input's, not a slide; the return to
  where testing began steps forward or back by Android's first item in
  view; and a list that moves on after the recorder's setup scroll back
  is listed for manual review (`AndroidQuietWatch.cs`,
  `AndroidSlideTracker.cs`, `AndroidScreenMapping.cs`).
  After phone run 124537, the mapped list's items seen whole in trees
  that passed the scope checks during testing count with mapping's for
  recognising the screen; a screen not found before with the shape of a
  known screen with a mapped list has its list scrolled back to the
  start before the tester is asked, and the request says what was seen;
  a scroll up to half a second before a scrollbar's appearance counts
  for it; and the stop after a return whose way turned says the steps
  went past where testing began (`AndroidScreenInvestigation.cs`,
  `AndroidNavigationGraph.cs`, `AndroidAppExploration.cs`,
  `AndroidQuietWatch.cs`, `AndroidScreenMapping.cs`).
  After phone run 134303, no step is sent towards a list's start when
  its first item is in view and it offers to scroll forward but not
  back; the rest of a way back from less than a whole step is a slow
  drag measured from the tree, not a scroll step that could reach the
  edge with distance to go; the return before keyboard testing or
  direct taps comes after TalkBack is switched off, so the drag can be
  sent, and stops with the reason where it cannot; and the run-on note
  says when a list thrown back fits Android's list code
  (`AndroidScreenMapping.cs`, `AndroidScreenInvestigation.cs`).
  After phone run 151419, a step back that leaves the list showing it
  is at its start is the start found, not a list that comes round; and
  focus stops with the same words as another node are told apart by
  their item of a scrolling list, from its row or its words, not by
  where they are on screen, with the Tab recovery note saying what was
  seen (`AndroidScreenMapping.cs`, `AndroidScreenInvestigation.cs`,
  `AndroidTalkBackExploration.cs`).
  After phone run 155832, the picture check brings the reference of a
  moving area up to date only where it compared it, so a list scrolled
  during testing and left out of the check is compared with how it
  looked at the start once it is back (`AndroidPreviewMotion.cs`).
  After phone run 165657, a scroll event from the mapped list counts as
  a scroll only when the list moved: one with no scroll distance whose
  tree, read after it, shows the list's items where they were is
  listed in the report and not taken as a scroll; and the list question
  tells the model its limits, with the report naming the one an answer
  broke (`AndroidScreenInvestigation.cs`, `AndroidEndlessLists.cs`).
  After phone run 173541, such an event judged only on a tree read
  before it waits for a fresh tree, asked for from Android, before it
  counts as a scroll; and the recorder's own scroll of the list back
  to its start is not taken for video or animation, since short-term
  motion is judged again from the pictures after it
  (`AndroidScreenInvestigation.cs`, `AndroidLivePreview.cs`).
  After phone run 182222, each direct tap waits, with no input, until
  the app's last toast has had time to go, so a toast the tap brings
  is shown at once and tied to it; the waiting stops when the app
  shows more toasts than the taps sent (`AndroidQuietWatch.cs`,
  `AndroidScreenInvestigation.cs`).
  Only events with the class name Android's own toasts give,
  `android.widget.Toast`, are waited for or judged as held back; other
  toast-named events are reported with their class. The toast time is
  the longer of 3.5 s and the phone's Time to take action setting, and
  about 0.5 s, and the project's longest toast wait caps the wait
  (`AndroidQuietWatch.cs`, `ProjectSettingsWindow.cs`).
  After a phone run on a real transit app, a container that Android
  lists in another place among its parent's children after a step is
  found again by its class and view id, when only one node in the
  window has them, and named by its new path, rather than taken as lost
  (`AndroidScrollContainers.cs`). A mapping step that moves the
  container's items while Android's events arrive with no scroll event
  from it is taken as a change of layout, such as a panel that slides:
  mapping stops and the screen is brought back to how it was first
  seen, by measured drags or steps, or the report says why not
  (`AndroidScreenMapping.cs`).
  After phone run 221800, a step's movement is measured by Android's
  item positions where they can be trusted, rather than by words that
  can come round again in a looping list (`AndroidScrollContainers.cs`).
  After phone run 100245, words are not used where the positions can be
  trusted even when no item is in view on both sides of a step, and
  measured drags end after two that bring the items no closer than the
  closest yet (`AndroidScrollContainers.cs`, `AndroidScreenMapping.cs`).
  After phone run 125910, the Tab pass and right swipes end on a list
  whose content mapping found repeating, at the first item at a
  position mapping never saw with words it saw
  (`AndroidScreenInvestigation.cs`, `AndroidSwipeInvestigation.cs`).
  After phone run 140135, Tab, swipe and Explore by Touch stops in a
  list's items are credited by Android's item positions where they can
  be trusted (`AndroidScreenInvestigation.cs`).
  After phone run 150017, a stop on the mapped list is told apart by
  its item's Android position, where mapping saw and trusted it, rather
  than by words that a card further along can share
  (`AndroidScreenInvestigation.cs`).
  After phone run 160402, a drag back that goes past teaches the next
  by how much, a stop by hand during that return says so in the
  status, and mapping says a list comes round where a step brings only
  known words at row numbers not seen before
  (`AndroidScreenMapping.cs`, `AndroidScreenInvestigation.cs`,
  `AndroidEndlessLists.cs`).
  A mapped screen's segments are then stitched into one tree, placed by
  the items matched across steps or by Android's scroll distance, with
  bars kept once (`AndroidScreenStitch.cs`), and their pictures are
  joined at the same places and checked where they overlap
  (`AndroidStitchedPicture.cs`).
  After phone run 190515, mapping steps a list forward by measured slow
  drags that leave an item in view whole on both sides of each step, so
  the segments can be placed, with the scroll action for a list that
  takes no drags, and a loading row the edge cut is seen giving way by
  its words (`AndroidScreenMapping.cs`, `AndroidEndlessLists.cs`).
  After phone run 213914, nodes drawn over a list's box, as an app's
  bars are, are left out of each segment's picture and drawn once, at
  the list's start or after its content (`AndroidScreenStitch.cs`,
  `AndroidStitchedPicture.cs`).
  After phone run 095805, mapping goes on past the judgment that a list
  loads more until every item it had loaded then has been in view, and
  every view of the list that testing scrolled to is stitched on after
  mapping's segments where it reaches further (`AndroidScreenMapping.cs`,
  `AndroidEndlessLists.cs`, `AndroidScreenStitch.cs`,
  `AndroidScreenInvestigation.cs`, `AndroidAppExploration.cs`).
  After phone run 112844, the last item loaded at that judgment counts
  as seen only when shown whole and clear of nodes drawn over the list,
  or passed, and targets after a list judged to keep loading are checked
  by Explore by Touch and a swipe back; after phone run 124852, focusable
  ones are checked by Shift+Tab keys, which go round the Tab order to its
  end, and views testing scrolled to are also placed against views read
  after them (`AndroidEndlessLists.cs`, `AndroidAfterListChecks.cs`,
  `AndroidScreenStitch.cs`).
  Otherwise the run stops on scrolling, lost evidence or physical input
  and does not replay the screen. It temporarily changes only the recognized
  TalkBack service, verifies restoration or reports a warning, and does not
  overwrite separate settings changes or restore app state. Paired markers
  summarize stages; the copyable per-proposal report remains live and is not
  automatically filed under playback Checks. The report opens with a
  summary for quick review: per-method counts of reached targets and of
  taps that produced an Android click on the matched control, a **Needs
  manual review** list grouped by TalkBack (swipe or Explore by Touch),
  keyboard Tab and direct touch, then a **Looks like a control, but
  isn't** group, and a results table with one row per vision target and
  one column per method. A target is in the look-alike group when its tap
  outcome is no response and the tree read just before each tap shows no
  visible node with a touch action (click, long press, context click,
  checkable or editable) at the tapped point. It stays in the method
  groups too, and a short note says it may be a control that does not work
  or something that should not look like a control. A count line gives how
  many targets are in the group. The summary reads outcomes
  recorded per target as each observation is made, not the report text.
  Reach outcomes are reached, unclear, not reached, no tree match, skipped
  and not tested; touch outcomes are click on the matched control, click
  on another control, opened another screen or app, picture change only,
  unclear, no response, skipped and not tested. A target sampled more than once keeps its strongest
  outcome. Swipe and Tab stops are credited only to a unique matched node,
  so an unmatched target reads "no tree match", and a target is "not
  reached" only when that pass ran to its own end; otherwise it is "not
  tested". **Save report...** (Ctrl+S) writes the finished report, built
  from the same blocks as the window, as a Word document through the
  shared Word writer: headings, a captioned table whose header row repeats
  on each page, and the outlined screenshots embedded as pictures at their
  on-screen width with text alternatives. The summary starts on page 1,
  with no table of contents or heading numbers; an exploration report's
  Word document has a table of contents over Heading 1 to 3 and headings
  numbered by Word's heading styles. It does not prove completeness
  or negative reachability and does not test screen-reader activation,
  off-screen targets or long presses.
- **Player.** The phone's frame takes the desktop's place, fitted to the
  height of the frame area.
- **MP4 export.** Uses the phone's frames as the picture. The export
  already shrinks a frame to fit within 4096 by 2304 with its shape kept
  ([MP4 export](mp4-export.md), "Encoding"), so a portrait phone picture
  is exported at about 1035 by 2304.
- **Secure windows** are expected to record as blank (design, "Limits").
- **Target test.** Start an Android recording, open three apps on the
  phone, stop. In the player the phone's screen shows each app as the
  time bar moves, upright and filling the frame's height. Rotate the
  phone during a second recording; the player shows the landscape
  picture after the rotation.

- **Built, step 3a (2026-11-08).** `ScrcpyProtocol` reads the codec id,
  session packets and packet headers; `ScrcpyLink` pushes the server,
  opens the reverse tunnel, starts the server through a long-running adb
  shell, waits up to 15 seconds for the phone to connect (or for the
  server to stop, quoting the last three lines of its log), then removes
  the reverse tunnel, as scrcpy does once connected. The server's own
  output is kept as `android/scrcpy-server.log`.
  `AndroidScreenCollector`, `android.screen`, starts after the companion
  and stops before it. It writes each packet to `android/screen.h264` as
  received, with its SHA-256 recorded as it is written, and records on
  `graphics.android.video` a `video-stream` event (server version, codec,
  bit rate, path), a `video-session` event for each capture session
  (width, height, byte offset) and a `video-packet` event for each packet
  (session, byte offset, size, phone time, configuration and key frame
  flags, and the time the recorder received it).
  - **Placing packets.** scrcpy sends the encoder's presentation time
    unchanged
    ([scrcpy 5.0.1, Streamer.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/device/Streamer.java),
    `writePacket`). The encoder is fed by a surface, so that time is
    the frame's timestamp from Android's graphics system, not one scrcpy
    sets. That it is on CLOCK_MONOTONIC, the clock the companion
    samples, is an inference, not checked. The collector's status shows
    the median delay from the mapped phone time to the time the packet
    arrived, so a wrong clock shows as a delay far from tens of
    milliseconds, or below zero. Packets are mapped through the
    companion's clock
    fit; times are held non-decreasing, flagged `clock-fit-held` where
    one is held. Without the phone's clock (companion not reached within
    3 seconds of the start), each packet is placed by the time it
    arrived, with the `receipt-time-stamp` flag. Session and
    configuration packets have no presentation time and are placed at
    the next picture packet's time, with the `next-packet-time` flag.
  - **Size.** scrcpy rounds the picture's width and height down to a
    multiple of the phone's H.264 encoder's alignment
    ([scrcpy 5.0.1, SurfaceEncoder.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/video/SurfaceEncoder.java)),
    not known for the Pixel, so the stream may be a few pixels smaller
    than 1080 by 2404. Each session records the size sent.
  - **Status.** "Phone screen:" with the number of packets, megabytes,
    the size, the number of capture sessions when there is more than
    one, and the median delay.
  - **Failures.** A server that cannot start, or a stream that ends
    during the recording, is recorded as `video-unavailable` and marks
    the collector Degraded; the recording goes on, as with the
    companion. A stream that closes is reported as "the phone was
    unplugged, adb stopped, or scrcpy's server on the phone stopped",
    as adb cannot tell them apart (test 19). A reason quotes up to three
    of the server's last warnings, errors or lines with no level, not
    its INFO lines.
  - **Storage.** Migration 0039 adds `android_video_streams`,
    `android_video_sessions`, `android_video_packets` and
    `android_video_unavailabilities`. The payload validator checks that
    a packet has no presentation time exactly when it is a configuration
    packet.

- **Built, step 3b (2026-11-09).** `PhoneFrames` makes the frames while
  the stream is recorded. The collector flushes each packet to
  `android/screen.h264` and passes its place to `PhoneFrames`, which
  reads the packet back from the file, so a decoder that falls behind
  holds only the packets' places in memory, never their bytes. At Stop
  the collector waits for the frames still to be made before the
  recording is completed.
  - **Decoding.** One thread decodes in order, as H.264 needs.
    `MediaFoundationH264Decoder` uses Windows' H.264 decoder in software,
    with NV12 out and low latency asked for, through its function
    tables, as the MP4 export calls Media Foundation. A configuration
    packet's bytes go to the decoder with the next picture packet. Each
    capture session gets a new decoder, as its size and parameter sets
    differ; the old one is drained first, so no picture is lost at a
    rotation. Each packet's tag goes in as the sample time, and each
    picture out is matched to its packet by it.
  - **Picture.** The decoder pads the picture to whole 16-pixel blocks
    (1088 by 2416 for 1080 by 2404), so each picture is cut to its
    session's size from the top left. It is compared with the picture
    before in every byte, and written only if it differs. It is
    converted to 8-bit RGB with the matrix and range the decoder reports
    from the stream; each 2 by 2 block of pixels takes its own colour
    sample, not one blended from its neighbours (`chromaUpsampling`
    `nearest`). If the decoder reports no matrix or range, BT.709
    limited range is used, the Pixel's, and the frame is flagged
    `colour-assumed`.
  - **PNG.** Written with the Up filter and zlib at its fastest level,
    which changes only the file's size, by up to four workers at once
    (half the processors), with the records given in order. Each file is
    written under a temporary name and renamed when complete, and its
    SHA-256 recorded.
  - **Record.** `device-frame` on `graphics.android.frames`, at its
    packet's session time, phone time, uncertainty and clock mapping,
    with the packet's flags and `compressed-on-phone`. The payload gives
    the path, size, session, the packet's byte offset and phone time,
    the PNG's length, pixel format, matrix, range, chroma upsampling,
    the decoder, the decoder's padded size, the number of pictures the
    same as the frame before it, and the session time the PNG was
    complete, so its delay behind the packet can be read.
  - **Failures.** If Windows' decoder cannot be made (an N edition of
    Windows without the Media Feature Pack) or fails, or a frame cannot
    be written, frames stop, `frames-unavailable` gives the reason once,
    the collector is Degraded with "The phone's frames stopped being
    made: <reason> The phone's screen is still recorded as a video
    stream.", and the stream goes on being recorded.
  - **Status.** The "Phone screen:" line adds the number of frames, and
    "(N packets waiting to be decoded)" while decoding is behind.
  - **Storage.** Migration 0040 adds `android_device_frames` and
    `android_frame_unavailabilities`.
  - **Checked on the development PC (2026-11-09).** A check program fed
    test 18's stream (237 packets, 13 portrait and 222 landscape
    pictures) through `PhoneFrames` with Windows' decoder. It made 235
    frames in 1.9 seconds, 24 processors and four workers; decoding took
    5.7 ms a picture (median, largest 22.3 ms). The decoder reported
    BT.709 and limited range, and padded the pictures to 1088 by 2416
    and 2416 by 1088. The first portrait and the hundredth frame are byte
    for byte the same files as those made by the same conversion from
    FFmpeg's decoding of the same pictures, so Windows' decoder gives
    FFmpeg's pixels exactly. Against FFmpeg's own conversion to RGB
    (BT.709, limited range, nearest), no value differs by more than 3.
  - **Repeats are not copies.** No picture of test 18 was the same as
    the one before, so none was left out. When the screen stops
    changing, the Pixel's encoder sends a picture every 100 ms for about
    a second. The first of these differ from the one before in tens of
    thousands of samples or more, the last ones in 768 to 1,784 samples
    by 1 level, which suggests each refines the last; that is an
    inference from the pixels, not documented. Each is kept, as a rule that ignored small
    differences could also miss a small change on the screen.
  - **Disk use.** Test 18's 235 frames take 146 MB, 0.62 MB a frame on
    average: 2.4 to 3.0 MB for a detailed portrait screen, 0.17 to 0.6
    MB for the landscape pictures. While the screen moves the phone
    sends up to 120 pictures a second (8 ms apart in test 18), so
    scrolling a detailed screen can use well over 100 MB a second, and
    the check made frames at about 125 a second. Both are measured again
    on the Pixel in tests 21 to 23 before any limit is considered.
  - **Measured on the Pixel, and decided (2026-11-09).** In test 21,
    3,080 frames from about 76 seconds of scrolling took 2,244 MB,
    against 26.5 MB for the stream, and decoding kept up. Decided by the
    owner: the frames stay as step 3b makes them, with no limit on how
    many and no harder compression. Disk space is cheap and plentiful,
    and temporary folders of 100 GB are not a problem. Not every picture
    of the stream gets a frame: a picture the same in every byte as the
    one before gets none, and the phone sends no pictures while its
    screen is still. On the Pixel, though, no picture has yet been the
    same as the one before, so in tests 18 and 21 every picture the
    phone sent got a frame. Evidence for analysis uses only what
    differs, as for the desktop.

- **Built, step 3c (2026-11-09).** The player and the MP4 export show
  the phone's frames.
  - **Which frames.** The playback index keeps the `device-frame`
    events, and its version is now 20, so a recording made with step 3b
    has its index derived again when it is opened; the player's status
    line then ends "The recording file's playback index is version 19".
    A recording with desktop frames shows them, as before. One with no
    desktop frames and some phone frames shows the phone's
    (`SessionFrameSource.Phone`). A recording has one or the other
    today, as a recording's target is the desktop or the phone; if one
    has both, the desktop's are shown.
  - **Player.** The phone's frame takes the desktop's place, drawn as
    large as fits the frame area with its shape kept, so a portrait
    picture fills the area's height and a landscape one its width. The
    Frames filter and the timeline's frame lane include the phone's
    frames. A screen reader hears the picture as "Recorded phone screen
    frame", with "Phone frame N of M" and its time. A recording with no
    frames of either kind says "This recording contains no desktop or
    phone frames."
  - **MP4 export: size.** The phone's pictures change shape when it is
    turned, so the export is as wide as the widest picture and as tall
    as the tallest, made smaller to fit within 4096 by 2304 with its
    shape kept. Each picture is drawn as large as fits, centred on black.
    A recording that stays portrait exports at 1034 by 2304; one turned
    on its side exports at 2304 by 2304, a portrait picture filling the
    height and a landscape one the width.
  - **MP4 export: rate.** 60 frames a second, fixed. The desktop's rate
    comes from its frames' usual spacing ([MP4 export](mp4-export.md),
    "Timing of the picture"), but the phone sends pictures only when its
    screen changes, up to 120 a second while it moves and none while it
    is still, so their spacing has no usual value. Each picture is shown
    from the video frame nearest its time, within 8.3 ms. Of pictures
    less than a sixtieth of a second apart, only the last before each
    video frame is shown; the recording's PNG files and stream keep them
    all, and the export window says so.
  - **Checked (2026-11-09).** In the Linux build environment the
    solution builds with no warnings and the tests pass, 4 of them new:
    the phone's frames replace the desktop's, the desktop's win when
    both are present, the export's size for both shapes, and the
    phone's frames kept by the playback index and shown. On the
    development PC a check program opened test 23's recording
    (`20261109-153003-26acc41259cf41d6a09c4f7f78e3990f`, 131 frames,
    18.7 seconds) with the recorder's own code: frames from the phone,
    tall from 1.590 seconds, wide from frame 14 at 6.076 seconds, tall
    again from frame 83 at 15.656 seconds. Of its 131 pictures, an
    export would show 69 at 30 frames a second, 89 at 60, 110 at 90 and
    128 at 120. Its pictures are 4.2 ms apart at the least and 8.6 ms
    at the median.
  - **Checked at 60 and 120 a second (2026-11-09).** The check program
    saved the recording at 2304 by 2304 with Windows' encoder, the
    graphics card's and the software one, at 60 and at 120 frames a
    second. All four were saved: 16.1 and 16.0 MB in 16 seconds at 60;
    14.6 and 21.5 MB in 25 to 26 seconds at 120. FFmpeg reads them as
    H.264 High profile, level 5.2 at 60 a second and level 6.0 at 120,
    with 1,125 and 2,249 frames, and decodes them without errors.
    Windows decoded six moments of each through `Windows.Media.Editing`
    on the development PC. Microsoft documents its decoder only up to
    level 5.1
    ([Microsoft, H.264 video decoder](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-decoder)),
    so both levels are past what is documented, and level 6.0 further
    past it; that other players and phones play level 6.0 is not
    checked. Decided by the owner on 2026-11-09: the phone's export
    stays at 60 frames a second, level 5.2, though 120 would show almost
    every picture.
  - **Tested on the Pixel (2026-11-09).** Tests 24 to 28 of the
    validation plan passed, with the installer built from `697f624`:
    test 23's recording shown upright in both shapes in the player and
    in its MP4, and a recording of three apps played back in order.
    Slice 3 is complete.

### Slice 4: the phone's sound

- **Steps.** The slice is built in three steps, each tested on the Pixel
  before the next: 4a stores the sound with its times, shows its level
  and the quiet message while recording, plays it on the PC, and adds the
  PC's microphone; 4b gives it a "Phone sound" lane and slider in the
  player and makes the MP4 export treat it as the system sound; 4c raises
  the phone's Accessibility volume as the recording starts. The owner
  chose on 2026-11-09 to build 4c before 4b. Playing the sound on the PC and recording
  the PC's microphone are in the design ([Recording an Android
  device](android-recording.md), "Device sound", and the owner's answer
  "phone plus PC's mic") but were missing from this slice until 4a.
- **Stored.** The audio socket gives raw PCM at 48 kHz, two channels,
  16 bits
  ([scrcpy 5.0.1, AudioConfig.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/audio/AudioConfig.java)).
  It is written to `audio/device.wav`, with an `audio-buffer` event per
  packet on `audio.device`, giving the byte offset, length and phone time,
  and the session time from the mapping. The export's sound placement
  (`AudioPlacement`) then places it from those times without change.
- **Level.** While recording, the recorder shows the phone sound's level.
  If sound is present but its loudest moments stay low, it shows "The
  phone's sound is very quiet. Raise the phone's Accessibility volume
  now." The threshold is set from check 1: a loudest half second of 2.9%
  of full scale was too quiet to use, and 32.0% at about 80%
  Accessibility volume was usable.
- **Volume over adb.** Settled from Android's source, step 4c: adb's
  shell cannot set the Accessibility volume, but the companion app can.
  Android's shell has `media_session volume --stream <n> --get` and
  `--set`
  ([AOSP, VolumeCtrl.java](https://github.com/aosp-mirror/platform_frameworks_base/blob/1cdfff555f4a21f71ccc978290e2e212e2f8b168/services/core/java/com/android/server/media/VolumeCtrl.java))
  and `cmd audio set-volume`
  ([AOSP, AudioManagerShellCommand.java](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/services/core/java/com/android/server/audio/AudioManagerShellCommand.java)).
  Both reach the audio service's `setStreamVolume`, which ignores a
  change to the Accessibility volume, with only a warning in the log,
  unless the caller holds `CHANGE_ACCESSIBILITY_VOLUME` or is an
  accessibility service that is on (`canChangeAccessibilityVolume`,
  [AOSP, AudioService.java](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/services/core/java/com/android/server/audio/AudioService.java)).
  The shell does not hold that permission
  ([AOSP, Shell's AndroidManifest.xml](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/packages/Shell/AndroidManifest.xml)).
  Every accessibility service that is on is given that right
  (`updateServicesLocked`,
  [AOSP, AccessibilityManagerService.java](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/services/accessibility/java/com/android/server/accessibility/AccessibilityManagerService.java)),
  so the companion app sets it. That setting it during the capture
  changes the captured level, as the volume keys do
  ([scrcpy issue 3790](https://github.com/Genymobile/scrcpy/issues/3790#issuecomment-1472079314)),
  was seen in test 30: the level fell from 36% to 14% when the owner
  moved the volume. That Android accepts the companion's change on the
  Pixel was checked by tests 33 to 36 on 2026-11-10: it raised 5 of 15
  steps (33%) to 12 of 15 (80%).
- **Player and export.** The phone's sound takes the system sound's place,
  labelled "Phone sound", with its own volume slider. The MP4 export
  treats it as the system sound, as the design says.
- **Target test.** Record 20 seconds while swiping through the Home
  screen with TalkBack on, raising Accessibility volume to about 80%
  during the recording. The level shown in the recorder rises after each
  swipe, and the quiet message goes once the volume is raised. In the
  player the timeline has a "Phone sound" lane across the whole
  recording, and the volume panel has a "Phone sound" slider. Steps 4a
  and 4b split this test in two.
- **Built, step 4a (2026-11-09).**
  - **Server.** The server is started with `audio=true`,
    `audio_codec=raw` and `audio_source=output`. It connects the audio
    socket after the video socket
    ([scrcpy 5.0.1, Server.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/Server.java)),
    so `ScrcpyLink` accepts two connections in that order, removes the
    reverse tunnel after both, and stops the server's adb shell only
    when both are closed. The audio socket starts with a codec id, sent
    once the phone has started capturing, or 0 if it could not capture,
    or 1 for another error, and then a 12-byte header and up to 4096
    bytes (1024 sample frames) per packet
    ([AudioRawRecorder.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/audio/AudioRawRecorder.java),
    [Streamer.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/device/Streamer.java)).
    When the recorder closes the audio socket, the server stops
    capturing the sound, the phone plays its own sound again, and the
    screen goes on: the server treats a closed audio socket as expected
    and not as an error that ends it (AudioRawRecorder.java).
  - **Collector.** `AndroidSoundCollector`, `android.sound`, starts
    after the screen collector and stops before it. It writes each
    packet to `audio/device.wav` as received and records on
    `audio.device` the desktop audio collector's events:
    `audio-stream-started` at the first sample's time, an
    `audio-buffer` per packet (byte offset, sample frames, placed time,
    estimated first sample time), and `audio-stream-stopped` with the
    totals and the loudest sample. Each buffer also keeps the phone time
    as sent (`presentationMicroseconds`) and the time the recorder read
    it (`receivedAtNanoseconds`), so its placement can be checked again
    later.
  - **Times.** The server times each packet by Android's audio timestamp
    on the monotonic clock
    ([AudioRecordReader.java](https://github.com/Genymobile/scrcpy/blob/a60891aea193d92e7e5c3942700eca63f9d19a5f/server/src/main/java/com/genymobile/scrcpy/audio/AudioRecordReader.java)),
    the clock the companion app samples, so a packet is placed through
    the companion's clock fit, flagged `phone-audio-time`. That the time
    is that of the packet's last sample is inference: the server reads
    the timestamp just after reading the packet. The status's median
    delay from phone to recorder is how this is checked on the Pixel.
    With no clock sample within 3 seconds of the codec id, packets are
    placed at the time they were read, flagged as such.
  - **Level and message.** `PhoneSoundLevel` keeps each packet's
    loudest sample for 10 seconds. The status line reads, for example,
    "Phone sound: 512 packets, 2.1 MB, loudest in the last 10 seconds
    32% of full scale, median delay from phone to recorder 15.2 ms,
    playing on Speakers (Realtek(R) Audio)." When sound is present but
    its loudest sample in the last 10 seconds is below 10% of full
    scale, the collector's health reason is the quiet message, which the
    app announces once; it goes when the level passes 10%. Exact silence
    gives "silent in the last 10 seconds" and no message, as TalkBack is
    silent between swipes. The 10% is a choice between check 1's 2.9%,
    unusable, and 32.0%, usable; it has not been tried at other levels.
    Below 10% the level is shown with one decimal.
  - **Played on the PC.** `audio_source=output` "disables playback on
    the device"
    ([scrcpy, audio.md](https://github.com/Genymobile/scrcpy/blob/master/doc/audio.md)),
    so each packet is also played on Windows' default playback device
    (`WasapiPhoneSoundOutput`, shared mode, 60 ms latency). When more
    than 250 ms is waiting to be played, as after a pause in the
    packets, it is dropped so what is heard does not drift behind the
    phone; the recording keeps every packet. If the PC cannot play it,
    the status ends "not played on this PC:" with the reason, and the
    sound is still recorded.
  - **PC microphone.** A recording of the phone also records the PC's
    default microphone, with the desktop's audio collector set to the
    microphone only, whether or not the microphone box is checked. As
    for the desktop, a PC with no working microphone cannot start the
    recording.
  - **Failures.** If the screen stream did not start, if the phone could
    not capture its sound, or if the sound's connection closes during the
    recording, the collector reports itself degraded with the reason,
    records an `audio-stream-error`, and the recording goes on without
    the sound.
  - **Player and export.** Built in step 4b, below.
- **Built, step 4c (2026-11-09).**
  - **Decision.** The owner decided on 2026-11-09 that the recorder sets
    the Accessibility volume itself, as check 1 found TalkBack usable at
    about 80% and every recording needs it, and that it is left at that
    level when the recording ends.
  - **Request.** Protocol 2 of the companion app adds a request,
    `{"type":"accessibility-volume","minimumPercent":80}`. The companion
    collector sends it once per recording, when the sound collector reads
    the first sound packet. The app answers with one
    `accessibility-volume` message: whether the volume is separate, the
    services that make it so, its largest step, the step before, the
    target step, the step after, and the outcome. The target is the
    smallest step at or above 80% of the largest.
  - **When.** Android keeps a volume for each output, and `setStreamVolume`
    sets the volume of the output the stream plays to at that moment
    (`getDeviceForStream`, AudioService.java). While the sound is
    captured, the phone plays to the capture (remote submix) and not to
    its speaker, so the volume is set only once the capture is running.
    This explains check 1, where raising the volume before the run
    changed nothing and raising it during the run did; that explanation
    is inference from the source. A consequence, also inference: the
    phone's own speaker volume is not changed, and the 80% stays with the
    capture, so the next recording should find it "already" set.
  - **Raised only.** The app raises the volume to the target if it is
    lower, and never lowers it ("already"). It reads the volume again
    after setting it, as Android ignores a change it does not allow
    without an error, and says "refused" if it did not change.
  - **Only when separate.** The Accessibility volume is a volume of its
    own only while a service that asks for one
    (`FLAG_ENABLE_ACCESSIBILITY_VOLUME`), such as TalkBack, is on
    (`isAccessibilityVolumeStreamActive`,
    [AOSP, AccessibilityManager.java](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/core/java/android/view/accessibility/AccessibilityManager.java)).
    Otherwise Android treats it as the media volume (`updateA11yVolumeAlias`,
    AudioService.java), and setting it would raise the media volume. So
    with TalkBack off the app changes nothing and says "not-separate".
  - **During the recording.** On Android 13 and later the app listens
    for accessibility services being turned on and off. When the volume
    becomes separate, or stops being separate, as when TalkBack is
    turned on or off during a recording, it does the same again and
    sends another message, with the reason "services-changed".
  - **Recorded.** Each answer is an `accessibility-volume` event on
    `android.companion`, placed by the companion's clock fit, and the
    companion's status line ends with it, for example "Accessibility
    volume raised from 9 of 25 steps (36%) to 20 of 25 steps (80%)", or
    "Accessibility volume not changed: no service that uses it, such as
    TalkBack, is on, so it is the media volume". The quiet message of
    step 4a stays, for a volume lowered during the recording.
  - **Older companion.** A companion app of protocol 1 is refused with
    "speaks protocol 1; this recorder speaks 2", and the checks panel
    offers to install the recorder's own, as its version code is lower.
  - **Tested (2026-11-10).** Tests 33 to 36 passed on the Pixel: the new
    companion installed with protocol 2; a volume lowered to 5 of 15
    steps during one recording was raised to 12 of 15 (80%) at the start
    of the next, and the slider read 80%; with TalkBack off the volume
    was left alone; and TalkBack turned on during a recording was
    followed by "already 12 of 15 steps (80%)". A volume set during one
    capture was what the next capture found, which fits the volume
    staying with the capture; that the speaker's volume is kept apart is
    still inference. Step 4c is complete.
- **Built, step 4b (2026-11-10).**
  - **Which recordings.** A recording with no system sound track whose
    picture is the phone's, or which has a phone sound track, is a
    recording of a phone. A recording has the phone's sound or the
    system sound, never both, as a recording of a phone records the PC's
    microphone only.
  - **Lane.** The `audio.device` events are drawn on the system sound's
    lane, as the phone's frames are drawn on the desktop frames' lane.
    The timeline's lanes have no names of their own; the list of lanes
    at the right of the status line at the bottom of the window ends
    "Mic | Phone sound" while a recording of a phone is open.
  - **Filter.** The system sound's filter covers `audio.device` and is
    labelled "Phone sound", so the phone's packets are no longer counted
    under "Other".
  - **Slider.** The system sound's slider is labelled "Phone sound:",
    with Alt+H, and named "Phone sound playback gain" for screen
    readers. It sets the phone sound's playback level, which it already
    did unlabelled in step 4a. A recording of a phone has no system
    sound, so the slider is the phone sound's own.
  - **MP4 export.** The export window offers "Phone sound" in the system
    sound's place, mixed at the slider's level, and its own track
    follows the microphone's. The export reads the phone's packet
    records from the recording file, as it reads the desktop's, and
    places them from their session times (`AudioPlacement`), with no
    change for the phone time and read time the records also keep.
  - **Not changed.** The "Screen reader" slider and filter are still
    shown for a recording of a phone, which has no screen reader track,
    so they change nothing. TalkBack's speech is part of the phone's
    sound.
  - **Tested (2026-11-10).** Tests 37 to 41 passed on the development
    PC with a recording of the Pixel: the note, the green "Phone sound"
    band under the microphone's, the "Phone sound:" slider and the lane
    list; the filter hid 8,124 records, the phone sound's 8,122 packets
    and its start and stop; the export window offered "Phone sound,
    mixed at -12 dB" from the slider; and the MP4 had 3 sound tracks,
    "mixed, then microphone, phone sound". Step 4b is complete, and
    with it slice 4.

### Slice 5: touches

- **Read.** `adb shell getevent -lp` at the start, for each input device's
  name, properties and axis ranges, and the touch screen chosen as the
  device with `ABS_MT_POSITION_X` and `INPUT_PROP_DIRECT`. Then
  `adb shell -tt getevent -lt`, through a terminal on the phone, because
  check 4 found `getevent` holds its output back when read through a pipe.
- **Stored.** Every raw line, with its phone time, on
  `input.android.raw`, and on `input.android.touch` one record per touch
  report: each finger's slot, tracking id, position in screen pixels,
  pressure and size where reported, and down, move or up. Positions are
  converted from the panel's units with the axis ranges and the
  display's rotation from the companion app, keeping the last known x and
  y when a report gives only one, as the feasibility script does.
  Hardware keys (volume, power) come from the same lines.
- **Fixtures.** Check 4's file holds only the touch screen's events and
  their times, and can be used as a test fixture.
- **Player.** Touches are drawn on the phone's picture as the pointer is
  drawn now: a circle for each finger while it is down, numbered when
  there is more than one, with its recent path.
- **Target test.** Record three taps at the top, middle and bottom of the
  screen, then a two-finger swipe. In the player a circle appears at each
  tap's place on the phone's picture, and two numbered circles move
  together during the swipe.
- **Steps (planned 2026-11-10).** As for slice 4, the slice is built in
  two steps, each with its own tests.
  - **Step 5a: read and store.** The touch collector, its three channels
    and their records, the touch screen chosen at the start, and the
    status line, with every line `getevent` printed kept. The player
    shows the records only in the inspector and on the timeline's
    "Other" lane.
  - **Step 5b: show.** The player draws the touches on the phone's
    picture, the touch channels get their own lane and filter, and the
    target test above is run. A test with the phone turned sideways
    checks the rotation.
- **Built, step 5a (2026-11-10).**
  - **Collector.** `AndroidTouchCollector`, `android.touch`, starts after
    the sound collector. At the start it runs
    `adb -s <serial> shell getevent -lp` and `adb -s <serial> shell wm size`,
    then `adb -s <serial> shell -tt getevent -lt` for the whole
    recording. Given no device, getevent reads every input device and
    begins each line with the device's path
    ([AOSP, getevent.c](https://android.googlesource.com/platform/system/core/+/refs/heads/main/toolbox/getevent.c)),
    so one command gives both the touches and the keys.
  - **Touch screen.** The touch screen is the first device with
    `ABS_MT_POSITION_X`, `ABS_MT_POSITION_Y` and `INPUT_PROP_DIRECT`, the
    property of a device whose positions are on the screen itself
    ([Linux, input event codes](https://www.kernel.org/doc/html/latest/input/event-codes.html));
    failing that, the first with both axes, as the feasibility script
    chose it. With none, the keys are still read and the collector is
    degraded: "The phone's touches could not be recorded: no touch screen
    was found in what "getevent -lp" listed. The recording goes on
    without them."
  - **Three channels.** `input.android.raw` keeps what `getevent -lp`
    printed (`input-devices`, with the touch screen, its ranges and the
    upright screen size), every later line (`getevent-lines`, one record
    for each device's report up to and including its `SYN_REPORT`, or one
    for a line that is not an event, such as a device added), and why
    input is missing (`input-unavailable`). `input.android.touch` has a
    `touch-report` for each report of the touch screen with a finger on
    it, or a finger lifted. `input.android.key` has a `hardware-key` for
    each `KEY_` press, release or repeat of any device, with the
    device's name from `getevent -lp`. The plan named two channels; the
    keys have a third so that the player can show and filter them apart
    from the touches.
  - **Fingers.** Only the multi-touch protocol B is read: `ABS_MT_SLOT`
    chooses a slot, a tracking id puts a finger in it and -1 takes it
    out, and each axis keeps its value until the panel sends a new one
    ([Linux, multi-touch protocol](https://www.kernel.org/doc/html/latest/input/multi-touch-protocol.html)).
    Each finger in a report has its slot, tracking id, action (down when
    its tracking id was set in the report, up when cleared, otherwise
    move), position in the panel's units, position on the upright
    screen, position on the screen as shown, and pressure and touch size
    when the panel sends them. A phone without protocol B has its lines
    kept and no touch reports; the collector says so in its
    capabilities (`multi-touch-protocol-b-only`).
  - **Pixels.** A position is scaled from its axis range,
    (value - min) x size / (max - min + 1), to the size `wm size` gives,
    or, without it, the display mode's size from the companion app; it
    is kept to a tenth of a pixel. It is then turned by the display's
    rotation from the companion app at the report's phone time: at 90
    degrees x and y swap and y is reversed, at 180 both are reversed,
    and at 270 they swap and x is reversed, as Android's input reader
    turns them (`rotateAndScale`,
    [AOSP, TouchInputMapper.cpp, Android 11](https://android.googlesource.com/platform/frameworks/native/+/refs/heads/android11-release/services/inputflinger/reader/mapper/TouchInputMapper.cpp)).
    That Android 17 still turns them this way, and that the input
    reader scales to the size `wm size` reports, are inference; step 5b
    tests the rotation on the Pixel. With no display state, the position
    is given upright and flagged `rotation-unknown`.
  - **Times.** getevent sets each device to CLOCK_MONOTONIC (getevent.c,
    `EVIOCSCLOCKID`;
    [Android, getevent](https://source.android.com/docs/core/interaction/input/getevent)),
    the clock the companion app samples, so each record is placed
    through the companion's clock fit, flagged `phone-input-time`, and
    keeps the phone time and the time the recorder read it. With no
    clock sample within 3 seconds of starting, records are placed at the
    time they were read, flagged `receipt-time-stamp`. Each channel's
    times are held so they never go backward (`clock-fit-held`).
  - **Terminal.** getevent unbuffers its output (getevent.c,
    `setbuf(stdout, NULL)`), yet check 4 found its lines held back when
    read through a pipe, so the terminal is kept. Stopping the recording
    stops adb; that this ends getevent on the phone, as its terminal
    closes, is inference: adb leaves a terminal's input open until the
    shell ends
    ([AOSP, shell_service.cpp](https://android.googlesource.com/platform/packages/modules/adb/+/refs/heads/main/daemon/shell_service.cpp)).
  - **Status.** The status line reads, for example, "Touches: 3 touches,
    25 reports, last up at x 613, y 2155 of 1080 by 2404, 1 hardware key
    press, median delay from phone to recorder 12.0 ms, touch screen
    /dev/input/event3 "fts_ts" with x 0 to 13439 and y 0 to 29919." A
    press is counted when a key goes down. The delay is measured for
    touch reports only. The ranges are given so that test 43 reads the
    Pixel's own from the screen; the numbers here are made up.
  - **Failures.** If the devices cannot be listed or getevent cannot
    start, the collector is degraded with "The phone's touches could not
    be recorded: ..."; if getevent ends during the recording, with "The
    phone's touches stopped being recorded during the recording. ...".
    The recording goes on in both.
  - **Not stored as evidence.** As in step 4a, nothing is added to the
    evidence tables, as those are not written for a recording with a
    recording file (session-database.md), so there is no migration.
  - **Fixture.** `tests/Recorder.Tests/TestData/android-touch-check4.txt`
    is check 4's file. The check did not save the axis ranges, so the
    tests use ranges that turn its three taps into the positions the
    check reported, to within half a pixel. Test 43 read the Pixel's own
    ranges on 2026-11-10, x 0 to 13439 and y 0 to 29919, the same as the
    tests use.
  - **Tested (2026-11-10).** Tests 42 to 44 passed on the Pixel: the
    note; three taps recorded at the top, middle and bottom with one
    volume key press, a median delay from phone to recorder of 5.4 ms,
    and the touch screen `/dev/input/event1` "synaptics_tcm_touch"; and
    two fingers held still followed together, "with 2 fingers". Test 43
    also recorded a touch before the taps, a short drag, which is
    inference to have been the tester's. Held fingers send over 100
    reports a second, each kept. Step 5a is complete.
- **Built, step 5b (2026-11-10).**
  - **Kept for playback.** The playback index, version 21, keeps each
    touch report in a compact form: the report's rotation and screen
    size, and each finger's slot, tracking id, action and position on
    the screen as shown (`PhoneTouchTimeline.Compact`). The positions in
    the panel's units and on the upright screen, and the pressure and
    sizes, stay in the recording file. An older index is derived again
    when a recording opens, so recordings made with step 5a draw their
    touches.
  - **Fingers at a time.** `PhoneTouchTimeline` gives the fingers down
    at a time: those down or moving in the last report at or before it.
    A finger lifted in that report is not drawn. Fingers are numbered
    from 1 in the order they went down, by tracking id, as the panel
    gives each new finger a larger one; a finger's slot can be reused.
    Each finger's path is its positions over the last second, oldest
    first, starting no earlier than the report it went down in.
  - **Drawn.** At every position of the playhead, as fingers move
    between the phone's frames, the player draws each finger over the
    frame: a circle about a fingertip across, 80 pixels on a screen
    1,080 wide (with a least size on the PC's screen, see "Built, step
    5b, larger circles"), with a yellow ring over a black one as the
    Magnifier outline is drawn, so it shows on light and dark content, and a
    dimmed middle. With more than one finger, each circle holds its
    number in yellow. The path is a yellow line over a black one, drawn
    under the circles. Positions are scaled from the screen size the
    report gives to the frame's size; a report made sideways has a
    sideways size, as does the frame. The touches are drawn by the
    player; the frames are not changed, and an MP4 export does not draw
    them. The picture's help text gains the fingers in words, for
    example "2 fingers on the screen, 1 at x 301, y 1459, 2 at x 702,
    y 1462".
  - **Lanes and filters.** A recording of a phone has no keyboard or
    mouse, so, as the phone's sound took the system sound's place in
    step 4b, the touches (`input.android.touch`) take the mouse's lane
    and filter, and the hardware keys (`input.android.key`) the
    keyboard's, in their blue and teal. While a recording of a phone is
    open, the filters read "Touches" and "Phone keys", and the list of
    lanes at the right of the status line reads "Phone keys | Touches |
    UIA | Window | Frames | Mic | Phone sound". "Phone keys" keeps the
    keyboard filter's access key, Alt+K; "Touches" has none, as every
    letter of it is taken in the window. The raw lines
    (`input.android.raw`) stay on the "Other" lane.
  - **Rotation.** The sideways test checks the turn step 5a took from
    Android 11's input reader on the Pixel: a tap on a control of a
    sideways app is drawn on that control.
- **Tested, step 5b (2026-11-10).** On the Pixel, tests 45 to 47 of the
  validation plan passed. Three taps were drawn where they were made,
  and a two-finger swipe as two numbered circles with their paths. The
  two fingers were not level, as the index and middle fingers seldom
  go down level, so test 46's check no longer asks for that. A tap on
  Chrome's menu button with the phone turned top to the left was drawn
  on the button, so the turn from Android 11's input reader holds on
  Android 17 for that turn; the other two turns were not tested. With
  the picture shown about 157 pixels wide, the circles were about 12
  pixels across on the PC's screen, and hard to see.
- **Built, step 5b, larger circles (2026-11-10).** A circle is still
  about a fingertip across on the phone's picture, but no smaller than
  24 device-independent pixels across on the PC's screen, with its
  rings and the paths at least 2 thick, however small the picture is
  shown. The player works out how large one of the frame's pixels is
  shown from the picture's width on the screen, and draws the touches
  again when that width changes. Only the drawing changed: the playback
  index stays at version 21, and recordings already made show the new
  size.

### Slice 6: what TalkBack said

- **Read.** `adb logcat -v monotonic` from the recording's start, keeping
  TalkBack's lines by its process, and following TalkBack to a new
  process if it restarts. TalkBack's log level must be Verbose; the
  recorder cannot set it, and shows "No TalkBack speech lines yet" until
  the first line arrives, so a tester who forgot can fix it at once.
- **Stored.** Every TalkBack line as received, with its phone time, on
  `screen-reader.talkback.log`. A parser, with its version in each
  record, makes `screen-reader.talkback.speech` from them: utterance
  started (text, utterance id, causing event type and time), word reached,
  and utterance interrupted, using the line forms check 3 found. The raw
  lines are kept so a new parser can run again on old recordings, because
  these are TalkBack's internal log lines and can change with any
  TalkBack version.
- **Privacy.** TalkBack's verbose log "exposes the contents of your
  screen to your device's logs"
  ([Google Issue Tracker](https://issuetracker.google.com/issues/517413745)).
  The recorder keeps only TalkBack's lines, and reminds the tester at
  Stop that verbose logging is still on. The repository is public, so the
  parser's test fixtures are lines from check 3 cut to those needed and
  reviewed by the owner before they are committed.
- **Player.** A "TalkBack said" lane, like the NVDA lane, with each
  utterance's text at its start time, interrupted ones marked, and the
  words reached shown when an utterance is selected.
- **Target test.** With TalkBack's log at Verbose, record three swipes on
  the Home screen. The lane shows three app names and their usage hints
  at the times of the swipes, and the hint cut off by the next swipe is
  marked interrupted.
- **Steps (planned 2026-11-10).** As for slices 4 and 5, the slice is
  built in two steps, each with its own tests.
  - **Step 6a: read and store.** The TalkBack collector, its two
    channels and their records, and the status line, with every
    TalkBack line kept. The player shows the records only in the
    inspector and on the timeline's "Other" lane.
  - **Step 6b: show.** The "TalkBack said" lane and its filter, and the
    target test above. As built, the lane is the Screen reader lane,
    with a strip under it (see "Built, step 6b").
- **Test data (decided 2026-11-10).** The owner said that the phone used
  for the checks holds nothing that needs to be hidden and that the test
  data needs no review, so the tests use all 1,189 of check 3's lines
  with TalkBack's tag, unchanged, rather than lines cut and reviewed
  first as planned above.
- **Built, step 6a (2026-11-10).**
  - **Collector.** `AndroidTalkBackCollector`, `android.talkback`, starts
    after the touch collector. It runs
    `adb -s <serial> logcat -v monotonic -v usec -T 1` for the whole
    recording, and keeps the lines with the tag `talkback`. `-T 1` starts
    at the newest line rather than printing the whole log first
    ([AOSP, logcat.cpp](https://android.googlesource.com/platform/system/logging/+/refs/heads/main/logcat/logcat.cpp)).
    As first built, it asked logcat to keep only that tag with
    `-s talkback:V`; see the fix below.
  - **By tag, not by process (decided 2026-11-10).** The plan above
    kept TalkBack's lines by its process. Check 3 found 1,189 of the
    1,196 lines of TalkBack's process had the tag `talkback`; the others
    were a media buffer pool's and a logging library's lines, and two
    lines logcat printed itself. Keeping lines by tag needs no process
    id, and follows TalkBack to a new process with no work.
  - **Phone times.** `-v monotonic` prints each line's time as seconds
    since boot, and `-v usec` with six decimals. The log stamps lines
    with the wall clock, and logcat converts that to CLOCK_MONOTONIC. It
    first reads `dmesg` for suspend and resume markers, then takes the
    difference between the two clocks at the time it prints its first
    line
    ([AOSP, logprint.cpp](https://android.googlesource.com/platform/system/logging/+/refs/heads/main/liblog/logprint.cpp)).
    On the Pixel `dmesg` is refused ("dmesg: klogctl: Permission denied",
    check 3), so that single difference is used for every line. As
    logcat starts with each recording, the difference is taken at the
    recording's start. From the code, it follows that a change to the
    phone's wall clock during the recording would shift the later
    lines; that is inference, not measured. CLOCK_MONOTONIC is the
    clock the companion app samples, so each record is placed on the
    session clock through the companion collector's clock fit, flagged
    `phone-log-time`, and otherwise at the time the recorder read it,
    flagged `receipt-time-stamp`. A line placed before the recording's start,
    such as the newest line `-T 1` gives, is not kept.
  - **Prompt delivery.** When following the log, logcat flushes its
    output after each read (logcat.cpp), so the lines can be read through
    a pipe as they come. That the pipe through adb delivers them promptly
    is inference; the status line's median delay from phone to recorder
    measures it.
  - **Two channels.** `screen-reader.talkback.log` has a
    `talkback-log-line` for every line as received, with its time,
    process, thread, level, tag and message, or with those null for a
    line that is not a log entry, such as "--------- beginning of
    main"; and a `talkback-log-unavailable` when the lines are missing.
    `screen-reader.talkback.speech` has what the reader, version 1,
    made of them: `utterance-started` for the first "Speaking fragment"
    line of an utterance, with its text, id and cause, `fragment-started`
    for a later one, `word-reached` for each "speak word" line, and
    `utterance-interrupted` for each "interrupting current item" line,
    with the cut-off text and fragment start index. A "speak word" line
    names no utterance, so it is given the utterance last started, or
    none when that one was cut off. Each speech record has the reader's
    version, so a later reader can be run again on the raw lines.
  - **Status line.** "TalkBack: no speech lines yet, N TalkBack log
    lines out of N read from the phone's log. If TalkBack is on, set "Log output level" to "Verbose" in
    TalkBack's settings, Advanced settings, Developer settings." until
    the first utterance; then "TalkBack: N utterances, N interrupted, N
    words reached, latest "...", N TalkBack log lines out of N read from
    the phone's log, median delay from phone to recorder X ms." (the
    count of lines read added by the fix below), the latest utterance cut to 60 characters,
    and the delay measured for speech lines only.
  - **Reminder at Stop.** When a line at level Verbose arrived, the
    status at Stop ends: "TalkBack's log output level is still Verbose,
    which writes what is on the phone's screen to the phone's log. If
    you prefer, set it back in TalkBack's settings, Advanced settings,
    Developer settings, "Log output level"."
  - **Failures.** If logcat cannot start or ends during the recording,
    the collector records why, reports itself degraded, and the
    recording goes on: "What TalkBack said could not be recorded: ..."
    or "What TalkBack said stopped being recorded during the recording.
    logcat on the phone ended with exit code N: the phone was unplugged,
    adb stopped, or the phone ended it. The recording goes on without
    it."
  - **Tests.** Against check 3's lines
    (`tests/Recorder.Tests/TestData/android-talkback-check3.txt`), the
    reader finds the utterances talkback_13 to talkback_18 ("Session",
    "O SCANada" and "Speedtest", each followed by its usage hint),
    talkback_12, 14 and 16 interrupted at fragment start indexes 105, 14
    and 14, and 42 words; the collector's arguments, records, times,
    status line, reminder and failures are tested with a fake adb and
    a fake phone clock.
- **Fix, step 6a: the tag matched on the PC (2026-11-10).** Test 52
  failed: with TalkBack on at log output level Verbose, the recorder
  received no lines. Two diagnostics on the Pixel the same day found
  why. In the first, after three more swipes, the phone's log held 1,905
  lines of TalkBack's process, read with `--pid`, 1,600 of them printed
  with the tag `talkback`, while `logcat -d -s talkback:V` found none.
  (The count the recorder's command received when run on its own was
  not in the part of the output sent.) In the second, run on
  the phone itself, `grep` counted 1,179 lines containing " talkback: ",
  while `-s talkback:V`, `talkback:V *:S` and `-s talkback` each printed
  0; the bytes of such a line showed the tag as the 8 letters of
  `talkback`, with nothing hidden. In AOSP's code, logcat compares the
  filter's tag with each line's tag exactly, the same tag it prints
  (logcat.cpp, `ProcessBuffer`; logprint.cpp, `filterPriForTag`), so
  why the filter misses on Android 17 is not known. The collector now
  runs logcat with no filter and keeps the lines whose tag is
  `talkback`, as well as lines that are not log entries, such as an
  error from adb. Other apps' lines are read from the phone but not
  kept. The status line gives the count of lines read as well, "N
  TalkBack log lines out of N read from the phone's log", so that lines
  arriving but not kept can be told from no lines arriving. Tests 53
  and 54 passed the same day: with three swipes, the line gave 5
  utterances, 2 interrupted and 15 words reached, 1,006 TalkBack lines
  out of 3,300 read, and a median delay from phone to recorder of
  6.8 ms, and Stop gave the reminder.
- **Built, step 6b (2026-11-10).**
  - **Lane and strip.** What TalkBack said takes the Screen reader
    lane's place rather than a new lane, as a recording of the phone has
    no NVDA and the timeline keeps its number of lanes: the speech
    records are drawn on the Screen reader lane, and the filter that
    reads "Screen reader" for a desktop recording reads "TalkBack said".
    Under the lane, where a desktop recording has NVDA's mode, window
    and reading position strips, a 16 pixel "TalkBack said" strip shows
    each utterance in teal (#2F6F73, white text at about 5.8:1) with its
    text, cut short with an ellipsis where it does not fit. An
    interrupted one is striped and its text ends ", interrupted", so it
    does not rely on colour; where no text fits, it reads "interrupted".
    Clicking an utterance in the strip selects its `utterance-started`
    record.
  - **Spans.** An utterance's span runs from its start to the next
    utterance's start, or to its interruption where that comes first;
    the last runs to the end of the recording. TalkBack's log says when
    speech started and when it was cut off, not when it ended, so a span
    is how long the utterance was the latest TalkBack started, not how
    long it was heard.
  - **Properties.** In the Screen reader group, "TalkBack said" gives
    the latest utterance's text in quotation marks, with "interrupted at"
    and the time for one cut off, and "Words reached" gives the words
    the speech engine reached in it, in order, with their count. The
    TalkBack said row's buttons step through the utterances. A word or
    interruption of an utterance that started before the recording is
    left out.
  - **Index.** The playback index is version 22: it keeps the speech
    records with their payloads, and an older index is derived again,
    so recordings made with step 6a show what TalkBack said.
  - **Tests.** `TalkBackSpeechTimelineTests` read check 3's lines with
    the step 6a reader and check the 6 utterances talkback_13 to 18,
    their texts (fragments joined), starts, the two interruptions, the
    words reached in each, the spans, the rows before and during an
    utterance, the summaries in the event list, records that belong to
    no utterance, a recording without speech, and the index keeping each
    speech record with its payload. The full suite
    gave 2,101 passed; the 10 that fail on Linux are the browser
    receiver's and Chromium launcher's tests, which need Windows.
    Tests 55 and 56 passed on the Pixel the same day, with test 56's
    expected result corrected, as the home screen's first items were
    the date and weather widget, with no usage hints. They found that
    "°" from the phone was stored as "Â°", which suggests that adb's
    UTF-8 output is decoded with Windows' code page (inferred, not yet
    fixed).
- **Fix, step 6b: adb's output read as UTF-8 (2026-11-10).** When a
  process's output is redirected and no encoding is named, .NET reads it
  with the console's code page on Windows, while adb passes on what the
  phone writes, which on Android is UTF-8. Every adb command the
  recorder reads now names UTF-8 for its output and errors:
  `AdbProcess.CreateStartInfo` builds the start of each, for logcat,
  `getevent`, the checks panel's commands and `adb version`. Lines
  already stored keep the text as it was read. `AdbProcessTests` check
  the start info and that a line with "12°C" reads back unchanged; the
  tests run on Linux, where .NET reads UTF-8 anyway, so only test 58
  shows the fix on Windows. Tests 57 and 58 passed the same day: a
  block of the strip read "Mostly clear. 9°".

### Slice 7: accessibility events and tree

- **App.** Sends every accessibility event with its type, event time,
  receipt time, package, class, window, source node, text, content
  description, change types and the other fields the event carries
  ([Android, AccessibilityEvent](https://developer.android.com/reference/android/view/accessibility/AccessibilityEvent)).
  Sends a snapshot of every window's tree at the start, on each window
  change and on content changes: for each node its bounds on screen,
  class, text, content description, state description, hint, view id,
  actions, states (checked, selected, enabled, focused, accessibility
  focused, heading), importance for accessibility, pane title,
  collection and range information, labelled-by, and traversal order.
  Chrome supplies its web content to accessibility services as a tree of
  virtual nodes
  ([Chromium, Chrome Accessibility on Android](https://chromium.googlesource.com/chromium/src/+/HEAD/docs/accessibility/browser/android.md)),
  so websites in Chrome are in this tree without the DevTools Protocol.
- **Rate.** How often content changes arrive is measured on the Pixel in
  this slice before any limit is set, as the design says. Until then,
  every change gets a snapshot.
- **Stored.** `accessibility.android.events` and
  `accessibility.android.tree`.
- **Player.** An "Accessibility events" lane, and the tree view used for
  UI Automation showing the phone's tree at the selected time, with the
  accessibility-focused node highlighted on the picture.
- **Target test.** With TalkBack on, record swipes through Settings and
  opening one page. The events lane shows an accessibility focus event at
  each swipe; selecting one shows, in the tree, the item TalkBack spoke,
  and its outline on the phone's picture.
- **Steps (planned 2026-11-10).** As for slices 5 and 6, the slice is
  built in steps, each with its own tests.
  - **Step 7a: events.** The companion app sends every accessibility
    event, with the item it came from, to a connection that asks for
    them; the recorder stores them on `accessibility.android.events` and
    counts them on the status line, including the most content changes
    in one second, which is the rate measured before step 7b sets any
    limit. The player shows the records only in the inspector and on the
    timeline's "Other" lane, until step 7c.
  - **Step 7b: tree snapshots.** Snapshots of every window's tree on
    `accessibility.android.tree`, at the start, on each window change and
    on content changes, with their size and rate measured on the Pixel.
  - **Step 7c: show.** The events lane, the tree view at the selected
    time, the accessibility-focused item's outline on the phone's
    picture, and the target test above.
- **Built, step 7a (2026-11-10).**
  - **App.** The companion app speaks protocol 3. A connection that sends
    `{"type":"accessibility-events"}` is sent, from then on, an
    `accessibility-event` message for every event the service receives,
    with an `index` counting from 1 on that connection, so a gap shows a
    missing event. The recorder's checks do not ask, and are sent none;
    with no connection asking, the service does not read the events. The
    service reads each event as it is delivered, while Android's copy is
    the service's, and sends it from the link's own thread, so a slow
    connection does not hold up the service.
  - **Fields.** Each message has every getter of the event and its
    records (Android,
    [AccessibilityEvent](https://developer.android.com/reference/android/view/accessibility/AccessibilityEvent)),
    such as type, time, package, class, window, display, text, content
    description, before text, content change and window change types,
    indexes, counts, scroll positions and deltas, and states; the class of
    its parcelable data, such as a notification's; its extra records; and
    its source, the item it came from, with that item's own fields: view
    id, texts, state description, hint, pane title, tooltip, error,
    bounds on screen, checked state, states such as focused,
    accessibility focused, heading and visible, input type, live region,
    actions with their labels, and collection, collection item and range
    information. A field the phone's Android version does not have is
    null; the API level of each was taken from the SDK's
    `api-versions.xml`. The item's children and its place in the tree
    are step 7b's.
  - **Times.** `getEventTime()` is set by Android's AccessibilityManager
    as the app sends the event, as `SystemClock.uptimeMillis()`
    ([AOSP, AccessibilityManager.java](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/view/accessibility/AccessibilityManager.java)).
    That clock "is the basis for most interval timing such as ...
    `System.nanoTime()`" and stops in deep sleep
    ([Android, SystemClock](https://developer.android.com/reference/android/os/SystemClock)),
    and `System.nanoTime()` is the clock the companion app samples. So
    each event is placed on the session clock through the companion
    collector's clock fit, flagged `phone-event-time`, with a millisecond
    more uncertainty as the time is in whole milliseconds. An event with
    no time is placed by when the service received it, flagged
    `phone-receipt-time`; with no clock fit, by when the recorder read
    it, flagged `receipt-time-stamp`. An event from before the
    recording's start is not kept, and a time earlier than the channel's
    last is held at it, flagged `clock-fit-held`, with the phone's own
    time kept in the record. Each message also gives the phone times the
    service received and had read the event, so the time the app takes
    to read each one is measured.
  - **Records.** `accessibility.android.events` has an
    `accessibility-event` for every event, with the fields above, the
    names of its change bits (a bit Android adds later named by its
    value, such as "0x20000"), and the session time the recorder read
    it; and an `accessibility-events-unavailable` when an event could not
    be read or the events are missing. One event the recorder cannot
    read is recorded as such and does not end the connection.
  - **Status line.** "Accessibility events: none yet." until the first;
    then "Accessibility events: N, including N content changes (at most
    N in one second), N accessibility focus events and N window changes,
    latest accessibility focus on "...", the app took a median X ms to
    read each, median delay from phone to recorder X ms." The item is
    named by its words, cut to 60 characters, or by its class when it
    has none. A window change is a `TYPE_WINDOW_STATE_CHANGED` or
    `TYPE_WINDOWS_CHANGED`.
  - **Failures.** If the companion app is not connected or the
    connection ends, the collector records why, reports itself degraded,
    and the recording goes on: "The phone's accessibility events could
    not be recorded: ..." or "The phone's accessibility events stopped
    being recorded during the recording: ...".
  - **Not pooled.** From Android 13 (API 33) `AccessibilityEvent.obtain()`
    and `recycle()` are deprecated, as the event pool was discontinued
    (AccessibilityEvent), so the service keeps no event after it returns
    and recycles none.
  - **Tests.** `AndroidAccessibilityTests` read an event line with every
    field, an extra record and a source; check that an unreadable event
    is a problem and not a failure; and test the collector's placement,
    flags, uncertainty, dropped early event, held time, count of content
    changes in one second, status line, failures and the validator, with
    a fake connection and a fake phone clock. `AndroidCompanionTests`
    check that the companion collector asks the app for the events and
    passes them on, that one bad event does not end the connection, and
    that an app with protocol 2 is refused. The full suite gave 2,122
    passed; the 10 that fail on Linux are the browser receiver's and
    Chromium launcher's tests, which need Windows. The companion app was
    built on Linux with `javac -Werror` against Android 17's
    `android.jar`; that it sends the events on the Pixel is for tests 59
    and 60.
- **Built, step 7b (2026-11-10).**
  - **App.** The companion app speaks protocol 4. A connection that sends
    `{"type":"accessibility-trees"}` is sent an `accessibility-tree`
    message at once, and more as the phone changes, each with its own
    `index` counting from 1 on that connection. With no connection
    asking, the service takes none.
  - **When.** A snapshot of every window when the connection asks
    (reason `requested`) and on each `TYPE_WINDOWS_CHANGED` or
    `TYPE_WINDOW_STATE_CHANGED` (`window-change`); and, on each
    `TYPE_WINDOW_CONTENT_CHANGED` (`content-change`), a snapshot whose
    window list is complete but which holds the items only of the window
    that changed. The same applies to `TYPE_VIEW_FOCUSED`,
    `TYPE_VIEW_ACCESSIBILITY_FOCUSED`, and
    `TYPE_VIEW_ACCESSIBILITY_FOCUS_CLEARED` (`focus-change`). A focus
    event with no window id requests every window. Focus changes can
    be taken together with content or window changes. The latest items
    of a window are those of the latest snapshot that holds them.
  - **No change missed, no limit.** Snapshots are taken one at a time on
    their own thread, so the service's events are not held up. A change
    that arrives while one is being taken is covered by the next, which
    starts as soon as that one ends. Each snapshot gives the number of
    changes it covers and the event times of the first and last, so a
    snapshot covering many is visible. This is not a limit: every change
    is followed by a snapshot taken after it. No limit on the rate is
    set; test 62 measures it.
  - **Windows.** Every window `getWindows()` gives, with its id, type and
    type name, layer, title, bounds, whether it is active, focused or
    accessibility focused, picture-in-picture, display, parent window,
    and from Android 14 (API 34) its transition time
    ([Android, AccessibilityWindowInfo](https://developer.android.com/reference/android/view/accessibility/AccessibilityWindowInfo)).
    A window whose items were not taken has `items` null.
  - **Items.** Each window's items are listed depth first from its root,
    children in their order, each with every field of an event's source
    item (step 7a) and its `index` (its place in the list), `parent`
    (its parent's place, null for the root) and `depth`, so the tree can
    be built again. Labels (`getLabeledByList()` from Android 16, API
    36, `getLabeledBy()` before) and traversal links
    (`getTraversalBefore()`, `getTraversalAfter()`) are given as places
    in the same list; a label in another window is counted in
    `labeledByOutside`, and a traversal link outside the list is null.
    Items are matched by `equals()`, which compares the item's source id
    and window id
    ([AOSP, AccessibilityNodeInfo.java](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/view/accessibility/AccessibilityNodeInfo.java)).
    From Android 13 (API 33) the root and children are asked for with
    `FLAG_PREFETCH_DESCENDANTS_DEPTH_FIRST`, so Android sends a batch of
    the items below each one it is asked for (same file). A window with
    more than 10,000 items is cut there and marked `truncated`; a child
    Android lists but cannot give, as when it goes away during the
    snapshot, is counted in `missingChildren`. If the windows change so
    that the snapshot cannot go on, what was read is sent with the
    reason in `problem`.
  - **Times.** Each snapshot gives the phone times the app started and
    finished taking it. It is placed halfway between, through the
    companion collector's clock fit, flagged `phone-snapshot-time`, with
    half the time it took as more uncertainty; with no clock fit, by when
    the recorder read it, flagged `receipt-time-stamp`. A snapshot holds
    the tree as it was while being taken, which can include changes
    after the ones it covers.
  - **Records.** `accessibility.android.tree` has an
    `accessibility-tree` for every snapshot, with the fields above, the
    size of the app's message in bytes, and the session time the
    recorder read it; and an `accessibility-tree-unavailable` when a
    snapshot could not be read or the snapshots are missing. The
    recorder reads a snapshot's line apart from the connection's
    reading, so a large one does not delay the clock replies behind it,
    and one it cannot read does not end the connection. The validator
    checks each window and item, that each item is in its place with an
    earlier parent, and that each link is a place in the list, reporting
    only the first item out of place in a window.
  - **Status line.** A new line, `android.accessibility-tree`:
    "Accessibility tree snapshots: none yet." until the first; then
    "Accessibility tree snapshots: N (at most N in one second), N of
    every window, the latest with N windows and N items, the largest N
    items and N KB, the app took a median X ms to take each and at most
    X ms, median delay from phone to recorder X ms." When they occur it
    adds how many had a window cut short, stopped early, are missing
    from the app's count, or could not be read.
  - **Failures.** As for step 7a: "The phone's accessibility tree could
    not be recorded: ..." or "... stopped being recorded during the
    recording: ...", the collector degraded and the recording going on.
  - **Tests.** `AndroidAccessibilityTreeTests` read a snapshot line with
    two windows, one with three items linked by parent, label and
    traversal; check that an unreadable one is a problem and not a
    failure; and test the collector's placement, flags, uncertainty,
    dropped early snapshot, count of missing ones, status line, no phone
    clock, failures and the validator (12 cases), with a fake connection
    and a fake phone clock. `AndroidCompanionTests` check that the
    companion collector asks for the snapshots and passes their lines
    on, and that an app with protocol 3 is refused. The full suite gave
    2,142 passed; the 10 that fail on Linux need Windows, as before. The
    companion app was built on Linux with `javac -Werror` against
    Android 17's `android.jar`; that it takes the snapshots on the Pixel,
    and their size, rate and time, is for tests 61 and 62.

- **Built, step 7c (2026-11-10).**
  - **Lane and filter.** The phone's accessibility events and tree
    snapshots are shown on the lane UI Automation has for a desktop
    recording, which a recording of a phone does not have, as touches
    and what TalkBack said took the mouse's and the screen reader's. For
    a phone the legend names the lane "Accessibility" and its filter
    "Accessibility events". The event list names each event's type and
    the item it came from, and each snapshot's reasons, windows and
    items. An item with no text or description of its own, such as a
    row of Settings, is named by the text in it: for an event, the
    event's text, which Android takes from the items in it; in the tree,
    the first three texts of the items below it.
  - **The item with accessibility focus.** It is the source item of the
    latest `TYPE_VIEW_ACCESSIBILITY_FOCUSED` event, until a
    `TYPE_VIEW_ACCESSIBILITY_FOCUS_CLEARED` from the same item, which is
    the one with the same unique id, or else the same window, class,
    view id, text and description. Bounds are not compared, as they
    change when a list scrolls between the focus and its clearing. The
    focus events give the item, because no snapshot is taken on a focus
    change.
  - **Tree view.** The Accessibility tree tab shows the phone's tree at
    the playhead: a row for each window of the latest snapshot, named by
    its title, type, states and id, with "items taken at" the time of
    the latest snapshot that took that window's items, and those items
    under it, each under its parent. A window whose items no snapshot
    has taken yet, or whose items were cut short or had children
    missing, says so in a row of its own. The item with accessibility
    focus is found in its window's items: in a snapshot taken after the
    focus was given, by the snapshot's own `accessibilityFocused` flag;
    otherwise, or when no item is flagged, by unique id; or else by
    class, view id, text and description, the nearest to the event's
    bounds. It is marked "accessibility focus" in words and with the
    reading position's bar, and "Show accessibility focus" expands the
    tree down to it and scrolls to it. "Show under the pointer" is
    hidden for a phone. The status line gives the windows and items, and
    says when no item is known to have accessibility focus, when the
    item is not in the tree, and when a window's items could not be
    read. Clicking an item, or pressing Enter on it, shows its fields as
    the snapshot holds them in Selected event values; clicking a window
    shows the snapshot that took its items. The playhead does not move.
  - **Outline.** The player draws a yellow rectangle over a black one,
    as the touches are drawn, around the item with accessibility focus
    on the phone's picture. Its bounds are those of the latest snapshot
    taken after the focus was given that holds it, as after a scroll, or
    else the focus event's. They are in the pixels of the screen as it
    was turned, from the latest `android.display` record (its mode size,
    swapped when turned a quarter), and are scaled to the frame's size.
    When the frame and the screen are turned differently, as for a
    moment after the phone is turned, no outline is drawn. The
    picture's help text adds "accessibility focus on" and the item.
  - **Index.** The playback index is version 23. It keeps each snapshot
    without its items: each window gains `itemsTaken` and `itemCount`.
    The tree view reads a window's items from the recording when it
    needs them, and keeps the last 8 snapshots it read. This keeps the
    index, which is stored in the recording, from holding a second copy
    of every snapshot; test 62's largest was 274 KB. The focus events
    and display records are kept whole. An index of an older version is
    made again when the recording is opened, so recordings made with
    step 7b show the tree.
  - **Tests.** `PhoneAccessibilityTimelineTests` (11 cases) check what
    the index keeps, that a compact snapshot is not changed by compacting
    it again, the tree before and at each snapshot, the focus found by
    the snapshot's flag, by the item's fields from an older snapshot and
    with newer bounds after a scroll, a window's items kept from an
    earlier snapshot, the focus cleared by its item after it moved,
    each snapshot read once as the playhead moves, the tree without the
    recording, the screen's size as it was turned, and the summaries,
    with records made from the step 7a and 7b lines. The full suite gave
    2,155 passed; the 10 that fail on Linux need Windows, as before.
    The companion app is unchanged. That the lane, the tree and the
    outline show TalkBack's focus on the Pixel is for tests 63 to 67.

### Slice 8: settings, the one-timeline check, and the whole recording

- **Settings.** At the start, `adb shell settings list secure`, `system`
  and `global`, keeping the accessibility-related keys named in a list in
  the source and documented with it, such as the enabled services,
  TalkBack, explore by touch, magnification, color inversion, color
  correction, font scale, display size, and the text-to-speech rate.
  TalkBack is often off in a recording, as the owner tests magnification,
  visual layout and colour without it (2026-11-08), so these settings
  are as much the recording's subject as TalkBack is. After that, the companion app's content
  observers on the same keys
  ([Android, Settings.Secure](https://developer.android.com/reference/android/provider/Settings.Secure)).
  TalkBack's own preferences, such as verbosity, are kept inside TalkBack
  and are not in these lists. Stored on `preferences.android`, shown in a
  settings panel like the Windows one
  ([accessibility preferences](accessibility-preferences.md)).
- **One-timeline check.** One recording in which a tap opens an app: the
  touch-down time, the accessibility event's time, the first video frame
  that shows the change, TalkBack's utterance start, and the sound's
  start are compared on the session clock. The expected order is touch,
  then event, then frame and utterance, then sound. A source out of order
  by more than its uncertainty shows which inference in "Time" failed.
- **Whole recording.** A five-minute recording with every source, checked
  for: nothing refused by the writer, clock error bounds, frame count
  against packets, sound length against the recording's length, and the
  MP4 export.
- **Installer.** `Build-Installer.ps1` adds the scrcpy server, checked by
  its SHA-256, and the companion app's APK to `android\`, and their
  licences to the notices. Validated with a fresh install on the
  development PC, then on the Alienware.
- **Target test (settings).** Start a recording, turn color inversion on
  and off on the phone, stop. The settings panel shows color inversion
  on, then off, at the two times.
- **Steps (planned 2026-11-11).** As for slices 5 to 7, the slice is
  built in steps, each with its own tests.
  - **Step 8a: settings.** The phone's settings, read at the start and
    the stop and on each change, stored on `preferences.android` and
    shown in the properties panel, and the target test above.
  - **Step 8b: the one-timeline check.** The recording and comparison
    above.
  - **Step 8c: the whole recording and the installer.** The five-minute
    recording, then the installer on the development PC and on the
    Alienware.
- **Built, step 8a (2026-11-11).**
  - **Which settings.** 34, listed in `AndroidSettingsRecords.All`
    (src/Recorder.Contracts/AndroidSettingsRecords.cs) with the group
    and label the panel shows: the accessibility services on, explore by
    touch, the accessibility button, shortcut and Quick Settings tiles;
    magnification, its area, scale and follow typing; color inversion,
    color correction and its mode, high contrast text, extra dim and its
    level, and dark theme; font size, bold text and display size; the
    three animation scales; the timeouts for controls and messages, the
    touch and hold delay, autoclick and the large pointer; captions, mono
    audio and audio balance; and the text-to-speech engine, rate and
    pitch. Each name was checked against Android's `Settings.java` on
    its main branch
    ([AOSP, Settings.java](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/provider/Settings.java)),
    which also gives the numbers behind the named values, such as
    magnification area 1 for full screen and 2 for part of the screen,
    and color correction 11, 12 and 13. TalkBack's own preferences, such
    as verbosity, are not settings of these tables and are not recorded.
  - **Read with adb, not by the app.** Several of the settings, such as
    extra dim, the Quick Settings tiles and follow typing, are not
    marked `@Readable` in `Settings.java`, so an app that targets a
    recent Android cannot read them, but adb's shell can. The recorder
    therefore reads every value with `adb shell settings list secure`,
    `system` and `global` at the start and the stop, and `settings get`
    for one setting when it is told that setting changed.
  - **App.** The companion app speaks protocol 5. A connection that sends
    `{"type":"settings","settings":[{"namespace":"secure","name":...}]}`
    has a `ContentObserver` registered for each of those settings, and
    is sent `{"type":"setting-changed","namespace":...,"name":...,
    "time":...}` each time one is written, with the phone's
    `System.nanoTime()` when the notice came. It sends no value. The
    observers are removed when the connection closes. Whether Android
    sends an app notices for settings it is not allowed to read is not
    known; color inversion, the target test's setting, can be read, so
    the target test does not depend on it. If notices do not come, the
    change is still recorded when the settings are read again at the
    stop.
  - **Recorder.** `AndroidSettingsCollector` asks for the notices, then
    reads the three tables and records a `android-settings` snapshot of
    all 34 (a setting not in its table is null, "not set"). On each
    notice it reads that setting, and records an
    `android-setting-changed` record, with the value before, only when
    the value differs; the record is placed at the notice's phone time
    through the companion's clock fit, flagged `phone-notice-time`, or at
    the time the recorder read the notice when there is no clock fit. A
    setting written twice before it is read, as when it is turned on and
    quickly off again, is read once and is not recorded as changed. At
    the stop, the notices waiting are read, then the tables again: a
    setting that differs is recorded as changed at the stop, flagged
    `found-at-stop`, with no time of its own, then a second snapshot. A
    phone whose tables cannot be read, or a companion app that is not
    connected, is recorded in an `android-settings-unavailable` record
    and makes the collector Degraded; the recording goes on. A value
    of the text "null" cannot be told from a setting that is not set,
    as `settings` prints both the same way. The status line reads, for
    example, "Phone settings: 34 read at the start, 2 changes, latest
    Color inversion off."
  - **Player.** In a recording with the phone's settings, the properties
    panel shows them in eight groups, "Phone accessibility" to "Phone
    text-to-speech", in place of the Magnifier and Windows groups, which
    were all "not recorded" for a phone; the TalkBack rows therefore
    come much nearer the top. Each row gives the value in words, such as
    "on", "full screen (1)" or "115 percent", when it was set ("at
    start", a time, or a time with "found at the stop"), and the
    change buttons and count, as the Windows rows do. The records are on
    the Windows settings lane, and the "Windows settings" filter reads
    "Phone settings" for a phone. The playback index is version 24,
    which keeps the records whole; an older index is made again when a
    recording is opened.
  - **Fixed on the way.** The change buttons of the "TalkBack said" and
    "Words reached" rows used to say "This recording has no Windows
    settings records": the step from a button left out what TalkBack
    said, though the count was right. They now step through what
    TalkBack said.
  - **Tests.** `AndroidSettingsTests` (11 tests, 27 cases) check the
    request and the notice, the list of settings, what `settings list`
    prints (with "null" and a value over two lines), the values in
    words, and a recording with a stand-in adb, companion connection and
    phone clock: color inversion on, then off, at the notices' times,
    with the panel's row before, at and after each; a notice with no
    change; no companion, with the change found at the stop; no clock
    fit; and tables that cannot be read; and that a value that is not
    text is refused. `AndroidCompanionTests` check that the companion
    collector asks for the notices and passes them on, and that an app
    with protocol 4 is refused. The full suite gave 2,179 passed; the 10
    that fail on Linux need Windows, as before. The companion app was
    built on Linux with `javac -Werror` against Android 17's
    `android.jar`, and converted with `d8`. That the notices come on the
    Pixel, and that the panel shows the change at its time, is for
    tests 68 to 71.
  - **Tested (2026-11-11).** Tests 68 to 71 passed on the Pixel: two
    changes of color inversion, recorded at 00:00:12.609 and
    00:00:22.395 and shown at those times in the panel. A setting the
    phone had never written reads "not set" at the start; the results
    are in the validation plan, "Results of part 8, step 8a". Step 8a is
    complete; step 8b, the one-timeline check, is next.
- **Done, step 8b (2026-11-11).** The owner chose that the comparison
  is not built into the recorder: the owner made one recording (test
  72), and its folder was read from the development PC and compared
  outside the recorder. In both a single tap (TalkBack's focus moving to
  Gmail's icon) and a double tap (Gmail opening), the touch came first,
  then the accessibility event, then the first visible change in the
  picture, then the utterance, then its sound, each by more than the
  sources' uncertainties together. Gmail's window event came after the
  launch animation's first picture, though the click event came before
  it. The results, with each time, are in the validation plan, "Results
  of part 8, step 8b". Step 8c, the whole recording and the installer,
  is next.
- **Done, step 8c, the whole recording (2026-11-11).** A recording of
  5:31 with every phone source (tests 73 and 74) finished "completed",
  with no events dropped or refused. Its clock samples' largest error
  bound was 29.7 ms, its 9,881 pictures matched its packets and decoded
  again, its sound files held all their packets with no bytes missing,
  and its MP4 had the expected length, frames, picture size and three
  sound tracks. The results are in the validation plan, "Results of part
  8, step 8c: the whole recording". The installer is next.

## Risks, and where each is settled

| Point | Status | Settled in |
|---|---|---|
| Media Foundation decodes the phone's 1080 by 2404 H.264 | Checked on the development PC with one frame; the Alienware not checked | slice 3 |
| Video packet times are CLOCK_MONOTONIC | Consistent on the Pixel (test 72): the first visible change came 29 ms after TalkBack's logged focus action and 77 ms after its click, never before; the delay is not measured | slice 8, step 8b |
| Accessibility event times match CLOCK_MONOTONIC | Checked on the Pixel (test 72): each event's time is 1 to 2 ms before TalkBack's logged action, and 2.5 to 23 ms before the companion app received it | slice 8, step 8b |
| Which sample a sound packet's time marks | Not known: scrcpy gives `AudioRecord.getTimestamp()`'s time without its frame position; on the Pixel (test 72) each utterance's sound began 10 to 23 ms after its first word was logged, within one 21.3 ms packet | slice 8, step 8b |
| `adb install` avoids the restricted settings block | Checked for the recorder's way: Android 17 on the Pixel accepted `settings put` for the app installed with `adb install` (test 11) | slice 2 |
| Accessibility volume can be read or set over adb | Settled from Android's source: adb's shell cannot set it; the companion app can, as an accessibility service that is on. Checked on the Pixel by tests 34 to 36 | slice 4, step 4c |
| "Display speech output" can be read over adb | Not checked | slice 1 |
| PNG for every changed frame keeps up on the PC | Not measured | slice 3 |
| Content change rate allows a snapshot per change | Not measured | slice 7 |
| TalkBack's log lines keep their form | Internal to TalkBack; raw lines kept | each TalkBack update |

## Questions for the owner

1. **Where the companion app is built.**
   - (a) Recommended: by `Build-Installer.ps1` on the development PC, as
     the rest of the installer is. The script fetches a pinned Java
     development kit and the Android SDK command-line tools on first use,
     and you accept the Android SDK licence there once. The build
     environment here also builds it, to test changes before they reach
     the PC.
   - (b) By GitHub Actions, with the APK attached to a release that
     `Build-Installer.ps1` downloads and checks by hash. Nothing extra on
     the PC, but every installer build depends on a release being made
     first.
2. **Chrome's DevTools Protocol.**
   - (a) Recommended: after the first version. Websites in Chrome are
     recorded through the accessibility tree, the picture, touches and
     TalkBack from slice 7 on; the DevTools Protocol adds page
     structure, navigation and network events.
   - (b) In the first version, as a slice after slice 7.
3. **Analysis of phone recordings.**
   - (a) Recommended: after the first version. The first version records,
     plays and exports phone recordings, and the analysis is planned
     once real phone recordings exist to design it against.
   - (b) In the first version, as a slice after slice 8.

## Decisions of 2026-11-08

The owner answered the three questions:

- **Companion app build (question 1, option a).** By the installer build,
  `Build-Installer.ps1`, on the development PC.
- **Chrome's DevTools Protocol (question 2, option a).** After the first
  version.
- **Analysis of phone recordings (question 3, option a).** After the
  first version, once real phone recordings exist.
