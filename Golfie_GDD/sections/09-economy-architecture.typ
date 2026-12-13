#import "../common.typ": ctp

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
    (<deployment>, "UGS"), (<proof>, "Proof"), (<installation>, "Offline"))
  grid(columns: (1fr, 1fr, 1.2fr, 0.65fr, 0.82fr, 0.83fr),
    ..tabs.enumerate().map(((j, pair)) => link(pair.at(0),
      tag("0" + str(j + 1) + "   " + pair.at(1), if j + 1 == i { mint } else { muted }))))
}

#pagebreak(weak: true)
= Economy architecture <architecture>
#set par(justify: false)
== Services and critical data <wiring>

`Bootstrap` wires the Unity SDK services and opens the map from cached progress. `EconomyService` creates gameplay commands. `UnitySaveService` owns confirmed values, durable pending commands and the installed versions.

#diagram(474)[
  #card(0, 0, 486, 66, blue, "Player interface", "Map, shop and rewards",
    [Read confirmed progress and server-assigned prices. Native assets supply names, visuals and content references.])
  #down(117, 66, 22, c: blue)
  #down(368, 66, 22, c: mint)
  #card(0, 88, 235, 90, lilac, "Gameplay", "IEconomyService",
    [Begin, complete or abandon a round. Buy an offer, use an ability or upgrade the Club.])
  #card(251, 88, 235, 90, mint, "Critical data", "ISaveService",
    [Load confirmed progress and installed versions. Persist pending actions before sending them.])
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
  #at(0, 424, tag("Local preferences", gold))
  #pill(0, 444, 486, 30, gold, "ISettingsService reads and writes PlayerPrefs")
]

#strip(mint, "Ownership", [
  `SaveKeys` names each critical value through `SaveKey<T>`. Cloud Code owns mutations. The device keeps a copy for display and offline play. The service submits actions and evidence, never a wallet snapshot.
])
#nav(1)

#pagebreak()
== Courses, prices and rewards <catalog>

An area owns an ordered list of courses. Each course keeps its ID when the designer rearranges the map. The economy service exposes one assigned `EconomyDefinition`. Catalog lookups point to its existing definitions.

#diagram(462)[
  #pill(0, 0, 229, 34, blue, "CourseCatalog")
  #down(114, 34, 27, c: blue)
  #pill(257, 0, 229, 34, lilac, "EconomyDefinition")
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
  #card(257, 61, 229, 124, mint, "Earnings", "Independent reward versions",
    [A win uses the course thresholds, the assigned win payout and the player's progression rules. A double Coins event changes only the payout data.])
  #card(0, 199, 229, 124, lilac, "Progression", "XP curve and rank thresholds",
    [The progression domain owns the XP curve, titles, thresholds and badge colors. A separate Club key controls upgrade prices and aim guide tiers.])
  #card(257, 199, 229, 124, coral, "During a hole", "Undo, Hole Magnet and Continue",
    [UseAbility takes the assigned ability ID. Remote Config sets costs and allowances. The attempt tracks uses. The scene owns the ball and puzzle state.])
  #card(0, 336, 229, 124, coral, "Shop", "OfferDefinition and Item",
    [Use the assigned offer and resolve its uSKU through Addressables. Each shop owns its items and offers. Unity IAP supplies store prices. Other offers may reuse an item by uSKU.])
  #card(257, 336, 229, 124, gold, "Native authoring", "Services > Golfie",
    [Preview payouts and compare changes. Apply a UGS Template to each JSON value. Check assets and references before publishing versions.])
]

#strip(coral, "Example event", [
  A weekend override replaces `golfie_wins` with version 2, its payout fields and an end time. The shop and courses keep their versions. The base payout returns when the event ends.
])
#strip(mint, "Bundled defaults", [
  Generate the initial definition from the same Remote Config resources and serialize it on Bootstrap. Keep published versions immutable while attempts, claims or payments depend on them.
])
#nav(2)

#pagebreak()
== Batched commands and retries <decision>

A batch carries an ID, the expected revision and one online action or up to six offline results. Its original payload survives a lost connection. Each command identifies an action and its inputs.

#diagram(463)[
  #for (i, c, title, note, outcome, reason) in (
    (0, blue, "Validate the batch", [Check fields, command count and IDs. Bind the fingerprint to the authenticated account.], "Rejected", [Malformed requests do not change player data.]),
    (1, gold, "Read revision and prior results", [Find a recorded batch before evaluating a new mutation. Compare its ID and fingerprint.], "Replay or conflict", [Return the same recorded result, or require a refresh after a changed revision.]),
    (2, gold, "Resolve rules and proof", [Keep accepted attempt terms. Match the permit to current reward rules on reconnect.], "Rejected", [Wrong version, expired permit, invalid slot or failed integrity proof.]),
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
  Apply a confirmed revision once and remove only its acknowledged commands. Keep an uncertain batch intact. Surface a definite rejection. Retain evidence for any action that may have reached the server.
])

*Cost and latency.* Reconnecting sends up to six compatible wins with the session request. Cloud Code uses one Remote Config assignment and one protected read to settle them. The wallet, permit, revision and receipt commit together. Individual shots stay on the device.
#nav(3)

