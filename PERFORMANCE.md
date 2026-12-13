# Android performance

## Reward rendering on Pixel 6 Pro

The Game camera draws a Screen Space Camera HUD and up to twelve pooled `MeshRenderer` coins above it. A full-screen RectTransform keeps the 3D children aligned with the UI when the display changes. The shared coin mesh stays on the GPU. Returning the last coin leaves no reward renderers active.

### What the player sees

On 13 December 2026, two runs of the same Android Development player recorded **24,384 Unity frames**. Each rendering mode contributed 6,096 frames, 24 three-coin flights and 48 twelve-coin flights. All four held the 60 FPS target. Median Unity frame intervals were 16.63 to 16.65 ms. Across 899 sampled [Android display intervals](https://developer.android.com/games/sdk/frame-pacing) from the game's SurfaceView in the second run, the longest interval was 17.03 ms. The samples cover the end of each block. Perfetto's FrameTimeline did not identify individual game SurfaceView frames.

### Where the work went

Each column below describes a frame with all twelve coins in flight. Times are p95 milliseconds. The two GPU columns show separate runs because the first rotation had unusually high GPU readings in two modes, including at idle. The second run omitted warm-up screenshots. The cause of the first rotation's spike is uncertain.

| Renderer | Draws / SetPass | Vertex + index upload B | Main | Render | GPU run 1 | GPU run 2 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Overlay canvas | 36 / 31 | 1,018,672 | 6.67 | 6.86 | 9.90 | 9.85 |
| Camera canvas | 36 / 30 | 1,018,672 | 7.01 | 3.12 | 13.80 | 6.09 |
| Pooled mesh renderers | 47 / 30 | 2,320 | 7.35 | 3.68 | 6.72 | 6.83 |
| Explicit GPU instancing | 36 / 30 | 2,320 | 7.19 | 3.65 | 16.44 | 6.70 |

Each mode drew 26,576 vertices and 21,532 triangles. Both 3D methods held [geometry uploads](https://docs.unity3d.com/6000.0/Documentation/Manual/ProfilerRendering.html) at the idle map's 2,320 bytes in the measured window. This counter excludes instance properties and other GPU traffic. The median twelve-coin flight added about 54 MiB of vertex and index uploads on either canvas and 0.06 MiB with either 3D method. All four measured zero managed allocations in the steady windows.

The camera canvas alone reduced render-thread time and had the lowest GPU p95 in run two. The pooled renderers retained most of that gain while removing the repeated geometry transfers. Relative to the overlay they lowered render-thread and GPU p95 in all eight twelve-coin rounds. Main-thread p95 increased by 0.68 ms in flight and 0.77 ms at idle. Three-coin flights showed little render-thread benefit, from 3.85 to 3.71 ms. The old overlay had the lowest idle main-thread cost.

[Instancing](https://docs.unity3d.com/6000.0/Documentation/Manual/GPUInstancing.html) saved eleven draws over the pooled renderers. The 0.03 ms difference in render-thread p95 was smaller than the variation between rounds. At twelve coins, native renderers handle sorting, visibility and transforms without a second script maintaining and submitting matrices. Revisit instancing if the simultaneous count grows. A smaller mesh could help both approaches if it preserves the spinning rim and inlay.

### Method and limits

The isolated player used Android 17, Unity 6000.7.0f1, ARM64 IL2CPP, OpenGL ES 3, a 1080 × 2340 surface, a local practice map and the same 2,066-vertex mesh and LitMotion flight in every mode. In each run four rotations balanced the position of each mode. Each block warmed its pool, settled for 30 frames, recorded 120 idle frames, then ran three groups of 3, 12 and 12 coins. The central 320 to 760 ms window excludes takeoff and landing. The analysis accounts for [Unity's four-frame timing delay](https://docs.unity3d.com/6000.0/Documentation/Manual/frame-timing-manager.html) and one frame for completed render counters. No timing timestamps were missing or repeated. [CPU thread times](https://docs.unity3d.com/6000.0/Documentation/Manual/frame-timing-manager-counter-reference.html) overlap GPU work and should not be added together.

The first run's median combined [hardware power readings](https://perfetto.dev/docs/data-sources/battery-counters) across CPU, GPU, DDR, memory interface and fabric were 627, 635, 616 and 618 mW respectively during repeated bursts. These rails include other processes. Android reported thermal status 0 at the sampled boundaries. Two four-minute runs on one USB-connected phone cannot establish battery life, long-session thermal behavior or performance on a lower-end phone.

The comparison used a temporary 3D parent aligned to the HUD and the original launch path. The integrated scene uses the reward anchor directly and now flies from the completed hole or claimed gift. The Editor showed 40 draws at rest, 52 with twelve visible renderers and 40 after landing. The profiling scripts and shader variants were confined to the isolated copy.

## Pixel 6 Pro after the rendering changes

Measured 13 December 2026 on Android 17, OpenGL ES 3, ARM64 IL2CPP, Unity 6000.7.0f1. The profiling build used its own Android package and a local test profile. Only this copy contained frame counters. The local profile opened the practice scorecard without sign-in or online rewards. A simulated win on Hole 1 moved Play to Hole 2 and a process restart kept that selection.

The table uses settled 300-frame samples. Frame times are in milliseconds. Unity MB is peak Total Used Memory. Android MB is a separate [process PSS](https://developer.android.com/tools/dumpsys#meminfo) sample in decimal MB. Graphics is part of PSS. Unity and Android totals overlap.

| View | FPS | Median | p95 | Draws | Unity MB | Graphics MB | Android MB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Earlier build, same local profile | 59.93 | 16.69 | 20.25 | 43 | 175.95 | 194.6 | 514.8 |
| Updated map after restart | 60.01 | 16.60 | 20.26 | 38 | 142.60 | 157.0 | 464.7 |
| Shop with nine offers | 59.97 | 16.64 | 20.74 | 63 | 153.10 | 158.7 | 481.8 |
| Practice scorecard after the shop | 59.99 | 16.94 | 20.94 | 11 | 152.55 | 158.7 | 481.7 |

The earlier map showed an offline warning and Retry action. The updated map identifies local play and hides those controls. The draw reduction includes that difference. The updated player reached the first Game frame at 2.402 seconds and finished the iris reveal at 3.318 seconds on Unity's clock. At the first shop opening a 300-frame window averaged 56.19 FPS. These short samples do not establish sustained performance.

### Where the memory went

On the updated map Android reported 153,340 KiB of graphics, 143,760 KiB of other private memory, 89,412 KiB of code and 37,096 KiB of native heap. A separate sample after opening the shop found 136,964 KiB in anonymous writable mappings, 52,744 KiB in libil2cpp.so and 20,820 KiB in libunity.so. The anonymous total cannot be assigned to specific objects from the mapping names alone.

Unity reported 75 loaded textures totaling 17,720,518 bytes and one created render texture of 1,049 bytes. The largest textures were the background and two font atlases. The measurement build included the new camera and mesh changes but preceded the final atlas repack. Graphics memory also includes the display buffers.

| Surface on the same device | Draws | FPS | Graphics MB | Android MB |
| --- | ---: | ---: | ---: | ---: |
| 1440 × 3120 | 38 | 60.01 | 157.0 | 464.7 |
| 1080 × 2340 | 38 | 59.99 | 99.9 | 404.2 |
| 720 × 1560 | 38 | 59.99 | 62.4 | 371.3 |

The [Android game mode experiment](https://developer.android.com/games/optimize/adpf/gamemode/gamemode-interventions) changed only the profiling package's surface. The phone kept its normal display settings. Unity reported the same texture total at 1440 and 1080 pixels wide. Reducing the surface size changed graphics memory far more than merging more draw calls could explain. Even at 720 pixels wide the development process exceeded the 350 MB budget. The profiling app was returned to standard mode and uninstalled.

### Installed build

Both Android build profiles use Unity's [Fixed DPI](https://docs.unity3d.com/6000.0/Documentation/Manual/class-PlayerSettingsAndroid.html) with a target of 420 and a quality factor of 1. This caps the game surface on high-density screens. The mobile render pipeline runs at scale 1 within that surface. Devices reporting 420 DPI or below keep their native resolution.

The regular development app ran in Android's standard game mode at 560 DPI. Unity reported a 1080 × 2340 EGL surface on the 1440 × 3120 display. At the first-launch age prompt the native-size build used 456,038 KiB PSS and 152,016 KiB graphics. The installed 420 DPI build used 393,761 KiB PSS and 94,256 KiB graphics. The latter is **403.2 MB PSS**, 53.2 MB above target. Both builds contained the repacked atlases. The later build also removed the premature Retry notice during onboarding. These samples cover the age screen. Signed-in sessions, a release build and a 3 GB device still need separate measurements.

### Android package

The development APK with the new atlases contained one 4096 × 2048 ASTC 6×6 background (3,737,376 bytes), one 1024 × 1024 ASTC 4×4 UI page (1,048,576 bytes), a 512 × 512 map atlas (262,144 bytes) and the canopies (935,712 bytes). Repacking removed 4,250,736 uncompressed texture bytes. Removing the obsolete hazards reference saved another 1,216,512 bytes. The original tiles survive as sprite metadata with no second set of textures.

Excluding the duplicate map from Addressables removed a 6,310,480-byte compressed bundle. Compressed ZIP entries in the 420 DPI build were 9,393,494 bytes smaller than in the earlier development installer. ZIP overhead varied separately. The package size difference does not predict resident memory.

The final 420 DPI APK is 75,572,073 bytes. A clean Gradle packaging pass removed 26,836,091 bytes of unused ZIP space. All 515 entry payloads matched the incremental build. The APK passed signing and 16 KiB alignment checks.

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

## Canvas and memory investigation

On 13 December 2026, Unity 6000.7.0f1 ran the Game scene in the Windows Editor at 1284 × 2778 with the mobile pipeline. These measurements describe scene dependencies and render targets. Android process memory still needs a new device capture.

| Capture | Textures referenced by Game | Unity texture bytes | Shared coin mesh bytes |
| --- | ---: | ---: | ---: |
| Local map | 34 | 51,202,124 | 196,488 |
| Twelve coins in flight | 34 | 51,136,436 | 196,488 |
| First shop visit, nine rows | 37 | 52,449,940 | 196,488 |
| After closing the shop | 37 | 52,449,940 | 196,488 |
| After the fourth visit and close | 37 | 52,449,940 | 196,488 |

The four largest map and extension textures accounted for 26,073,856 bytes on the first visit. The shop retained three additional textures for reuse. Their measured total stayed flat over the next three visits. The Editor uses desktop compression. Android uses a different import format.

At render scale 0.8, Unity allocated 9,129,140 bytes for intermediate color and 18,257,124 bytes for depth at 1027 × 2222. Changing to native scale removed both targets in the same session. The simulator's own render target stayed allocated. Native scale increases the pixel count for future 3D course geometry, so measure course GPU time on device.

The earlier reward canvas drew one shared 3D mesh with two metal colors. It needed no second camera, light or render texture. The original map also appeared in an Addressables bundle despite being part of Game. The runtime already used the embedded copy.

### Reward and map batching

The following samples use Unity Editor rendering counters for individual Game frames. The earlier table records the mesh before removing duplicate vertices. All 1,720 triangles retained their positions, normals, colors and UVs in the same order. The mesh fell from 2,410 to 2,066 vertices and measured 184,104 bytes in the updated scene.

| Editor frame | Draw calls | SetPass calls | Vertex upload bytes | Index upload bytes |
| --- | ---: | ---: | ---: | ---: |
| Map, no coins | 50 | 42 | 83,952 | 3,312 |
| Map with 12 coins, original vertices | 51 | 43 | 1,173,712 | 129,072 |
| Map with 12 coins, shared vertices | 51 | 43 | 1,025,104 | 129,072 |

The effect added one draw and returned to zero extra draws when the last coin landed. Sharing identical vertices cut the effect's vertex uploads by 148,608 bytes per full flight frame. All coins already share a [uGUI canvas batch](https://unity.com/how-to/unity-ui-optimization-tips). GPU instancing would require a different render path. A sprite animation would add textures for the different spin angles.

The pulsing hole number originally rebuilt 1,100 map vertices per frame. A subcanvas on the plate inside the first node split the surrounding batches and raised the draw count from 50 to 58. Moving the active plate into a single canvas above the markers kept the other nodes together. Only 28 vertices now change with the pulse. The canvas moves with the map, sits below the ball and has no raycaster. A solid camera clear also removed a skybox hidden behind the menu.

| Final Editor frame | Draw calls | SetPass calls | Vertex upload bytes | Index upload bytes |
| --- | ---: | ---: | ---: | ---: |
| Pulsing hole number | 51 | 43 | 2,480 | 96 |
| Pulse and 12 coins | 52 | 44 | 943,632 | 125,856 |
| After the coins landed | 51 | 43 | 2,480 | 96 |

### Map and UI textures

The Editor bakes the hazard mask and fairway material into `Fairway.png`. Three RawImages use one 1632 × 3932 texture for the full-size 1080 × 3920 course and two 540 × 1960 overscroll regions. Padding isolates the edges across compression blocks.

Edit each tree under **CoreMap > Decor**. All 80 Images share the canopy sheet and the standard UI material. Move, scale, rotate or swap a tree without rebaking the fairway. Keep the trees together in the hierarchy so uGUI can batch them.

In a stationary practice map in the Windows Editor, hiding the trees changed the draw count from 42 to 41. Restoring them brought it back to 42. The trees contributed 320 vertices and 160 triangles. All three samples used 36 SetPass calls and uploaded 2,480 vertex bytes and 96 index bytes each frame. This measures batching while the hole number pulses. It does not measure GPU overdraw or the cost of scrolling.

At ASTC 6 × 6 with no mipmaps, the expected fairway payload is 272 × 656 blocks × 16 bytes, or 2,854,912 bytes. Including the 935,712-byte canopy sheet, the total falls from 4,673,088 to 3,790,624 bytes. These are storage calculations. The earlier Android package used the original four textures.

The map and scorecard share the 273 × 190 `CoursePlate` sprite. Its four layers preserve the draw order of shadow, edge, turf and cup. Unity's atlas preview dropped from 512 × 512 to 512 × 256 for the plate and path dot. The path stays one mesh. Hole transforms, flags, hit targets and moving number plates remain independent. The card, wallet and pill shadows use nine-slicing with shorter uniform center strips.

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

The [milestone 5 import audit](Milestones/5/textures.json) ranked textures by Editor-loaded object memory. The hazard mask now lives with the Editor sources. The current Android imports use the following settings.

| Texture | Imported dimensions | Max size | Android format | Mipmaps |
| --- | --- | ---: | --- | --- |
| Fairway | 1632 x 3932 | 4096 | ASTC 6 x 6 | Off |
| Canopies | 2048 x 1024 | 2048 | ASTC 6 x 6 | Off |
| Grain | 512 x 512 | 512 | ASTC 4 x 4 | On |

Grain keeps mipmaps because it repeats across material surfaces. Sprite textures do not need them here.

## Allocation and disk work

`CoinRewardEffect` rents up to 12 instances of `RewardCoin` on demand through `IObjectPool<Transform>.Get(out …)`. Each flight holds one lease. Landing or cancellation disposes it in O(1). One unscaled LitMotion handle advances the active flights and samples the wallet once per animation tick. The allocation test covers warmed rentals, animation and return on the calling thread. It excludes first creation, canvas rebuilds and whole-frame GC.

Save parsing, detached copies and atomic disk writes run on workers. State adoption, SDK calls and UI events remain on Unity's main thread. Native tests cover publication order, failed writes, interrupted lifetimes and persistence before proof acquisition. See the [test results](Milestones/5/test-results.json).

## Android packaging

The final Development APK is **64,322,631 B**, down from 105,281,299 B after a native Clean Build and shared shop preview entries. Most of that reduction removes incremental packaging free space; compressed ZIP entries decreased by 169,264 B. This comparison does not measure runtime performance.

Coin, ball and diamond previews each have one Addressables shop bundle owner, shared by nine product bundles. Both final packages matched all 12 bundle hashes from the build layout. The HUD retains its direct diamond reference. The [verification record](Milestones/6/cloud-verification.json) contains the package sizes, source commits and hashes.

## Frame target

`Bootstrap.Awake` sets `Application.targetFrameRate = 60`. The [6 December decision](DECISIONS.md#2026-12-06---android-frame-rate) records the responsiveness and battery trade-off.
