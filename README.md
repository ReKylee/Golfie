# Golfie

Kylee Benisty and Peleg Ben Dor, Mobile Game Development, Shenkar

Golfie is a portrait mini-golf puzzle game for Android. Drag back from the ball and release to shoot. Use portals, buttons and wind fields to reach the hole before running out of moves.

The current project includes the level map, daily reward presentation, shop and skin previews. The six playable courses and the Club aim guide remain in development. Course approval is configured in Remote Config. Development builds include a manual scorecard; it uses the same Cloud Code checks as the rest of the game.

[Game design document](Golfie_GDD/Golfie_GDD.pdf), [Typst source](Golfie_GDD/Golfie_GDD.typ), [Economy sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970)

## Run the project

Open `Unity/Golfie` in Unity 6000.6.8f1 and start with the Bootstrap scene. The project imports `Unity/Shared/Contracts` as the local `com.theclub.golfie.contracts` package. Install the .NET 10 SDK to build or deploy the Cloud Code module.

With Android Build Support installed, **Android Development** builds an Instrumented APK with script debugging off and **Android Production** builds a Release AAB; native Player Settings overrides preserve these choices when switching profiles.

Set these public values in the build environment before starting Unity:

| Variable | Value |
| --- | --- |
| `GOLFIE_ENVIRONMENT_NAME` | `development` for development builds; `production` for release |
| `GOLFIE_PLAY_PROJECT_NUMBER` | Google Cloud project number linked to Play Integrity |
| `GOLFIE_PRIVACY_EMAIL` | Optional public privacy contact address |

The Editor keeps the environment values on Bootstrap. The linked `development` and `production` environments run the same Cloud Code module; each environment selects its assigned configuration. Production requires Play Integrity; development uses its configured service-testing policy. [Cloud Code setup](Unity/Cloud/README.md) documents the deployed policies and remaining Google Play configuration. Server credentials belong in UGS Secrets.

Unity Authentication starts anonymously. Link a Unity Player Account in Settings for recovery after reinstalling or on another device. Critical data is scoped to the project, environment and authenticated player. Pending offline commands remain on their original device until synchronized.

## Data flow

