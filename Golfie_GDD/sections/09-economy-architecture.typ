#import "../common.typ": ctp, T, win-xp, daily-gift

// This chapter uses the same A4 text width and Mocha palette as the rest of the GDD.
// Coordinates are in points. Each diagram reads down the page, then across a branch.
#let blue = ctp.blue.rgb
#let mint = ctp.green.rgb
#let gold = ctp.yellow.rgb
#let lilac = ctp.mauve.rgb
#let coral = ctp.peach.rgb
#let muted = ctp.subtext0.rgb
#let wire = ctp.overlay2.rgb
#let ink = ctp.text.rgb
#let sans = ("Segoe UI", "Libertinus Serif")
#let tag(s, c) = text(font: sans, size: 8pt, weight: "bold", tracking: 0.7pt, fill: c, upper(s))
#let face(s, c: ink, size: 11pt) = text(font: sans, weight: "semibold", size: size, fill: c, s)
#let arrow = text(font: ("JetBrainsMono NF", "DejaVu Sans Mono"), features: ("calt",), "->")
#let at(x, y, body) = place(top + left, dx: x * 1pt, dy: y * 1pt, body)
#let rect-node(x, y, w, h, c, body, center-text: false, future: false) = at(x, y,
  block(width: w * 1pt, height: h * 1pt, fill: ctp.mantle.rgb, radius: 6pt,
    stroke: (paint: c, thickness: 0.65pt, dash: if future { "dashed" } else { "solid" }),
    inset: (x: 9pt, y: 4pt),
    align(horizon + if center-text { center } else { left }, body)))
#let card(x, y, w, h, c, label, title, note, future: false, size: 11pt) = rect-node(
  x, y, w, h, c, future: future, stack(dir: ttb, spacing: 7.5pt,
    tag(label, c), face(title, size: size), text(size: 9.7pt, note)))
#let pill(x, y, w, h, c, title) = rect-node(x, y, w, h, c, face(title, c: c), center-text: true)
#let seg(x, y, w, h, c: wire) = at(x, y, line(end: (w * 1pt, h * 1pt), stroke: 0.95pt + c))
#let down(x, y, n, c: wire) = {
  seg(x, y, 0, n - 4, c: c)
  at(x - 3, y + n - 5, polygon((0pt, 0pt), (6pt, 0pt), (3pt, 5pt), fill: c))
}
#let rightward(x, y, n, c: wire) = {
  seg(x, y, n - 4, 0, c: c)
  at(x + n - 5, y - 3, polygon((0pt, 0pt), (5pt, 3pt), (0pt, 6pt), fill: c))
}
#let diagram(h, body) = block(width: 486pt, height: h * 1pt, breakable: false, above: 12pt, below: 12pt)[
  #set par(leading: 0.48em, spacing: 0.6em, justify: false)
  #set text(hyphenate: false)
  #body
]
#let strip(c, title, note) = block(width: 100%, inset: (x: 11pt, y: 9pt),
  stroke: (left: 2pt + c), fill: ctp.mantle.rgb)[
  #tag(title, c) #v(4pt) #note
]
#let nav(i) = {
  v(1fr)
  line(length: 100%, stroke: 0.45pt + ctp.surface2.rgb)
  v(5pt)
  let tabs = ((<wiring>, "Services"), (<catalog>, "Catalog"), (<decision>, "Transaction"),
    (<deployment>, "UGS"), (<proof>, "Verification"))
  grid(columns: (1fr, 1fr, 1.2fr, 0.7fr, 1.2fr),
    ..tabs.enumerate().map(((j, pair)) => link(pair.at(0),
      tag("0" + str(j + 1) + "   " + pair.at(1), if j + 1 == i { mint } else { muted }))))
}

#pagebreak(weak: true)
= Economy architecture <architecture>
#set par(justify: false)
== Services and critical data <wiring>

`Bootstrap` wires the Unity SDK services and opens the map from cached progress. `EconomyService` creates gameplay commands. `UnitySaveService` owns confirmed values, durable pending commands and direct Cloud Save reads.

