# Golfie Cloud Code

[GolfieEconomy](Economy/GolfieEconomy.csproj) runs trusted economy rules and store verification. Unity Authentication supplies identity; Cloud Save owns durable player data. The module includes only engine-free sources from [Shared/Contracts](../Shared/Contracts). Native Unity authoring and the server implementation do not depend on each other.

The module targets .NET 10 with Cloud Code Core 0.0.9 and APIs 0.0.29. Unity 6000.6 uses client package 2.10.4 and the [module reference workflow](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/how-to-guides/write-modules/unity-editor-module-reference). `Assets/_Project/Cloud/Economy/GolfieEconomy.ccmr` links to `Unity/Cloud/Economy/GolfieEconomy.sln`.

## Execution and data ownership

```mermaid
flowchart TD
    C[UnitySaveService] -->|typed batch and required proof| E[Authenticated stateless entry]
    E -->|official server SDK and player scope| P[Service-only PlayerEconomy]
    R[Remote Config] -->|assigned or retained definition| P
    G[Google Play APIs] -->|integrity and payment verdicts| P
    P -->|protected batch| S[Cloud Save]
    S -->|direct protected read| C
    P -->|confirmed result| E
    E --> C
```

The public entry takes identity from Unity's execution context and derives the target scope from it. Internal functions require `Access.Service` and validate the player scope. Unity documents [ordered calls for the same scope type and ID](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/state-scopes); an awaited call into the same scope would deadlock. The stateless entry lets the current client SDK reach a player scope through the official server SDK. The scope has no persistent wallet fields.

| Public endpoint | Purpose |
| --- | --- |
| `OpenSession` | Return assigned and retained definitions, server time, revision and account binding |
| `ExecuteBatch` | Validate a typed batch, then return its recorded or newly committed result |
| `PreparePurchase` | Authorize one native payment flow against the assigned offer |
| `RedeemPurchase` | Verify Google Play evidence and grant an accepted order once |

`ReconcileGooglePurchases`, `ReadGoogleRefunds`, `ReadGooglePurchaseReviews` and internal `*Scoped` functions are service-only. Requests cannot select another player or supply a balance to write.

[EconomyLimits](../Shared/Contracts/TransactionState.cs) caps batches at four commands. Changed values, the next revision and the deduplication record fit within the 20-key protected commit. A retry keeps the original batch ID and payload. Identical recorded batches return their result; a revision conflict requires reconciliation. Pending rewards never fund purchases. The first protected read page captures the revision write lock. Administrative progress changes must update that revision in the same atomic batch, so an intervening update rejects a stale transaction.

## Build and tests

Run from the repository root with the .NET 10 SDK and NuGet access:

```sh
dotnet build Unity/Cloud/Economy/GolfieEconomy.csproj -c Release
dotnet test Unity/Cloud/Economy.Tests/GolfieEconomy.Tests.csproj -c Release
```

Tests exercise explicit rule inputs and provider responses. The live checks below cover deployed Unity policies and development custom-event ingestion. Google permissions and real store delivery still require separate Android verification.

Publish current sources before [CLI module deployment](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/how-to-guides/write-modules/cli) so the deployment package contains the current assemblies. Replace `PROJECT_ID` with the linked Unity project ID:

```sh
dotnet publish Unity/Cloud/Economy/GolfieEconomy.csproj -c Release -p:PublishProfile=FolderProfile
unity ugs deploy Unity/Cloud/Economy/GolfieEconomy.sln --project-id PROJECT_ID --environment-name development
```

The publish profile targets Linux x64. Deploy the referenced domain resources and manifest under `Assets/_Project/Cloud/Economy` before activating `Active.rc`. Deploy the access policy through Unity's Deployment window or the same CLI with its resource path. For a module schema change, deploy the compatible module between staging the manifest and activating its pointer. Game Overrides use the Editor workflow described below.

### Development milestone fixture

