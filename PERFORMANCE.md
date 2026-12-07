# Android performance

Home and warm Shop browsing stayed near the 60 fps target on the Pixel 6 Pro. The first Shop opening had a 203 ms frame, including 190 ms of UI shader-program creation. Native startup shader warmup removed on-demand shader-program creation from the subsequent first-open capture. First activation and content completion still produced visible hitches; they are not described as resolved.

## Device and capture conditions

The current captures use a Google Pixel 6 Pro, Android 17/API 37, 1440 x 3120, Unity 6000.6.8f1, ARM64 IL2CPP, and the Android Development profile's Instrumented managed-code variant. Script debugging and deep profiling were disabled. Remote Config assigned economy manifest 8. Measurements were taken on 7 December 2026.

The selected renderer was OpenGL ES 3.2 on Mali-G78. Unity first probes Vulkan, but the existing Android compatibility filter rejects this Pixel 6 model and selects OpenGL ES. That filter was preserved.

Each native Unity Profiler capture recorded 300 Player frames. The summary excludes the first partial frame and analyzes 299 frames. These are short, approximately five-second samples with a 60 fps cap. They do not establish Release performance, sustained thermal behavior, or performance on other phones. GPU frame timing was available; detailed GPU sample profiling was not enabled.

## Observed frame costs

| Workload | CPU median (ms) | CPU p95 (ms) | CPU maximum (ms) | Mean GC bytes/frame | Peak GC bytes/frame |
| --- | ---: | ---: | ---: | ---: | ---: |
| Home idle, before startup warmup | 16.679 | 17.101 | 17.841 | 1 | 64 |
| First Shop opening, before startup warmup | 16.686 | 17.202 | 202.891 | 6,255 | 970,375 |
| Warm Shop categories and scrolling | 16.667 | 17.121 | 18.478 | 672 | 129,854 |
| First Shop opening, native startup warmup enabled | 16.686 | 17.140 | 138.662 | 6,221 | 967,687 |

Median GC allocation was zero in every capture, but first activation and interaction allocated memory. Warm browsing included Skins, Packs and All selections and drag gestures. The visible catalog contained the available virtual-currency listings. Real-money listings without valid Google Play metadata remained unavailable; this is not a measurement of a configured real-money storefront.

The post-warmup GPU median was 15.545 ms and p95 was 18.947 ms. Small CPU timing differences around 16.667 ms include frame-cap jitter; the fraction barely exceeding that threshold is not treated as a dropped-frame percentage.

[Baseline counters and capture details](Milestones/6/DeviceVerification/profiler-baseline.json) and [startup-warmup evidence](Milestones/6/DeviceVerification/shader-warmup.json) retain the measurements. Raw binary Profiler captures and diagnostic logs remain in the ignored verification output.

## Native startup warmup

[AndroidOpenGLES.graphicsstate](Unity/Golfie/Assets/_Project/Settings/AndroidOpenGLES.graphicsstate) contains the 20 shader variants recorded from the actual phone's Home and Shop views. It contains no Vulkan PSO states. Unity imported it as Android/OpenGLES3 at the Mobile quality level.

Graphics Settings selects that collection with Collection Startup Behavior set to Warmup, Warmup Asynchronously disabled, and Warmup After Showing First Scene disabled. Trace mode and cache-miss tracing are off. No runtime warmup component or global shader warmup was added.

The native startup log confirms that parallel PSO creation is unsupported on this device and that GraphicsStateCollection uses shader-variant warmup. This is Unity's documented fallback for legacy graphics APIs; see the [Unity 6.6 GraphicsStateCollection reference](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/rendering/graphicsstatecollection) and [Graphics Settings reference](https://docs.unity.com/en-us/engine/6000.6/manual/unity-editor/editor-settings-reference/comp-manager-group/class-graphics-settings).

The slow baseline frame created clipped variants of Golfie/UI/Surface for paper, leather and no grain, TextMeshPro/Mobile/Distance Field, and UI/Default. Their Shader.CreateGPUProgram samples totaled 189.701 ms. All were present in the recorded collection. The post-change first-open capture contained zero Shader.CreateGPUProgram samples across all recorded frames and threads; maximum render-thread active time was 10.901 ms, compared with 196.994 ms in the baseline capture.

The device's driver caches were already warm during the post-change run. These timings are not a clean first-install A/B comparison. The verified claims are the actual recorded collection, native warmup before the first scene, and absence of on-demand shader-program creation in that first-open capture. Vulkan warmup and other devices remain unmeasured.

## Remaining first-use costs

The post-warmup opening frame took 138.662 ms. ShopPopup.OnEnable accounted for 96.448 ms, including 93.746 ms without finer child markers and 270,038 allocated bytes. The first touch also initialized an Input System device, taking 11.946 ms and allocating 156,656 bytes.

A later content-completion frame took 64.284 ms. AsyncOperation.InvokeCompletionEvent accounted for 59.570 ms and 898,530 allocated bytes, with a further 3.466 ms and 68,660 bytes in logging. Without deeper method instrumentation, these measurements do not attribute the unmarked time to a specific SDK or project method. They establish the remaining first-use work rather than a sustained scrolling cost.

The initial observed online launch began at 04:44:00 UTC; the first protected account binding was observed at 04:44:23 UTC. That interval includes service initialization and network activity. It is not a precise time-to-interactive benchmark, and the much shorter Android activity-start measurement is not presented as full game readiness.

## Phone verification

The installed development app completed a real virtual-currency purchase through Cloud Code. An independent privileged Cloud Save read confirmed the resulting balance and item ownership. A later cold launch with no default internet network loaded the same cached player, wallet, manifest and owned item; Shop browsing remained available with purchasing disabled. Automatic reconnection retained the confirmed state without pending commands or a conflict.

[Service verification details](Milestones/6/DeviceVerification/service-verification.json) and the [offline Shop capture](Milestones/6/DeviceVerification/shop-offline.png) retain that evidence. Courses are deliberately unapproved, so these checks do not claim an offline gameplay result was awarded. Real Google Play payment testing remains deferred.

| Home on the phone | Shop after the confirmed purchase |
| --- | --- |
| ![Home on Pixel 6 Pro](Milestones/6/DeviceVerification/home.png) | ![Owned item in the phone Shop](Milestones/6/DeviceVerification/shop-owned.png) |

## Earlier texture import measurement

The retained Milestone 5 comparison measured Home before and after texture import changes on the same Pixel 6 Pro. Loaded Texture2D memory fell from 17.476 MiB to 14.701 MiB, a 2.775 MiB reduction, with no measurable frame-rate gain. Those absolute memory totals belong to that earlier Home-only capture, not the current Shop workload.

| Android texture | Max size | ASTC block | Mipmaps |
| --- | ---: | --- | --- |
| Canopies | 2048 | 6 x 6 | Off |
| Hazards | 2048 | 5 x 5 | Off |
| Grain | 512 | 4 x 4 | On |

Canopies fell from 2.667 MiB to 0.893 MiB and Grain from 1.334 MiB to 0.334 MiB. Grain keeps mipmaps because it is a repeating material texture. The earlier [Profiler before](Milestones/5/profiler-before.png), [Profiler after](Milestones/5/profiler-after.png), [map before](Milestones/5/map-before.png) and [map after](Milestones/5/map-after.png) captures remain available.