#diagram(474)[
  #card(0, 0, 486, 66, blue, "Player interface", "Map, shop and rewards",
    [Read confirmed progress and server-assigned prices. Native assets supply names, visuals and content references.])
  #down(117, 66, 22, c: blue)
  #down(368, 66, 22, c: mint)
  #card(0, 88, 235, 90, lilac, "Gameplay", "IEconomyService",
    [Begin, complete or abandon a round. Buy an offer, upgrade the Club or claim a daily gift.])
  #card(251, 88, 235, 90, mint, "Critical data", "ISaveService",
    [Load typed keys, read protected Cloud Save data and queue original commands before sending them.])
  #rightward(235, 133, 16, c: lilac)
  #down(368, 178, 22, c: mint)
  #card(251, 200, 235, 90, mint, "Device persistence", "Confirmed cache and outbox",
    [Persist account identity, confirmed revision, active attempt and pending commands together. Pending rewards stay unspendable.])
  #seg(368, 189, -251, 0, c: lilac)
  #down(117, 189, 123, c: lilac)
  #card(0, 312, 235, 90, lilac, "Trusted execution", "Cloud Code player scope",
    [Validate a batch against its assigned or retained rules. Compute only changed values and record the result.])
  #card(251, 312, 235, 90, mint, "Durable authority", "Cloud Save protected data",
    [Store wallet, progress, ownership and deduplication records. The player can read but cannot write these keys.])
  #rightward(235, 357, 16, c: mint)
  #seg(486, 133, 0, 167, c: mint)
  #seg(486, 300, -118, 0, c: mint)
  #down(368, 300, 12, c: mint)
  #at(0, 424, tag("Local preferences", gold))
  #pill(0, 444, 486, 30, gold, "ISettingsService reads and writes PlayerPrefs")
]

#strip(mint, "Ownership", [
  `SaveKeys` names each critical value through `SaveKey<T>`. Cloud Code owns mutations. The client cache is a device copy used for display and offline play; uploading it never changes the authoritative wallet.
])
#nav(1)

#pagebreak()
== Courses, prices and rewards <catalog>

Each area resource owns an ordered course catalog. The native CourseCatalog references that area in the assigned EconomyConfig graph and caches its positions. Stable string IDs stay separate from map labels. Level prefabs and puzzle components remain native Unity content.

#diagram(462)[
  #pill(0, 0, 229, 34, blue, "CourseCatalog: area view")
  #down(114, 34, 27, c: blue)
  #pill(257, 0, 229, 34, lilac, "EconomyConfig: rules cache")
  #seg(371, 34, 0, 14)
  #seg(243, 48, 128, 0)
  #seg(243, 48, 0, 350)
  #seg(243, 123, 14, 0)
  #for y in (261, 398) {
    seg(229, y, 28, 0)
    at(240, y - 3, circle(radius: 3pt, fill: wire))
  }
  #card(0, 61, 229, 124, blue, "Course area", "CourseCatalogDefinition",
    [An area owns its ordered course list. Remote Config defines stable IDs, prerequisites, result limits and approval. The native view references those same definitions.])
  #card(257, 61, 229, 124, mint, "Earnings", "Manifest and domain resources",
    [A manifest pins exact reward and progression resources. Cloud Code composes the assigned EconomyDefinition from those shared types.])
  #card(0, 199, 229, 124, lilac, "Progression", "ProgressionRules and RankDefinition",
    [Remote Config owns the XP curve, rank thresholds, titles, exact RGBA colors and Club tiers. Shared rules compute progression.])
  #card(257, 199, 229, 124, coral, "During a hole", "Undo, Hole Magnet and Continue",
    [UseAbility takes the assigned ability ID. Remote Config sets costs and allowances. AttemptData tracks uses; the scene owns ball and puzzle state.])
  #card(0, 336, 229, 124, coral, "Shop", "OfferDefinition and Item",
    [Use the assigned offer and resolve its uSKU through Addressables. Remote Config owns catalog items, grants and wallet prices; Unity IAP supplies store prices.])
  #card(257, 336, 229, 124, gold, "Native authoring", "Structured economy Editor",
    [Edit shared types, validate the schema and graph, and preview pulls. Native Deployment publishes resources; Game Overrides select versions.])
]

