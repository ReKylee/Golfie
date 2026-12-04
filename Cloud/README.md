# Golfie economy on UGS

The local game runs on a device controlled by the player. Keep its saves separate from live accounts. A patched build can change what the player sees and what the app submits. Only transactions accepted by the backend should affect online balances, ownership, progression or leaderboards.

## Client responsibilities

ISaveService.Load reads typed keys for preferences and confirmed progress, including the latest receipt. Save only accepts preference keys and stages their values for FlushAsync. Neither operation makes a network request. IConfigService exposes each configuration through a typed, read-only property. ScriptableObjectConfigService supplies the bundled economy and course catalog. IEconomyService submits commands. The UI reads player data from the save service and listens for ProgressChanged after a successful commit.

An online client should hydrate confirmed values on sign-in, apply server-confirmed changes once per revision and refresh from the server on gaps. Serve UI reads from that cache. Keep online `ITransactionSaveService` writes on the server. The offline demo implements both save and transaction interfaces on a single PlayerPrefs instance.

## Course definitions and progress

`CourseCatalog` lists courses in map order. Each `Course` defines a stable ID, a playable content address, move and star thresholds, collectible limits and verification status. The addresses reserve names for future Addressables. Keep the course ID when changing map order or moving a playable asset. Use a new rules version when publishing changes.

`Begin` supplies a stable course ID. The server looks up the course and its predecessor in the approved catalog. The first course is open. For later courses, Cloud Save reads both best scores in one request. A player can replay a completed course even if its position changes. A win uses the course ID from the protected attempt.

`SaveKeys.Course(id).BestStars` is a single integer field. The batch includes it only when the score improves. Sticker ownership stays in the shared album. The map can show which stickers a player found on each course by intersecting ownership with the course's sticker set. No serialized course or catalog is written to player storage.

## Shared code

Run the offline protocol checks with `dotnet run --project Cloud/Checks/Golfie.Economy.Checks.csproj`. To check an exported release, append `-- economy.json courses.json`. The checks simulate provider responses. They make no network requests.

Build the library with `dotnet build Cloud/Golfie.Economy.csproj` from the repository root. It includes the shared transaction code, `CloudSaveTransactions` and `PlayIntegrityVerifier`. No endpoints or credentials are deployed. The local demo verifier is restricted to the Editor or a player explicitly built with GOLFIE_DEMO. Never enable `GOLFIE_DEMO` in production.

- Send an `EconomyRequest` with a unique ID, `ExpectedRevision` and `RulesVersion`. Keep the original command until its outcome is known. The authenticated host supplies the store, rules, course catalog, verifier and clock to `EconomyAuthority`.
- The state retains the active attempt and latest receipt. An exact retry of the last committed command returns its receipt. An older request is stale and cannot change state. Reconcile against confirmed state before starting a new action. Do not silently resubmit a stale command at a newer revision.

## Planned Remote Config workflow

The Unity Remote Config and Deployment packages are not installed. Unity authors each definition separately. Export `JsonUtility.ToJson(config.Economy)` from `EconomyConfig` and `JsonUtility.ToJson(courseConfig.Courses)` from `CourseConfig`. The server calls `EconomyReader.FromJson(economyJson, coursesJson)` to validate both, including each course's sticker assignments against the album. The host must fetch both documents from the same approved release. Only the economy document carries the release version.

