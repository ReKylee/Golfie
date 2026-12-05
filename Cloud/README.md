# Golfie backend

[Architecture and cost comparison](Architecture.md) includes the service diagrams, developer reports and storage decisions. The [GDD](../Golfie_GDD/sections/08-technical.typ) proposes Cloud Code. This implementation runs its transaction logic in a portable .NET library and uses ASP.NET Core as the host. Unity Authentication, Remote Config and protected Cloud Save remain part of the design.

## Build and verify

The [backend](Backend/Golfie.Backend.csproj) references [Golfie.Rules](../Shared/Golfie.Rules.csproj). Unity compiles the same rules from a [local package](../Shared/Rules). Both .NET and [Docker](Server/Dockerfile.dockerignore) can build the server with only `Cloud` and `Shared` present.

Changes confined to the game need no server build or deployment. Approve new Android version codes through `GOLFIE_PLAY_VERSIONS_FILE`. Publish compatible tuning and course data as a rules release. Rebuild and deploy when the server needs changed logic or a new contract.

Run from the repository root with .NET 10 and NuGet access.

```sh
dotnet build Cloud/Server -c Release
dotnet run --project Cloud/Checks -c Release
dotnet run --project Cloud/Checks -c Release -- economy.json courses.json
docker build -f Cloud/Server/Dockerfile -t golfie .
```

The checks use signed test tokens, a loopback HTTP host, SQLite and simulated Unity and Google responses. Test doubles and SQLite stay outside the serving image.

To run the [PostgreSQL checks](Checks/Server/PostgresChecks.cs), point `GOLFIE_TEST_DATABASE` at an **empty disposable** database named `golfie_test`. The checks create the tables from the EF model and leave test rows in place.

## Local purchases

