# AGENTS.md — context for AI coding tools

AI tools read this file before working on the repo. Keep it short, true and up to date.
Claude Code reads it through `CLAUDE.md`, which contains one line: `@AGENTS.md`.
**Refer to 'Golfie_GDD.typ' for any graphs, diagrams, and game-specifics implementation.**

## Project and sources

Golfie is a hybrid-casual puzzle mini-golf game for Android, played in portrait with one thumb from a third-person camera behind the ball. The player drags back from the ball to aim, releases to shoot, and looks for a route to the hole through portals, buttons, doors and wind fields before running out of moves. The submission has 6 levels.

- `pitch.md` is the short version of the game and `README.md` the project overview.
- `Golfie_GDD/` is the **game-design document**: Typst sources in `Golfie_GDD.typ`, `common.typ` (all shared numbers) and `sections/`, built into `Golfie_GDD.pdf`. Use it for intended gameplay, terminology and constraints. It is **not** an implementation specification and does not prescribe code structure.
- The economy sheet linked from the GDD holds the tuning numbers. Its inputs and the constants in `common.typ` must agree.
- `DECISIONS.md` records the team's decisions. Follow the latest applicable one. Entries up to 2026-11-18 were made for an earlier game, Snake Post: ignore their game rules, but the technical ones still describe the code (async `ISaveService`, assembly definitions, uGUI with LitMotion, daily reset at 00:00 UTC). The team writes the reasoning; AI may only fix the wording.
- `Scratch.md` is rough notes, so do not treat it as a decision.
- Read the relevant material and existing code, callers, tests and project settings before editing. Prefer working behavior and confirmed decisions over speculative prose. Flag material conflicts; otherwise choose a sensible implementation without asking about every unspecified detail.
- Do not rewrite the GDD to justify an implementation or treat tentative design ideas as locked requirements. Keep documentation changes within the requested scope.

The Unity project is `Unity/Golfie` (Unity 6, URP, Input System, uGUI, Addressables, LitMotion). First-party content is in `Assets/_Project`, with the scenes `Bootstrap` (creates the services) and `Game`. Check the actual editor version and package manifest before relying on a package.

## Gameplay vocabulary

| Term | Meaning |
| --- | --- |
| **Level / Attempt** | A hand-made course with a move limit. An attempt is one play of it; retrying starts a new one. |
| **Move** | One shot. |
| **Stars** | 1–3 per level, from the moves left when the ball drops. |
| **Puzzle component** | Portal, Button, Door or Wind Field. Say it in full, because "component" alone means a Unity component. |
| **Booster** | Undo a shot or Hole Magnet, bought with Coins during a level. |
| **Continue** | Extra moves in the same attempt after running out, for a rewarded ad or Diamonds. |
| **Club / Aim guide** | Club upgrades extend the aim guide, the dotted line that previews the ball's path. |
| **Coins / Diamonds** | Soft and hard currency. Coins never become Diamonds. |
| **Sticker / Album** | A collectible hidden in a level. Every 5 stickers fill an album page. |
| **XP** | Earned on every win and for new stickers, and ranked on the leaderboard. |
| **Skin** | A cosmetic look for the ball or the club. Never changes physics. |

Use these terms consistently, but **do not create separate class hierarchies or state models just to mirror UI labels**.

## Engineering approach

- Follow Ponytail's practical YAGNI discipline: understand the real workflow, reuse existing code, prefer C# and Unity's built-in facilities, then implement the smallest complete solution. Simplicity must never remove requested behavior, validation, or a necessary test.
- Prefer cohesive, domain-oriented code for the ball and shot, levels and puzzle components, boosters, economy, progression, shop and ads. Avoid generic technical layers and classes whose only purpose is forwarding calls.
- Unity-native by default: GameObjects, MonoBehaviours, Prefabs, ScriptableObjects, and appropriate Unity physics APIs. A data-oriented design does not require ECS/DOTS. Adopt Jobs, Burst, custom simulation, or additional packages only for a demonstrated need.
- Levels are prefabs assembled from reusable puzzle component prefabs, linked in the Inspector, plus one authored definition for the level's rules. A new level must not need new code. Prefer one authoritative definition for each level, skin and Club upgrade.
- Keep **one owner for each mutable state**. Treat authored definitions as read-only during play; attempt state belongs to the attempt and resets with it; persistent progress belongs to the save/profile. Do not mirror Unity transforms, duplicate inventories, or invent registries and caches without a reason.
- Separate domains through small, explicit APIs. Use direct references and calls for ordinary dependencies. `ServiceProvider` is the only service locator; do not add others. Expose services through interfaces on `ServiceProvider` and wire concrete implementations in `Bootstrap`. Add other interfaces, events, or shared coordination only when concrete interactions require them.
- Prefer composition and ordinary C# types. Use MonoBehaviours for Unity-facing state and lifecycle; plain C# for rules that benefit from independent testing. Split components when responsibilities genuinely differ, not to enforce a component count.
- Design for mobile responsiveness and maintainability. Avoid repeated searches, `GetComponent`, and avoidable allocations in hot loops; cache references or inject them at setup. Profile representative Android devices before adding complex optimizations. LINQ and allocations outside hot paths are fine when clear.
- Treat backend services, IAP, ads, and cloud features as integration choices to make when implementing those features. Do not install SDKs or commit to a provider based only on the GDD.

