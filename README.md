# Golfie

Kylee Benisty and Peleg Ben Dor, Mobile Game Development, Shenkar

Golfie is a portrait mini-golf puzzle game for Android. The map, shop, account recovery and cloud economy are implemented. Playable courses and the Club aim guide remain in development. Development builds include a manual Scorecard that uses the normal Cloud Code checks.

[Game design document](Golfie_GDD/Golfie_GDD.pdf) | [Typst source](Golfie_GDD/Golfie_GDD.typ) | [Economy sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit)

## Run the project

Open `Unity/Golfie` in **Unity 6.7 LTS (6000.7.0f1)** and start the Bootstrap scene. Cloud Code 3.1.1 compiles the native module and generates its client bindings in the Editor. Shared definitions are in `Assets/_Project/Scripts/Contracts`.

With Android Build Support installed, select **Android Development** for an Instrumented APK or **Android Production** for a Release AAB. Script debugging is disabled. Production excludes the Editor assembly and manual result tools. For release packaging, choose **Clean Build** from the Build button's menu; see [Unity's clean-build workflow](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/build-clean-build).

Set these public environment values before starting Unity:

| Variable | Value |
| --- | --- |
| `GOLFIE_ENVIRONMENT_NAME` | `development` or `production` |
| `GOLFIE_PLAY_PROJECT_NUMBER` | Google Cloud project number linked to Play Integrity |
| `GOLFIE_PRIVACY_EMAIL` | Optional public privacy contact |

The Editor uses the values on Bootstrap. Both environments run the same Cloud Code module. Server credentials belong in UGS Secrets. See [Cloud Code setup](Unity/Golfie/Assets/_Project/Cloud/README.md).

Authentication starts anonymously. Link a Unity Player Account in Settings to recover progress after reinstalling or on another device. Unsynchronized offline commands remain on their original device.

## Data flow

```mermaid
flowchart TD
    P[Unity Player Accounts] -->|link or recover| A[Unity Authentication]
    A -->|player identity| S[UnitySaveService]
    U[Map, shop and gameplay] -->|actions| E[IEconomyService]
    E -->|typed commands| S
    F[Account cache and pending commands] <--> S
    S <-->|batched commands and results| C[Unity Cloud Code]
    R[Remote Config manifest and parts] --> C
    C -->|validated protected writes| D[Unity Cloud Save]
    D -->|direct protected reads| S
    S -->|confirmed progress| U
    S -->|assigned snapshot| K[EconomyConfig cache]
    K -->|rules and lookups| E
    K -->|prices and presentation| U
```

`ISaveService` owns confirmed progress, its durable account cache and the command queue. Cloud Code validates rewards, spending and purchases before writing protected data. The client reads that data directly through Unity Cloud Save and cannot upload a replacement wallet. Local settings stay in PlayerPrefs through `ISettingsService`.

Cache parsing and atomic disk writes run on a worker. Save state, Unity SDK calls and UI events stay on Unity's main thread; commands are durable before they are sent.

Offline rounds require a server-issued permit and its retained rules version. Original command IDs and payloads survive retries and synchronize in batches. Pending rewards cannot fund purchases or unlock courses. A first launch needs an online session to obtain a permit.

## Economy and content

Remote Config owns progression, rewards, Club tiers, abilities, course areas and shop catalogs. An immutable `EconomyManifest` pins their resource versions. Changing an event catalog requires a new version of that catalog and its manifest; unchanged domains are reused. Game Overrides select manifests for A/B tests.

The server composes these resources into one `EconomyDefinition`. `EconomyConfig` stores its bundled offline snapshot and shared lookup indexes, then applies the player's latest durable assignment to a runtime instance. Each `CourseCatalog` is a thin view of an area in that same graph. Course IDs such as `core_01` are separate from map order and labels.

Each shop catalog owns its items, grants and offers. Offers may reference another catalog's item by uSKU. Native `Item` assets provide presentation and use that uSKU as their Addressables address; `Skin` adds cosmetic content. The app uses the assigned `OfferDefinition` directly. Closing a sale window retains the item definitions and assets needed by owners.

Undo, Hole Magnet and future abilities use `UseAbility` with an assigned ability ID. Shared rules support client previews; Cloud Code decides the accepted result.

## Author configuration

Open **Services > Golfie Economy**. **Author** provides searchable item cards, typed Odin fields and progression, reward and Club previews. Narrow windows switch between **Browse** and **Details**. Canonical resources are in [Assets/_Project/Cloud/Economy](Unity/Golfie/Assets/_Project/Cloud/Economy).

1. Edit and **Save** a resource. For a published resource, use **Fork new version**.
2. Fork a manifest and replace the changed references. **Validate** checks the schema, shared rules and native content references. **Update bundled defaults** refreshes the existing `EconomyConfig` asset.
3. Select the environment in Unity's Deployment window. **Compare publication**, then **Publish resources**. **Activate manifest** becomes available after its resources are verified.
4. To retrieve remote changes, use **Preview pull**, inspect replacements, then **Apply pull**. Unsaved or subsequently changed files require another comparison.

