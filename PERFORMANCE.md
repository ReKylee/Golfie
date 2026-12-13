# Android performance

## Versioned economy on Pixel 6 Pro

Measured 13 December 2026 on a Pixel 6 Pro, Android 17/API 37, 1440 × 3120, Unity 6000.7.0f1, ARM64 IL2CPP, Android Development. The measurement build used a temporary component in an isolated project copy. It recorded Unity's render and memory counters and timed 300 consecutive frames at a time. The component is absent from the project and the development APK left on the phone.

### Cold start and offline use

With no prior player and no network permission, Unity drew the first Game frame at 2.40 seconds and finished the iris reveal at 3.30 seconds on the player clock. The map offered practice. A simulated win gave no progress. With the same installation online, anonymous sign-in delivered the first 50-coin gift.

A cold offline restart restored those 50 coins. An eligible first-hole result showed one pending claim. On reconnect the balance reached 200 coins, Hole 2 unlocked, and the competitive XP board stayed empty. A separate player-targeted Game Override changed the Clubhouse Ball from 400 to 325 coins. After another offline restart the shop kept 325 and disabled checkout. It returned to 400 after the override was removed and the player reconnected.

The offline and online builds shared an isolated application ID, signing key and game data. Only their manifests differed. Removing the INTERNET permission simulated an unreachable service while leaving the rest of the phone connected. This exercise used the development Scorecard.

### Render cost

The comparison used the same anonymous player, shop visit and Hole 2 practice card. Once the iris closes, Golfie hides the map canvas and the two bars. It restores them before opening the iris. Each row reports a settled 300-frame sample. Times are in milliseconds. Unity memory is peak Total Used Memory in decimal MB.

| View | FPS | Median | p95 | Draw calls | Unity MB |
| --- | ---: | ---: | ---: | ---: | ---: |
| First offline map | 60.01 | 16.59 | 19.79 | 43 | 197.28 |
| Online map, after gift | 60.01 | 16.69 | 19.58 | 41 | 207.31 |
| Shop, nine listings | 60.05 | 16.50 | 20.56 | 65 | 215.61 |
| Practice card, map rendering behind it | 59.98 | 16.67 | 20.45 | 51 | 215.15 |
| Practice card, map canvas hidden | 60.08 | 16.73 | 20.74 | 42 | 214.77 |
| Practice card, map and bars hidden | 60.03 | 16.67 | 20.30 | 13 | 214.60 |

The covered menu accounted for **38 of 51 draw calls** on this card. In the final capture the first Game frame arrived 3.572 seconds after the Android cold launch command, and the iris finished opening at 4.483 seconds. The phone clock supplied both timestamps. The controls returned on leaving the card.

Android reported **557,076 KiB PSS** on that card, including 195,592 KiB in the graphics category. This exceeds the 350 MB process budget even though Unity's own allocation counter was lower. The first online gift window averaged 56.88 FPS. Short settled samples near 60 FPS cannot establish sustained thermal performance. Release memory, a 3 GB phone, playable course draw calls and level-to-level timing still need measurement on their respective builds and hardware.

## Earlier shop profiling

The first Shop opening fell from **148.637 ms to 73.464 ms** on the Pixel 6 Pro, a 50.6% reduction. Creating the Unity IAP controller during that interaction cost 94.761 ms. The controller now initializes once when the authenticated account is bound; pending purchases recover after save synchronization. Shop metadata still loads on demand.

## Capture conditions

Measured on 7 December 2026 with Unity's native Player Profiler over USB: Pixel 6 Pro, Android 17/API 37, 1440 x 3120, OpenGL ES 3.2 on Mali-G78. Both APKs used Unity 6000.6.8f1, ARM64 IL2CPP, OptimizeSpeed and the Android Development profile's Instrumented variant. Script debugging and deep profiling were off.

Both captures opened Shop for the first time after restarting the app process. They used the same player at revision 16, rules version 13, 350 Coins and 480 XP, with nine shop cards. Reinstalling each APK preserved app data. Driver caches were warm. Google Play billing was unconfigured, so these measurements cover browsing and metadata loading, not a completed real-money checkout.