1. Use Unity's [Remote Config and Deployment packages](https://docs.unity.com/en-us/remote-config/write-configuration/unity-editor) to publish the JSON settings `economy_v2` and `courses_v2` in the intended environment. In a [Remote Config file](https://docs.unity.com/en-us/remote-config/remote-config-files), put the objects under `entries.economy_v2` and `entries.courses_v2`. Publish a fresh pair whenever either document changes. Keep prior versions available for active attempts.
2. For client display, [fetch settings](https://docs.unity.com/en-us/remote-config/code-integration) with `await RemoteConfigService.Instance.FetchConfigsAsync(userAttributes, appAttributes)` and read each object with `RemoteConfigService.Instance.appConfig.GetJson(key)`. Keep the bundled pair available for offline play.
3. In a player-authenticated [Cloud Code module](https://docs.unity.com/en-us/cloud-code/modules/how-to-guides/unity-services-integration), use `IGameApiClient.RemoteConfigSettings.AssignSettingsGetAsync` to fetch both versioned settings in the authenticated project and environment. Pass both values to `EconomyReader.FromJson`. Reject a missing document or an economy version that differs from the selected release. Cache validated settings by project, environment and version. Exclude these keys from player-specific overrides. Never accept a client-supplied catalog or let a player select an older price.

## Backend responsibilities

The following integration is still required before online play. It uses [Unity's recommended services for new projects](https://docs.unity.com/en-us/economy#economy-service-status).

| Service | Responsibility |
| --- | --- |
| [Unity Authentication](https://docs.unity.com/en-us/authentication/platform-signin/google-play-games) | Link anonymous accounts using a supported identity provider. Google Play Games is one option. Take the account ID from the authenticated Cloud Code execution context. Handle an existing account link without silently overwriting progress. |
| [Remote Config](https://docs.unity.com/en-us/cloud-code/modules/how-to-guides/unity-services-integration) | Publish immutable, validated versions of the rules. Retain versions pinned by active attempts. Resolve prices, grants and eligibility on the server. Reject an unavailable or stale version before charging. |
| [Cloud Code](https://docs.unity.com/en-us/cloud-code/server-access-control) | Validate commands, use server UTC and authorize every state transition. Deny direct player writes to economic state and leaderboard scores. Keep service credentials and verification results on the server. |
| [Protected Cloud Save](https://docs.unity.com/en-us/cloud-save/concepts/player-data) | Store player-readable progress under server write authority. Commit changed keys, the next revision and the receipt together. Keep raw tokens and secrets out of player-readable data. |

Construct `CloudSaveTransactions` per invocation with the authenticated project, environment and player IDs. Supply an HTTP client with the matching [Cloud Code service token](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/how-to-guides/token-support). Provision the protected `eco_v2_receipt` once per account as a default `EconomyReceipt` (PascalCase, revision zero). Serialize provisioning across workers. A missing [write lock](https://docs.unity.com/en-us/cloud-save/concepts/write-locks) permits an unconditional overwrite. Never recreate or reset a live account's receipt.

Every change to an `eco_v2_*` key must participate in the [atomic protected batch](https://docs.unity.com/en-us/oas-cloud-save-data-client/1.0.0) with the write lock on `eco_v2_receipt`. The limit is 20 keys including the receipt. On conflict, reread the receipt and state.

The authority loads the receipt and the keys for the command in one protected read. A skin purchase reads its payment currency and ownership by resource ID. A win first reads the active attempt to select the course, then checks that the receipt and lock still match on the second read. If the revision advances between reads, the authority discards the course data and uses the new receipt to resolve the retry or report a conflict. A stale win needs only the first read. `PrepareAsync(null, rules, courses)` refreshes the receipt alone and clears the previous read set. The shared `ISaveReader.Load(key)` reads prepared values synchronously. Missing progress uses the default from `SaveKeys`. Successful commands write the new receipt and only changed values. When adding a rule that reads a new key, include it in the command's read set. Unrequested reads fail instead of defaulting a balance or ownership flag.

## App integrity

Select an IEconomyVerifier on the server for each approved distribution channel. Account sign-in, app integrity and payment verification are separate decisions. Reject unsupported channels. Never let a caller select weaker checks.

### Google Play distribution

Obtain a [standard Play Integrity token](https://developer.android.com/google/play/integrity/standard) using `EconomyRequest.Hash("project/environment/player")` with the actual IDs as `requestHash`. Send the token in `proof`, separate from the command. Retries may require a fresh token. Keep tokens out of logs.

Construct `PlayIntegrityVerifier` on the server with a dedicated Google-authenticated HTTP client, redirects disabled, the expected package, the 32-byte Play app signing certificate digest and approved version codes. Supply short-lived Google credentials scoped to `playintegrity`. Keep this client separate from the UGS client.

The verifier calls [Google's decode API](https://playintegrity.googleapis.com/$discovery/rest?version=v1). It checks the command digest, package, single signing certificate, version, time window (120 seconds old to 10 seconds ahead), `PLAY_RECOGNIZED`, `LICENSED` and `MEETS_DEVICE_INTEGRITY`. It rejects test verdicts. This policy may exclude legitimate players. Test supported devices and plan for signing-key rotation before rollout.

## Required evidence

- **Installation.** [Licensing](https://developer.android.com/google/play/integrity/verdicts) signals Play entitlement and can survive uninstall on older devices. It cannot prove payment or the outcome of a shot. [Play automatic protection](https://support.google.com/googleplay/android-developer/answer/10183279) can add an installer check to eligible releases.
- **Course results.** Win, Continue, Undo and Hole Magnet require an `IGameplayVerifier`. It must resolve evidence by player, attempt and `EvidenceHash`, check continuity with the last accepted action and validate the claimed outcome against the course and rules version. Only then return the SHA-256 digest of the verified bytes. The adapter matches this digest against the unpadded base64url `EvidenceHash`. No gameplay verifier exists yet. Keep `Course.Verified` disabled for each provisional course and offline results pending. Course limits alone cannot prove a win.
- **Rewarded ads.** Accept [LevelPlay server callbacks](https://docs.unity.com/en-us/grow/levelplay/platform/settings/server-to-server-callback) on a backend endpoint. Verify the provider signature, bind the signed user and event to an eligible pending action, enforce its limits and deduplicate by `EVENT_ID`. Optional placement metadata alone cannot authorize a grant. Acknowledge only after a durable result.

## Real-money purchases

No store is selected. [Unity IAP 5.5+](https://docs.unity.com/en-us/iap/purchasing-controller) can manage several stores through one PurchasingController. Keep one game catalog and map each approved provider and store product ID to its grant. Use localized prices from the selected store. The client cannot specify a grant.

- **Native stores.** Send the pending order's [store evidence](https://docs.unity.com/en-us/iap/receipt-validation) to a trusted backend. Select a configured IPurchaseVerifier and check the app, purchase state, product and account binding. Apple provides signed StoreKit transaction data via OrderInfo.Apple.jwsRepresentation. For Google Play, pass the `Payload` from the unified receipt to the verifier. It extracts the purchase token from the nested json field and queries Google. Ignore any payment claims in the payload. Only the Google verifier is implemented.
- **Unity direct-to-consumer checkout.** Prefer the [Cloud Code fulfillment integration](https://docs.unity.com/en-us/iap/payment-providers/cloud-code-fulfillment). Cloud Code validates the purchase event. Restrict the grant endpoint to trusted invocations. For an [external webhook](https://docs.unity.com/en-us/iap/payment-providers/implement-backend), verify Unity's signed event first. Match the paid order to the expected project, environment, account and catalog. Map all delivery paths for that order to the same Unity order ID. Mark it fulfilled after the durable grant.

Handle native orders in OnPurchasePending. Keep the order pending while verification or persistence is unavailable. Call ConfirmPurchase only after the server reports a durable grant or confirms that the same purchase was already granted to this account. Handle confirmation failure via OnPurchaseConfirmed. Redelivery must never grant again. Do not fulfill deferred or failed orders.

Deduplicate across players by the canonical provider and verified purchase key. Never use the notification ID, raw evidence hash for a renewable signature, client request ID or player ID as the unique purchase identity. Bind the grant to the verified account. No purchase fulfillment or global ledger is deployed.

### Optional Google Play verifier

`GooglePlayPurchases` verifies a single unrefunded, unconsumed one-time item through the Android Publisher API. Use a server-authenticated HTTP client with redirects and request-URL logging disabled. Set the checkout account binding to `GooglePlayPurchases.ObfuscatedAccountId` of the project/environment/player scope. The verifier rejects test orders, mismatched accounts and products, rentals, preorders, and quantities other than one. Its result includes a token fingerprint. There is no redemption endpoint or global token ledger yet, so verification alone grants nothing.

1. [Unity IAP](https://docs.unity.com/en-us/iap/purchases) delivers a `PendingOrder` for fulfillment. Send its [store receipt](https://docs.unity.com/en-us/iap/receipt-validation) to the backend. The Unity transaction ID helps trace the order. It cannot establish payment.
2. [Verify with Google](https://developer.android.com/google/play/billing/security) using the [one-time purchase API](https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.productsv2/getproductpurchasev2). Require `PURCHASED`, the expected package, product, quantity and matching obfuscated account binding. Google's `PENDING` means payment is incomplete. Derive the grant from the server catalog.
3. Uniquely bind the Play `purchaseToken` to one account across all players. Keep a durable fulfillment record through retries, restarts and account changes. A per-player batch cannot enforce cross-account uniqueness. Use a transactional store or a globally unique reservation with crash recovery and an idempotent per-player grant.
4. Confirm the Unity order only after fulfillment. Coordinate consumption or acknowledgement with the store adapter and retry interrupted confirmations without granting again. Reconcile [refunds and revoked purchases](https://developer.android.com/google/play/billing/lifecycle/one-time).

Leave each online grant disabled until its required verifier and persistence path are in place. Do not substitute a client callback, a player-supplied ID or a local save for missing evidence.

## Before enabling live accounts

- Replace provisional course limits with authored data and verify gameplay evidence before approving course rewards.
- Test competing writes from different workers, including the first write, and recovery after a lost response. Confirm that direct player writes and stale commands have no effect.
- Test invalid and unavailable proof, cross-account purchase claims, duplicate callbacks, interrupted confirmations and refunds in isolated environments. Confirm that missing proof cannot activate the demo path.
