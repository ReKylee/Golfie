# Working on Golfie

Golfie is a portrait Android puzzle mini-golf game. The camera follows the ball from behind. Drag back to aim and release to shoot. The submission calls for six hand-built levels. The map and economy work in the Editor. Playable courses and production sign-in are still in development.

## Before editing

- Check `git status` and the relevant diff. Read the code, callers, assets and tests. For Unity, check `Unity/Golfie/ProjectSettings/ProjectVersion.txt` and `Unity/Golfie/Packages/manifest.json`. Search online before coding and verify APIs against the installed versions using official docs.
- Use [README.md](README.md) for setup, [pitch.md](pitch.md) for the concept and [Golfie_GDD.typ](Golfie_GDD/Golfie_GDD.typ) for gameplay, diagrams and terminology. Keep tuning in the economy sheet and [common.typ](Golfie_GDD/common.typ) consistent. The GDD describes intended behavior. Check the code before saying a feature works.
- Follow the latest applicable entry in [DECISIONS.md](DECISIONS.md). Older Snake Post entries may explain technical choices. Ignore their game rules. Flag conflicts that affect the task and use your judgment on routine details.
- Use Ponytail for implementation and reviews. Fix the root cause with the smallest complete change. Reuse existing code and remove obsolete files and callers within scope. Preserve unrelated work.

## Code and asset ownership

| Location | Responsibility |
| --- | --- |
| `Shared/Rules/Courses`, `Shared/Rules/Economy` | Course and economy rules, transaction contracts, domain `Validation` folders and `Economy/Save` keys and interfaces |
| `Unity/Golfie/Assets/_Project/Scripts` | Unity code by domain, service interfaces and implementations in `Services`, tools in `Editor`, tests in `Tests/EditMode` and `Tests/PlayMode` |
| `Unity/Golfie/Assets/_Project/Data` | Authored configuration, gameplay items, shop catalogs and native IAP listings |
| `Cloud` | .NET backend, HTTP server, local purchase simulator and checks. See [Cloud/README.md](Cloud/README.md). |

Unity imports `Shared/Rules` as a local package. The `Courses`, `Economy` and `Services/Save` folders in Unity use assembly references. Cloud references `Shared/Golfie.Rules.csproj` and must build with the entire `Unity` directory absent. Keep physics, visuals and Editor tools in Unity. Keep credentials, store verification and database access on the server.

## Startup, progress and purchases

- `Bootstrap` loads the authored rules, wires services through `ServiceProvider` and opens `Game` from the saved profile. Keep startup independent of server availability. `ServiceProvider` is the only service locator.
- Read rules through `IConfigService` and progress through `ISaveService`. Send economy commands through `IEconomyService`. `EconomyAuthority` calculates grants and spending. Never accept a client balance or grant a purchase twice.
- PlayerPrefs holds device settings only. `ProfileSaveService` keeps confirmed progress and pending commands in a per-account file. Pending wins cannot fund purchases or unlock levels. Preserve attempt IDs, rules versions and single-use offline claims across retries. Keep conflicts for player review.
- Play Mode and Local Purchases share a SQLite test wallet. The standalone `GOLFIE_DEMO` has its own save. Never import either into live accounts, bypass production checks or approve a course to make a test pass. Course approval and Play Integrity cannot prove that the ball reached the hole.
- Each item owns its `uSKU`. Each offer has a unique `catalogListingId` and references the item. Wallet offers set Coin and Diamond prices. Real-money offers require matching Remote Catalog IDs and the store's price. Preserve payment verification and recovery after interrupted fulfillment.

## Gameplay rules

- Author each level as a prefab with Inspector-linked puzzle components and one course definition. Tune move limits, star thresholds, prices and payouts in assets. A new level should need no new code.
- One shot costs one move. Going out of bounds returns the ball to the shot's origin and still costs the move. The Club's aim guide must match the real shot. Skins never affect physics.
- Portals work both ways and preserve speed and direction. Buttons stay pressed. Doors never close on the ball. Use *puzzle component* for a Portal, Button, Door or Wind Field.
- Buy and use boosters during the attempt. Never stock them or sell them in the shop. Undo restores the ball, puzzle state, pickups and move. Hole Magnet lasts until completion or retry. A Continue adds moves and caps the win at one star. Reset attempt state and effects on retry without relying on a scene reload.
- Bank pickups only on a win. Replays earn Coins and XP. Owned stickers stay in the album and disappear from the course. Coins never convert to Diamonds.
- Pause for blocking UI. Keep the shop and ads out of active play except for a requested rewarded Undo.

## Implementation and verification

- Give each mutable value one owner. Keep ScriptableObjects read-only in play. Prefer native Unity physics, prefabs, uGUI, LitMotion and Odin authoring tools. Avoid duplicate state, parallel simulations, forwarding wrappers and speculative abstractions.
- Wire dependencies explicitly, cache references and pair subscriptions with cleanup. Avoid scene searches and allocations in hot loops. Profile on representative devices before adding complexity.
- Use `Golfie.<Domain>` namespaces and the existing assemblies. Match local formatting and Allman braces. Use PascalCase for types and members, `IName` for interfaces, `_camelCase` for private fields and `camelCase` for serialized fields, locals and parameters. Prefer `[SerializeField] private`. Keep XML summary tags on separate lines. Explain non-obvious constraints in comments.
- Preserve asset GUIDs, serialized references and `.meta` files. Match public MonoBehaviour and ScriptableObject filenames to their types. Use `FormerlySerializedAs` only when a rename must preserve authored values. Change packages, build profiles and project settings only when the task requires it.
- Test each consequential rule at the narrowest useful scope. Mark every NUnit fixture `[Category("Unit")]` for isolated logic, `[Category("Integration")]` for assets or collaborating systems, or `[Category("System")]` for player flows. Keep unit tests independent of project assets.
- Run affected Unity Edit or Play Mode tests. Inspect UI changes in the actual window or Game view. For shared rules, also run `dotnet run --project Cloud/Checks -c Release`. Use disposable test accounts and databases. Report what ran, failed or remains unverified.

## Documentation and Git

Use Writing Whip. Keep the README focused on setup, current features and project links. Edit `DECISIONS.md` only when asked. The team supplies each decision and its reasoning. Help with wording only. Keep GDD edits in scope and rebuild with `typst compile Golfie_GDD/Golfie_GDD.typ`.

Never stage, commit, discard work or rewrite shared history or open PR branches without permission. Flag destructive actions first. Group commits by purpose and use conventional commit messages. Never commit secrets or generated caches. Never mention AI or LLMs in commit messages or pull requests.
