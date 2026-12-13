# Working on Golfie

Golfie is a portrait Android puzzle mini-golf game. The submission calls for six hand-built levels. The map, shop and reward presentation are implemented. Playable courses and the Club aim guide remain in development; the GDD describes their intended behavior.

## Before editing

- Check `git status` and the relevant diff. Read the code, callers, assets and tests. Check `Unity/Golfie/ProjectSettings/ProjectVersion.txt` and `Unity/Golfie/Packages/manifest.json`; verify APIs against the installed versions using official documentation.
- Use [README.md](README.md) for setup, [pitch.md](pitch.md) for the concept and [Golfie_GDD.typ](Golfie_GDD/Golfie_GDD.typ) for gameplay and terminology. Remote Config owns runtime tuning; update the economy sheet and [common.typ](Golfie_GDD/common.typ) when documenting changed values. Check the code before saying a feature works.
- Follow the latest applicable entry in [DECISIONS.md](DECISIONS.md).
- Use Ponytail for implementation and review. Fix the root cause with the smallest complete change. Remove obsolete files and callers within scope. Preserve unrelated work.

## Code and asset ownership

| Location | Responsibility |
| --- | --- |
| `Unity/Golfie/Assets/_Project/Scripts/Courses`, `Unity/Golfie/Assets/_Project/Scripts/Economy` | Native Unity authoring, content relationships and presentation |
| `Unity/Golfie/Assets/_Project/Scripts/Contracts` | Engine-free definitions, shared progression rules, Cloud Code request/result types and typed save keys |
| `Unity/Golfie/Assets/_Project/Scripts/Bootstrap` | Startup wiring and scene entry |
| `Unity/Golfie/Assets/_Project/Scripts/Services` | Account, save, economy, content, IAP, advertising, leaderboards, Analytics and settings services |
| `Unity/Golfie/Assets/_Project/Scripts/Editor` | Build configuration, structured Remote Config authoring and native deployment |
| `Unity/Golfie/Assets/_Project/Data` | Presentation, item assets and native IAP listings |
| `Unity/Golfie/Assets/_Project/Cloud/Economy/Cloud` | Cloud Code C# module: trusted economy rules, protected writes and store verification |
| `Unity/Golfie/Assets/_Project/Cloud/Economy/Tests/Editor` | Server rule, replay, concurrency and purchase verification tests |

Both the native Cloud Code module and generated client reference `Golfie.Contracts`. Keep its serializable definitions free of Unity, Odin and provider dependencies. The `GolfieEconomy.ccmu` asset links the Editor-only `GolfieEconomy` server assembly and runtime `Golfie.Cloud.Client` assembly. Use C# 9 and .NET Standard 2.1 APIs. Keep server, Editor, simulated providers and tests out of release builds. The Editor consumes runtime types without adding runtime entry points for tools or tests.

## Data ownership and execution

- `Bootstrap` wires services through `ServiceProvider` and starts the game. Keep account, persistence and synchronization logic in their services. Inject dependencies explicitly and avoid additional locators. Put service interfaces and implementations under `Scripts/Services` by domain.
- Generate the bundled `EconomyDefinition` on Bootstrap from the active Remote Config domains. `IEconomyService` exposes the installed definition for prices, rewards, gameplay and eligibility. Never mutate the bundled data during play. Use an ability ID with `UseAbility`. Add code only for new behavior.
- Each Remote Config domain has one stable JSON key with a positive `Version`, optional `EndsAt` and its own fields. Keep each version immutable. Game Overrides replace the whole value for the affected domain. Each area owns ordered courses with stable IDs and prerequisites. Each shop catalog owns items and offers. Reference items across catalogs by uSKU and use that same Addressables address for native presentation. Use `Item` directly unless a subclass adds behavior or content. Closing sales must preserve owned items.
- Maintain Draft 7 Remote Config Templates under `Cloud/Schemas`. Verify native template bindings and preview incoming changes in **Services > Golfie**. Check cross-resource references, course cycles and native content at publication. Keep project and environment fixed during each operation. Publish assets and preserve required historical versions before activating a new domain value or Game Override. Retain versions required by attempts, permits and payment evidence.
- Core assets stay local. CCD activation requires billing and bucket setup. Use native remote Addressables groups, a verified release and the existing project content catalog for future remote assets.
- `ISaveService` owns confirmed progress, installed resources, player assignments and pending operations. Isolate players by project, environment and authenticated identity. Store each changed definition once per environment. Prepare required assets, then commit the account selection atomically. Keep the previous complete installation until commit. Open the map without waiting for sign-in. Offline first launch permits practice only.
- Persist original batch IDs and payloads before sending. Apply confirmed results directly. Keep uncertain requests and provider evidence. Never upload a local balance. Reconcile offline claims against the permit and current relevant versions. Pending wins cannot fund purchases, unlock courses or contribute to rankings. Only online wins affect competitive scores.
- Cloud Code owns protected mutations. Use generated player-scoped bindings, `Access.Player` and injected `IExecutionContext`. Verify the authenticated owner, use the context token and keep administrative and provider operations service-only. Preserve revision checks, deduplication and atomic protected batches. Use typed keys. Determine integrity policy on the server from the trusted environment ID. Never let Remote Config or client input override it.
- Match Unity IAP Remote Catalog identity and localized pricing before checkout. Bind each single-use authorization to its player, flow, listing and accepted terms. Keep verification mandatory for real payments. Confirm orders only after the verified grant and receipt commit. Preserve unresolved evidence and expose paid rejections for operator review.
- Use UGS events, completion callbacks and known deadlines. Avoid repeated polling or disposable synchronization keys. Require verified provider callbacks before awarding ad value. Keep consent separate from purchase and reward state. Store local preferences through `ISettingsService` in PlayerPrefs.

