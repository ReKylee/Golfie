# Golfie cloud deployment

The development target is **development-next** (`9e05e5a7-8e42-44db-8757-402e8df10330`) in project `e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f`. Verify both identifiers before writing. Use disposable accounts. Keep production and project-wide Authentication identities intact. Before retiring another environment, preserve unresolved payment and review records. Analytics deletion follows [Unity's separate process](https://docs.unity.com/en-us/analytics/game-data-deletion).

[GolfieEconomy.ccmu](Economy/GolfieEconomy.ccmu) links the server [module](Economy/Cloud), its [generated client](Economy/Client) and [shared contracts](../Scripts/Contracts). Unity **6000.7.0f1** and Cloud Code **3.2.0** compile them in the Editor. Keep C# 9 and .NET Standard 2.1 compatibility. Server dependencies stay out of the player. [Provider assembly versions and licences](Economy/Cloud/Plugins/README.md) and [IL2CPP preservation](../Scripts/Services/link.xml) are in the project.

## Provision an environment

1. Sign in with Unity Hub and select the intended environment in **Services > Deployment**. Check its ID in **Services > Golfie** before each publication. Run affected Edit Mode tests in `GolfieEconomy.Tests` and the corresponding client fixtures.
2. Deploy [GolfieAccess.ac](GolfieAccess.ac) and provision the indexes below **before the first account or report**. Deny player writes to Cloud Save and Leaderboards. Verify that a player token cannot invoke operator or callback endpoints, write a wallet or access another player's scope.
3. Create the descending Best Score boards [online_xp](online_xp.lb), [online_stars](online_stars.lb) and [online_stickers](online_stickers.lb). Register the [Analytics events](#analytics) in the same environment. Configure Unity Player Accounts for linking and recovery.
4. Register Templates and prepare the domains using the [configuration workflow](#configuration-workflow). Keep the new environment isolated until the module, assets and configuration agree.
5. Deploy [GolfieEconomy.ccmu](Economy/GolfieEconomy.ccmu) through **Services > Deployment**. Check the deployed module name, revision and function list. Activate the reviewed configuration. Deploy [CompetitiveScores.tr](CompetitiveScores.tr) and [GooglePurchaseReviews.tr](GooglePurchaseReviews.tr) to that same environment and verify actual delivery. Deploy intended Game Overrides last.
6. Run the [release checks](#release-checks) on the selected environment. Check a clean offline launch and reconnect with a disposable account before opening the environment to testers.

Use the [Cloud Save indexes](https://docs.unity.com/en-us/cloud-save/concepts/queries) for a protected account lookup and private operator queue. Create missing indexes only. With the UGS CLI signed in, run from this directory in PowerShell.

```powershell
$target = @('--project-id', 'e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f', '--environment-name', 'development-next')
ugs cloud-save data index player create --visibility protected --body ./Indexes/GoogleAccounts.json @target
ugs cloud-save data index custom create --visibility private --body ./Indexes/PurchaseReviews.json @target
```

## Configuration workflow

[Remote Config resources](Economy) are the source for the bundled defaults and LiveOps changes. Each active domain has one stable JSON key. The value holds a positive integer `Version`, an optional UTC expiry `EndsAt` in Unix seconds and the actual domain fields. For example, a new payout updates `golfie_wins` with a new version and the revised payouts. Other domains keep their values. Never reuse a version for different terms.

| Domain | Active JSON key | [Template](Schemas) |
| --- | --- | --- |
| Progression | `golfie_progression` | Progression |
| Win and album rewards | `golfie_wins` | WinRewards |
| Daily streak | `golfie_daily_gifts` | DailyGifts |
| Club | `golfie_club` | Club |
| Continue | `golfie_continue` | Continue |
| Ability | `golfie_ability_<id>` | Ability |
| Course area | `golfie_courses_<area>` | CourseCatalog |
| Shop | `golfie_shop_<id>` | ShopCatalog |
| Ad placements | `golfie_advertising` | Advertising |

In **Services > Golfie**, compare local, bundled and deployed definitions. Preview pulls before replacing files. Advance the version of a changed domain and run **Validate local**. Make sure all prerequisite courses, granted items, listings and native assets exist in every intended combination. Keep course IDs independent of map position. Each item owns one uSKU and uses it as its Addressables address. Offers can reuse another shop's item.

- Each file uses the [Unity Remote Config file format](https://docs.unity.com/en-us/remote-config/remote-config-files). In **Schemas**, choose **Compare templates**. For a missing [Unity Template](https://docs.unity.com/en-us/remote-config/templates), use **Copy JSON** and **Open Unity Templates**. Register the Draft 7 value schema under its unique URI, select **Bind Templates**, then **Verify latest**. The normal workflow uses Unity sign-in.
- **Create missing** can register new Templates through the [Admin API](https://docs.unity.com/en-us/oas-remote-config-admin/1.0.0) when a project service account has Remote Config API Editor. In Windows Credential Manager, add a generic credential named `Golfie/UGS/RemoteConfig` with the key ID as the user name and the secret as the password. Other desktop platforms use the UGS CLI service account environment variables. Never store credentials in project files.
- Under **Deployment**, use **Compare for publication** to inspect active changes and retained versions. An archive key such as `archive_wins_v1` preserves earlier terms for outstanding operations. Base publication leaves saved event drafts alone.
- Use **Publish and activate** to write the reviewed domains and archives together once the templates match. Compare again and run **Verify templates** after publication. Avoid bulk replacements that strip Template bindings or overwrite unrelated settings. For a rollback, restore the exact earlier JSON and its version.
- **Update bundled defaults** serializes the intended selection directly into the Bootstrap scene. Review that scene change before building. Never bundle a player-specific experiment.

### Timed events

Use [Game Overrides](https://docs.unity.com/en-us/game-overrides/get-started) to target a schedule, audience and rollout. Override the full JSON for each affected key. Use a distinct version and set its `EndsAt` from the campaign schedule. Separate domains can overlap. Publish base edits in **Deployment**. In **Events**, save the campaign and choose **Deploy**. Review the target, schedule, rollout and retained versions. Golfie writes the missing archives and verifies Template bindings before Unity deploys that campaign's native `.ugo`. A stale readback can be checked again without repeating the write. Other drafts stay local. Review overlaps and set priorities in Unity Dashboard. Unity resolves priority per key.

Remote Config assigns the JSON for the authenticated player and environment. Use dates, rollout percentage and audiences available to that identity. The service request supplies no device, app or custom player attributes. A condition that relies on one of those attributes cannot target the player reliably. Advance versions through the reviewed workflow. Editing a published value in place would make two installations disagree about the same version.

An authenticated session uses one Remote Config delivery. The `golfie_` filter selects live settings. When a protected round needs historical terms on a cold worker, the same delivery asks for missing `archive_` keys. Cloud Code returns only definitions missing on the device. Installed keys can reduce response size and cannot authorize rewards. [Unity's runtime cache](https://docs.unity.com/en-us/remote-config/caching-mechanism) replaces its last client response. Golfie needs an account-specific installation and retained round terms, so the economy uses the session response without an additional `FetchConfigsAsync` call.

Publishing changes what Remote Config returns on the next assignment. It does not broadcast to open screens. Golfie syncs on sign-in, reconnect, a [new session after 30 minutes in the background](https://docs.unity.com/en-us/remote-config/game-overrides-and-settings), a known expiry, UTC rollover or a relevant player update. An expired quote refreshes the shop without retrying checkout. A scheduled event starting during uninterrupted play appears at the next sync. Preserve immutable definitions while attempts, permits or unresolved payments still reference them. The [assignment hash](https://docs.unity.com/en-us/remote-config/code-integration) expires after 56 hours, so use it for attribution only.

Keep core assets local. [Unity 6.7 Content Directories](https://docs.unity.com/en-us/engine/6000.7/manual/assets-and-media/assets-managing-runtime/content-directories/introduction) only support local builds. To release remote content, configure [Addressables and CCD](https://docs.unity3d.com/Packages/com.unity.addressables@5.0/manual/ccd-configure.html), build remote AssetBundle groups, release the catalog to the correct bucket and verify the badge and addresses on a device. Activate the associated rules afterwards. Keep owned assets available when a sale ends.

## Player data and recovery

```mermaid
flowchart TD
    A[Unity Authentication] -->|player identity| C[Generated player client]
    C -->|installed keys and durable commands| M[PlayerEconomy]
    R[Remote Config and Game Overrides] -->|assigned terms| M
    M -->|revision checked batch| S[Protected Cloud Save]
    M -->|confirmed changes and missing definitions| L[Account installation]
    L -->|adopt after commit| U[Map and shop]
    S -->|changed online total| T[Unity Trigger]
    T -->|absolute best score| B[Leaderboards]
```

`Access.Player` and the [player scope](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/state-scopes) bind calls to the authenticated owner. Use the execution context for player, environment and access token. Keep administrative functions [service-only](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/function-access-control).

`OpenSession` resolves the assignment and accepts up to six queued results from one offline permit. It settles the claims before maintaining the gift and permit, using the same protected read and commit. `ExecuteBatch` handles one online action. Abandoning a round only needs the protected attempt. Persist the ID, original payload and expected revision before sending. A repeated ID must match the recorded fingerprint. Write changed keys, the retry record and the next revision in the same protected transaction under the revision write lock. Apply confirmed results directly. Resolve a stale revision or uncertain reply before considering any replacement operation. Never resubmit spending as a new command automatically.

On the device, immutable resources are shared within the project and environment. Keep each player's selected versions, confirmed progress and queued commands separate. Prepare assets and write missing versions before committing the account selection. A failed install leaves the prior complete selection in place. An unchanged selection needs no definition rewrite. An app update can reuse a bundled version by immutable key. Retain versions referenced by other accounts and unresolved work.

First launch offline permits practice. A returning player can queue up to six wins on a seven-day permit. The permit retains only course area, win reward and progression versions and their applicable deadlines. Cloud Code checks ownership, expiry, slot and course eligibility. Each win depends on its own area, win rewards and progression. A shop update alone cannot invalidate a win. Pending claims cannot pay for purchases or unlock courses. Only online results update the competitive totals. The device clock supplies estimates only.

[Cloud Save key-saved events](https://docs.unity.com/en-us/triggers/manage-events/supported-ugs-events) include values smaller than 128 bytes. Each changed protected score is a small absolute number. `PublishScore` sends the total to a Best Score board with a fractional tie-breaker derived from the saved timestamp. An earlier commit sorts ahead when the fractions are distinguishable. The UI shows the integer points. Duplicate or out-of-order deliveries cannot add points. The client requests the global top 100 or the ranks around the player on demand.

## Request budget

These counts describe the intended successful paths in [PlayerEconomy](Economy/Cloud/PlayerEconomy.cs) and [purchases](Economy/Cloud/Purchasing/PlayerEconomy.Purchases.cs). Count each [Cloud Save API call](https://discussions.unity.com/t/cloud-save-pricing-905056/905056) once, including any extra refresh. Exclude token exchange, provider calls, retries and operational reports. A changed score adds its own row.

| Operation | Cloud Code calls | Cloud Save reads | Cloud Save writes |
| --- | ---: | ---: | ---: |
| Open a returning session, including gift and permit maintenance | 1 | 1 | 1 |
| Resume with no changes | 1 | 1 | 0 |
| Begin an online course | 1 | 1 | 1 |
| Complete an online course | 1 | 1 | 1 |
| Publish one changed score | 1 | 0 | 0 |
| Reconnect and settle up to six compatible offline wins | 1 | 1 | 1 |
| Make one wallet purchase | 1 | 1 | 1 |
| Authorize and redeem a paid order, current revision | 2 | 2 | 2 |
| Replay an already granted receipt | 1 | 1 | 0 |
| Offline startup, practice, individual shots or unchanged UI | 0 | 0 | 0 |

[Batch compatible actions](https://docs.unity.com/en-us/services/solutions/command-batching). Keep protected writes within the [20-item batch limit](https://docs.unity.com/en-us/oas-cloud-save/1.0.0). An uncertain transaction, cross-device change, deferred order or missed push may require another authenticated session. All six wins from a permit fit in one authenticated batch. `SaveKeys.Progress` groups balances, grants and stars in one protected entry. The score Trigger also writes once to Leaderboards.

### Illustrative monthly overage

Assume 10,000 returning players each day for 30 days. Each opens the map once, claims a gift, begins and completes an online course and changes one competitive score. Assume 100 ms of billed compute and a 1 KiB successful response per Cloud Code call. These are assumptions for a cost model. The economy sheet uses a separate play-frequency model for tuning.

| Meter | Usage | Monthly allowance | USD after allowance | Estimated USD |
| --- | ---: | ---: | ---: | ---: |
| Cloud Code calls | 1,200,000 | 1,000,000 | 1.50 per million | 0.30 |
| Compute | 120,000 s | 72,000 s | 0.00002 per second | 0.96 |
| Response egress | 1.144 GiB | 1 GiB | 0.25 per GiB | 0.04 |
| Cloud Save reads | 900,000 | 1,000,000 | 0.009 per 10,000 | 0.00 |
| Cloud Save writes | 900,000 | 1,000,000 | 0.025 per 10,000 | 0.00 |

The modeled overage is **$1.30 per month**. Three changed scores per win increase calls to 1.8 million and the overage to **$3.54**. One extra Cloud Save read on every session would add 300,000 reads and $0.18, taking the scenarios to $1.48 and $3.72. A separate Cloud Code refresh would add its own call and compute costs.

These estimates assume the full organization allowances are available. [UGS pricing](https://unity.com/products/gaming-services/pricing) lists Authentication, Remote Config and Leaderboards as free. Cloud Save storage beyond 5 GiB costs $0.50 per GiB. Analytics includes 50,000 monthly active users with applicable event and query limits. Storage, Analytics overages, CCD, provider and gateway costs are outside the model. Compare real [module billing](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/reference/cost), warm-up time, response sizes and retries in the target organization.

For a separate bandwidth comparison, 300,000 full 8 KiB session responses total 2.29 GiB. At 512 bytes for unchanged responses the total would be 0.14 GiB. The potential 2.15 GiB saving applies to the device response path only. Do not subtract it again from the 1 KiB model.

## Provider setup

Development builds use the configured environment. Override both `GOLFIE_ENVIRONMENT_NAME` and `GOLFIE_ENVIRONMENT_ID` together when selecting another development target. Android release builds target production and require `GOLFIE_PLAY_PROJECT_NUMBER`. Use the public number of the Google Cloud project linked to Play Console. The server decides whether [Play Integrity](https://developer.android.com/google/play/integrity/standard) proof is required using the trusted environment ID. Only the designated development ID has an exemption. Real Google orders always require verification.

Set these [UGS Secrets](https://docs.unity.com/en-us/services/secret-manager/tutorials/store-secrets) in each environment and restrict access to Cloud Code. Keep secrets out of player builds, asset files, Remote Config and logs.

| Secret | Contents |
| --- | --- |
| `GOLFIE_GOOGLE_CREDENTIALS` | Dedicated service account credential JSON for the linked Play app |
| `GOLFIE_PLAY_POLICY` | JSON with `PackageName`, `CertificateSha256`, `VersionCodes` and `AcceptTestPurchases` |

Configure the Play Console app and upload a signed AAB to an internal test track. Enable the Android Publisher and Play Integrity APIs, [link the project](https://developer.android.com/google/play/integrity/setup) and grant the service account only the required [Play Console app permissions](https://developers.google.com/android-publisher/getting_started). Set `CertificateSha256` to the unpadded base64url digest of the **Play app signing certificate**. Use the supported version codes. Reject test purchases in production. Verify the package, certificate, license and device verdict on an install delivered by Google Play.

### Purchase lifecycle

Publish the [native Unity IAP listings](../Data/Shop/Listings) and matching one-time Google products. Confirm the Remote Catalog listing ID, uSKU, native product and localized quote before checkout. The Editor [Fake Store](https://docs.unity.com/en-us/iap/stores) provides a preview only.

`PreparePurchase` authorizes one account and flow for up to 15 minutes, capped by applicable sale terms. `RedeemPurchase` checks the durable receipt, verifies the Google purchase and matches the account, flow and product. Verify [order creation](https://developers.google.com/android-publisher/api-ref/rest/v3/orders) during the authorized window unless that pending token was already bound while authorization was valid. A deferred payment can complete after the window. Never grant or acknowledge a pending payment.

Commit the grant and receipt with the revision and consumed authorization. [Confirm the native order](https://docs.unity.com/en-us/iap/purchases) only after durable fulfillment. A lost response must use the original flow and provider token. Keep unresolved evidence across restarts and account switches. Monitor the shared [5 MiB and 2,000-key protected limits](https://docs.unity.com/en-us/cloud-save/concepts/player-data). Deleting old receipts removes protection against replays.

### Reviews and refunds

A verified paid order that cannot be fulfilled stays unconfirmed. Cloud Code records private evidence and returns a support reference. The purchase review Trigger filters on the existing `record_kind = google_purchase_review` index entry. `NotifyGooglePurchaseReview` logs the reference. Group duplicate deliveries by review ID.

Use the service-only `ReadGooglePurchaseReviews(offset)` to retrieve reports. Check the protected receipt and current Google order before correcting delivery or [issuing a refund in Play Console](https://developer.android.com/google/play/billing/integrate#handle-rejected-or-unfulfilled-purchases). Save the operator's decision separately under `review` with `Resolution`, `Note` and `ReviewedAtMilliseconds`.

For production, configure [real-time developer notifications](https://developer.android.com/google/play/billing/rtdn-reference) and a trusted Pub/Sub receiver. Authenticate the incoming request and check the expected app before invoking service-only `HandleGoogleRefund` with the token, order ID, product type and refund type. The module queries Google, matches the protected account and original receipt, and reverses only clearly attributable remaining entitlements. Consumed, partial or ambiguous cases require private review. Acknowledge delivery only after successful processing. The receiver needs external setup.

### LevelPlay

Supply the Android app key and placement unit IDs only after provider and consent setup. Apply the age and privacy requirements in the [GDD](../../../../../Golfie_GDD/Golfie_GDD.pdf). Treat previews as presentation only. The server authorizes eligible requests through `PrepareAd`.

For rewards, configure a trusted HTTPS receiver for [LevelPlay server callbacks](https://docs.unity.com/en-us/grow/levelplay/platform/settings/server-to-server-callback). Verify provider authentication and match the event to the player and ticket. Invoke service-only `ConfirmLevelPlayReward` with the player ID, placement, ticket ID and provider event ID. Never let a client callback submit the grant. A successful grant can notify a connected player through Cloud Code push. Reopen the authenticated session on reconnect if a notification was missed.

## Analytics

Start with Analytics consent denied. Allow opt-in, withdrawal and a player deletion request in Settings. Create and enable these [custom event schemas](https://docs.unity.com/en-us/analytics/events/custom-event) in Event Manager. Every event includes string fields `assignmentId` and `configAssignmentHash`.

| Event | Additional strings | Integers | Booleans |
| --- | --- | --- | --- |
| `golfie_config_assigned` | None | None | None |
| `golfie_economy_action` | `commandId`, `commandKind`, `abilityId`, `course`, `catalogListingId`, `uSku` | `coinsDelta`, `diamondsDelta`, `xpEarned`, `stars`, `newStickers`, `tier` | `firstClear`, `offline` |
| `golfie_interaction` | `interactionType`, `catalogListingId`, `uSku`, `placement` | None | None |

Use `commandId` to deduplicate confirmed actions within an account. Keep pending results, raw tokens, credentials and receipt contents out of events. Let Unity record automatic session and purchase revenue events. Check Event Browser with a consenting test account and verify withdrawal separately.

## Release checks

- Test account linking and recovery, access denials, stale revisions and a lost response. Confirm that retries preserve the original operation and never double the grant.
- Install a changed domain, terminate the game and relaunch offline. Check two accounts, an interrupted update and a rollback. Reconnect after both relevant and unrelated rule changes. Verify that an expired event cannot authorize spending.
- Check actual Template enforcement, scheduled assignments and overlapping Game Overrides in the target environment. Compare selected versions with the bundled defaults.
- Verify online-only rankings, repeated and delayed score deliveries, ties and private review notifications. Check that operators can locate evidence without exposing receipts to players.
- Test a [Play-distributed purchase](https://developer.android.com/google/play/billing/test), deferred settlement across expiry and restart, interruption before acknowledgment, duplicate delivery, refund and an invalid proof. Verify LevelPlay callback authentication, replay protection, consent and limits before enabling rewards.
- Audit the release build for production identity, release signing, excluded tools and simulated providers. Profile a representative Android device against the GDD targets. [Earlier device results](../../../../../PERFORMANCE.md) apply to the builds named there.