`Assets/_Project/Cloud/DevelopmentFixtures/Milestones` is outside `EconomyResources.Root`. Its variant manifest 13 shares the approved `core_01` course area with development manifest 12 and changes only the win payout curve. The control uses the canonical development graph. The variant resources belong only in development and must never enter production or bundled defaults.

The `.ugo` condition allowlists test player IDs. Cloud Code supplies `customUserId` from the authenticated player scope. Select `development`, publish the referenced course area and payout resources, then its manifests. Deploy and enable the targeted `.ugo` last through Unity's native Editor Deployment window; the headless UGS CLI does not deploy Game Overrides. Manual results exercise normal command validation and do not establish playable course completion.

Disable the override after captures. Keep pinned manifests and resources while active attempts, offline permits or unresolved purchases reference them.

## Environment setup

The linked project has deployed `development` and `production` environments. Both run the same `GolfieEconomy` module. Environment manifests select the approved course areas and shop catalogs; integrity is configured separately. Both native access policies contain eight denial statements. For a new environment, provision the same services, policy and indexes before activating its manifest.

`Security.rc` owns the mutable `golfie_require_integrity` setting. Only the trusted Cloud Code context named `development` can honor an explicit `false`; production, unknown environments and a missing setting always require integrity. `OpenSession.RequiresIntegrity` tells the client whether to acquire a proof, while the server independently decides its policy. This permits authenticated development economy commands while Google setup is deferred. Google payment verification remains mandatory in every environment.

The deployed environment values are `false` in development and `true` in production. The Editor's ordinary resource publication and manifest activation preserve that setting; changing it uses the separate integrity-setting control for the selected environment.

Client build values are public configuration:

| Variable | Meaning |
| --- | --- |
| `GOLFIE_ENVIRONMENT_NAME` | UGS environment; defaults to `development` for development builds and `production` for release |
| `GOLFIE_PLAY_PROJECT_NUMBER` | Google Cloud project number linked to Play Integrity |
| `GOLFIE_PRIVACY_EMAIL` | Optional public privacy contact |

Google Play Integrity 2.0.0 and its bundled Core 1.8.6 are embedded under `Packages/com.google.play.integrity` and `Packages/com.google.play.core`. Both come from Google's [official 2.0.0 release archive](https://github.com/google/play-integrity-unity/releases/download/v2.0.0/com.google.play.integrity-2.0.0.unitypackage), SHA-256 `b5c2b798a24a1ce3d240a4e6788a9eecf32d50fd1b9ea9eb81448bfbcd629cb6`. The registry's Core package omits the V2 failure-callback overload; its Integrity package omits README/LICENSE files while retaining their metadata. The embedded packages preserve the release source, binaries, licenses and `.meta` files. The Integrity sample app is excluded. Core's dependency metadata selects supported Unity External Dependency Manager 2.2.0 instead of the deprecated Google package; Integrity's package metadata is unchanged from the release archive. These are packaging adjustments only. Google Play Common 1.9.2 still resolves through OpenUPM. Replace the embedded packages when Google's published packages include these files and the V2 API.

Android Production excludes manual result tooling and requires the Release managed-code variant. Build checks reject production settings in a development build and a development environment in a production build.

Store server credentials only in the selected environment's UGS Secrets:

| Secret | Value |
| --- | --- |
| `GOLFIE_GOOGLE_CREDENTIALS` | Google service account credential JSON for the linked Play Console app |
| `GOLFIE_PLAY_POLICY` | JSON with `PackageName`, `CertificateSha256`, `VersionCodes` and `AcceptTestPurchases` |

`CertificateSha256` is the base64url SHA-256 signing-certificate digest expected in the integrity verdict. `VersionCodes` lists allowed Android version codes. Development may allow Google test purchases; production must reject them. These values never bypass request, account or payment verification.

### Google Play setup

Google provisioning and real purchases are intentionally deferred. The following setup is for the later Android store integration; current validation keeps production verification enforced.

