# Working on Golfie

Golfie is a portrait Android puzzle mini-golf game. The submission calls for six hand-built levels. The map, shop and reward presentation are implemented. Playable courses and the Club aim guide remain in development; the GDD describes their intended behavior.

## Before editing

- Check `git status` and the relevant diff. Read the code, callers, assets and tests. Check `Unity/Golfie/ProjectSettings/ProjectVersion.txt` and `Unity/Golfie/Packages/manifest.json`; verify APIs against the installed versions using official documentation.
- Use [README.md](README.md) for setup, [pitch.md](pitch.md) for the concept and [Golfie_GDD.typ](Golfie_GDD/Golfie_GDD.typ) for gameplay and terminology. Remote Config owns runtime tuning; update the economy sheet and [common.typ](Golfie_GDD/common.typ) when documenting changed values. Check the code before saying a feature works.
- Follow the latest applicable entry in [DECISIONS.md](DECISIONS.md).
- Use Ponytail for implementation and review. Fix the root cause with the smallest complete change. Remove obsolete files and callers within scope. Preserve unrelated work.
- Search existing components, their prefab references and callers before adding code. Update this guide in the same change when ownership, reusable components, authoring steps or constraints change. Replace obsolete guidance so the next contributor has one current set of instructions.

## Code and asset ownership

Paths below are relative to `Unity/Golfie/Assets/_Project`. Start in `Data` for designer-authored content and `Cloud` for service configuration and the backend. Keep the two sets separate. Use a folder when it groups related work or enforces an assembly or Unity import boundary. Avoid intermediate folders that only lead to another folder.

| Location | Responsibility |
| --- | --- |
| `Data/RemoteConfig` | All active `.rc` files in one folder. Name each file after its key. Edit in **Services > Golfie**. |
| `Data/Events` | Game Override drafts. Saving the first campaign creates this folder. |
| `Data/PhysicsMaterials`, `Art/Surfaces` | Each surface's physics material and look, paired by name: Grass, Wall, Block, Cup and Forest. |
| `Courses` | Level prefabs, each named after its course ID, and the `Hole` prefab. |
| `Data/Items`, `Data/IAP` | Native `Item` and `Skin` assets, and Unity IAP `.ucat` listings respectively. Preserve uSKU addresses and listing filenames. |
| `Cloud/Code` | `GolfieEconomy.ccmu` links `Server` and the generated `Client`. Keep the Editor-only `Tests` assembly beside them. |
| `Cloud/Triggers`, `Cloud/Leaderboards` | Use the UGS CLI for trigger files and Unity Deployment for board definitions. Saving progression generates `xp.lb`. |
| `Cloud/Schemas`, `Cloud/Indexes`, `Cloud/GolfieAccess.ac` | Remote Config value templates, Cloud Save indexes and player access policy. |
| `Scripts/Bootstrap`, `Scripts/Services` | Startup wiring and services by domain. Session owns Android network callbacks. Save and Purchasing share the Integrity assembly. |
| `Scripts/Contracts` | Engine-free definitions, shared progression rules, Cloud Code requests and results, typed save keys. |
| `Scripts/Courses`, `Scripts/Economy` | Player area navigation and native item types respectively. |
| `Scripts/Gameplay` | Playing a course: the level's `Course`, shot input, ball physics, the aim guide, the move count, out of bounds and the attempt's win, loss and Retry. |
| `Scripts/Editor` | `GolfieWindow` owns the workspace UI, `Economy` owns local authoring and validation, `Deployment` owns UGS integrations, `UI` owns previews and baking, and `HoleCutter` cuts holes into greens. |
| `Scripts/UI`, `UI` | Reusable controls and screen behavior live in scripts. Author map prefabs and trees in `UI/Map`, other prefabs in `UI/Prefabs` and visual resources under `UI`. |
| `Scripts/Tests` | Client Edit Mode and Play Mode fixtures. |

Both the native Cloud Code module and generated client reference `Golfie.Contracts`. Keep its serializable definitions free of Unity, Odin and provider dependencies. The `GolfieEconomy.ccmu` asset links the Editor-only `GolfieEconomy` server assembly and runtime `Golfie.Cloud.Client` assembly. Use C# 9 and .NET Standard 2.1 APIs. Keep server, Editor, simulated providers and tests out of release builds. The Editor consumes runtime types without adding runtime entry points for tools or tests.

## Data ownership and execution