#pagebreak()
== Connections to Unity Gaming Services <deployment>

`GolfieEconomy.ccmu` under `Assets/_Project/Cloud/Economy` defines the native module. Unity 6.7 generates `PlayerEconomyClient` in its own assembly. `Golfie.Contracts` shares types between the module and client. Provider libraries stay on the server.

#diagram(477)[
  #at(0, 0, tag("On the player's device", blue))
  #for (x, title, note) in (
    (0, "IAccountService", [Sign in with Unity Authentication. Link an account for recovery.]),
    (165, "IEconomyService", [Use the installed rules for actions and price previews.]),
    (330, "UnitySaveService", [Submit durable batches. Adopt only confirmed results.]),
  ) {
    card(x, 18, 156, 95, blue, "Client service", title, note)
  }
  #down(408, 113, 40, c: lilac)
  #at(0, 129, tag("On Unity Cloud Code", lilac))
  #card(0, 153, 486, 67, lilac, "Authenticated player scope", "PlayerEconomy",
    [Cloud Code checks the player identity against the scope. The client can call only the functions exposed to players.])
  #down(243, 220, 19, c: lilac)
  #pill(0, 239, 486, 32, lilac, "Owner calls run in order within this player's scope")
  #for (x, c, label, name, note, provider, detail) in (
    (0, blue, "Rules", "RulesResolver", [Resolve assigned domains and retained rules.], "Remote Config", [Apply the right overrides for this player.]),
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
  Production builds exclude Editor tools and simulated purchases. The server decides which requests require integrity proof. Store provider credentials in UGS Secrets.
])

A Cloud Save Trigger forwards each changed online score to a service-only function. Sending absolute totals to a Best Score board makes repeat deliveries harmless.
#nav(4)

#pagebreak()
== Offline rounds and store purchases <proof>

Offline rewards and paid orders have separate proofs and retry records. A local completion claim cannot authorize a payment or make pending rewards spendable.

#diagram(460)[
  #at(0, 0, tag("Offline rounds", gold))
  #at(251, 0, tag("Store purchases", coral))
  #card(0, 22, 235, 90, gold, "Before disconnecting", "Bounded offline permit",
    [One permit covers six wins in seven days. It pins only course area, win reward and progression versions.])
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
  #card(0, 246, 235, 98, gold, "After reconnecting", "OpenSession",
    [Send compatible wins together. Check each claim against the permit, unused slots and current rules for that course.])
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
  A server permit bounds the possible award. A claim cannot prove that the ball reached the hole. Keep offline results out of competitive rankings and manual scorecards out of production builds.
])

A paid order that cannot be fulfilled stays unconfirmed. The server records the evidence privately. A Cloud Save Trigger gives operators the review reference.
#nav(5)

#pagebreak()
== Installing updates for offline play <installation>

The save service keeps immutable versions once per project and environment. Each account selects its own versions. Someone else using the same device can reuse installed content without inheriting another player's event.

#diagram(448)[
  #card(0, 0, 235, 84, blue, "On sign-in or refresh", "OpenSession",
    [Send installed version keys, the known progress revision and one eligible batch of offline claims, if available.])
  #card(251, 0, 235, 84, lilac, "Cloud Code", "Resolve the assignment",
    [Check claims against the assigned rules. Return the selected versions and only the missing definitions.])
  #rightward(235, 42, 16, c: lilac)
  #down(368, 84, 17, c: lilac)
  #pill(0, 101, 486, 34, gold, "Have any selected versions changed?")
  #down(117, 135, 17, c: mint)
  #down(368, 135, 17, c: blue)
  #card(0, 152, 235, 88, mint, "No", "Keep the installed rules",
    [Reuse the existing definitions and lookups. A new timestamp alone needs no economy file write or card rebuild.])
  #card(251, 152, 235, 88, blue, "Yes", "Prepare the changed versions",
    [Resolve required assets first. Store missing definitions separately from the account's frequently changing progress.])
  #down(368, 240, 18, c: blue)
  #card(251, 258, 235, 88, mint, "Ready", "Commit the selection",
    [Replace the account snapshot atomically. Adopt the new rules and update affected views. Keep active attempt terms.])
  #card(0, 258, 235, 88, coral, "Interrupted before commit", "Keep the previous selection",
    [A failed download or write leaves the complete installation available. Resume on the next authenticated sync.])
  #seg(251, 229, -13, 0, c: coral)
  #seg(238, 229, 0, 19, c: coral)
  #seg(238, 248, -121, 0, c: coral)
  #down(117, 248, 10, c: coral)
  #down(117, 346, 18, c: mint)
  #down(368, 346, 18, c: mint)
  #card(0, 364, 486, 84, mint, "Next launch in airplane mode", "Open the complete map",
    [Resolve committed versions from the app bundle and installed files. Restore progress and pending results before showing the map. A player without an account can practise with the included content.])
]

#strip(blue, "Example after an update", [
  The app ships with win rewards, core courses and a shop. An update changes only rewards and the shop. After a restart, the account reads those versions from disk and the unchanged courses from the app.
])

An app update may supply an installed version. Reuse it by key. Keep earlier versions referenced by another account or pending operation, even when a newer version exists.
#nav(6)
