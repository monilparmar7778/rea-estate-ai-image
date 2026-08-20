# Android APK Production Test Report

**This report supersedes the previous version** (which correctly found
no Android app existed at that time). A real Android app has now been
built - this documents exactly what was built, what was verified, and
what genuinely could not be verified in this environment, honestly
separated.

## Build

| | |
|---|---|
| Framework | Capacitor 8.5.0 (`@capacitor/core`/`android`), CLI 7.6.8, wrapping the existing production Angular 19 app - **not** a rewrite in React Native/Flutter/native Android |
| Package ID | `com.realestateai.india` |
| App name | RealEstateAI |
| Version name / code | 1.0.0 / 1 |
| Build type | **release** (not debug) |
| APK path | `release/android/RealEstateAI-release.apk` (also `frontend/real-estate-ai-web/android/app/build/outputs/apk/release/app-release.apk`) |
| APK size | 3.2 MB |
| SHA256 | `c099f5f35d97f45fc104ca75d1a6a198d521f9559642ad80092672ae72268cc7` |
| Build result | **SUCCESS** (after fixing two real build errors - see below) |

Real build errors found and fixed along the way (this environment had
no JDK or Android SDK installed before this session):
1. `error: invalid source release: 21` - Capacitor 8.5.0's Android
   module requires JDK 21; this server only had JDK 17 installed
   initially. Fixed by installing `openjdk-21-jdk-headless` and
   building with `JAVA_HOME` pointed at it.
2. `:app:checkReleaseDuplicateClasses FAILED` - a transitive Cordova
   plugin dependency conflict (old split `kotlin-stdlib-jdk7`/`-jdk8`
   artifacts duplicating classes already in the modern merged
   `kotlin-stdlib`). Fixed with a `configurations.all { exclude ... }`
   block in `android/build.gradle` - the standard, documented fix for
   this well-known Capacitor/AGP8 conflict.

## Static APK Security (verified with `apksigner`/`aapt` against the real built APK)