```mermaid
flowchart TD
    P[Unity Player Accounts] -->|link or recover| A[Unity Authentication]
    A -->|player identity| S[UnitySaveService]
    U[Map, shop and gameplay] -->|explicit actions| E[IEconomyService]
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

`ISaveService` owns critical progress, its local cache and the command outbox. `UnitySaveService` reads protected values directly through the Unity SDK. Cloud Code validates spending, rewards and purchases before writing them. The player cannot replace the cloud wallet with a local balance. Device settings stay in PlayerPrefs through `ISettingsService`.

Offline rounds use a server-issued permit and a retained rules version. The client stores original commands and batches them after reconnecting. Rewards remain pending until accepted; pending value cannot buy an item or unlock a course. A first launch needs an online session before it can obtain an offline permit.

Unity Remote Config owns the modular resources under `Assets/_Project/Cloud/Economy`. A versioned `EconomyManifest` pins the exact progression, rewards, Club, abilities, course areas and shop catalogs. The server composes them into the shared `EconomyDefinition`; `EconomyIndex` validates that graph and builds its lookups. Each catalog owns its item definitions, sale window and ordered offers. `CoreCatalog.rc` contains the default products; event catalogs can add products or offer a core item by uSKU without copying its grants. Undo and Hole Magnet use the same `UseAbility` command with an assigned ability ID.

`EconomyConfig` is the client's ScriptableObject cache. It ships a bundled definition resolved from the local resources, then takes the latest assigned definition from the account's durable session cache. Each player has a runtime instance. Native item assets provide names and visuals and use their uSKU as the Addressables address; the definition owns the item list and rank titles, colors and thresholds. Each area resource, such as `CoreCourses.rc`, owns its ordered course definitions. The native `CourseCatalog` is a per-player view of that area in the same cached graph, with an ID-to-position lookup and no second rule list. Course IDs are stable strings such as `forest_01`; map labels and positions are separate. The app uses the assigned `OfferDefinition` directly.

## Author economy configuration

Open **Services > Golfie Economy** and select **Author**. Search the catalog's item cards, then select an item to edit its canonical grants and associated offers. Shared items link to their owning catalog. **Catalog settings** contains availability and native Addressables controls. At narrow widths, **Browse** and **Details** share the same space; wider windows show both panels. The resource navigation can be resized.

Progression shows its XP curve, rank colors and a total-XP probe. Reward and Club previews use the shared payout rules; scenario inputs are temporary. Odin draws the typed fields directly. The checked-in JSON schema supplies field names, types and bounds, while `EconomyIndex` checks references and economic invariants. Publication also requires usable native assets for offered products and inventory grants. Currency products need no cosmetic prefab; a Skin requires its Addressable visual. Resource files include their schema location, and the repository's VS Code settings associate them with JSON.

1. Select a resource and edit its fields. **Save** writes that file. The resource actions menu contains **Fork new version**, which preserves the previous resource and creates a new immutable key.
2. Fork a manifest and replace only the references whose values changed. In **Publish**, select that manifest. **Validate** checks the complete graph; **Update bundled defaults** updates the existing `EconomyConfig` asset from it.
3. Select the intended environment in Unity's Deployment window. **Compare publication** shows the new resources and refuses to overwrite a published key. **Publish resources** creates and verifies the required domains before the manifest. **Activate manifest** changes the active pointer only after all referenced resources are present and match.
4. **Preview pull** reads remote settings through Unity's public Remote Config Editor API. Inspect the proposed replacements and remote values, then choose **Apply pull**. Unsaved work blocks pull; a file changed after the preview must be compared again. Unrelated local versions are retained.

Sign in through Unity Hub before remote operations. The editor uses Unity's existing sign-in session. The window captures the project and environment and aborts if either changes. Credentials stay outside the project. Game Overrides select complete manifests for A/B tests; unchanged domain versions can be shared by multiple manifests. Retain versions referenced by attempts, offline permits and unresolved purchases.

`Security.rc` contains `golfie_require_integrity`. Cloud Code honors `false` only in the trusted `development` environment for Editor and service testing. Other environments require proof regardless of that value. This setting is published separately from an economy version.

## Content delivery

Core assets currently load from local Addressables using their uSKU. Cloud Content Delivery is disabled pending billing and bucket setup. The catalog Editor opens Unity's native **Addressables Groups** and **Profiles** windows; CCD Management is installed for the later build workflow.

When enabling delivery, configure a CCD profile for the target environment, bucket and badge. Keep core content local and place event assets in remote AssetBundle groups. Enable the remote catalog and include that setting in a new player build; an already shipped player without remote-catalog support will need an update. Use native **Build & Release** to publish content and verify its addresses before activating the matching Remote Config manifest. The existing uSKU loads resolve the new locations without another client content layer. Addressables produces one project catalog; economy catalogs such as Core and Winter remain independently authored resources. See Unity's [CCD configuration](https://docs.unity3d.com/Packages/com.unity.addressables@5.0/manual/ccd-configure.html) and [catalog workflow](https://docs.unity3d.com/Packages/com.unity.addressables@5.0/manual/build-content-catalogs.html).

Close an expired catalog's sale window while retaining its item definitions and assets for owners. Sale availability does not remove ownership or content.

## Assemblies and ownership

| Assembly or project | Responsibility |
| --- | --- |
| `Golfie.Contracts` | Engine-free definitions, shared progression rules, Cloud Code messages, fingerprints and typed save keys in `Unity/Shared/Contracts` |
| `Golfie.Courses` | Native view and position lookup for an assigned course area |
| `Golfie.Economy` | ScriptableObject definition cache and native item assets |
| `Golfie.Save` | Direct Cloud Save reads, confirmed cache, durable commands and reconciliation |
| `Golfie.Purchasing` | Unity IAP, native catalog and Android integrity requests |
| `Golfie.Services` | Authentication, settings, economy command creation, Analytics and startup wiring |
| `Golfie.UI` | Presentation and interaction with the service interfaces |
| `Golfie.Editor` | Build checks, structured Remote Config editing and native deployment workflow; Editor only |
| `GolfieEconomy` | Separate Cloud Code module under `Unity/Cloud/Economy`; trusted rules and provider verification |

The Unity client depends on the contract package. It does not import the Cloud Code implementation. Native Unity assets are not compiled into the server. `Item` holds generic product presentation; `Skin` adds its cosmetic prefab and rarity. Each `CourseCatalog` ScriptableObject references its assigned area's existing definitions and owns only its position lookup. Mutable balances and attempts have one durable owner in Cloud Save; the module keeps no persistent wallet copy.

## Purchasing and Analytics

Unity IAP displays the store's localized price. Cloud Code authorizes each checkout for its assigned listing and rules version. That authorization lasts at most 15 minutes and ends when the sale closes. Google Play binds the payment to the authenticated account and original flow ID. Redemption verifies when the order was created, or uses an exact pending token recorded during the authorization window, then consumes the authorization and saves the grant before the client confirms the order. Repeated delivery uses the saved receipt; paid orders that need review remain unconfirmed and show a support reference.

Keep Remote Config versions referenced by unresolved purchases, even after offline permits expire. Store setup and live Android purchase verification are required before enabling checkout for players.

Analytics starts with consent denied. Players can opt in or withdraw consent in Settings. The privacy action requests Analytics data deletion through the SDK. Confirmed economy events include the rules version and assignment identifiers for A/B analysis; Unity IAP records its own confirmed transaction events. Both environments have the custom schemas enabled; [Cloud Code setup](Unity/Cloud/README.md#analytics-and-experiment-attribution) lists their fields.

## Service testing

Open **Services > Golfie Testing**. In Play mode, **Account** shows the active identity and uses the existing account service for linking, recovery and naming. **Cloud Save** shows confirmed balances, revision, pending command count and the current rules assignment; its controls refresh data or flush the existing queue. **Purchases** shows assigned native listings, available localized prices and the service's pending or review status. Google Play checkout requires an Android test installation.

**Local tests** runs the existing purchase lifecycle and checkout fixtures through Unity Test Runner. These fixtures exercise native order callbacks without opening a store or granting cloud value. The window does not enable Analytics automatically or confirm a payment. **Native tools** opens Authentication, Player Accounts, the `.ucat` asset folder and Test Runner. The window and its SDK test entry points are compiled only into `Golfie.Editor`.

## Verification

Run affected Edit Mode and Play Mode suites in Unity Test Runner. The UI suites use explicit confirmed snapshots and do not simulate a second economy authority. `UnitySaveProofTests` is an explicit Play Mode integration fixture: run it in an empty test scene without Bootstrap. It requires the development environment, creates a disposable Authentication profile and restores the prior profile afterward. Run server tests from the repository root:

```sh
dotnet test Unity/Cloud/Economy.Tests/GolfieEconomy.Tests.csproj -c Release
```

The grouped-course module passed 200/200 tests from source and 200/200 against the exact published Linux artifact. Native authoring passed 28/28 and the corrected Shop fixture passed 3/3. These were focused reruns following the broader suites; [Milestone 4](Milestones/4/README.md) records their scope and results without combining separate runs into a single suite result.

On a Pixel 6 Pro, the restored Unity Player Account completed a three-star Win, a 100-Coin Club upgrade and a loss under assigned rules version 13. The confirmed state changed from 230 Coins, 120 XP and tier 0 to 310 Coins, 240 XP and tier 1, then survived restart. Independent protected reads matched the client and durable receipts. The manual development Scorecard supplied the result; playable golf physics was not part of this check.

The first-Shop Android Profiler capture measured a 118.163 ms opening frame: native IAP controller creation accounted for 74.048 ms and the Addressables open path for 20.426 ms. Visible row creation took 9.999 ms. A later SDK catalog response caused a separate 94.825 ms frame. These are the current baseline, not an optimization result. Earlier shader and texture measurements remain in [PERFORMANCE](PERFORMANCE.md) with their original scope.

Earlier production smoke tests verified session reads and access denials: economy mutations without integrity proof, direct client writes and client calls to internal functions left protected state unchanged. The pre-cutover Release AAB passed `bundletool`, signature and packaged-code checks. That older artifact does not establish a release build of the current grouped-course source. The current module is deployed to both environments; provider setup and release verification are documented in the [deployment guide](Unity/Cloud/README.md#live-release-verification).

Both Analytics environments now map `golfie_economy_action.course` as a string. The client emits stable course IDs through that field. Earlier SDK ingestion was verified before this schema change; a new consented event under the revised schema has not yet been observed. Verification never enables Analytics consent on the player's behalf.

The AAB uses the existing Android debug certificate. Release signing, successful Play Integrity verification on a Play-distributed Android build and real store delivery remain unverified. CCD hosting is deferred. Course bounds and app integrity do not prove that a ball reached the hole; trusted gameplay completion remains release work. The [deployment guide](Unity/Cloud/README.md#live-release-verification) describes the remaining release checks.

## Project links

- [Art credits](CREDITS.md)
- [Phone measurements](PERFORMANCE.md)
- [Team decisions](DECISIONS.md)
- [Native scripts and tests](Unity/Golfie/Assets/_Project/Scripts)
- [Remote Config resources](Unity/Golfie/Assets/_Project/Cloud/Economy), [authoring schema](Unity/Golfie/Assets/_Project/Cloud/Schemas/economy-resource.schema.json), [bundled config](Unity/Golfie/Assets/_Project/Data/Config) and [shop assets](Unity/Golfie/Assets/_Project/Data/Shop)
- [Cloud Code source](Unity/Cloud/Economy) and [deployment guide](Unity/Cloud/README.md)
- [Milestone 4 verification](Milestones/4/README.md)
- [Milestone 6 recordings](Milestones/6/README.md), retained as historical coursework evidence until their current-architecture replacement