The window uses Unity Hub authentication and public Remote Config and Deployment APIs. It captures the project and environment for each operation and refuses to overwrite published immutable keys. The [JSON schema](Unity/Golfie/Assets/_Project/Cloud/Schemas/economy-resource.schema.json) also supports file editing through the repository's VS Code association.

Retain versions referenced by active attempts, offline permits or unresolved purchases. Payment evidence can outlive an offline permit.

## Content delivery

Core assets currently use local Addressables. CCD awaits billing and bucket setup. The catalog Editor opens Unity's native Addressables tools.

For remote content, configure the target environment, bucket and badge; place event assets in remote AssetBundle groups and enable the remote catalog in a player build. Use native **Build & Release** and verify the uSKU addresses before activating the matching economy manifest. Addressables owns the project content catalog; Core and event economy catalogs remain separate Remote Config resources.

See Unity's [CCD configuration](https://docs.unity3d.com/Packages/com.unity.addressables@5.0/manual/ccd-configure.html) and [content catalog workflow](https://docs.unity3d.com/Packages/com.unity.addressables@5.0/manual/build-content-catalogs.html).

## Assemblies

| Assembly | Responsibility |
| --- | --- |
| `Golfie.Contracts` | Engine-free definitions, shared rules, messages and save keys in `Assets/_Project/Scripts/Contracts` |
| `Golfie.Courses` | Assigned course area view and position lookup |
| `Golfie.Economy` | ScriptableObject cache and native item assets |
| `Golfie.Save` | Cloud Save reads, durable commands and reconciliation |
| `Golfie.Purchasing` | Unity IAP, native catalog and Android integrity requests |
| `Golfie.Services` | Authentication, settings, economy actions, Analytics and startup |
| `Golfie.UI` | Presentation through service interfaces |
| `Golfie.Editor` | Authoring, deployment, build checks and service testing |
| `Golfie.Cloud.Client` | Generated, typed calls to the authenticated player scope |
| `GolfieEconomy` | Editor-only Cloud Code source in `Assets/_Project/Cloud/Economy/Cloud` |
| `GolfieEconomy.Tests` | Server rules, replay, concurrency and provider verification in Unity Edit Mode |

Both module assemblies reference `Golfie.Contracts`. Unity generates the runtime client from the Editor-only server assembly; server code and Google verification libraries are excluded from player builds. [Deploy the native module](Unity/Golfie/Assets/_Project/Cloud/README.md#build-tests-and-deployment) through Unity's Deployment window.

## Purchasing and Analytics

Unity IAP initializes when the authenticated player is bound. After save synchronization, it recovers pending orders without blocking the game. Shop metadata and localized prices load on demand. An unresolved paid order can share that metadata fetch; an unknown product type is never guessed or confirmed.

Cloud Code binds checkout to the account, listing, flow ID and rules version. Authorization lasts at most 15 minutes and ends when the sale closes. The server verifies provider evidence and durably records the grant before the client confirms the order. Receipts prevent duplicate delivery. Paid rejections remain unconfirmed and expose a support reference.

Analytics starts with consent denied. Settings supports opt-in, withdrawal and a data-deletion request. Confirmed economy events include the rules version and assignment identifiers; Unity IAP records its confirmed transaction events. See the [event schemas](Unity/Golfie/Assets/_Project/Cloud/README.md#analytics-and-experiment-attribution).

## Testing

**Services > Golfie Testing** uses the real account, save and purchasing interfaces. It shows identity, confirmed progress, pending commands, assigned rules and store availability. Its local purchase tests use existing fixtures without granting cloud value or confirming payments.

Run affected Edit Mode and Play Mode suites in Unity Test Runner. `UnitySaveProofTests` is an explicit integration fixture for an empty scene without Bootstrap; it requires development and restores the prior profile after using a disposable account.

Server tests are in the `GolfieEconomy.Tests` Edit Mode assembly. They exercise the same server source that the native module deploys. Keep API Compatibility Level at **.NET Standard 2.1**; the native module uses Unity's C# 9 compiler.

| Evidence | Scope |
| --- | --- |
| [Milestone 4](Milestones/4/README.md) | Phone Win, upgrade, loss, persistence and responsive Editor views |
| [PERFORMANCE](PERFORMANCE.md) | Phone measurements and texture configuration |
| [Unity test results](Milestones/5/test-results.json) | Native Edit Mode and Play Mode run |
| [Milestone 6](Milestones/6/README.md) | Service and offline synchronization checks; [account recovery video](Milestones/6/recovery.mp4) |

## Release setup

Production requires Play Integrity. Development permits Unity-authenticated service tests through its trusted environment policy. A client setting cannot relax production checks.

Release signing, Play-distributed integrity verification and real Google Play purchases still require provider setup. The current Android certificate is a debug certificate. CCD hosting is deferred. Course bounds and app integrity do not prove gameplay completion; trusted completion verification remains release work. See [live release verification](Unity/Golfie/Assets/_Project/Cloud/README.md#live-release-verification).

[Art credits](CREDITS.md) | [Team decisions](DECISIONS.md) | [Native source and tests](Unity/Golfie/Assets/_Project/Scripts)
