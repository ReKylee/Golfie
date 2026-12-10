# Working on Golfie

Golfie is a portrait Android puzzle mini-golf game. The submission calls for six hand-built levels. The map, shop and reward presentation are implemented. Playable courses and the Club aim guide remain in development; the GDD describes their intended behavior.

## Before editing

- Check `git status` and the relevant diff. Read the code, callers, assets and tests. Check `Unity/Golfie/ProjectSettings/ProjectVersion.txt` and `Unity/Golfie/Packages/manifest.json`; verify APIs against the installed versions using official documentation.
- Use [README.md](README.md) for setup, [pitch.md](pitch.md) for the concept and [Golfie_GDD.typ](Golfie_GDD/Golfie_GDD.typ) for gameplay and terminology. Remote Config owns runtime tuning; update the economy sheet and [common.typ](Golfie_GDD/common.typ) when documenting changed values. Check the code before saying a feature works.
- Follow the latest applicable entry in [DECISIONS.md](DECISIONS.md). Older Snake Post entries record coursework history; their game rules do not apply to Golfie.
- Use Ponytail for implementation and review. Fix the root cause with the smallest complete change. Remove obsolete files and callers within scope. Preserve unrelated work.

## Code and asset ownership

| Location | Responsibility |
| --- | --- |
| `Unity/Golfie/Assets/_Project/Scripts/Courses`, `Unity/Golfie/Assets/_Project/Scripts/Economy` | Native Unity authoring, content relationships and presentation |
| `Unity/Golfie/Assets/_Project/Scripts/Contracts` | Engine-free definitions, shared progression rules, Cloud Code request/result types and typed save keys |
| `Unity/Golfie/Assets/_Project/Scripts/Services` | Unity Authentication, Cloud Save, economy command creation, settings, IAP and Analytics |
| `Unity/Golfie/Assets/_Project/Scripts/Editor` | Build configuration, structured Remote Config authoring and native deployment |
| `Unity/Golfie/Assets/_Project/Data` | Presentation, item assets and native IAP listings |
| `Unity/Golfie/Assets/_Project/Cloud/Economy/Cloud` | Cloud Code C# module: trusted economy rules, protected writes and store verification |
| `Unity/Golfie/Assets/_Project/Cloud/Economy/Tests/Editor` | Server rule, replay, concurrency and purchase verification tests |

Unity compiles the engine-free `Golfie.Contracts` assembly from `Assets/_Project/Scripts/Contracts`. Both the native Cloud Code module and its generated client reference it. The `GolfieEconomy.ccmu` asset links the Editor-only `GolfieEconomy` server assembly and runtime `Golfie.Cloud.Client` assembly. Keep server and provider dependencies out of player builds. Use C# 9 and .NET Standard 2.1 APIs. Definition DTOs use serializable public fields; keep Unity and Odin dependencies out of `Golfie.Contracts`. `EconomyConfig` is a native ScriptableObject containing one `EconomyDefinition` plus nonserialized shared indexes. Its bundled defaults are a snapshot resolved from local Remote Config resources. Instantiate it per player and apply the latest assigned definition from the durable session cache; never mutate the authored asset during play or maintain another item/rank list.

Use `Item` directly for generic products; subclasses must add content fields or behavior. Resolve native item assets through their existing Addressables uSKU address. `CourseCatalog` is a per-player ScriptableObject view of an assigned `CourseCatalogDefinition`. It stores only the area ID for binding and a nonserialized definition reference with its position lookup; the bundled graph is stored once in `EconomyConfig`. Remote Config's modular `.rc` files own economic values, XP curves, ranks, Club tiers and course rules. Each course area owns its ordered `Courses` in a resource such as `CoreCourses.rc`; course IDs are stable strings, separate from map positions, and prerequisites may cross areas. Each Core or event shop catalog owns its Items and Offers; there is no per-item resource or second aggregate item array. Offers and inventory grants may reference an item from another catalog in the same manifest; every target must exist in that graph. Closing a catalog's sale window must retain its owned content. An `EconomyManifest` pins their immutable resource keys. Its `Resources` and `Compose` methods assemble the canonical graph, and `EconomyIndex` supplies the shared validation and indexes. Do not add another tuning model or field-copy exporter.

## Data ownership and execution

