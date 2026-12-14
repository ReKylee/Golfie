# Golfie cloud deployment

The development target is **development-next** (`9e05e5a7-8e42-44db-8757-402e8df10330`) in project `e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f`. Verify both identifiers before writing. Use disposable accounts. Keep production and project-wide Authentication identities intact. Before retiring another environment, preserve unresolved payment and review records. Analytics deletion follows [Unity's separate process](https://docs.unity.com/en-us/analytics/game-data-deletion).

[GolfieEconomy.ccmu](Code/GolfieEconomy.ccmu) links the [server module](Code/Server) and its [generated client](Code/Client). Both use the [shared contracts](../Scripts/Contracts). Unity **6000.7.0f1** and Cloud Code **3.2.0** compile them in the Editor. Keep C# 9 and .NET Standard 2.1 compatibility. Server dependencies stay out of the player. See [provider assembly versions and licences](Code/Server/Plugins/README.md) and [IL2CPP preservation](../Scripts/Services/link.xml).

## Provision an environment

1. Sign in with Unity Hub and select the intended environment in **Services > Deployment**. Check its ID in **Services > Golfie** before each publication. Run affected Edit Mode tests in [`GolfieEconomy.Tests`](Code/Tests) and the corresponding client fixtures.
2. Deploy [GolfieAccess.ac](GolfieAccess.ac) and provision the indexes below **before the first account or report**. Deny player writes to Cloud Save and Leaderboards. Verify that a player token cannot invoke operator or callback endpoints, write a wallet or access another player's scope.
3. Deploy the descending Best Score boards [xp](Leaderboards/xp.lb), [stars](Leaderboards/stars.lb) and [stickers](Leaderboards/stickers.lb) without buckets or resets. Register the [Analytics events](#analytics) in the same environment. Configure Unity Player Accounts for linking and recovery.
4. Register Templates and prepare the domains using the [configuration workflow](#configuration-workflow). Keep the new environment isolated until the module, assets and configuration agree.
5. Deploy [GolfieEconomy.ccmu](Code/GolfieEconomy.ccmu) through **Services > Deployment**. Check the deployed module name, revision and function list. Activate the reviewed configuration. Use the UGS CLI for [CompetitiveScores.tr](Triggers/CompetitiveScores.tr), [GooglePurchaseReviews.tr](Triggers/GooglePurchaseReviews.tr) and [AssignmentChanged.tr](Triggers/AssignmentChanged.tr) in the same environment and verify delivery. Deploy intended Game Overrides last.
6. Run the [release checks](#release-checks) on the selected environment. Check a clean offline launch and reconnect with a disposable account before opening the environment to testers.

Use the [Cloud Save indexes](https://docs.unity.com/en-us/cloud-save/concepts/queries) for a protected account lookup and private operator queue. Create missing indexes only. With the UGS CLI signed in, run from this directory in PowerShell.

```powershell
$target = @('--project-id', 'e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f', '--environment-name', 'development-next')
ugs cloud-save data index player create --visibility protected --body ./Indexes/GoogleAccounts.json @target
ugs cloud-save data index custom create --visibility private --body ./Indexes/PurchaseReviews.json @target
```

For step 5, run `ugs deploy ./Triggers --dry-run @target` from this directory. Check the three trigger names and the target before publishing with `ugs deploy ./Triggers @target`. Use **Services > Deployment** for the module, access policy, leaderboards and IAP listings.

## Configuration workflow

Use **Services > Deployment** for a reviewed change to base settings. Select all changed `.rc` files together. Review the target environment and the versions to activate, retain or roll back. Deploy changed IAP listings or `xp.lb` first, or use **Services > Golfie** to coordinate those updates. If Unity accepts a write before the readback catches up, use **Verify latest** in Golfie.

[RemoteConfigDeployment](../Scripts/Editor/Deployment/RemoteConfigDeployment.cs) keeps Unity's native files and validation. It routes **Deploy** through the same publication logic as Golfie because the standard 4.3.1 command omits every Template ID when writing settings. Leave `.rc` files unchecked for **Deploy Selected On Play**. Settings require interactive review. Avoid direct imports and bulk uploads that bypass this workflow. [Golfie.ddef](../Data/Golfie.ddef) excludes bare `.ugo` drafts. Publish scheduled changes from **Services > Golfie > Events**.

The `.rc` files in [Data/RemoteConfig](../Data/RemoteConfig) supply the bundled defaults and live settings. Each active domain has one stable JSON key. The value holds a positive integer `Version`, an optional UTC expiry `EndsAt` in Unix seconds and the domain fields. For example, a payout change updates [golfie_wins.rc](../Data/RemoteConfig/golfie_wins.rc) with a new version and the revised payouts. Other domains keep their values. Never reuse a version for different terms.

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

The first course area in the bundle, sorted by Remote Config key, supplies the home map for a fresh install. Check that order before shipping a new area. A temporary assignment can sort earlier without moving home. Keep the home area in every assignment.

In **Services > Golfie**, compare local, bundled and deployed definitions. Preview pulls before replacing files. Advance the version of a changed domain and run **Validate local**. Make sure all prerequisite courses, granted items, listings and native assets exist in every intended combination. Keep course IDs independent of map position. Each [item asset](../Data/Items) uses its uSKU as its Addressables address. Offers can reuse another shop's item.

- Each file follows the [Remote Config file format](https://docs.unity.com/en-us/remote-config/remote-config-files). The Draft 7 schema under [Schemas](Schemas) governs the JSON value. A single [Unity Template](https://docs.unity.com/en-us/remote-config/templates) can serve several keys of the same type.
- In **Schemas**, choose **Compare templates**, then **Create missing**. **Bind Templates** associates the keys with their schemas. Choose **Verify latest** to check the result. The [Admin API](https://docs.unity.com/en-us/oas-remote-config-admin/1.0.0) uses the signed-in Editor account. That account needs permission to edit Remote Config in the selected environment.
- Under **Deployment**, use **Compare for publication** to inspect active changes and retained versions. An archive key such as `archive_wins_v1` preserves earlier terms for outstanding operations. Base publication leaves saved event drafts alone.
- Use **Publish and activate** to write the reviewed domains and archives together once the templates match. Compare again and run **Verify templates** after publication. For a rollback, open **Version history**, review the exact archived version and compare it with the live assignment before publishing.
- **Update bundled defaults** checks the starting map, local Addressables and Content Directories before saving the definitions to Bootstrap. Android release builds check the saved references again. Keep remote-only content and player-specific experiments out of the bundle.

### Timed events

Use [Game Overrides](https://docs.unity.com/en-us/game-overrides/get-started) to target a schedule, audience and rollout. Override the full JSON for each affected key and assign a distinct version. Separate domains can overlap. Publish base edits in **Services > Golfie > Deployment**.

**Events > Save** sets `EndsAt` from the campaign schedule and writes a local `.ugo` draft under `Data/Events`. Review the target, schedule, rollout and retained versions. **Events > Deploy** writes missing archives, includes each key's Template ID in the [Remote Config Admin API](https://docs.unity.com/en-us/oas-remote-config-admin/1.0.0) request and verifies Unity's response. Publishing a bare `.ugo` can omit Template IDs even when the base keys have bindings. A stale readback can be checked again without repeating the write. Other drafts stay local. Review overlaps and set priorities in Unity Dashboard. Unity resolves priority per key.

Remote Config assigns the JSON for the authenticated player and environment. Use dates, rollout percentage and audiences available to that identity. Cloud Code supplies the authenticated player ID as `user.customUserId`. For a player-specific JEXL condition, use **All** to clear audience restrictions. Unity receives an empty audience list. A blank field preserves existing audience IDs when updating an override. The service request supplies no device or app attributes. Advance versions through the reviewed workflow. Editing a published value in place would make two installations disagree about the same version.

An authenticated session uses one Remote Config delivery. The `golfie_` filter selects live settings. When a protected round needs historical terms on a cold worker, the same delivery asks for missing `archive_` keys. Cloud Code returns only definitions missing on the device. Installed keys can reduce response size and cannot authorize rewards. [Unity's runtime cache](https://docs.unity.com/en-us/remote-config/caching-mechanism) replaces its last client response. Golfie needs an account-specific installation and retained round terms, so the economy uses the session response without an additional `FetchConfigsAsync` call.

Once a publication is verified, the Editor schedules a [one-time announcement](https://docs.unity.com/en-us/triggers/tutorials/use-cases/happy-new-year) for the base change or the start of the override. The assignment-changed Trigger calls the service-only `NotifyAssignmentChanged` endpoint. A project push asks connected clients in that environment to sync. Duplicate and older announcements are ignored. The message carries only a timestamp. The game reads the player's actual assignment from the next authenticated session.

Each client arms one deadline for the next relevant content change, assignment expiry or daily rollover. A disconnected client may miss a push. Golfie syncs on sign-in, reconnect, a [new session after 30 minutes in the background](https://docs.unity.com/en-us/remote-config/game-overrides-and-settings), UTC rollover or a relevant player update. Direct Dashboard edits bypass the Editor announcement. An expired quote refreshes the shop without retrying checkout. Preserve immutable definitions while attempts, permits or unresolved payments still reference them. The [assignment hash](https://docs.unity.com/en-us/remote-config/code-integration) expires after 56 hours, so use it for attribution only.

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
    S -->|changed XP, stars or sticker mask| T[Unity Trigger]
    T -->|absolute best score| B[Leaderboards]
```

`Access.Player` and the [player scope](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/state-scopes) bind calls to the authenticated owner. Use the execution context for player, environment and access token. Keep administrative functions [service-only](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/function-access-control).

`OpenSession` resolves the assignment and accepts up to six queued results from one offline permit. It settles the claims before maintaining the gift and permit, using the same protected read and commit. `ExecuteBatch` handles one online action. Abandoning a round only needs the protected attempt. Persist the ID, original payload and expected revision before sending. A repeated ID must match the recorded fingerprint. Write changed keys, the retry record and the next revision in the same protected transaction under the revision write lock. Apply confirmed results directly. Resolve a stale revision or uncertain reply before considering any replacement operation. Never resubmit spending as a new command automatically.

On the device, immutable resources are shared within the project and environment. Keep each player's selected versions, confirmed progress and queued commands separate. Prepare assets and write missing versions before committing the account selection. A failed install leaves the prior complete selection in place. An unchanged selection needs no definition rewrite. An app update can reuse a bundled version by immutable key. Retain versions referenced by other accounts and unresolved work.

First launch offline permits practice. A returning player can queue up to six wins on a seven-day permit. The permit retains only course area, win reward and progression versions and their applicable deadlines. Cloud Code checks ownership, expiry, slot and course eligibility. Each win depends on its own area, win rewards and progression. A shop update alone cannot invalidate a win. Pending claims cannot pay for purchases, unlock courses or affect standings. Online wins and approved offline wins use the same rewards. The device clock supplies estimates only.

### Lifetime standings

Tune the three boards through their source data in **Services > Golfie**. Each approved win, including one settled after reconnecting, commits the affected protected values in the same Cloud Save batch as course progress. The [score trigger](Triggers/CompetitiveScores.tr) publishes only changed totals.

| Goal | Where to edit | What changes |
| --- | --- | --- |
| Change levels or promotions | **Economy > Progression and XP tiers** | Set the starting cost, growth and cap. Give each rank a stable ID, title, badge color and first level. The XP column calculates the cutoff. Enter total XP in the preview to check the membership card. |
| Change XP earnings or album rewards | **Economy > Win rewards and sticker album** | Tune XP per win, extra star, first clear and new sticker. Set the album capacity and page rewards here. Replays can earn XP again. |
| Add a hole or change star difficulty | **Courses** | Choose the area, add the course with its own stable ID and prerequisite, set moves and star thresholds, then approve it when its content is ready. The stars board adds only improvements over each course's previous best. |
| Add stickers | **Courses > Stickers** | Select unused album slots on the course. The board counts distinct owned slots. Replacing artwork keeps its slot. Retiring a course preserves earned stars and stickers. |

Advance the version of each edited resource before saving. Saving [progression](../Data/RemoteConfig/golfie_progression.rc) generates [xp.lb](Leaderboards/xp.lb). **Deployment > Compare for publication** and **Publish and activate** update and verify the XP board as needed before activating progression. Keep tier IDs and cutoffs global. Game Overrides can change XP earnings through win rewards. The card uses the same progression locally before the first score arrives. The [stars](Leaderboards/stars.lb) and [stickers](Leaderboards/stickers.lb) boards have no tiers and need no edits when adding content.

Unity may deliver a score event more than once or out of order. Each submission uses the absolute total and the Cloud Save commit time. Best Score preserves the highest result. Correcting a score downward requires an operator to correct the leaderboard entry too.

[Cloud Save key-saved events](https://docs.unity.com/en-us/triggers/manage-events/supported-ugs-events) include values smaller than 128 bytes. Each protected score is a small absolute number. `PublishScore` submits that total to a Best Score board. Retries cannot add points. The fractional part of the score sorts earlier commits first. The entry metadata preserves the full UTC commit time when two fractions round to the same number.

The client requests the global top 100 or the ranks around the player on demand. One extra entry at each open edge detects ties across pages. Only a tie that crosses an edge requires another request. The client orders equal scores by commit time, keeps Unity's order for exact timestamp ties and shows integer points.

## Request budget

These counts describe the intended successful paths in [PlayerEconomy](Code/Server/PlayerEconomy.cs) and [purchases](Code/Server/Purchasing/PlayerEconomy.Purchases.cs). Count each [Cloud Save API call](https://discussions.unity.com/t/cloud-save-pricing-905056/905056) once, including any extra refresh. Exclude token exchange, provider calls, retries and operational reports. A changed score adds its own row.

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

[Batch compatible actions](https://docs.unity.com/en-us/services/solutions/command-batching). Keep protected writes within the [20-item batch limit](https://docs.unity.com/en-us/oas-cloud-save/1.0.0). An uncertain transaction, cross-device change, deferred order or missed push may require another authenticated session. All six wins from a permit fit in one authenticated batch. `SaveKeys.Progress` groups balances, grants and per-course bests in one protected entry. Each changed score adds one Trigger invocation and one Leaderboards write per batch before retries, at most three of each. The publisher reads the value from the event.

### Measured development usage

Unity Dashboard's **Cost and usage** export for Golfie / `development-next` on 13 December 2026 at 15:40 UTC reported 34.95618 seconds of Cloud Code compute and 4.3120235 × 10⁻⁷ average monthly GiB of Cloud Save storage. Both subtotals were $0.00. The export covered 6–13 December UTC, with usage only on the 13th. Reporting can lag by 24 hours. The storage figure measures usage over time, so it cannot tell us how large a player's save is.

The export contained no rows for invocation counts, total egress or Cloud Save reads and writes. Check [Service usage](https://docs.unity.com/en-us/services/pricing-and-billing) for organization totals. Store and ad provider charges require separate reports.

On 13 December 2026 from 03:00 to 04:00 UTC, the [Trigger logs](https://docs.unity.com/en-us/cloud-code/triggers/tutorials/define-triggers/unity-dashboard) in `development-next` recorded 12 score updates, two assignment announcements and one simulated purchase review. Each source event ID had one dispatch and one HTTP 200 response. There were no repeated dispatches or dead-letter entries. The 15 logged response bodies totaled 225 UTF-8 bytes.

Median dispatch-to-response time was 104 ms. The purchase review took 11.615 seconds. These timings include transport. The simulated review involved no store transaction.

### Illustrative monthly overage

Assume 10,000 returning players each day for 30 days. Each opens the map once, claims a gift, begins and completes an online course and changes one competitive score. Assume 100 ms of billed compute and a 1 KiB successful response per Cloud Code call. These are assumptions for a cost model. The economy sheet uses a separate play-frequency model for tuning.

| Meter | Usage | Monthly allowance | USD after allowance | Estimated USD |
| --- | ---: | ---: | ---: | ---: |
| Cloud Code calls | 1,200,000 | 1,000,000 | 1.50 per million | 0.30 |
| Compute | 120,000 s | 72,000 s | 0.00002 per second | 0.96 |
| Response egress | 1.144 GiB | 1 GiB | 0.25 per GiB | 0.04 |
| Cloud Save reads | 900,000 | 1,000,000 | 0.009 per 10,000 | 0.00 |
| Cloud Save writes | 900,000 | 1,000,000 | 0.025 per 10,000 | 0.00 |

A scheduled announcement adds one Scheduler event, one Trigger invocation and one Cloud Code broadcast. Budget one authenticated session refresh per connected installation that accepts it. For example, a change reaching 1,000 active installations can add 1,000 session calls and 1,000 Remote Config assignments. The number of changed domains affects response bytes, not the number of sessions. The example below excludes these optional campaigns.

The modeled overage is **$1.30 per month**. Three changed scores per win increase calls to 1.8 million and the overage to **$3.54**. One extra Cloud Save read on every session would add 300,000 reads and $0.18, taking the scenarios to $1.48 and $3.72. A separate Cloud Code refresh would add its own call and compute costs.

These estimates assume the full organization allowances are available. [UGS pricing](https://unity.com/products/gaming-services/pricing) lists Authentication, Remote Config and Leaderboards as free. Cloud Save storage beyond 5 GiB costs $0.50 per GiB. Analytics includes 50,000 monthly active users with applicable event and query limits. Storage, Analytics overages, CCD, provider and gateway costs are outside the model. Compare real [module billing](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/reference/cost), warm-up time, response sizes and retries in the target organization.

At revision `a1b7c38`, serializing the ten published domains locally with [the session serializer](Code/Server/RulesResolver.Serialization.cs) produced 8,450 UTF-8 bytes for `SessionInfo.Resources`. The shop catalog alone took 3,923 bytes. A fully installed assignment took 2 bytes (`{}`). For 300,000 unchanged sessions, caching avoids 2.36 GiB of resource JSON compared with resending every domain. This comparison excludes the rest of the response and is separate from the 1 KiB model.

## Provider setup

Development builds use the configured environment. Override both `GOLFIE_ENVIRONMENT_NAME` and `GOLFIE_ENVIRONMENT_ID` together when selecting another development target. Android release builds target production and require `GOLFIE_PLAY_PROJECT_NUMBER`. Use the public number of the Google Cloud project linked to Play Console. The server decides whether [Play Integrity](https://developer.android.com/google/play/integrity/standard) proof is required using the trusted environment ID. Only the designated development ID has an exemption. Real Google orders always require verification.

Set these [UGS Secrets](https://docs.unity.com/en-us/services/secret-manager/tutorials/store-secrets) in each environment and restrict access to Cloud Code. Keep secrets out of player builds, asset files, Remote Config and logs.

| Secret | Contents |
| --- | --- |
| `GOLFIE_GOOGLE_CREDENTIALS` | Dedicated service account credential JSON for the linked Play app |
| `GOLFIE_PLAY_POLICY` | JSON with `PackageName`, `CertificateSha256`, `VersionCodes` and `AcceptTestPurchases` |

Configure the Play Console app and upload a signed AAB to an internal test track. Enable the Android Publisher and Play Integrity APIs, [link the project](https://developer.android.com/google/play/integrity/setup) and grant the service account only the required [Play Console app permissions](https://developers.google.com/android-publisher/getting_started). Set `CertificateSha256` to the unpadded base64url digest of the **Play app signing certificate**. Use the supported version codes. Reject test purchases in production. Verify the package, certificate, license and device verdict on an install delivered by Google Play.

### Purchase lifecycle

In **Shop**, choose **Inspect listing** to open the offer's [Unity IAP listing](../Data/IAP). The filename [starter_pack.ucat](../Data/IAP/starter_pack.ucat) supplies the native ID `catalog/starter_pack`. The offer uses `starter_pack` as its listing ID and `com.theclub.golfie.starter.pack` as the product uSKU. Each Google Play product must match its uSKU.

In **Deployment**, choose **Compare for publication**, then **Compare IAP listings**. Review the environment and changed listings before confirming deployment. The window uses Unity's [Remote Catalog](https://docs.unity.com/en-us/iap/payment-providers/configure-remote-catalog) and reads back the deployed values. A shop or shop override goes through the same check before activation. A conflicting uSKU or product type requires a new listing ID. Unity IAP deployment and Remote Config activation are separate operations. A successful listing deployment remains in place if activation fails.

Publish matching one-time products in Play Console. Confirm the listing, uSKU, native product and localized quote before checkout. The Editor [Fake Store](https://docs.unity.com/en-us/iap/stores) provides a preview only.

`PreparePurchase` authorizes one account and flow for up to 15 minutes, capped by applicable sale terms. `RedeemPurchase` checks the durable receipt, verifies the Google purchase and matches the account, flow and product. The Google profile ID combines the flow ID and a server-issued nonce. Verify [order creation](https://developers.google.com/android-publisher/api-ref/rest/v3/orders) during the authorized window unless that pending token was already bound while authorization was valid. A deferred payment can complete after the window. Never grant or acknowledge a pending payment.

Before Google Play opens, the player's checkpoint records the request ID, expiry and accepted shop versions. The device keeps those catalogs across app updates until native confirmation or cancellation. After a successful [purchase history fetch](https://docs.unity.com/en-us/iap/restore-purchases), cleanup releases expired checkouts with no open order. Pending and deferred payments keep their catalogs. Local cleanup never revokes server authorization.

Commit the grant and receipt with the revision and consumed authorization. [Confirm the native order](https://docs.unity.com/en-us/iap/purchases) only after durable fulfillment. A lost response must use the original flow and provider token. Keep unresolved evidence across restarts and account switches. Monitor the shared [5 MiB and 2,000-key protected limits](https://docs.unity.com/en-us/cloud-save/concepts/player-data). Deleting old receipts removes protection against replays.

### Reviews and refunds

A verified paid order that cannot be fulfilled stays unconfirmed. Cloud Code records private evidence and returns a support reference. The purchase review Trigger filters on the existing `record_kind = google_purchase_review` index entry. `NotifyGooglePurchaseReview` logs the reference. Group duplicate deliveries by review ID.

Open **Services > Golfie > Development > Purchase review logs** for the selected environment, or [open the last seven days in development-next](https://cloud.unity.com/organizations/3709224/projects/e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f/environments/9e05e5a7-8e42-44db-8757-402e8df10330/cloud-code/logs?duration=PT7D&query=body+%7E%3D+%22requires+operator+review%22). To diagnose delivery, choose **Triggers > google-purchase-review > View Trigger Logs** in the [Unity Dashboard](https://docs.unity.com/en-us/cloud-code/triggers/tutorials/define-triggers/unity-dashboard). The private queue retains unresolved cases beyond the log window. No external alerts are configured.

Use the service-only `ReadGooglePurchaseReviews(offset)` to retrieve reports. Check the protected receipt and current Google order before correcting delivery or [issuing a refund in Play Console](https://developer.android.com/google/play/billing/integrate#handle-rejected-or-unfulfilled-purchases). Save the operator's decision separately under `review` with `Resolution`, `Note` and `ReviewedAtMilliseconds`.

For production, configure [real-time developer notifications](https://developer.android.com/google/play/billing/rtdn-reference) and a trusted Pub/Sub receiver. Authenticate the incoming request and check the expected app before invoking service-only `HandleGoogleRefund` with the token, order ID, product type and refund type. The module queries Google, matches the protected account and original receipt, and reverses only clearly attributable remaining entitlements. Consumed, partial or ambiguous cases require private review. Acknowledge delivery only after successful processing. Route a cancelled one-time order (notification type 2) to `HandleGoogleCancellation(purchaseToken)`. Cloud Code checks the Google order before releasing a matching deferred authorization. A local cancel cannot establish that a payment failed. The receiver needs external setup.

### LevelPlay

Publish the [Google privacy messages](https://developers.google.com/admob/android/privacy) and include ironSource and the enabled mediation partners. Resolve the Android dependencies, including UMP, with External Dependency Manager. Set `GOLFIE_UMP_APP_ID` for the build. Fill in the LevelPlay Android app key and ad unit IDs on Bootstrap. The checked-in scene leaves these blank.

For an online adult, the first clear menu starts a UMP update. UMP displays any required form. Golfie waits for permission to request ads and checks [device storage consent](https://docs.unity.com/en-us/grow/is-ads/legal-resources/ironsource-gdpr-compliance) before starting LevelPlay. Google's limited-ad mode alone cannot authorize LevelPlay. The [SDK reads UMP choices](https://docs.unity.com/en-us/grow/levelplay/sdk/unity/regulation-advanced-settings) for supported networks. Keep vendor choices intact. Never infer permission to personalise ads from an age group, Analytics consent or a successful ad request.

**Settings > Privacy** offers the provider form when available and a separate sale and sharing preference. Changing choices discards loaded ads. Switching accounts after LevelPlay starts requires a restart before ads can resume. Check acceptance, storage refusal, personalisation refusal, withdrawal and reconnection on a configured test device. The No Ads entitlement suppresses banners and interstitials while leaving rewarded placements optional. The current catalog has no No Ads product. The server authorizes eligible full-screen requests through `PrepareAd`. Previews grant no value.

For rewards, configure a trusted HTTPS receiver for [LevelPlay server callbacks](https://docs.unity.com/en-us/grow/levelplay/platform/settings/server-to-server-callback). Verify provider authentication and match the event to the player and ticket. Invoke service-only `ConfirmLevelPlayReward` with the player ID, placement, ticket ID and provider event ID. Never let a client callback submit the grant. A successful grant can notify a connected player through Cloud Code push. Reopen the authenticated session on reconnect if a notification was missed.

## Analytics

The game denies both Unity Developer Data intents before UGS starts. Only an authenticated adult can opt in to Analytics. A saved choice belongs to one player in one environment. Players can withdraw it offline. Connected players can request Analytics deletion even when collection is off. Both Android build profiles disable [engine diagnostics](https://docs.unity.com/en-us/cloud/developer-data/configure-diagnostics-editor), which operate independently of the in-game consent controls.

Create and enable these [custom event schemas](https://docs.unity.com/en-us/analytics/events/custom-event) in Event Manager. Every event includes string fields `assignmentId` and `configAssignmentHash`.

| Event | Additional strings | Integers | Booleans |
| --- | --- | --- | --- |
| `golfie_config_assigned` | None | None | None |
| `golfie_economy_action` | `commandId`, `commandKind`, `abilityId`, `course`, `catalogListingId`, `uSku` | `coinsDelta`, `diamondsDelta`, `xpEarned`, `stars`, `newStickers`, `tier` | `firstClear`, `offline` |
| `golfie_interaction` | `interactionType`, `catalogListingId`, `uSku`, `placement` | None | None |

Use `commandId` to deduplicate confirmed actions within an account. With Analytics enabled, the device saves the pending currency ad ticket. The next session resolves that ticket against the protected provider ledger in the existing Cloud Save read. The client retires the ticket with the checkpoint and reports a confirmed grant against its original assignment only while consent is active. A display event alone carries no grant.

Keep pending results, raw tokens, credentials and receipts out of events. Let Unity record automatic session and purchase revenue events. Check Event Browser with a consenting test account and verify withdrawal separately.

## Development verification

On 13 December 2026, the signed-in Editor read back all ten settings and their nine Templates in **development-next**. Both Cloud Save indexes were ready. The live checks covered protected writes, blocked player requests, session recovery, offline settlement, simultaneous player-targeted overrides and a scheduled project message. Unity rejected a deliberately invalid Template-bound override. The temporary campaigns were removed.

The next deployment bound the progression v2 Template and installed the lifetime boards, Cloud Code and score trigger. In Unity Play Mode, a disposable player queued a win with zero confirmed XP, stars and stickers. After reconnecting, the win matched a second player's online result on all three boards with 120 XP, one star and two stickers. The membership card showed Junior Member at level 2 with 20 of 150 XP earned toward level 3. The deployed promotion cutoffs matched the local rules. The fixture removed the test scores and accounts.

A disposable private review record produced a Cloud Code error with the same reference through `google-purchase-review`. The test record was removed. This exercises notification delivery independently of payment verification. All eight published IAP listings matched their local assets. A disposable player could reserve an ad, but Access Control denied a direct reward callback and the balance stayed unchanged.

Unity's Event Browser accepted all three synthetic events using the Analytics 6.3 payload format. A first probe that supplied an explicit event version failed schema lookup. The device test kept Analytics off, so the schema check does not cover collection from a consenting device. With the under-13 profile active, the Editor opened the map and local Settings with no player ID and UGS uninitialized.

## Release checks

Before distribution, review [Google Play audience settings](https://support.google.com/googleplay/android-developer/answer/9867159?hl=en) and the [regional protections](https://developer.android.com/distribute/age-appropriate-experiences/regional-protections) for the chosen markets. The development age bands assume online play from 13. Where [Unity Authentication](https://docs.unity.com/en-us/authentication/privacy-and-consent/overview) requires verified parental consent, keep affected players local unless verification is available. The in-game arithmetic prompt only adds a step before checkout. Add the game's own terms and privacy links to Unity Player Accounts before release.

Run the explicit live fixtures only in **development-next** with the signed-in Editor. The disposable accounts need separate [Authentication and Cloud Save cleanup](https://docs.unity.com/en-us/authentication/privacy-and-consent/overview). The Editor needs permission to remove their protected items and leaderboard rows. The override fixture also creates short-lived, player-targeted campaigns and a one-time project notification.

- Test account linking and recovery, access denials, stale revisions and a lost response. Confirm that retries preserve the original operation and never double the grant.
- Install a changed domain, terminate the game and relaunch offline. Check two accounts, an interrupted update and a rollback. Reconnect after both relevant and unrelated rule changes. Verify that an expired event cannot authorize spending.
- Check actual Template enforcement, scheduled assignments and overlapping Game Overrides in the target environment. Compare selected versions with the bundled defaults.
- Verify approved offline and online rankings, XP tier boundaries, repeated and delayed score deliveries, ties and private review notifications. Check that operators can locate evidence without exposing receipts to players.
- Test a [Play-distributed purchase](https://developer.android.com/google/play/billing/test), deferred settlement across expiry and restart, interruption before acknowledgment, duplicate delivery, refund and an invalid proof. Verify LevelPlay callback authentication, replay protection, consent and limits before enabling rewards.
- Audit the release build for production identity, release signing, excluded tools and simulated providers. Profile a representative Android device against the GDD targets. [Earlier device results](../../../../../PERFORMANCE.md) apply to the builds named there.