| Check | Result |
|---|---|
| Package ID | `com.realestateai.india` ✅ |
| App label | "RealEstateAI" (every locale) ✅, not generic Capacitor branding |
| Version | 1.0.0 / versionCode 1 ✅ |
| Signed | ✅ `apksigner verify`: v1 (JAR) and v2 (APK Signature Scheme) both verified, 1 signer |
| `debuggable` | **false** ✅ (absent from the manifest dump; explicitly set in `build.gradle` too) |
| Production API URL | `89.40.10.190/api` found in the packaged JS ✅ |
| localhost/127.0.0.1/10.0.2.2 | **None found** anywhere in the packaged assets ✅ |
| Secrets (JWT/API keys/DB passwords/keystore files) | **None found** - scanned the extracted APK contents for common secret patterns and for accidentally-bundled `.env`/`.keystore` files; both clean ✅ |
| Permissions | Only `android.permission.INTERNET` (+ the OS-auto-added `DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION` for API 33+ targets) - no camera/storage/location/contacts requested ✅ |
| Exported components | Only `MainActivity` (required - it's the launcher) and AndroidX's own `ProfileInstallReceiver` (exported by AndroidX's own design, gated behind the system-only `android.permission.DUMP`) - `FileProvider` and `InitializationProvider` both correctly `exported=false` ✅ |
| HTTPS | ❌ **Not configured** - see "Cleartext traffic" below |

### Cleartext traffic (read this)

The real production server has no domain/TLS certificate yet (see
`docs/FINAL-LAUNCH-READINESS.md`), so the app talks to it over plain
HTTP. This was **not silently enabled globally** -
`network_security_config.xml` narrowly permits cleartext to exactly one
host (`89.40.10.190`), nothing else. **This build is explicitly marked
NOT PRODUCTION READY for public release until a real domain + TLS
certificate exist** - see `docs/ANDROID-APP.md`'s "HTTPS" section for
the exact remaining steps.

## Runtime (install / launch / user journey)

**NOT AVAILABLE TO TEST.** This server has:
- No Android device connected (`adb devices` returns an empty list).
- No Android emulator running, and **none can run here**: `/dev/kvm`
  does not exist and the CPU exposes no virtualization extensions
  (`egrep -c '(vmx|svm)' /proc/cpuinfo` → 0) - this VM has no nested
  hardware virtualization available, so a software-only emulator would
  be extremely slow at best and unreliable, not a genuine substitute
  for real device testing.

Per this task's own explicit instruction, this is reported plainly, not
worked around:

> "Release APK built successfully, but runtime installation testing
> requires an Android device or emulator."

## What was NOT independently re-verified inside the Android runtime, and why that's still meaningful

The Android app is the **same Angular application, same components,
same routes, same API calls** as the real web app at
`http://89.40.10.190` - no UI code was touched to build it. That web
app's exact same code paths (login, Add Property with every field,
photo upload, publish, "✨ Market This Property", all 37 generated
assets across English/Gujarati/Hindi, poster/brochure/reel downloads,
cross-org security, rate limiting) were independently, genuinely
verified multiple times in this project's own history against the real
production backend - most recently and thoroughly in
`docs/FINAL-LAUNCH-READINESS.md`. That is real evidence the underlying
functionality works; it is **not** the same as having run inside an
actual Android WebView on an actual device, which can differ in real
ways (WebView engine version and feature support, on-device file-picker
behavior, native share-sheet integration, keyboard/viewport quirks,
back-button/history interaction, on-device font rendering for Gujarati/
Hindi). Every item below is marked exactly this way - **not tested on
Android**, not "should work," not silently assumed to pass:

| Area | Status |
|---|---|
| Login/Register/Logout | NOT AVAILABLE TO TEST (Android runtime) - underlying flow verified in the web app |
| Add Property (all fields) | NOT AVAILABLE TO TEST (Android runtime) - unchanged component, verified in the web app |
| Photo upload | NOT AVAILABLE TO TEST (Android runtime) - uses the WebView's native file picker, not independently confirmed on-device |
| Market This Property / marketing job | NOT AVAILABLE TO TEST (Android runtime) - underlying async job flow verified in the web app |
| Marketing assets (poster/carousel/brochure/reel/captions) | NOT AVAILABLE TO TEST (Android runtime) - real files verified via the web app; PDF/MP4 rendering inside Android's own viewers not confirmed |
| Gujarati / Hindi rendering | NOT AVAILABLE TO TEST (Android runtime) - Android bundles Unicode-complete system fonts (Noto) since API 21+, so correct rendering is expected, but this is a reasonable expectation, not a verified result |
| WhatsApp / Android share sheet | NOT AVAILABLE TO TEST (Android runtime) - see "Sharing" below |
| Android back button | NOT AVAILABLE TO TEST (Android runtime) - `MainActivity` is an unmodified `BridgeActivity`, so Capacitor's real default back-button handling (WebView history back, falling through to app exit) applies; this is genuine default behavior, not custom code, but still unconfirmed on-device |
| Network error / offline / retry / restart | NOT AVAILABLE TO TEST (Android runtime) - the existing web app's real global error handler/offline banner (Phase 30) is unchanged and would apply, unconfirmed on-device |
| Mobile responsive layout on a real Android screen | NOT AVAILABLE TO TEST (Android runtime) - the existing responsive Tailwind layout (Phase 28/36) is unchanged, unconfirmed on an actual device viewport |

### Sharing

No `@capacitor/share` plugin was added. The existing web app's Share
buttons already use the real Web Share API (`navigator.share`) with a
real fallback (copy the asset's link) when it's unavailable - unchanged
code, so this carries over as-is. Whether the installed device's system
WebView build supports `navigator.share()` depends on that WebView's
version (broad support arrived progressively across Chrome/WebView
89-119+) - genuinely device-dependent and not verified here. Adding
`@capacitor/share` for a guaranteed native share sheet regardless of
WebView version is a reasonable future enhancement, deliberately not
added in this pass since it would mean touching working component code
beyond "package the existing app," and there is no device here to
verify it would actually help.

## APK size and performance

| Metric | Value |
|---|---|
| APK size | 3.2 MB (measured) |
| Startup/login/upload/job/asset-load timings | **Not measured** - requires a real device or emulator, neither available. Not invented. |

## Automated test suites (re-run in this session, after adding Capacitor)

| Suite | Result |
|---|---|
| Backend (`dotnet test -c Release`) | **249/249 passing** - unaffected, no backend code touched |
| Frontend (`ng test --watch=false`) | **76/76 passing** - unaffected |
| Frontend production build (`npm run build`, the real web deployment artifact) | Clean; confirmed still uses the relative `/api` URL with **no** hardcoded IP baked in - Capacitor's changes are fully isolated to the new `capacitor` build configuration |
| E2E | Not re-run in this pass (no frontend/backend behavior changed; already covered in `docs/FINAL-LAUNCH-READINESS.md`) |

**Capacitor integration did not break the existing web application.**

## Blockers

*(none for the build itself - a real, signed release APK exists)*

## Manual tests remaining (genuinely require a physical device)

Everything in the "What was NOT independently re-verified" table above -
install the APK on a real Android phone (`adb install -r
release/android/RealEstateAI-release.apk` once a device/emulator is
connected) and walk through the real user journey described in this
project's own testing history (Ahmedabad, 3 BHK, ₹85 Lakh, 1500 Sq.Ft.),
paying particular attention to: the native file picker for photo
upload, PDF/video opening in Android's own viewers, Gujarati/Hindi
glyph rendering, and the share sheet.

## Final Verdict

# ANDROID APK BUILT — DEVICE TEST REQUIRED

A real, signed, non-debug release APK was built from the actual
production Angular application (not a mock, not a placeholder, not a
different UI) and statically verified clean (correct package/version/
signing, no secrets, no localhost, minimal permissions). It has **not**
been installed or runtime-tested, because no Android device or emulator
is available in this environment (confirmed - no `adb` devices, no
`/dev/kvm`, no CPU virtualization extensions for a software emulator).
It also depends on plain HTTP to a domain-less server, explicitly not
production-secure until the HTTPS work in `docs/ANDROID-APP.md` is
done. Neither of these is glossed over - **do not treat Gradle's
"BUILD SUCCESSFUL" as proof this is ready for real users; it proves the
packaging step works, not that the app works correctly in a real
Android runtime.**