- `Bootstrap` wires services through `ServiceProvider` and opens the map from cached data. Keep startup independent of service availability. Do not add another service locator.
- `ISaveService` owns confirmed critical progress, the account cache and durable pending commands. `UnitySaveService` reads protected player data directly through Unity Cloud Save. Only Cloud Code writes balances, ownership, progress and transaction records.
- `ISettingsService` reads and writes local settings directly through PlayerPrefs. Settings never enter the critical save or the server command queue.
- `IEconomyService` defines gameplay actions and eligibility. `EconomyService` creates commands from the captured current assignment or active attempt; `EconomyConfig` owns rule lookups. UI prices, rewards and eligibility use that assignment. Native assets supply visuals, names and content addresses. Use an ability ID with `UseAbility`; do not add a separate command kind per ability.
- Cloud Code executes account mutations in the official player scope. Generated `PlayerEconomyClient` bindings call `Access.Player` functions directly. Inject execution context with `[CloudCodeService]`, require the authenticated player to own the scope and read the player token from that context. Keep administrative functions service-only. Preserve revision checks, deduplication records and the protected batch.
- Preserve the original batch ID and command payload across uncertain retries. Offline permits and retained definitions bound offline claims. Pending rewards cannot fund purchases or unlock courses. Never upload a local balance or silently discard an uncertain operation.
- Published manifests and domain resources are immutable. Fork only changed resources and pin them from a new manifest. The integer `golfie_economy` selects its version; Game Overrides may change that selection. Retain the manifest and all its parts while active attempts, offline permits or unresolved purchase authorizations need them. A pending payment can outlive the offline permit lifetime.
- The authorized Editor window edits canonical `.rc` resources, checks the JSON schema and shared `EconomyIndex`, and rebuilds bundled defaults. Use the public Remote Config Editor API for remote reads and public Unity Deployment APIs for publishing. Preview pull conflicts, preserve unsaved work, verify immutable keys and publish domains before their manifest and active pointer. Capture the project/environment throughout the operation. Keep these tools in the Editor assembly. Publication must also check native Addressables identities and usable Skin visuals for offered products and inventory grants; virtual currency products do not need a prefab. Service-testing windows call the real interfaces or existing isolated fixtures and must never grant cloud value, auto-enable consent or confirm an unverified order.
- Development and production use the same service code. Environment values select the deployment. Compile manual result tools only for the Editor or development builds. The trusted `development` Cloud Code context may honor `golfie_require_integrity=false` for Editor/service tests; all other environments require integrity. A client value cannot relax that policy. Keep course approval and real provider verification intact.
- Each item owns its uSKU. `OfferDefinition` from Remote Config is the sole listing model; the client uses its purchase kind and resolves presentation by uSKU. Test authored asset identities and references; do not add a duplicate editor economy validator. Remote Catalog IDs and the store's localized price must match before checkout. Each checkout authorization is single-use, bound to its account, flow ID, listing and immutable rules version, and limited by the sale window. Preserve unresolved provider evidence and receipt deduplication. Confirm a Unity IAP order only after its verified grant is durably recorded; expose paid rejections for operator review.

CCD activation is deferred until billing and bucket setup are complete. Keep the current core assets local. Future event content uses native remote AssetBundle groups and the project's remote Addressables catalog, with the same uSKU addresses. Publish and verify content through the native CCD workflow before activating its economy manifest; do not add a catalog URL or another content model to each economy catalog.

## Gameplay rules

- Author each level as a prefab with Inspector-linked puzzle components and one course definition. Tune move limits, star thresholds, prices and payouts in Unity Remote Config. A new level should need no new code.
- One shot costs one move. Going out of bounds returns the ball to the shot's origin and still costs the move. The Club's aim guide must match the real shot. Skins never affect physics.
- Portals work both ways and preserve speed and direction. Buttons stay pressed. Doors never close on the ball. Use *puzzle component* for a Portal, Button, Door or Wind Field.
- Buy and use boosters during the attempt. Never stock them or sell them in the shop. Undo restores the ball, puzzle state, pickups and move. Hole Magnet lasts until completion or retry. A Continue adds moves and caps the win at one star. Reset attempt state and effects on retry without relying on a scene reload.
- Bank pickups only on a win. Replays earn Coins and XP. Owned stickers stay in the album and disappear from the course. Coins never convert to Diamonds.
- Pause for blocking UI. Keep the shop and ads out of active play except for a requested rewarded Undo.

## Implementation and verification

- Give every mutable value one owner. Prefer native Unity physics, prefabs, uGUI, LitMotion and Odin authoring. Avoid duplicate state, parallel simulations, forwarding wrappers and speculative abstractions.
- Small leaf definitions are values: RewardDefinition, ClubTierDefinition, RankDefinition, RgbaColor and GrantDefinition are structs. Collection-owning definitions and mutable account state remain classes. Snapshot copies must still clone their arrays. Preserve authored color components exactly.
- Let Unity SDKs handle their transport formats. Required JSON serialization belongs beside its domain type in a `*.Serialization.cs` file. Avoid custom object reconstruction or general serialization pipelines.
- Keep Unity APIs, SDK calls, state adoption and UI events on Unity's main thread. Await network APIs without blocking. Run pure cache parsing, detached copies and durable file writes on workers; hold the save's async gate until adoption and persist commands before sending them. An `await` alone does not move work to another thread.
- Wire dependencies explicitly, cache references and pair subscriptions with cleanup. Build ID, SKU and listing dictionaries once when definitions load, with explicit invalidation when their source changes. Avoid repeated catalog searches, scene scans and allocations in hot loops. Profile on representative devices before adding complexity.
- Use `Golfie.<Domain>` namespaces and explicit assembly references. Match local formatting and Allman braces. Use PascalCase for types and members, `_camelCase` for private state and `camelCase` for serialized fields and parameters. Keep XML summary tags on separate lines; explain non-obvious invariants in comments.
- Preserve asset GUIDs, serialized references and `.meta` files. Match MonoBehaviour and ScriptableObject filenames to their types. Use `FormerlySerializedAs` only when a rename must preserve authored values.
- Test consequential rules at the narrowest useful scope. Mark NUnit fixtures `Unit`, `Integration` or `System`. Keep server authority tests in `Unity/Golfie/Assets/_Project/Cloud/Economy/Tests/Editor`; UI tests consume explicit confirmed snapshots and must not invent another economy implementation.
- Run affected Unity Edit or Play Mode tests and inspect affected UI in the actual Game view. Run the `GolfieEconomy.Tests` Edit Mode assembly for server changes. Deploy `GolfieEconomy.ccmu` through Unity's Deployment window; do not add an external SDK project or hand-maintained client transport. Real-service tests use disposable accounts in the development environment. Report what ran and what remains unverified.

## Documentation and Git

Use Writing Whip. Keep the README focused on setup, current features and project links. Edit `DECISIONS.md` only when asked; record the team's choices without inventing agreement. Keep GDD changes in scope and rebuild with `typst compile Golfie_GDD/Golfie_GDD.typ`.

Never stage, commit, discard unrelated work or rewrite shared history or open PR branches without permission. Flag destructive actions first. Group commits by purpose and use conventional commit messages. Never commit secrets or generated caches. Never mention AI or LLMs in commit messages or pull requests.