## Gameplay rules

- Author each level as a prefab with Inspector-linked puzzle components and one course definition. Tune move limits, star thresholds, prices and payouts in Unity Remote Config. A new level should need no new code.
- One shot costs one move. Going out of bounds returns the ball to the shot's origin and still costs the move. The Club's aim guide must match the real shot. Skins never affect physics.
- Portals work both ways and preserve speed and direction. Buttons stay pressed. Doors never close on the ball. Use *puzzle component* for a Portal, Button, Door or Wind Field.
- Buy and use boosters during the attempt. Never stock them or sell them in the shop. Undo restores the ball, puzzle state, pickups and move. Hole Magnet lasts until completion or retry. A Continue adds moves and caps the win at one star. Reset attempt state and effects on retry without relying on a scene reload.
- Bank pickups only on a win. Replays earn Coins and XP. Owned stickers stay in the album and disappear from the course. Coins never convert to Diamonds.
- Pause for blocking UI. Keep the shop and ads out of active play except for a requested rewarded Undo.

## Implementation and verification

- Give every mutable value one owner. Prefer native Unity physics, prefabs, uGUI, LitMotion and Odin authoring. Avoid duplicate state, parallel simulations, forwarding wrappers and speculative abstractions.
- Keep shop layout in native prefabs. Sections follow assigned catalogs; new event catalogs must not require another screen or duplicated offers. Reuse cards while their offer and quoted price remain unchanged.
- `CoinRewardEffect` is presentation only. Reuse its native `ObjectPool<Transform>` and shared mesh; disable its camera, light and output when idle. Future course pickups target the pending run tally until Cloud Code confirms the win.
- Small leaf definitions are values: RewardDefinition, ClubTierDefinition, RankDefinition, RgbaColor and GrantDefinition are structs. Collection-owning definitions and mutable account state remain classes. Snapshot copies must still clone their arrays. Preserve authored color components exactly.
- Let Unity SDKs handle their transport formats. Required JSON serialization belongs beside its domain type in a `*.Serialization.cs` file. Avoid custom object reconstruction or general serialization pipelines.
- Keep Unity APIs, SDK calls, state adoption and UI events on Unity's main thread. Await network APIs without blocking. Run pure cache parsing, detached copies and durable file writes on workers; hold the save's async gate until adoption and persist commands before sending them. An `await` alone does not move work to another thread.
- Wire dependencies explicitly, cache references and pair subscriptions with cleanup. Index frequently queried identities only where useful. Reuse lookups while their source remains unchanged. Avoid repeated catalog searches, scene scans and allocations in hot loops. Profile on representative devices before adding complexity.
- Use `Golfie.<Domain>` namespaces and explicit assembly references. Match local formatting and Allman braces. Use PascalCase for types and members, `_camelCase` for private state and `camelCase` for serialized fields and parameters. Keep XML summary tags on separate lines; explain non-obvious invariants in comments.
- Preserve asset GUIDs, serialized references and `.meta` files. Match MonoBehaviour and ScriptableObject filenames to their types. Use `FormerlySerializedAs` only when a rename must preserve authored values.
- Test consequential rules at the narrowest useful scope. Mark NUnit fixtures `Unit`, `Integration` or `System`. Keep server authority tests in `Unity/Golfie/Assets/_Project/Cloud/Economy/Tests/Editor`; UI tests consume explicit confirmed snapshots and must not invent another economy implementation.
- Run affected Unity Edit or Play Mode tests and inspect affected UI in the actual Game view. Run the `GolfieEconomy.Tests` Edit Mode assembly for server changes. Deploy `GolfieEconomy.ccmu` through Unity's Deployment window; do not add an external SDK project or hand-maintained client transport. Real-service tests use disposable accounts in the isolated development environment documented in [Cloud setup](Unity/Golfie/Assets/_Project/Cloud/README.md). Report what ran and what remains unverified.

## Documentation and Git

Use Writing Whip. Keep the README focused on setup, current features and project links. Edit `DECISIONS.md` only when asked; record the team's choices without inventing agreement. Keep GDD changes in scope and rebuild with `typst compile Golfie_GDD/Golfie_GDD.typ`.

Never stage, commit, discard unrelated work or rewrite shared history or open PR branches without permission. Flag destructive actions first. Group commits by purpose and use conventional commit messages. Never commit secrets or generated caches. Never mention AI or LLMs in commit messages or pull requests.
