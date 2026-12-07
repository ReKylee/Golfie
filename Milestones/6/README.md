# Milestone 6 account recovery on Android

This page records the December 6 build. It used the earlier ASP.NET Core host; current development uses Unity Cloud Code as described in the [project README](../../README.md).

The test device was a Pixel 6 Pro with Unity Authentication and protected Cloud Save in development. It connected over USB to the local host.

## Predictions

| Action | Expected result |
| --- | --- |
| Restart offline with a cached account | Home opens with the last confirmed wallet and course progress. |
| Win offline, reconnect and win again | The first win waits for confirmation. Each win pays once. |
| Force stop and reopen | The player ID, Club tier and progress survive. |
| Uninstall and reinstall | Unity creates a new anonymous player with no course progress. |
| Sign in with the original username | The original player ID and confirmed progress return. |
| Use two phones at once | The server accepts the first valid revision. Conflicting offline results wait for review. |

## Observed on December 6

[Watch the 50 second recovery video](recovery.mp4). Android removed the temporary app and ADB reinstalled the same APK. The recording skips password entry and the install wait. Android still showed the old launcher icon in this build.

| Action | Result |
| --- | --- |
| Restart in airplane mode | The saved account opened Hole 2 with 100 Coins and a tier 1 Club. |
| Finish Hole 2 offline | [Pending confirmation](pending.png). The 150 Coins were unavailable to spend. |
| Reconnect and finish Hole 3 | [Hole 3 unlocked at 250 Coins](synced.png). The online win brought the balance to 400. |
| Force stop and reopen | The linked player, balance and unlocked hole returned. |
| Reinstall | A new guest opened Hole 1 with a different Player ID and the 50 Coin daily gift. |
| Sign back in | The original Player ID, 701 Coins, 600 XP, tier 1 Club and Hole 6 returned. |

## Unity Remote Config

Three one-shot wins on the same APK. Unity supplied the values and the server accepted the matching approved releases. No variant is active.

| Rules version | Coins for one, two and three stars | Three-star win | Balance |
| --- | --- | --- | --- |
| 2 | 50, 100, 150 | [Hole 3](v2.png) | 400 |
| 3 | 50, 100, 151 | [Hole 4](v3.png) | 551 |
| 4 | 50, 100, 150 | [Hole 5](v4.png) | 701 |

The APK included version 2. Its SHA-256 was `0cdb7f1c12de72093212768122c84c5db87fcee8aeb4b816914db49b78931f97`. Version 4 restored the original values and was the bundled default for that build.

## Second session

Only one phone was available. After the recording, a separate Windows session signed in as the same player and read revision 14. A Club upgrade against revision 13 returned Conflict and left the wallet unchanged. Submitting it against revision 14 succeeded. Revision 15 held 563 Coins and Club tier 2.

[The Pixel loaded the updated balance and tier.](second-session.png)

## Analytics and assignments

In a later build on the same Pixel, ASP.NET asked Unity for the player's assignment. The phone used that assignment to fetch version 4 from Unity. After the player allowed Analytics, the development Event Browser showed three valid events and no invalid events. The events were `clientDevice`, `gameStarted` and `newPlayer`.

The choice survived a restart and an app update. We then turned Analytics off and restarted the host with only version 4 enabled. The phone confirmed the original payouts. No A/B test ran, so there are no group results.

## Current Cloud Code verification

On December 7, the development Event Browser accepted `golfie_config_assigned` and `golfie_economy_action` from the native SDK after a confirmed Cloud Code daily gift under manifest 8. The event UUIDs matched the SDK upload, with no invalid events in the checked session. This verifies the current custom-event schemas and ingestion; it does not verify a Google purchase or an A/B experiment.

The current Pixel 6 Pro development APK also verified Unity Authentication and the automatic 50-Coin gift. An isolated account funded to 450 Coins through the administrative test setup bought `ball_01` for 400 Coins. An independent protected read confirmed revision 3, 50 Coins and one entitlement. A cold offline restart kept the same identity, ownership and rules version 8, with spending disabled. Automatic reconnect preserved those values.

The post-change Shop capture contained no `Shader.CreateGPUProgram` samples across 300 frames after native Android/OpenGLES3 shader preloading. Initial CPU activation remained about 139 ms, and driver caches were already warm. See [phone measurements](../../PERFORMANCE.md) and the [current verification status](../../README.md#verification) for the measurement limits and remaining release checks.