#strip(coral, "Deployment definition", [
  The `Golfie.Contracts` assembly under `Assets/_Project/Scripts/Contracts` supplies `EconomyDefinition`. EconomyConfig ships a bundled snapshot and takes the player's latest assigned cache. Catalogs define each item once by uSKU.
])
#strip(mint, "Version selection", [
  Remote Config stores immutable `golfie_economy_vN` manifests that pin domain resources. The integer `golfie_economy` selects the version. A/B tests change this pointer. Retain each manifest and its referenced resources while authorized work remains unresolved.
])
#nav(2)

#pagebreak()
== Batched commands and retries <decision>

A new batch carries an ID, expected account revision and up to four commands. Its original payload survives a lost connection. Each command names an action and relevant identifiers; it never supplies the wallet balance to save.

#diagram(463)[
  #for (i, c, title, note, outcome, reason) in (
    (0, blue, "Validate the batch", [Check fields, command count and IDs. Bind the fingerprint to the authenticated account.], "Rejected", [Malformed requests do not change player data.]),
    (1, gold, "Read revision and prior results", [Find a recorded batch before evaluating a new mutation. Compare its ID and fingerprint.], "Replay or conflict", [Return the same recorded result, or require a refresh after a changed revision.]),
    (2, gold, "Resolve rules and proof", [Use the trusted attempt or offline permit version. New commands use the active assignment.], "Rejected", [Wrong version, expired permit, invalid slot or failed integrity proof.]),
    (3, lilac, "Evaluate the commands", [Check eligibility, limits and affordability. Calculate changes against the confirmed state.], "Rejected", [Examples include an owned skin, insufficient coins or an already claimed gift.]),
    (4, mint, "Commit the protected batch", [Write changes, next revision and deduplication result together under the current write lock.], "Concurrent change", [A failed write lock leaves the transaction uncommitted and requires a refresh.]),
  ) {
    let y = 86 * i
    rect-node(0, y, 266, 68, c, stack(spacing: 7pt, face(str(i + 1) + "    " + title, c: c), note))
    rightward(266, y + 34, 22)
    rect-node(288, y, 198, 68, wire, stack(spacing: 7pt, face(outcome, c: gold, size: 10.5pt), reason))
    down(133, y + 68, 18, c: c)
  }
  #pill(0, 430, 266, 32, mint, "Return the confirmed BatchResult")
]

#strip(mint, "Client reconciliation", [
  Apply a confirmed revision once and remove only its acknowledged commands. Keep an uncertain batch intact. A definite rejection requires review; it cannot silently erase progress that may already have reached the server.
])

*Cost and latency.* The client batches queued offline wins. Cloud Code reads relevant keys and submits changed keys together. Individual shots do not create service requests. The batch limit leaves room for revisions, attempts and deduplication within the protected-write limit.
#nav(3)

#pagebreak()
== Connections to Unity Gaming Services <deployment>

`GolfieEconomy.ccmu` under `Assets/_Project/Cloud/Economy` defines the native module. Unity 6.7 builds its cloud assembly and generates `PlayerEconomyClient` in the client assembly. `Golfie.Contracts` supplies shared types; native assets stay in Unity. `*.Serialization.cs` handles local-cache and SDK value conversions.