- `Bootstrap` wires services through `ServiceProvider` and starts the game. Keep account, persistence and synchronization logic in their services. Inject dependencies explicitly and avoid additional locators. Put service interfaces and implementations under `Scripts/Services` by domain.
- Use **Services > Golfie > Overview > Reset age group** to repeat onboarding next Play Mode. Development shares the same `ServiceDiagnostics.DrawAgeGroup` control. Clear only `AgePolicy.PreferenceKey` in the Editor. The current session keeps its age policy.
- `PlayModeStartupScene` owns the toolbar's saved scene GUID. **Open Scene** clears the override. Play Mode fixtures inherit `GameSceneFixture` or `DevelopmentPlayerFixture`, or use `[PrebuildSetup(typeof(GameSceneStartup))]` directly. The test runner opens its own scene. Never persist that scene as a startup choice. Returning to Edit Mode reapplies the toolbar selection.
- `UnityAccount` routes native sign-in through the shared `PlayerSession` refresh. A cached ID selects a save. Use `IAccountService.IsSignedIn` and `IdentityChanged` for identity, `ISaveService.IsOnline` and `StatusChanged` for online actions, `SessionChanged` for assigned rules and `ProgressChanged` for confirmed values. Open panels must update on reconnect and ignore late replies after disconnect. Only a confirmed session enables spending.
- Generate the bundled `EconomyDefinition` on Bootstrap from the active Remote Config domains. `IEconomyService` exposes the installed definition for prices, rewards, gameplay and eligibility. Never mutate the bundled data during play. Use an ability ID with `UseAbility`. Add code only for new behavior.
- Keep course order in `CourseCatalogs` and each catalog's `Courses` array. Use `EconomyDefinition.AreaSlots` for an area's position and `EconomyDefinition.Courses` for a course's `CourseLocation`. Read its `Catalog`, `Slot` or `Course` directly. Both indexes belong to the definition and can be reused when the catalog array is unchanged. Never write an area or slot onto a shared course. Active and retained rules may place it differently.
- Use `IEconomyService.Courses` for the visible area, ordered course access and area-scoped `IndexOf`. Call `SwitchArea()` through the service. `CourseNavigation` skips closed events and keeps the bundled home available for practice when its override expires. `AreaChanged` refreshes the map. `NextAreaChanged` updates only the destination control. `SessionSchedule` owns the wake-up for deadlines.
- Each Remote Config domain has one stable JSON key with a positive `Version`, optional `EndsAt` and its own fields. Keep each version immutable. Game Overrides replace the whole value for the affected domain. Each area owns ordered courses with stable IDs and prerequisites. Each shop catalog owns items and offers. Reference items across catalogs by uSKU and use that same Addressables address for native presentation. Use `Item` directly unless a subclass adds behavior or content. Closing sales must preserve owned items.
- Maintain Draft 7 Remote Config Templates under `Cloud/Schemas`. Verify native template bindings and preview incoming changes in **Services > Golfie**. Check cross-resource references, course cycles and native content at publication. Keep project and environment fixed during each operation. Publish assets and preserve required historical versions before activating a new domain value or Game Override. Retain versions required by attempts, permits and payment evidence.
- Use **Services > Deployment** for base settings, Cloud Code, access policies, leaderboards and IAP. `RemoteConfigDeployment` keeps Unity's items and validation but sends reviewed settings through the same `EconomyPublication` used by **Services > Golfie**. The stock 4.3.1 write drops `schemaId` for every key. Never publish settings on Play or via raw imports. Use **Services > Golfie > Events** for Game Overrides. `Data/Golfie.ddef` keeps bare `.ugo` drafts out of the Deployment window.
- Core assets stay local. CCD activation requires billing and bucket setup. Use native remote Addressables groups, a verified release and the existing project content catalog for future remote assets.
- `ISaveService` owns confirmed progress, installed resources, player assignments and pending operations. Isolate players by project, environment and authenticated identity. Store each changed definition once per environment. Prepare required assets, then commit the account selection atomically. Keep the previous complete installation until commit. Open the map without waiting for sign-in. Offline first launch permits practice only.
- In `AccountSettings`, linking keeps the guest's identity. Restoring an existing Unity Player Account replaces it. Warn before leaving a guest, keep the cancel action under the original tap and use `IAccountService.RestoreAsync` only after confirmation. `PlayerSession.CanSwitch` checks for unfinished work before and after browser sign-in. Never transfer rewards between identities or delete a player as a side effect of restoration.
- Persist original batch IDs and payloads before sending. Apply confirmed results directly. Keep uncertain requests and provider evidence. Never upload a local balance. Reconcile offline claims against the permit and current relevant versions. Pending wins cannot fund purchases, unlock courses or contribute to rankings. Only online wins affect competitive scores.
- Resolve a permitted course against the active definition and use `EconomyResources.PermitRewardsActive` on both client and server for version and deadline checks. Cloud Code independently verifies permit ownership, eligibility, usage and scoring.
- Cloud Code owns protected mutations. Use generated player-scoped bindings, `Access.Player` and injected `IExecutionContext`. Verify the authenticated owner, use the context token and keep administrative and provider operations service-only. Preserve revision checks, deduplication and atomic protected batches. Use typed keys. Determine integrity policy on the server from the trusted environment ID. Never let Remote Config or client input override it.
- Match Unity IAP Remote Catalog identity and localized pricing before checkout. Bind each single-use authorization to its player, flow, listing and accepted terms. Keep verification mandatory for real payments. Confirm orders only after the verified grant and receipt commit. Preserve unresolved evidence and expose paid rejections for operator review.
- Use UGS events, completion callbacks and known deadlines. Avoid repeated polling or disposable synchronization keys. Require verified provider callbacks before awarding ad value. Keep consent separate from purchase and reward state. Store local preferences through `ISettingsService` in PlayerPrefs.