The Windows Editor and [Play Mode](../README.md#local-purchases) use the same test wallet. Starting the loopback server exports the current rules. Only the simulator approves provisional courses for test rewards. `Library/GolfieLocal` holds the SQLite ledger and per-player JSON caches. Never import test data into live accounts. Unity Edit Mode tests named `LocalPurchase` cover rejection, concurrency and redelivery after a restart.

## Deploy by role

Use separate credentials for database setup, publication and serving. The `schema` command prints SQL without connecting to a database or reading credentials. Set secrets for the other commands through a secret manager. Never include them in a Unity build, image, URL or command line.

| Setting | Required by |
| --- | --- |
| `GOLFIE_DATABASE` | All except `schema`. Npgsql connection string for one strongly consistent PostgreSQL primary per project/environment. Use a DNS name covered by its certificate and a trusted CA. |
| `GOLFIE_PROJECT`, `GOLFIE_ENVIRONMENT` | All except `schema`. Unity project and environment UUIDs. |
| `GOLFIE_CONFIG_KEY_ID`, `GOLFIE_CONFIG_SECRET` | Publisher only. Unity service account with Remote Config API Viewer for this project. |
| `GOLFIE_UNITY_KEY_ID`, `GOLFIE_UNITY_SECRET` | Serving only. Dedicated Unity service account with only the protected Cloud Save permissions needed. |
| `GOLFIE_PLAY_PACKAGE`, `GOLFIE_PLAY_SERVICE_ACCOUNT` | Serving and voided-order reports. Android package and dedicated Play service account email. |
| `GOLFIE_PLAY_CERT_SHA256` | Serving only. Play app signing certificate digest as 64 hex digits. |
| `GOLFIE_PLAY_VERSIONS_FILE` | Serving only. Path to a server-controlled, read-only file of approved positive Android version codes separated by commas. On Cloud Run, [mount a Secret Manager volume](https://docs.cloud.google.com/run/docs/configuring/services/secrets) tracking `latest`. Publish a new list before rollout, keeping supported older codes. Each instance caches approvals for one minute. Missing or invalid files block verification after cache expiry. |
| `GOLFIE_CHECKOUT` | Serving only. Defaults to `false`. Blocks preflight for new sales. Verified paid orders remain deliverable. Also disable sales at the store when closing checkout. |

1. For a new database, run `dotnet Golfie.Server.dll schema`. Review the SQL and apply it once in a transaction to the empty database's `public` schema as its owner. For an existing database, compare the tables and constraints with the output before deployment. The server never creates or updates them.
2. Export `economy.json` with `Golfie.Economy.Editor.EconomyExport.ExportJson(config)` and `courses.json` with `JsonUtility.ToJson(courseConfig.Courses)`. Review both, including course IDs, sale windows, grants and purchase limits. Deploy them as JSON defaults named `economy_v2` and `courses_v2` under `entries` in a Unity [Remote Config file](https://docs.unity.com/en-us/remote-config/remote-config-files). Exclude both keys from player-specific overrides.
3. Run `dotnet Golfie.Server.dll publish <directory> <version>`. The publisher compares both files with one [Remote Config admin response](https://docs.unity.com/en-us/oas-remote-config-admin/1.0.0), checks the scope and version, validates the rules and appends the pair in a serializable transaction. Retry a serialization conflict after reviewing the latest release. A change or rollback requires a higher version. A different paid grant requires a new uSKU. Retain all archived releases and compatible readers.
4. Serve with `dotnet Golfie.Server.dll`. All deployments must read the same primary. The runtime role needs SELECT on all Golfie tables, INSERT on accounts and purchases, and UPDATE on the purchase fulfillment flag. Grant the publisher SELECT and INSERT on releases. Neither role needs DELETE or schema changes. Restrict CREATE on the public schema.

### Hosting and credentials

On Cloud Run, expose HTTPS to the mobile client and authorize players in the API. A Unity token cannot satisfy Google Invoker IAM. Configure ingress and throttling so callers cannot bypass the edge. Cloud Run supplies `K_SERVICE` and `PORT`. Elsewhere Kestrel binds loopback port 8080 and requires a TLS proxy. The Google credential adapter requires an attached Google Cloud identity. Other hosts need their own credential source.

Enable the IAM Service Account Credentials, Android Publisher and Play Integrity APIs. Give the runtime identity `iam.serviceAccounts.getAccessToken` on the dedicated Play identity only. Link the Play application to the correct Google project and restrict Play Console permissions to that app. The server caches short-lived credentials by audience and refreshes on demand. Restart after rotating the Unity key or changing the app certificate policy.

Use private database networking and verified TLS. Budget up to eight connections per replica across both serving and overlapping deployments. Set an instance ceiling, an ingress request limit and billing alerts. The API's concurrency and rate limits are per process. Redact tokens, authorization headers and request bodies from logs. Disable outbound URL capture in tracing because Google requires the purchase token in the path. Monitor p95 latency, provider quotas, conflicts, pending orders and initialization failures. `GET /health` checks process liveness only.

## Player protocol

All `/v1` routes require a Unity player access token in the Bearer header. The server checks the signature, issuer, expiry, project and environment. Use `project/environment/player` with canonical UUIDs as the scope for each hash. Send the corresponding [standard Play Integrity token](https://developer.android.com/google/play/integrity/standard) as `proof`. Numeric enums and camelCase JSON follow the shared C# contracts. Request bodies cannot set a player, grant, price or balance.

| Route | Request | Response |
| --- | --- | --- |
| GET `/v1/progress` | Returning player | `rulesVersion`, `snapshot` with latest receipt and stored integer values. HTTP 404 for an empty account. |
| POST `/v1/account` | `proof` for `ProofHash.Account(scope)` | Creates a new account once or returns its current snapshot. |
| GET `/v1/rules` | Fetch when the approved version changes | `economy` and `courses` from the same approved release. |
| POST `/v1/commands` | `request`, `proof` for `request.Hash(scope)` using `Golfie.Economy/v4` | `receipt` and absolute changed `values`. Read `receipt.status` even on HTTP 200. |
| GET `/v1/iap/{catalogListingId}?uSKU={uSKU}` | Check the selected listing and expected item before starting payment | Both identifiers, `available` and obfuscated `accountId` to pass to Google Play. |
| POST `/v1/iap/redeem` | `catalogListingId`, `uSKU`, original Google Play receipt `Payload` as `evidence`, and `proof` for `ProofHash.Purchase(scope, catalogListingId, uSKU, evidence)` | Both identifiers and either `granted` with receipt and changed values, or `already_granted`. |

Every offer requires a unique snake_case `catalogListingId`. Its item has one permanent reverse-domain `uSKU` such as `com.theclub.golfie.ball.01`. The Economy version covers all catalogs in a Remote Config release. Each catalog groups its `offers` under a shared sale `window`. An offer's `__type` distinguishes `WalletOffer` and `IapOffer`. Wallet offers require both `coins` and `diamonds`. Zero means that currency is unused. IAP offers have no price fields. Wallet commands and receipts carry both identifiers. Several listings can share one item's grant. An approved IAP listing cannot be reassigned to another item. Keep paid orders out of gameplay [command batches](https://docs.unity.com/en-us/services/solutions/command-batching).

In `economy.json`, `shop.items` contains one definition per `uSKU`, including skins available only in bundles. Each item declares its `__type`. A bundle’s `skins` array contains uSKU strings. Each entry in `shop.catalogs[].offers` carries its `catalogListingId` and the `uSKU` of its grant.

Use the authenticated account's current revision and active attempt ID. Example of a daily gift for a new account under version 2.

```json
{
  "request": {
    "requestId": "97d8a029-0680-431c-9453-5c0389a714cb",
    "expectedRevision": 0,
    "rulesVersion": 2,
    "action": 7
  },
  "proof": "<fresh Play Integrity token>"
}
```

An exact retry of the latest command returns its receipt with null values. Refresh progress after a lost response, a revision gap or `already_granted`. Use defaults from `SaveKeys` for absent keys. Never retry a spend at a different revision.

On HTTP 401 refresh the login. On 429 or 503 back off with jitter and retry the original request with fresh proof. On 409 inspect the error. `retry_order` means contention, `open_account` requires initialization and `fulfillment_blocked` requires investigation. Never confirm an order on rejection or an uncertain outcome.

## Unity IAP 5.6.2 on Google Play

The serving adapter supports single-unit Google Play consumables and non-consumables. [Unity's remote validation flow](https://docs.unity.com/en-us/iap/receipt-validation) sends the store payload to Golfie. The [Unity Orders API](https://docs.unity.com/en-us/iap/payment-providers/implement-backend) is a separate integration for third-party payment providers. [Google Play Console sets the native price](https://docs.unity.com/en-us/iap/payment-providers/configure-remote-catalog). Golfie requires the Google Play product ID to match the approved item's uSKU. Unity IAP owns the [catalog listing ID](https://docs.unity.com/en-us/iap/catalog-schema) for native checkout.

[Google Play supports discounts](https://developer.android.com/google/play/billing/one-time-product-multi-purchase-options-offers) for one-time products through eligible offers selected with an `offerToken` at checkout. Unity IAP 5.6.2 reads the single backward-compatible one-time offer in `ProductDetailsConverter`. Its `BillingClient` only selects offer tokens for subscriptions. A second Remote Catalog listing cannot select a Play discount. Keep exactly one Play listing per uSKU. Display the current localized store price for that listing and stop checkout if it changes.

1. Require an available preflight response for the selected listing and expected uSKU. Pass the account ID to `SetObfuscatedAccountId` on the Google store extension. Refresh the binding when the player changes.
2. Handle `OnPurchasePending` and the pending orders in `OnPurchasesFetched` through the same delivery function. Unity IAP can suppress repeat pending callbacks in one session. Allow one in-flight delivery per transaction and keep unfinished orders retryable. Never log the Google transaction ID or receipt.
3. Extract the original `Payload` string from `order.Info.Receipt`. Redeem using both identifiers and the signed-in account. [Google verifies payment, product ID and account](https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.productsv2). The approved rules establish which Unity listings belong to the verified uSKU. Google does not attest the Unity listing ID. The order ledger binds the token fingerprint to the account and both identifiers. The server records the grant before acknowledging it.
4. For consumables, only after `granted` or `already_granted`, call [`ConfirmPurchase(pendingOrder)`](https://docs.unity.com/en-us/iap/purchases). This consumes the product on Google Play and allows repurchase. Check the result of `OnPurchaseConfirmed` for failure. Retry confirmation without granting locally. For non-consumables, Google has already acknowledged the grant. Refresh Unity with `FetchPurchases` to retrieve the confirmed order and avoid a second acknowledgement. Never run preflight again to decide whether an existing paid order deserves delivery.

The online shop requires both IDs in the player's Remote Catalog when loading prices and again before checkout. A local `.ucat`, an Economy release or a cached Play price alone cannot enable a listing. Unity IAP 5.6.2 can reuse cached Google Play prices when a store query omits a product. Its public API does not report how old the price is. Verify pricing and failure behavior on a device before enabling sales.

Keep the original listing and uSKU in Unity Remote Catalog during recovery. Close sales through Economy rules. Load the catalog before fetching purchases. The SDK reconstructs Google orders by store product ID and can classify an acknowledged order as confirmed if the product type is unknown. Missing or ambiguous listings can prevent recovery.

## Online attempts

Send Begin with the course ID. The server checks approval and unlock status and issues an attempt ID tied to the rules version. Keep both for Win, Continue, Undo and Hole Magnet. Wait for confirmation of paid actions. Win reports the course ID, remaining moves, coin pickups and new sticker bits.

The server checks Play Integrity, the active attempt, move and pickup limits, and the stored Continue count. It computes the payout and commits progress with the receipt.

The course's `verified` field enables online attempts. It does not certify individual wins. The server trusts the client about reaching the hole, collecting pickups and when an Undo or Continue is needed. A fabricated result within the limits can pass. Leave courses unapproved until the team accepts that risk or adds gameplay checks.

## Offline wins

If the connection drops during an online attempt, queue its Win with the original attempt ID and rules version. For new attempts without a connection, `PrepareOffline` issues six ordered tickets while online. Only approved courses already unlocked in confirmed progress qualify. Each `OfflineWin` uses one ticket. Reconnect to replenish an exhausted batch. Spending, boosters, Continues and daily gifts require a connection.

The client saves the queue alongside confirmed progress in a per-account JSON file. Pending wins pay nothing and unlock nothing. On reconnect, refresh the account, check receipts for an already accepted win and submit outstanding claims in order with fresh proof. Only a win with a matching active attempt or unused ticket can move to a newer revision. If the account no longer matches, pause for review. The player can retry or explicitly discard the conflicting result. Tickets limit outstanding claims and prevent reuse. They cannot prove a win.

## Recovery and launch gates

- An unlocked initial Cloud Save write can overwrite progress. A durable claim allows one attempt. If the response is lost, refresh progress. If the receipt remains absent, isolate the account and investigate before any repair. Never automatically remove claims, clear receipts or restore one store independently.
- Reserve each verified order under its provider/token fingerprint. Commit the grant, next receipt and recovery marker in one protected batch, then complete the ledger entry. Before replacing a marker, reconcile its order. Competing writers must hold the same receipt lock.
- [Consumption also acknowledges a Google purchase](https://developer.android.com/google/play/billing/lifecycle/one-time). Golfie's separate acknowledgement costs an extra API call and protects a delivered order from the acknowledgement deadline if the client disconnects. An acknowledged or consumed order must match a completed ledger row. The server stores no raw token for background retries.
- Run `dotnet Golfie.Server.dll voided-orders` regularly with read-only database access. It matches [Google Play voids](https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.voidedpurchases/list) seen within 30 days against the ledger. Review the hash, listing ID, uSKU, status and UTC time. Reports over 30 pages fail. This command never deducts currency.
- Keep checkout disabled until staged purchase, refund and account-link tests pass. Monitor and reconcile interrupted grants and acknowledgements. Back up both stores and rehearse coordinated recovery.
- Unity's production bootstrap still needs Unity Authentication, an open backend account and a Play Integrity token provider. Enable the checkout adapter only after those are available. The production verifier rejects Google test purchases. The six provisional courses cannot earn live rewards while they remain unapproved. LevelPlay callbacks, leaderboard writes and automatic refund policy are separate work. Never enable `GOLFIE_DEMO` for live accounts.
