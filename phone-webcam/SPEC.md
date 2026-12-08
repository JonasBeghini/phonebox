# Phone webcam widget

This specification was written against `395b0ed9`. Its goal is to use live Android camera video in a Windows call. Enable the feature on the PC, start the webcam on the Android panel, and select **OBS Virtual Camera** in the calling app. Stopping capture releases the Android camera even if OBS is unavailable.

## Wi-Fi ADB extension

When **Allow webcam over Wi-Fi ADB** is enabled, the agent also accepts the wireless ADB transport selected under **Phone to use**. The APK uses the same TLS reverse tunnel and device-key authentication as USB. The agent checks the ADB transport type, binds the selection to the authenticated device, and cancels capture if the device disconnects or authorization is revoked. Both transports share the H.264 pipeline, the PhoneBox window, and the OBS output. The user starts capture again after a disconnection. [Wi-Fi ADB setup](../docs/SETUP.md#use-the-webcam-over-wi-fi)

## Compact controls

New webcam widgets default to two columns by one row. The first button starts or stops video, and the second switches between the front and rear cameras. The layout editor can set the initial lens per widget. Switching while idle selects the lens for the next start. Switching during capture ends the outgoing camera session before opening the other lens. An explicit stop takes precedence over a pending switch.

A background status request keeps the controls available. A button command cancels a pending status request, and the widget discards any late result from that request. The widget disables the controls while a command is in progress or the current state does not allow that command. Existing widget positions and sizes are stored in the layout and are preserved.

## Repository context

The working branch is `spec/phone-webcam`. The local Git checkout is `C:\Projetos\PhoneBox\repo`, and `..\install` contains an earlier distribution. Build and test the agent and APK from the checkout. Run `git status -sb` and `git diff --stat upstream/main...HEAD` to review the current work.

Identify the target with `adb devices -l` and `adb -s SERIAL shell getprop ro.build.version.sdk`. When hardware is unavailable, develop the scrcpy 5.0.1 parser, synthetic fixtures, state machine, and builds, and record physical validation as pending. Use the numbered implementation sequence for API 31 and later. For API 21–30, use the Android capture approach at the end of this specification with the same control contract, agent window, and OBS output.

## Project integration

| Area | Files and conventions |
|---|---|
| Service and transport | Follow the `AddMonitor<PhoneMic>` registration in `agent/PhoneBox.Agent/Program.cs`. Routes, the monitor, and the global stop command share one `PhoneWebcam` instance. Follow the `#if WINDOWS` isolation in `PhoneMic.Windows.cs` so the portable target can build. Keep the byte parser in a separate file testable on that target. |
| Transport authorization | `UsbLink.Allowed(method, path)` delegates common routes to `Lan.AllowedOverLan`. Add explicit webcam routes and check the exact methods. Use `UsbLink.SerialsOf(authorization)` to resolve candidate devices and validate the transport. The panel's device identification header alone cannot prove device ownership. |
| Global stop | Extend `MicsCameraOff` in `ControlDeck.cs` and cover it in `ControlDeckPanicTests.cs`. Stop local capture even if microphone muting or `StopVirtualCam` fails. Preserve the outcome of each operation and report partial failures. |
| Editor and settings | Keep `Config.cs`, `config.default.json`, `config.default.linux.json`, `config.default.macos.json`, `widgets.json`, and `settings.html` consistent. Test saving, reopening, and loading legacy configurations that lack the webcam key. |
| Android panel | Add `android/app/src/main/assets/www/widgets/phone-webcam.js`, register `W['phone-webcam']` through `registry.js`, import the module from `main.js`, and add its icon to `WIDGET_ICONS`. Follow the project's DOM, localization, and agent API conventions. Render text with `textContent` and retain Chromium 83 compatibility. |
| Tests and documentation | Follow `UsbLinkTests.cs` and `PhoneMicTests.cs` in `agent/PhoneBox.Agent.Tests/`. Add webcam tests in this project and in `tools/ui-tests/phone-webcam.spec.js`. Document setup, usage, and data handling in `docs/SETUP.md`, `docs/GUIDE.md`, and `PRIVACY.md`. |

## Scope and compatibility

| Requirement | Verification |
|---|---|
| Windows desktop session, .NET 10 Windows agent, and Media Foundation H.264 decoder | Setup instantiates the decoder and reports a missing media component. |
| Android 12 or later (API 31+), a usable camera, and authorized debugging | Check the SDK and enumerate cameras on the selected device. Verify capture on the first start. |
| ADB Platform Tools and a USB data cable or paired Wi-Fi ADB connection | Confirm the chosen transport is online. Wireless ADB devices also appear in `adb devices`. |
| Official scrcpy-server 5.0.1 | Use the same file and SHA-256 expected by the microphone pipeline. Share server preparation without enabling the microphone or requiring VB-CABLE. |
| OBS Studio with Window Capture and Virtual Camera | Configure a dedicated source on the PC and verify the output in a second application's camera selector. WebSocket is required only for additional OBS controls. |

The panel remains compatible with API 21. The reference UMIDIGI BISON runs Android 11 and needs a different webcam capture implementation. Confirm the target Android version before estimating the work. Linux, macOS, iOS, webcam audio, and a native Windows virtual camera are separate deliverables. [Reference device](../extras/umidigi-bison/README.md) · [scrcpy camera compatibility](https://github.com/Genymobile/scrcpy/blob/v5.0.1/doc/camera.md)

## Usage and video pipeline

1. Open **Settings → General → Set up** under Phone webcam to check the requirements and see the OBS setup instructions. Webcam authorization is off by default. Setup and the layout editor do not start video capture.
2. Add the `phone-webcam` widget to the phone's page and enable its `control` option in the editor. Settings also provides a default lens. Start with 1280 × 720 at 30 fps. Offer 640 × 480 at 15 fps if the device advertises it. Report unsupported modes before trying to capture.
3. Show **Connecting** after the user starts the webcam. Show **Phone camera active** after the first frame is presented. The agent creates an aspect-ratio-preserving window with the stable title `PhoneBox Webcam` and a client area containing only video. Keep the window open and restored during use.
4. In OBS, add **Window Capture**, select that window, require an exact title match, capture the client area, and disable cursor capture. Configure **Virtual Camera** to output this source or a dedicated scene containing it. Start the virtual camera and select **OBS Virtual Camera** in Teams, Zoom, or the browser. PhoneBox capture and OBS output have independent states. The OBS placeholder in a call can mean that the virtual camera output is inactive. Check that OBS is running and that the virtual camera is started. [Window Capture](https://obsproject.com/kb/window-capture-sources) · [Virtual Camera output modes](https://obsproject.com/kb/virtual-camera-guide)
5. On stop, clear the window immediately and end capture. Closing the window, disabling the feature, revoking widget control, or disconnecting the selected ADB transport also ends the session. Reconnecting requires another start action. **Mics off, camera off** stops phone capture even when OBS is unavailable.

The Android camera feeds an H.264 encoder. Its stream travels over a dedicated ADB socket to the Media Foundation decoder and then to the agent window. OBS captures that window and presents it as a camera device to the calling application. The widget exchanges commands and status only. The pipeline does not need HTTP image endpoints, frame storage, or its own Windows driver. [Roadmap](../docs/ROADMAP.md) · [Original issue](https://github.com/ersinkoc/phonebox/issues/661)

## Implementation sequence

### 1. Prove the media pipeline

Start with a local Windows prototype. Use `PhoneMic.cs`, `PhoneMicStream.cs`, and `PhoneDeviceSetup.cs` to locate ADB, validate the server JAR, and create a forward. Share only the server preparation and serialize pushes per device. Generate a unique SCID per session, use an ADB-allocated local port, and explicitly select the authorized device. Each session owns its process, socket, and forward. Clean up only its own resources.

Use the same Java entry point and version as `ScrcpyAudio.ServerCommand`. Construct `video=true video_source=camera video_codec=h264 audio=false control=false tunnel_forward=true cleanup=false power_on=false` internally and validate `scid`, `camera_facing`, `camera_size`, and `camera_fps`. Use `ProcessStartInfo.ArgumentList` to invoke ADB. Keep the standard metadata enabled, separate stderr from media, and bound its retention. Exercise microphone capture concurrently to verify that both sessions can coexist.

Build a testable video reader over `Stream`. Read the initial acceptance byte, 64 bytes for the name, and the 4-byte big-endian codec ID exactly. Accept H.264 and handle codec errors before reading frames. Check the most significant bit of each 12-byte header. A set bit denotes a session packet, with width and height in the last two uint32 fields and no payload. Otherwise, extract the configuration and keyframe flags, a 61-bit PTS, and the uint32 payload length. Validate dimensions and sizes before allocation. The proposed bounds are 1920 × 1920 and 8 MiB per packet. Cover fragmented reads, EOF, and cancellation. The PCM parser uses different framing and limits. [Pinned protocol](https://github.com/Genymobile/scrcpy/blob/v5.0.1/doc/develop.md)

On Windows, initialize Media Foundation and instantiate `CLSID_CMSH264DecoderMFT`. Configure `MFVideoFormat_H264` input, pass Annex B access units with SPS/PPS before an IDR, and convert microsecond PTS to 100 ns units. Negotiate NV12 output. Drain `ProcessOutput` until `MF_E_TRANSFORM_NEED_MORE_INPUT`, handle backpressure, and renegotiate on `MF_E_TRANSFORM_STREAM_CHANGE`. Convert NV12 to BGRA using the correct stride and visible area. Present only the latest decoded frame on the WinForms thread, with at most one pending paint. Reset the decoder on a new session and wait for configuration and a keyframe. Release samples, buffers, COM objects, and bitmaps on exit. Isolate the Windows interop as configured in `PhoneBox.Agent.csproj`. [Microsoft H.264 decoder](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-decoder)

Before moving on, verify output in a real Windows calling application, check orientation with legible text, and confirm that the Android camera app can reopen the camera after stopping. Record versions, resolution, frame rate, and observed delay. The agent window or OBS preview alone does not establish that a calling application receives video.

### 2. Integrate sessions, settings, and authorization

Implement `PhoneWebcam` as a singleton with Windows capture. Other targets return `state=unavailable` and `reason=unsupported-platform`. Model `disabled / unavailable / ready / starting / streaming / stopping / error`. Serialize transitions, associate each start with a generation, and discard old callbacks. A repeated start from the owner returns the current session. A repeated stop succeeds. Stop during startup cancels the pending first frame. The original proposed timeouts were 10 seconds for the first frame and 5 seconds without video. Clean up in `finally`, including after partial failures.

Define `phoneWebcam: { enabled: false, allowWifi: false, facing: "back", width: 1280, height: 720, fps: 30 }` in `Config.cs` and the default JSON files. Normalize legacy settings and accept only valid presets. Keep settings and setup on the local administrative surface and omit private details from `ToPublic()`. Register the service and routes in `Program.cs`.

| Endpoint | Contract |
|---|---|
| `GET /api/phone-webcam` | Return sanitized status for the requester, such as `{"state":"ready","canStart":true,"canStop":false,"reason":null}`. Omit serials, paths, frames, and keys. |
| `POST /api/phone-webcam/start` | Accept an empty body and an optional validated `facing` query parameter. Recheck global authorization, the device's widget permission, and the transport identity. Return 202 on start, 200 when already active, 403 when blocked, and 409 when occupied or unavailable. |
| `POST /api/phone-webcam/stop` | Accept an empty body. Allow the owning device to stop even after widget authorization is revoked, and return the effective state. A second device cannot stop the owner's session. |
| `POST /api/phone-webcam/flip` | Accept an empty body. Validate the active session owner, widget permission, and transport before moving to the other lens. Return status and the selected lens. |
| `POST /api/phone-webcam/setup` | Local administration only. Report per-requirement diagnostics and prepare the official server only on explicit request. |

Review `UsbLink.cs`, `Lan.cs`, and the middleware in `Program.cs` before adding routes. Expose panel commands only through the authenticated ADB tunnel with exact HTTP methods. Bind the key and transport to the selected device. Reject an ambiguous transport or mismatched requester. Allow a network serial only under the explicit Wi-Fi ADB policy. Never accept a client-supplied serial, executable path, or command arguments. Test the administrative listener, USB, Wi-Fi ADB, and a second panel separately. Return a structured failure reason for unsupported Android versions, missing transports, unavailable cameras or decoders, and missing video frames.

### 3. Deliver the widget and setup flow

Register the widget in `agent/PhoneBox.Agent/widgets.json` and add the panel renderer and icon. Follow `widgets/controls.js` and [CONTRIBUTING](../CONTRIBUTING.md) for WebView compatibility. Include localized labels and a state for previews without a device bridge. Poll only while the widget is visible, and cancel requests when it is unmounted. Mounting or switching pages never starts capture. Update `tools/pages/demo.js`, the README catalog count, the setup guide, and the privacy notes. Use synthetic data to demonstrate the behavior in the editor.

### 4. Verify the delivery

| Layer | Required evidence |
|---|---|
| Agent | Test framing, invalid sizes, concurrent stop, stale sessions, timeouts, device authorization, and forward cleanup on failure. Use synthetic streams and fake transports. |
| Panel | Test rapid clicks, missing bridge, denied access, capture errors, unmounting, state restoration, lens switching, and delayed status polling in Playwright. |
| Compatibility | Build both agent target frameworks on Windows. Run `dotnet test agent/PhoneBox.Agent.Tests`, `python tools/check-release.py`, and Playwright as described in [DEVELOPMENT](../docs/DEVELOPMENT.md). When the APK changes, also run `.\gradlew.bat lintDebug assembleDebug` from `android`. |
| Physical acceptance | Run for 10 minutes at 720p30. Measure presented fps and delay by filming a timer beside the video output. The proposed targets are at least 24 fps and median delay of at most 400 ms. Record actual results, CPU usage, and sustained memory growth, if any. |
| Recovery | Exercise a busy camera, a missing lens, disconnect and reconnect, OBS shutdown, closing the capture window, permission revocation, and ten start/stop cycles with microphone capture active. Confirm the camera is available to another app, the ADB forward is gone, and the receiver retains no frame after stopping. |

Report files changed, tests, and acceptance evidence for each increment. Mocks and parser tests cover the contract. Calling-app compatibility requires physical validation.

### 5. Build, install, and repeat acceptance

Use .NET SDK 10, JDK 17, Android SDK Platform 35, Python 3, and Node 22. Run these PowerShell commands at the Git root and check each result. The widget JavaScript is part of the Android APK even though the capture pipeline is implemented in C#.

```powershell
dotnet build agent/PhoneBox.Agent -f net10.0
dotnet build agent/PhoneBox.Agent -f net10.0-windows10.0.19041.0
dotnet test agent/PhoneBox.Agent.Tests
python tools/check-release.py
Push-Location android
.\gradlew.bat lintDebug assembleDebug
Pop-Location
Push-Location tools/ui-tests
npm ci
npx playwright install chromium
npx playwright test
Pop-Location
```

1. For a hardware-free demo, run `python tools/demo-server.py`, open the editor at `http://127.0.0.1:8790/settings/` and the panel at `http://127.0.0.1:8790/panel/`, add the widget, save, and check simulated state transitions.
2. For a device test, use a signing-compatible APK. Install it with `adb -s SERIAL install -r android/app/build/outputs/apk/debug/app-debug.apk`. If the signing key differs, use a compatible build or test device to preserve existing app data. Run one instance with `dotnet run --project agent/PhoneBox.Agent -f net10.0-windows10.0.19041.0`. Confirm the ADB connection before running setup.
3. Follow the usage steps and test in a call with a second participant or receiving client. Check motion, orientation, and what happens on stop. Measure local delay with a timer and local preview in the same recording. Record remote call delay separately because it includes the network.
4. Stop capture and disable the feature in Settings. Confirm that the device camera can reopen, the panel and microphone still work, and restarting the agent leaves webcam capture off.
5. Record the tested commit, Windows and OBS versions, Android model and API level, receiving app, preset, results, and limitations. Keep any unverified acceptance criteria open. For distribution artifacts, follow `.\scripts\build.ps1` and inspect the packages in `dist/`.

## Android 5–11 follow-up

For targets below API 31, prototype capture in the APK before implementing the panel changes. Use Camera2 and `CameraManager` to query lenses and sizes, then feed the input surface of a `MediaCodec` AVC encoder. Request CAMERA permission from the visible Activity when required, provide a Stop control, and end capture if the Activity is lost, permission is revoked, or the connection drops. Use a binary transport with backpressure over the authenticated ADB tunnel and pinned TLS already used by `AgentLink.kt`. Reserve a short-lived device-bound session after the user gesture. Send AVC configuration and access units with PTS in bounded messages. Normalize to Annex B before the shared decoder. Test actual camera and encoder combinations and coexistence with the panel before assuming 720p support. This path needs separate native code, permission tests, and sizing validation. [Camera2](https://developer.android.com/reference/android/hardware/camera2/package-summary) · [MediaCodec](https://developer.android.com/reference/android/media/MediaCodec)