A Google Cloud project automatically receives a numeric project number. Copy it from the selected project's information into `GOLFIE_PLAY_PROJECT_NUMBER`. This number is public configuration; the service account credential stays in UGS Secrets. Google documents [creating projects](https://docs.cloud.google.com/resource-manager/docs/creating-managing-projects) and [finding project identifiers](https://docs.cloud.google.com/resource-manager/docs/view-update-projects).

- Create or select the Golfie app in Play Console and complete the account and [payments profile](https://support.google.com/googleplay/android-developer/answer/3092739) prerequisites for in-app products. Upload an Android App Bundle to an internal testing track. Check the built package name and version code against the app entry before configuring the server policy.
- In Google Cloud, enable Play Integrity API and Google Play Android Developer API. In Play Console, select Golfie, then **Protected with Play > Play Integrity API > Get started > Link Cloud project**. Select that Cloud project. Follow Google's [Integrity setup](https://developer.android.com/google/play/integrity/setup).
- Create a dedicated service account in the linked Cloud project. In Play Console **Users and permissions**, invite its service account email and select access to Golfie only. The [Billing API setup](https://developers.google.com/android-publisher/getting_started) requires **View financial data** and **Manage orders and subscriptions**. Leave account-wide administration and release permissions unchecked. Manage orders includes refund rights; the Golfie module only reads purchase and voided-order records. [Integrity decoding](https://developer.android.com/google/play/integrity/standard#decrypt-verify-google-servers) uses the linked-project service account and the `playintegrity` scope.
- In Unity Dashboard, open **Development > Environments**, select the environment, then **Secrets**. Add the credential JSON directly as `GOLFIE_GOOGLE_CREDENTIALS`, and configure `GOLFIE_PLAY_POLICY` using the table above. Select **Cloud Code** as the service allowed to access both secrets. Use separate environment values and restrict human secret administration to the project roles described in [Grant roles](https://docs.unity.com/en-us/services/secret-manager/tutorials/grant-roles). Follow [Store secrets](https://docs.unity.com/en-us/services/secret-manager/tutorials/store-secrets); keep private keys out of chat, source control, Remote Config and player assets.
- In **Protected with Play > Play Store protection > Manage Play app signing**, obtain the **app signing key** SHA-256 fingerprint. Convert the 32 fingerprint bytes to unpadded base64url for `CertificateSha256`; a colon-separated hex string will be rejected. The [Play signing certificate](https://support.google.com/googleplay/android-developer/answer/9842756) differs from the upload certificate. Set `VersionCodes` to the supported uploaded Android versions and retain versions while their installed clients remain supported.
- Activate the Google one-time products and publish the matching Unity IAP `.ucat` resources. Google product IDs must match the dot-separated uSKU; catalog listing IDs remain separate snake-case identifiers. Add the test account to the internal track and to **Manage account > Play apps settings > Monetization settings > License testing**. Opt in and install the build through Google Play. Follow [license-test setup](https://support.google.com/googleplay/android-developer/answer/6062777) and [Billing tests](https://developer.android.com/google/play/billing/test).

Use a Play-certified device for the end-to-end test. When integrity is required, server checks require `PLAY_RECOGNIZED`, `LICENSED` and `MEETS_DEVICE_INTEGRITY`; configured Integrity test responses are rejected. Allowing test purchases changes only the accepted Google payment type. See [Integrity verdicts](https://developer.android.com/google/play/integrity/verdicts).

Monitor the linked project's [Integrity quotas](https://developer.android.com/google/play/integrity/setup#usage-limits). The default daily quotas include 10,000 standard provider preparations and 10,000 server token decryptions, shared with classic requests as documented by Google. The client reuses its prepared provider and requests a fresh proof for each batch that requires integrity. Request a quota increase before expected traffic exceeds the configured limit.

## Economy configuration and A/B tests

Native Remote Config files under `Unity/Golfie/Assets/_Project/Cloud/Economy` own the configuration. The checked-in schemas and economy Editor window edit these canonical DTOs directly. The bundled Unity definition is a generated offline fallback; it does not contain a second authoring model. Item assets provide presentation and are addressed by their uSKU.

| Resource | Responsibility |
| --- | --- |
| `Progression.rc` | XP curve and complete rank values, including titles and exact RGBA float colors |
| `Wins.rc`, `DailyGifts.rc` | Win rewards and daily gifts |
| `Club.rc`, `Continue.rc` | Club tiers, feature thresholds and continue prices/moves |
| `Abilities/*.rc` | Configured ability identity, supported effect, price and free/per-attempt limits |
| `Courses/CoreCourses*.rc` and other area files | Ordered course definitions, prerequisites, approval and result bounds for each area |
| `Catalogs/CoreCatalog.rc` | Core items, their grants, ordered offers and the catalog window |
| Additional catalog files | Seasonal items/offers and their availability windows |
| `Manifest*.rc`, `Active.rc` | Immutable combinations of resource references and their mutable active pointer |
| `Security.rc` | Environment integrity policy |

The integer `golfie_economy` selects a `golfie_economy_vN` manifest. Each manifest references independently versioned domain keys, such as `golfie_progression_v1` and `golfie_catalog_core_shop_v4`. Changing a catalog requires publishing that catalog's new key and a small manifest pointing to it; unchanged domains keep their existing keys. Publish the referenced resources first, then the manifest, and activate the pointer last. The editor reads remote settings through the public Remote Config Editor API and publishes through native Deployment. Remote Config allows existing values to be edited; the Editor publication check rejects changes to already published versioned keys. Do not bypass that check to rewrite accepted purchase or gameplay terms.

Each `CourseCatalogDefinition` owns an area's `Courses[]`; `EconomyDefinition.CourseCatalogs` contains those area references without a second flat course array. `EconomyIndex` supplies a global course lookup and validates prerequisites across areas. Course IDs are stable strings, currently `core_01` through `core_06`; changing map order does not change a save key. The native `CourseCatalog` binds to one assigned area and indexes its positions. Its fallback comes from the bundled `EconomyConfig` graph.

Each catalog owns its `Items[]` and `Offers[]`. An offer can reference an item in another included catalog. uSKUs and listing IDs are globally unique within the assigned combination. Closing a catalog's window stops sales while retaining its item definitions for existing ownership. Keep its content available after the event ends. Addressables uses one global content catalog with separate seasonal bundle groups; there is no duplicated content URL on every economy catalog. CCD hosting activation is deferred until its billing setup is complete.

`AbilityDefinition.Effect` selects supported gameplay behavior. `UseAbility` sends only the configured ability ID; prices and limits come from the pinned definition. The initial effects are Undo and Magnet. An assigned combination cannot alias the same effect under multiple IDs, and Magnet permits one use per attempt. Continue remains a separate command because it changes moves and star eligibility.

`Club.Tiers[n]` owns tier `n`'s price, guide multiplier and bounce count; index zero is the free base tier. Shared `ProgressionRules` calculates level and rank using confirmed XP, with rank thresholds bounded at 10,000 before the direct lookup is allocated. Its lookup stores integer indexes into the assigned rank array. `WinDefinition.CoinsFor` and `XpFor` supply the same checked arithmetic to the server and Editor previews; the server owns eligibility and grants.

Cloud Code reads the active pointer and integrity policy with the official Remote Config `int`/`bool` type filter. Unity's key filters match substrings; excluding JSON prevents retained manifests from growing this frequent response. A warm lookup uses that one small request. A cache miss adds a JSON manifest request and one batched JSON request for all referenced domains. There is no request per item or course. See the [Remote Config assignment API](https://docs.unity.com/en-us/oas-remote-config-client/1.0.0).

Validated `EconomyIndex` instances are cached by project, environment and manifest version, bounded to sixteen versions per module process. Shared indexes provide constant-time course, ability, item, listing and parent-catalog lookup. Configuration validation walks each definition and grant once, including cross-catalog inventory targets. The manifest supports at most 512 referenced domain resources.

Retain every manifest and domain resource referenced by an active attempt, seven-day offline permit or unresolved purchase authorization. A deferred payment can outlive the offline period. Purchase authorizations store only their accepted manifest version and listing.

Game Overrides assign the active manifest pointer for A/B tests. Separate manifests can share all domains except the version under test. Cloud Code records the trusted assignment ID and configuration hash; attempts, offline permits and purchase authorizations retain the accepted combination. No experiment runs by default. Native [Game Overrides configuration](https://docs.unity3d.com/Packages/com.unity.services.tooling@1.3/manual/Authoring/game_overrides_config.html) uses `.ugo` files through the Editor's Deployment window. `EconomyExperimentTemplate.ugo` is an undeployed template with rollout 100, a false condition and identical arms. The false condition keeps it ineligible; native deployment rejects rollout 0. Author real versions, audience and schedule before deployment. The headless UGS CLI does not deploy this `.ugo` resource. Analytics schemas require Event Manager configuration.

## Offline reconciliation

`PrepareOffline` issues a permit for up to six claims with a seven-day expiry, bound to a rules version and assignment. The device saves original result commands and submits them in bounded batches. Cloud Code checks permit expiry, slot order, course limits and identity before granting value.

A live session anchors the client's time estimate to the returned server time and monotonic elapsed time. Permit renewal and shop windows use that estimate. An offline restart falls back to device UTC until the next live session; a cached server timestamp is never treated as the current time. Cloud Code remains responsible for final expiry checks.

Only confirmed balances and unlocks are spendable. An uncertain response keeps its in-flight batch intact. A definitive rejection stays visible for review. Reinstalling before synchronization can lose pending local claims even when the account is linked.

Course approval is authored per area. Bounds checks and Play Integrity cannot prove that a ball reached the hole. Trusted gameplay completion remains a release requirement; manual development scorecards use the same server checks.

## Store delivery and refunds

Unity IAP fetches Google's localized price. Before opening payment, `PreparePurchase` verifies the displayed rules version, listing, uSKU, eligibility and any required integrity proof. Its unique 32-character request ID becomes the native Google profile ID. Protected authorization records bind that flow to its immutable definition and listing for fifteen minutes, capped by the listing and catalog sale windows. Retrying the same flow returns its original expiry; it cannot renew an expired authorization.

`RedeemPurchase` checks the durable token receipt first. For a new grant, Google must verify the player account, exact flow profile, product and payment state. The [Orders API](https://developers.google.com/android-publisher/api-ref/rest/v3/orders) supplies the order creation time, which must fall inside the persisted authorization window; the order ID, token and product must also match. A Google-verified PENDING token observed while the window is open can be bound to that flow and later settle after expiry. PENDING never grants value or acknowledges delivery. Interrupted delivery retries the same provider token.

The successful protected transaction removes the authorization and writes its token receipt alongside every grant and the next wallet revision. A maximum sixteen-key bundle uses nineteen atomic keys including authorization, receipt and revision. The client confirms only after a direct protected read observes the committed revision. The receipt retains the flow, listing and rules version for refund correlation.

Authorizations use `purchase_auth_<prefix>` dictionaries, partitioned by the flow ID's first two hexadecimal characters. Only the relevant bucket is read. Each bucket allows 512 unresolved flows; a full bucket or rejected authorization write fails before opening payment. Fulfilled flows are removed atomically. Expiry alone does not prove that a provider payment was canceled, so unknown and deferred authorizations are retained until their provider state can be resolved.

Receipts use 256 `orders_<prefix>` dictionaries with a 4,096-entry bound per bucket. Together, the authorization and receipt partitions can consume up to 512 Cloud Save keys. Cloud Save's [5 MiB and 2,000-key limits per player access class](https://docs.unity.com/en-us/cloud-save/concepts/player-data) are shared with all other protected progress and can be reached before the per-bucket bounds.

For scale, a compact serialized receipt for `diamonds_xl` is 167 bytes; a receipt with a 128-character listing ID is 284 bytes. Ignoring metadata and all other player data, these examples fill 5 MiB at roughly 31,500 or 18,500 receipts. They are storage estimates, not supported account capacities. An authorization in the same examples is 157 or 274 bytes, growing by 62 bytes once bound to a pending-token hash. Monitor actual protected storage before high-volume accounts approach its limit. Receipt capacity is checked after the provider token exists; a verified paid order that exceeds it enters operator review.

Do not delete token receipts to make room: that would remove replay protection. No automatic archival or unresolved-flow pruning policy is implemented. A client cancellation, an expired authorization or an empty local pending-order list cannot prove that Google has no deferred payment. Google's [pending-purchase guidance](https://developer.android.com/google/play/billing/integrate#pending) starts the acknowledgment deadline when payment completes, so that deadline does not provide a safe authorization-pruning age.

A verified paid order that cannot be fulfilled produces `ReviewRequired` and a private operator record. The client leaves it unconfirmed and displays its review reference. `ReadGooglePurchaseReviews(offset)` reads the `record_kind = google_purchase_review` queue using the same private index as refund reports. Before acting, an operator must check the current protected token receipt and the Google order. Resolve recoverable fulfillment faults, or refund the rejected payment through Play Console. Write the operator decision to the record's separate private `review` key with `Resolution`, `Note` and `ReviewedAtMilliseconds`; redelivery preserves that decision. [Google's rejected-purchase guidance](https://developer.android.com/google/play/billing/integrate#handle-rejected-or-unfulfilled-purchases) requires explicit handling; waiting for the acknowledgment timeout is not the refund workflow. The module does not issue refunds. Provider/network failures remain retryable.

The delayed-payment path still needs a Play sandbox test with a payment that completes after authorization expiry, including a restart before its PENDING callback reaches the server. Missing creation evidence or a creation time outside the window cannot be treated as proof of earlier initiation. Such a paid order enters operator review. No real Google purchase, deferred settlement or refund has been verified in this workspace.

Scheduled polling is inactive while Google setup is deferred. The development schedule is deactivated and its trigger is removed; the native resources remain authored for later deployment. After configuring and verifying the Google integration, deploy `Assets/_Project/Cloud/GoogleRefunds.sched` and `GoogleRefunds.tr` to invoke `ReconcileGooglePurchases` hourly. [Unity Scheduler](https://docs.unity.com/en-us/oas-scheduler-admin/1.0.0) enforces a minimum recurring interval of one hour. Provision ascending indexes for protected player key `account_id` and private custom key `record_kind`. Refund records use `record_kind = google_refund`.

The protected `account_id` and private `record_kind` indexes are ready in development and production. For a new environment, create them once with the official CLI and native request bodies. Deploy the trigger and schedule only after Google setup and its sandbox verification:

```sh
unity ugs cloud-save data index player create --visibility protected --body Unity/Cloud/Indexes/GoogleAccounts.json --project-id PROJECT_ID --environment-name development
unity ugs cloud-save data index custom create --visibility private --body Unity/Cloud/Indexes/GoogleRefunds.json --project-id PROJECT_ID --environment-name development
unity ugs deploy Unity/Golfie/Assets/_Project/Cloud/GoogleRefunds.tr --project-id PROJECT_ID --environment-name development
unity ugs deploy Unity/Golfie/Assets/_Project/Cloud/GoogleRefunds.sched --project-id PROJECT_ID --environment-name development
```

Monitor private custom item `google_purchase_reconciliation`, key `checkpoint`. `LastCompletedMilliseconds` records the last completed scan; `CompletedThroughMilliseconds` records its coverage. Check this daily. A gap beyond Google's available history fails visibly. When `MorePages` is true, invoke reconciliation again until the scan finishes.

Refund records use custom IDs `refund_<digest>` with `record` and `record_kind` keys. `ReadGoogleRefunds(offset)` returns up to 50 operator records per page. Operators may write a separate `review` value with `Resolution`, `Note` and `ReviewedAtMilliseconds`; reporting never replaces it. Reports do not deduct currency or ownership. Agree on a refund enforcement policy before adding those mutations.

## Analytics and experiment attribution

Consent starts denied. Authenticated players may opt in or withdraw in Settings. The privacy action requests deletion through the Analytics SDK. Unity IAP records confirmed transaction events; application code does not add duplicate purchase transaction events.

The application emits the following schemas. Create and enable matching schemas in **Analytics > Event Manager** for each environment. Names and types must match. See Unity's [custom-event guide](https://docs.unity.com/en-us/analytics/events/custom-event); `commandKind` avoids the reserved `ACTION` name.

| Event | String parameters | Integer parameters | Boolean parameters |
| --- | --- | --- | --- |
| `golfie_config_assigned` | `assignmentId`, `configAssignmentHash` | `rulesVersion` | None |
| `golfie_economy_action` | `commandId`, `commandKind`, `abilityId`, `course`, `catalogListingId`, `uSku`, `assignmentId`, `configAssignmentHash` | `rulesVersion`, `coinsDelta`, `diamondsDelta`, `xpEarned`, `stars` | `firstClear`, `offline` |

`course` is the canonical string course ID, or an empty string when the command has no course. It replaces the former integer `courseId` parameter; do not emit both. Event Manager readbacks verified the optional STRING mapping in development and production, with no `courseId` mapping on the event. Post-change ingestion remains pending verification.

Confirmed command events carry the transaction's assignment, including retained offline rules. The SDK batches uploads; code does not flush after each action. Analyze the planned experiment period by immutable `rulesVersion`, deduplicate actions by `commandId`, and retain `assignmentId` and `configAssignmentHash` for attribution. Unity's [Remote Config metadata](https://docs.unity.com/en-us/remote-config/code-integration) defines `assignmentId` per request, so session and later command IDs can differ; correlate immutable rule combinations using `rulesVersion` and `configAssignmentHash`.

The development Event Browser accepted both custom events from the native SDK after `UnitySaveService` opened a session and submitted a confirmed daily gift under manifest 8. The observed event UUIDs matched the SDK upload, and the checked session contained no invalid events. This verifies custom-event ingestion; Google purchase transaction events still require a real store test.

## Live release verification

The earlier manifest-8 Pixel 6 Pro development build verified Unity Authentication, the automatic 50-Coin gift and a virtual `ball_01` purchase for 400 Coins. The isolated test account was administratively funded to 450 Coins; a separate protected read confirmed revision 3, 50 Coins and one entitlement. A cold offline restart retained the identity, ownership and manifest 8 with spending disabled. Automatic reconnect left that confirmed state unchanged. Google payment was not part of this test. See [phone measurements](../../PERFORMANCE.md) for the device captures and native shader warmup limits.

Before the string-course-ID cutover, production smoke checks verified Authentication, `OpenSession` and direct protected reads. A daily-gift request without integrity proof returned `integrity_rejected`; checkout preparation without proof failed. Direct client writes and calls to all player-scoped and administrative functions were denied. Protected values and write locks remained unchanged at revision zero.

The pre-cutover production Release AAB built successfully with 0 errors and 16 native warnings for icons, TMP native code generation and expected Hot Reload exclusion. `bundletool` and `jarsigner` validation passed. Fresh linked assemblies and packaged IL2CPP data exclude Scorecard types, fields and its prefab, project Editor/tests, the Pipeline server/interpreter and Hot Reload runtime. Packaged Bootstrap selects the production environment, and native symbol metadata is included. The bundle uses the existing Android debug certificate; release signing and real Play verification remain required.

Use disposable development accounts for regression checks of protected reads and access denials. Exercise simultaneous devices, uncertain replies, revision conflicts, offline permit exhaustion and reconciliation against an older retained version.

On a Play-distributed Android test build, verify integrity acceptance and rejection, account linking and recovery, a sandbox purchase, interrupted fulfillment and duplicate delivery. Inspect protected data and refund reporting. Exercise a real Game Override and verify its assignment in accepted Analytics events; verify Unity IAP's transaction event after store fulfillment. Repeat the packaged-code exclusion audit for each release. Record the environment, build and observed results before enabling production traffic.