## Gameplay behavior and correctness

- A shot uses one move. A ball that crosses the edge of the course returns to where the shot was taken from, and the move stays used.
- Move limits, star requirements, prices and payouts are authored configuration. Do not hard-code them or infer them from examples in the GDD. A level won after a Continue earns 1 star at most.
- Portals work both ways and keep the ball's speed and direction. Buttons are pressed once and stay pressed. A door never closes on the ball.
- The aim guide must match the path of the real shot for as far as it reaches.
- Boosters are bought and used during a level and never stocked or sold in the shop. Undo a shot restores the ball, puzzle components, coins, stickers and the move. Hole Magnet stays on until the level is finished or retried.
- Coins and stickers count only when the attempt that collected them finishes the level. Replays pay coins and XP again. A sticker in the album does not reappear in its level and is never removed.
- A new attempt starts with fresh state. Do not rely on scene loading to reset gameplay or leave active effects or subscriptions behind.
- Avoid duplicate rewards and repeated purchase fulfillment. When real-money purchasing or online balances are implemented, validate transactions with the authoritative service and never trust client-submitted balances.
- No ads or shop popups during a level, except the ad a player asks for to get an Undo. Pause gameplay when a blocking UI is shown.
- Write focused tests for consequential rules and regressions. Test observable behavior and edge cases, rather than reproducing illustrative GDD calculations verbatim.
- Categorize every NUnit fixture by scope with `[Category("Unit")]` for isolated logic, `[Category("Integration")]` for real assets or collaborating subsystems, or `[Category("System")]` for end-to-end player flows. Edit Mode and Play Mode describe execution, independently of scope. Keep unit fixtures independent of project assets and other fixtures.
- Cover each behavior at the narrowest useful scope. Avoid duplicate cases, tests of framework behavior, and permanent tests for trivial formatting.

## C# and Unity conventions

- Follow conventions already established in code: PascalCase for types/methods/properties; `IName` for interfaces; `_camelCase` for private fields, plain camelCase for `[SerializeField]` fields, locals and parameters; Allman braces.
- **Namespaces:** new code uses `Golfie.<Domain>` (e.g. `Golfie.Levels`), with editor and test code under the same root. Existing files still use `_Project.Scripts.<Folder>`; do not rename them as a side effect of another task. Namespace boundaries follow cohesive domains, not every folder level. Name public MonoBehaviour/ScriptableObject files after their types; keep small related helpers together when clearer.
- Assembly definitions are `Golfie.<Domain>.asmdef`, one per long-lived domain (`Services`, `Economy`, `Currency`, `Meta` and `UI` so far).
- Prefer `[SerializeField] private` for Inspector configuration. Expose only the API other code actually needs. Do not add `[FormerlySerializedAs]` routinely; use it only when a field rename must preserve important existing scene, prefab, or asset values.
- Respect Unity lifecycle and ownership: initialize required references once, pair subscriptions with unsubscriptions, and avoid hidden initialization order assumptions. Use `[RequireComponent]` or validation when they prevent real errors.
- ScriptableObject definitions are assets, not mutable containers. Keep attempt state such as moves left, undo history and active boosters in runtime objects.
- Use named configuration for values designers will tune; simple mathematical literals and self-evident constants do not need ceremonial wrappers. Use supported C# and Unity APIs for the actual installed editor version.
- Rely on the implicit parameterless constructor when no initialization is needed. Use explicit constructors to require dependencies or enforce invariants.
- Write C# XML summaries on multiple lines. Put `/// <summary>` and `/// </summary>` on their own lines, with the description on one or more `///` lines between them.
- Comments explain intent, non-obvious constraints, and pitfalls. Remove dead/commented-out code. Log actionable failures with context; avoid per-frame log noise.
- Preserve asset GUIDs and `.meta` files when adding, renaming, or moving Unity assets. Use the Editor where useful, but safe file operations are allowed if references and metadata remain valid. Do not make the user perform Editor steps that available tools can do.

## Working practices and tools

- Use `@Ponytail` for implementation and architectural reviews when available; apply its simplicity-first principles even when the plugin cannot be invoked. Prefer built-in Unity features over a new dependency or bespoke abstraction.
- For documentation and project communication, avoid the patterns in `tropes.md` and use `the-writing-whip` when available. Keep prose direct, do not invent rules or numbers the team has not decided, and do not let stylistic tooling override technical accuracy.
- After changing the GDD sources, rebuild the PDF with `typst compile Golfie_GDD/Golfie_GDD.typ`.
- Before edits, inspect relevant code paths, assets, tests, and Git changes. Preserve unrelated work and keep changes reviewable. Fix root causes rather than patching symptoms in multiple places.
- Do not change packages, project settings, build profiles, or backend configuration incidentally. Change them when the feature needs it, and explain the reason.
- Run the smallest meaningful verification available (Edit Mode/Play Mode tests, scene check, or device profiling as appropriate). Never claim a Unity test, Editor validation, or Android build ran unless it did; report any remaining manual steps precisely.
- Never commit secrets or generated Unity caches. Keep `.meta` files alongside their assets. Do not stage, commit, or discard the user's work unless requested.