## Measurements

| First Shop opening | Before | After |
| --- | ---: | ---: |
| CPU frame | 148.637 ms | 73.464 ms |
| `ShopPopup.OnEnable` | 123.835 ms | 27.827 ms |
| IAP controller construction during Shop | 94.761 ms | No call |
| GC allocated in frame | 396,226 B | 436,539 B |
| Draw calls | 46 | 46 |
| SetPass calls | 42 | 42 |
| Texture memory | 71.639 MiB | 71.639 MiB |

The controller work moved to account startup; it was not eliminated. This capture shows a CPU improvement, while allocation in the opening frame increased by 40,313 B. The later native catalog callback still produced a 77.958 ms frame, above the 16.7 ms target.

| Native Profiler before | Native Profiler after |
| --- | --- |
| ![Pixel Player opening frame, 148.64 ms](Milestones/5/profiler-before.png) | ![Pixel Player opening frame, 73.46 ms](Milestones/5/profiler-after.png) |

The selected zero-based frame indices are 34 and 32; the Profiler toolbar displays 35 and 33. [Recorded counters, markers and artifact hashes](Milestones/5/profiler.json) retain the native output. The baseline APK's recorded source snapshot included uncommitted changes, so its SHA-256 identifies the tested artifact. The after APK was built from `cea73f1`; [the IAP change](https://github.com/ReKylee/Golfie/commit/9bc202b) contains the fix.

Each capture covers roughly five seconds. Excluding the initial partial frame, CPU medians were 16.643 and 16.648 ms; p95 values were 17.049 and 17.030 ms. These samples establish the first-opening improvement, not sustained thermal or production performance. The fraction just above 16.667 ms includes frame-cap jitter and is not a dropped-frame rate.

## Android textures

The [native import audit](Milestones/5/textures.json) ranks project textures by Editor-loaded object memory; it does not report phone GPU residency. The largest assets have explicit Android overrides and Read/Write disabled.

| Texture | Imported dimensions | Max size | Android format | Mipmaps |
| --- | --- | ---: | --- | --- |
| Canopies | 2048 x 1024 | 2048 | ASTC 6 x 6 | Off |
| Hazards | 1440 x 1320 | 2048 | ASTC 5 x 5 | Off |
| Grain | 512 x 512 | 512 | ASTC 4 x 4 | On |

Grain keeps mipmaps because it repeats across material surfaces. Sprite textures do not need them here.

## Allocation and disk work

`CoinRewardEffect` prewarms 12 images in Unity's `ObjectPool<Image>`, stores active flights in a fixed struct array and returns each lease in O(1). The native Play Mode test measured **0 managed bytes** across 64 warmed rent/animate/return cycles on its caller thread. This covers the component's code, not Canvas rebuilds or whole-frame GC. Confirmed rewards trigger the effect; snapshots and pending rewards do not.

Save parsing, detached copies and atomic disk writes run on workers. State adoption, SDK calls and UI events remain on Unity's main thread. Native tests cover publication order, failed writes, interrupted lifetimes and persistence before proof acquisition. See the [test results](Milestones/5/test-results.json).

## Android packaging

The final Development APK is **64,322,631 B**, down from 105,281,299 B after a native Clean Build and shared shop preview entries. Most of that reduction removes incremental packaging free space; compressed ZIP entries decreased by 169,264 B. This comparison does not measure runtime performance.

Coin, ball and diamond previews each have one Addressables shop bundle owner, shared by nine product bundles. Both final packages matched all 12 bundle hashes from the build layout. The HUD retains its direct diamond reference. The [verification record](Milestones/6/cloud-verification.json) contains the package sizes, source commits and hashes.

## Frame target

`Bootstrap.Awake` sets `Application.targetFrameRate = 60`. The [6 December decision](DECISIONS.md#2026-12-06---android-frame-rate) records the responsiveness and battery trade-off.