## Gameplay rules

- Build course geometry from ProBuilder shapes at scale 1, sized by Shape Size. Give each shape a surface: set the Mesh Renderer to the `Art/Surfaces` look and the Mesh Collider to the physics material of the same name. A green is a flat box. Place `Courses/Hole` on it, select the holes, Ctrl+click the green last and run **Tools > Golfie > Cut Hole**. Cut again after moving a hole. To resize a cut green, click **Reset Shape**, change Shape Size and cut again.
- Surround each course with Forest ground level with the green, behind the walls as well as along open sides, so a ball that jumps a wall lands on it. The ball goes out of bounds when it touches ground with the Forest physics material, which `OutOfBounds` on the ball names. Because the Forest is level with the green, the ball touches it only once its centre has crossed the edge. A ball that flies past the Forest is out of bounds once it falls `OutOfBounds`' Fall Depth below the shot's origin, so keep every course's lowest ground above that.
- Author each level as a prefab with Inspector-linked puzzle components and one course definition. Name the prefab after its course ID, such as `core_01`. Put a `Course` on its root and assign its Tee, an empty child placed on the ground where the ball starts. The ball and its `Attempt` stay in the scene, never in the prefab. `Attempt` sets `Course.Attempt` during `Awake`, so a level object reads it from `GetComponentInParent<Course>()` in `Start` to subscribe to `Restarted`, and unsubscribes in `OnDestroy`. Code that creates a level must pass it to the attempt in the same frame. Run `CourseRulesTests` after every change to a level.
- Tune move limits, star thresholds, prices and payouts in Unity Remote Config. A new level should need no new code.
- One shot costs one move. Going out of bounds returns the ball to the shot's origin and still costs the move. `Attempt` judges each move once the ball is asleep: resting on Cup ground wins, otherwise using the last move loses. It is the only script that switches `ShotController` on and off. The Club's aim guide must match the real shot. Skins never affect physics.
- Portals work both ways and preserve speed and direction. Buttons stay pressed. Doors never close on the ball. Use *puzzle component* for a Portal, Button, Door or Wind Field.
- Buy and use boosters during the attempt. Never stock them or sell them in the shop. Undo restores the ball, puzzle state, pickups and move. Hole Magnet lasts until completion or retry. A Continue adds moves and caps the win at one star. Reset attempt state and effects on retry without relying on a scene reload: each part subscribes to `Attempt.Restarted` and resets itself.
- Bank pickups only on a win. Replays earn Coins and XP. Owned stickers stay in the album and disappear from the course. Coins never convert to Diamonds.
- Pause for blocking UI. Keep the shop and ads out of active play except for a requested rewarded Undo.

## Composing the UI

Keep layout, sprites, references and tuning on the prefab. Use concrete components for local UI wiring. Use an interface for a real boundary such as Unity pointer events, a pool or a service. Keep animation in LitMotion, retain the `MotionHandle` and cancel it on disable or reuse.

| Need | Existing components and how to use them |
| --- | --- |
| Panels and feedback | Put a `Popup` on the panel's group. In the Game scene, assign each menu popup once on `PopupLayer`. The shop is `bannerPanel`. All others, including the shop's nested Contents popup, go in `blockingPanels`. Assign controls and labels in the Inspector so reordering children cannot change their bindings. Add `PressFeedback` to a selectable or call `ElementFeedback.Play` for an accent. |
| Inputs and rewards | Reuse `NumberPad`, `PlayerNameField`, `VolumeSlider`, `CurrencyLabel` and `RewardedAdButton`. Bind settings with `SettingsPages` and the existing account and privacy panels. |
| Home map | `MapViewport` mounts the embedded or Addressable `CourseMap`. Assign its tee and ordered `LevelNode` slots. Keep the animated label on the pulse canvas. `MapTransition` handles focus and reveal. Bootstrap passes `CourseMap.ValidatePrefab` to `AddressableContent` so publication and installation use the same slot checks. |
| Dotted trail | On `CoreMap/Path`, set `DottedPath`'s start to the tee, then assign each arc's end to a hole. Bend is the signed sweep in degrees. Positive bows left as you travel, negative bows right and zero draws a straight link. Set clearance for the plates and labels. Dots are centred on each span at the chosen spacing. `DottedPathPreview` refreshes the mesh on authoring changes. Scrolling and pulsing a label need no path updates. |
| Shop | `ShopPopup` displays assigned catalogs through `ShopCatalogSection` and `ShopOfferRow`. Reuse cards while offer and quote match. Use `ShopContentsPopup` for contents and `ShopCheckout` for purchases. New event catalogs use the same prefabs. |
| Round and gift rewards | `RoundActions` presents choices. `Scorecard` is development tooling. `MenuRewards` waits for the menu to clear and supplies the source hole when available. `DailyRewardPopup` binds its tiles on open. Show the confirmed day and both currency amounts even if the gift schedule has changed. |
| Coin flights | Wire `CoinRewardEffect` to the authored `RewardCoin` mesh prefab and wallet target. Return each `IObjectPool<Transform>` lease on arrival or cancellation. Use the existing camera and shared mesh. The effect never changes balances. Future course pickups target the pending run tally until Cloud Code confirms the win. |