#diagram(477)[
  #at(0, 0, tag("On the player's device", blue))
  #for (x, title, note) in (
    (0, "UnityAccount", [Unity Authentication owns sign-in and account linking. Credentials stay with the provider.]),
    (165, "IEconomyService", [Defines gameplay actions and eligibility. EconomyConfig supplies assigned rule lookups.]),
    (330, "UnitySaveService", [Calls generated PlayerEconomyClient with durable batches; reads Cloud Save directly.]),
  ) {
    card(x, 18, 156, 95, blue, "Client service", title, note)
  }
  #down(408, 113, 40, c: lilac)
  #at(0, 129, tag("On Unity Cloud Code", lilac))
  #card(0, 153, 486, 67, lilac, "Authenticated player scope", "PlayerEconomy",
    [The generated client calls Access.Player functions. Cloud Code checks scope ownership; each entry also requires matching player identity.])
  #down(243, 220, 19, c: lilac)
  #pill(0, 239, 486, 32, lilac, "Owner calls run in order within this player's scope")
  #for (x, c, label, name, note, provider, detail) in (
    (0, blue, "Rules", "RulesResolver", [Resolve the trusted version and validate its definition.], "Remote Config", [Select active rules; retain versions for attempts, permits and unresolved purchases.]),
    (165, gold, "Verification", "Google Play APIs", [Check app integrity and store purchase evidence.], "Google Play", [Validate request binding, application policy, payment and account association.]),
    (330, mint, "Persistence", "PlayerData", [Read and commit protected data with the server SDK.], "Cloud Save", [Store each critical value once. Scope objects keep no persistent wallet fields.]),
  ) {
    down(x + 78, 271, 18, c: c)
    card(x, 289, 156, 81, c, label, name, note, size: 10pt)
    down(x + 78, 370, 18, c: c)
    card(x, 388, 156, 89, c, "Connect to", provider, detail)
  }
]

#strip(mint, "Development and production", [
  Both environments use the same code. The trusted development context may disable integrity for service tests; production always requires it. Production builds exclude Editor code and manual result tools. Cloud credentials remain in UGS Secrets.
])

Scheduled reconciliation and operator review use `Access.Service` functions. Player tokens cannot invoke those administrative operations.
#nav(4)

#pagebreak()
== Offline rounds and store purchases <proof>

Offline rewards and paid orders have separate proofs and retry records. A local completion claim cannot authorize a payment or make pending rewards spendable.

#diagram(460)[
  #at(0, 0, tag("Offline rounds", gold))
  #at(251, 0, tag("Store purchases", coral))
  #card(0, 22, 235, 90, gold, "Before disconnecting", "Bounded offline permit",
    [Cloud Code issues a permit for six claims with a seven-day lifetime. The permit records its rules version and assignment.])
  #card(251, 22, 235, 90, coral, "Before checkout", "PreparePurchase",
    [Authorize the assigned offer for one account and flow. The 15-minute window cannot outlast the sale.])
  #down(117, 112, 18, c: gold)
  #down(368, 112, 18, c: coral)
  #card(0, 130, 235, 98, gold, "On the device", "Durable pending commands",
    [Save each result under its original command ID and permit slot. Confirmed wallet and unlocks stay unchanged.])
  #card(251, 130, 235, 98, coral, "At the store", "Unity IAP pending order",
    [Show the localized price. Google Play records the account and flow IDs. Keep the original pending order recoverable.])
  #down(117, 228, 18, c: gold)
  #down(368, 228, 18, c: coral)
  #card(0, 246, 235, 98, gold, "After reconnecting", "ExecuteBatch",
    [Check permit expiry, slot order, retained rules and course limits. Confirm only accepted results. Retries reuse the batch.])
  #card(251, 246, 235, 98, coral, "On Cloud Code", "RedeemPurchase",
    [Verify the account, product and paid creation time. A pending token bound during authorization may complete later.])
  #down(117, 344, 18, c: gold)
  #down(368, 344, 18, c: coral)
  #card(0, 362, 235, 98, mint, "Confirmed progress", "Update the account cache",
    [Apply the committed reward and remove its queued command. A rejected result remains visible for review.])
  #card(251, 362, 235, 98, mint, "Durable fulfillment", "Commit before confirming",
    [Atomically consume authorization, grant value and record the token receipt. Then confirm the Unity IAP order.])
]

#strip(gold, "Gameplay verification remains required", [
  Course bounds and Play Integrity cannot establish that a ball reached the hole. Course approval is configurable; playable courses and trusted completion evidence remain release work. Manual scorecards are excluded from production builds.
])

Rewarded ad verification and a refund clawback policy remain separate release work. See #link("../Unity/Golfie/Assets/_Project/Cloud/README.md")[Cloud Code setup] for environment setup and live-service verification.
#nav(5)
