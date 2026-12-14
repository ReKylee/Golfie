# Milestone 4: loop, economy and art

Golfie's map, manual result flow, rewards and Club upgrade use Unity Authentication, Cloud Code and protected Cloud Save. This branch records the renewed Android verification on 7 December 2026, using Unity 6000.6.8f1 and the grouped course catalog.

## Acceptance

| Requirement | Implementation and evidence |
| --- | --- |
| Play, win or lose, return Home | The development Scorecard sends Begin, Win or Abandon through the normal economy service. The [Win and upgrade video](win-upgrade.mp4), [loss](loss.png), [Home after restart](home.png) and independent [protected-state read](protected-state.json) show the results. The rubric permits this manual result stand-in; playable golf physics remains unfinished. |
| Config through a service | Remote Config resources compose one shared definition. EconomyConfig supplies bundled defaults and the assigned runtime cache; screens use IEconomyService.Config. Course areas, shop catalogs, progression, Club tiers and abilities are separate versioned resources. |
| Coin sink and persistence | Club tier 1 costs 100 Coins. Cloud Code commits the debit and tier together. The confirmed balance, tier and course stars survive closing and reopening the app. |
| Economy sheet | The [team sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970) contains the current curve and session assumptions; both required checks read Yes. Planned ad income is labelled. |
| Art and app icon | The authored [Home](home.png), [shop](shop.png), Coin display and Android crest icon are included. [CREDITS](../../CREDITS.md) records art and font sources. |
| Dated decision | The 5 December entry in [DECISIONS](../../DECISIONS.md) records the 100-Coin first Club tier and 1.38 growth multiplier. |

The assignment names IConfigService and Services.Config.Economy. This implementation exposes the assigned EconomyConfig through IEconomyService.Config, the existing gameplay boundary. It omits a second forwarding service. This is a literal API-name deviation from the rubric.

## Observed Android result

The Pixel 6 Pro ran the Instrumented Development build with rules version 13, the targeted reward experiment. The original linked Unity Player Account was restored before this sequence. Analytics consent stayed denied.

| Step | Revision | Coins | Total XP | Club tier | Result |
| --- | ---: | ---: | ---: | ---: | --- |
| Initial confirmed state | 7 | 230 | 120 | 0 | Existing progress restored |
| Three-star Win on core_01 | 9 | 410 | 240 | 0 | +180 Coins, +120 XP, three stars saved |
| Club upgrade | 10 | 310 | 240 | 1 | 100-Coin debit; next displayed price 138 |
| Lose / Abandon | 12 | 310 | 240 | 1 | No reward; attempt closed |
| App restart | 12 | 310 | 240 | 1 | Same account and progress; no pending or in-flight commands |

Begin commands account for the intervening revisions. Version 12, the canonical development control, awards 150 Coins for the same simulated three-star Win with no pickups; version 13 awards 180. The server selects the assignment. Local presentation cannot choose a more generous rules version.

[verification.json](verification.json) binds the recording to the APK hash, client checkpoint and deployed module hash. [protected-state.json](protected-state.json) records the independent cloud read and Win, Upgrade and Abandon receipts. The 55-second video contains Win, upgrade and return Home. It is an uninterrupted segment with its end trimmed and resolution reduced; loss and restart are separate screenshot and receipt evidence.

## Reproduce

1. Build the native Android Development profile and launch Bootstrap in the development environment. Check the assigned rules version in Services > Golfie Testing or the session evidence. An existing account may receive an automatic daily gift before the starting balance settles.
2. Open core_01 and choose Win in the development Scorecard. Wait for the confirmed result. With version 12 and no pickups, the simulated three-star Win adds 150 Coins; version 13 adds 180.
3. Buy the next Club tier after the result settles. Tier 1 costs 100 Coins; later prices come from Club.Tiers in the assigned definition. Record the confirmed debit and tier, then return Home.
4. Replay core_01, choose Lose and return Home. Abandoning the attempt adds no Coins or XP.
5. Close and reopen the app without clearing its data. Confirm the same identity, balances, Club tier and course stars. Compare them with a protected Cloud Save read.

Manual result controls compile only into the Editor and Instrumented builds. They send the same commands and cannot write balances directly. Cloud Code still checks course approval, reward bounds, attempt state, revisions and replay receipts. Pending rewards cannot fund an upgrade. These checks constrain claims; they do not prove that a ball reached the hole.

## Designer and service tools

The native Economy window uses a visual catalog browser and typed fields. Wide windows show the selected item's details beside the catalog; narrow windows switch between Browse and Details. The Testing window exposes Account, Cloud Save, Purchases and local fixtures through the existing service APIs.

- Economy: [wide](Editor/Economy-wide.png), [narrow browser](Editor/Economy-narrow.png), [narrow details](Editor/Economy-narrow-details.png).
- Live services: [account](Editor/Testing-account-wide.png), [save state](Editor/Testing-save-wide.png), [purchases](Editor/Testing-purchases-wide.png), [narrow purchases](Editor/Testing-purchases-narrow.png).
- [Local tests](Editor/Testing-local-tests-wide.png) and [native layout review](Editor/review.json). Narrow windows measured 800 × 600 logical pixels; the desktop clamped the requested wide window to approximately 1265 × 763. No new Console warnings or errors appeared during this review.

The catalog contains two wallet offers and eight IAP listings. The starter pack appears only during its configured window after the first win on core_06. Eligible IAP listings stay visible while native prices are unavailable, with checkout disabled. Google Play product setup and live purchases remain deferred; the shop does not invent localized prices.

## Source and verification

- [EconomyConfig](../../Unity/Golfie/Assets/_Project/Scripts/Economy/EconomyConfig.cs), [EconomyService](../../Unity/Golfie/Assets/_Project/Scripts/Services/Economy/EconomyService.cs) and [Scorecard](../../Unity/Golfie/Assets/_Project/Scripts/UI/Home/Scorecard.cs).
- [Remote Config resources](../../Unity/Golfie/Assets/_Project/Cloud/Economy), [server rules](../../Unity/Cloud/Economy/EconomyRules.cs) and [service setup](../../Unity/Cloud/README.md).
- The native authoring fixture passed 28/28 and the final Shop fixture passed 3/3. The broader Play Mode rerun passed 21/22 before its remaining Shop fixture was corrected; the subsequent three-case Shop run passed. These are separate runs, recorded in [test-runs.json](test-runs.json).
- Cloud Code passed 200/200 tests from source and 200/200 against the exact published Linux module. The suite includes assigned-version rejection, purchase and replay constraints, and the paged-read revision regression.
- [GDD](../../Golfie_GDD/Golfie_GDD.pdf) separates the implemented services from planned playable courses.