### Map art and atlases

- Edit `UI/Editor/SurfaceBakes.asset` and use `UiTextureBaker` for layered surfaces. Keep independently placed trees editable. Share their canopy texture.
- `CoreMap` packs the dot and course plate with rotation and tight packing enabled. `DottedPath` reads the sprite's vertices, UVs and indices. Use a Simple uGUI Image with **Use Sprite Mesh** on every plate, including `LevelNode` and `Scorecard`. Check the packed sprites in Game view after a rebake.
- Keep sliced controls on `CoreUI` with rotation and tight packing disabled. Their borders require rectangular UVs. Leave `UI/Icons/flag.svg` out of atlases. The `Pennant` shader samples the full texture as it flutters.

## Implementation and verification

- Give every mutable value one owner. Prefer native Unity physics, prefabs, uGUI, LitMotion and Odin authoring. Avoid duplicate state, parallel simulations, forwarding wrappers and speculative abstractions.
- Small leaf definitions are values: RewardDefinition, ClubTierDefinition, RankDefinition, RgbaColor and GrantDefinition are structs. Collection-owning definitions and mutable account state remain classes. Snapshot copies must still clone their arrays. Preserve authored color components exactly.
- Let Unity SDKs handle their transport formats. Required JSON serialization belongs beside its domain type in a `*.Serialization.cs` file. Avoid custom object reconstruction or general serialization pipelines.
- Keep Unity APIs, SDK calls, state adoption and UI events on Unity's main thread. Await network APIs without blocking. Run pure cache parsing, detached copies and durable file writes on workers; hold the save's async gate until adoption and persist commands before sending them. An `await` alone does not move work to another thread.
- Wire dependencies explicitly, cache references and pair subscriptions with cleanup. Index frequently queried identities only where useful. Reuse lookups while their source remains unchanged. Avoid repeated catalog searches, scene scans and allocations in hot loops. Profile on representative devices before adding complexity.
- Use `Golfie.<Domain>` namespaces and explicit assembly references. Match local formatting and Allman braces. Use PascalCase for types and members, `_camelCase` for private state and `camelCase` for serialized fields and parameters. Organize code into clear sections with local scopes for distinct steps. Keep XML summary tags on separate lines. Comment the intent and non-obvious invariants.
- Preserve asset GUIDs, serialized references and `.meta` files. Match MonoBehaviour and ScriptableObject filenames to their types. Use `FormerlySerializedAs` only when a rename must preserve authored values.
- Test consequential rules at the narrowest useful scope. Mark NUnit fixtures `Unit`, `Integration` or `System`. Keep server authority tests in `Cloud/Code/Tests`. UI tests consume explicit confirmed snapshots and must not invent another economy implementation.
- Run affected Unity Edit or Play Mode tests and inspect affected UI in the actual Game view. Run the `GolfieEconomy.Tests` Edit Mode assembly for server changes. Deploy `GolfieEconomy.ccmu` through Unity's Deployment window; do not add an external SDK project or hand-maintained client transport. Real-service tests use disposable accounts in the isolated development environment documented in [Cloud setup](Unity/Golfie/Assets/_Project/Cloud/README.md). Report what ran and what remains unverified.

## Documentation and Git

Never use em dashes or middle dots in writing or UI copy.

Use Writing Whip. Keep the README focused on setup, current features and project links. Edit `DECISIONS.md` only when asked; record the team's choices without inventing agreement. Keep GDD changes in scope and rebuild with `typst compile Golfie_GDD/Golfie_GDD.typ`.

Never stage, commit, discard unrelated work or rewrite shared history or open PR branches without permission. Flag destructive actions first. Group commits by purpose and use conventional commit messages. Never commit secrets or generated caches. Never mention AI or LLMs in commit messages or pull requests.
