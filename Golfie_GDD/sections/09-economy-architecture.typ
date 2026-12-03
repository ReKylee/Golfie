#import "../common.typ": ctp, T, win-xp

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
    (<deployment>, "UGS"), (<proof>, "Verification"))
  grid(columns: (1fr, 1fr, 1.2fr, 0.7fr, 1.2fr),
    ..tabs.enumerate().map(((j, pair)) => link(pair.at(0),
      tag("0" + str(j + 1) + "   " + pair.at(1), if j + 1 == i { mint } else { muted }))))
}

#pagebreak(weak: true)
= Economy architecture <architecture>
#set par(justify: false)
== Who owns the rules, the actions and the save? <wiring>

In the Editor and offline demo, `Bootstrap` wires three services into `ServiceProvider`.
The map uses all three. A currency label only reads the save and listens for changes.

#diagram(519)[
  #for (x, c, title, iface, impl, desc) in (
    (0, blue, "Read rules", "IConfigService", "ScriptableObjectConfigService",
      [Exposes the shared Economy inside the bundled EconomyConfig asset.]),
    (165, lilac, "Submit actions", "IEconomyService", "LocalEconomyService",
      [Forwards an EconomyRequest to the authority and returns its EconomyReceipt.]),
    (330, mint, "Read progress", "ISaveService", "PlayerPrefsSaveService",
      [Loads typed keys, stages preferences and raises ProgressChanged after a commit.]),
  ) {
    at(x, 0, tag(title, c))
    pill(x, 20, 156, 33, c, iface)
    down(x + 78, 53, 18, c: c)
    card(x, 71, 156, 101, c, "Implemented by", impl, desc, size: 9.6pt)
  }
  #down(243, 172, 25, c: lilac)
  #card(0, 197, 486, 65, lilac, "Local service calls", "EconomyAuthority.ExecuteAsync",
    [Uses the three dependencies below and a UTC clock to decide which keys may change.])
  #for (x, c, label, name, note) in (
    (0, blue, "Rules", "Economy", [The same definition exposed to the UI. It holds no player balances.]),
    (165, gold, "Proof", "IEconomyVerifier", [The local DemoVerifier accepts every claim. It cannot prove a win.]),
    (330, mint, "Commit", "ITransactionSaveService", [The same PlayerPrefsSaveService instance writes progress and the receipt.]),
  ) {
    down(x + 78, 262, 21, c: c)
    card(x, 283, 156, 98, c, label, name, note, size: 10pt)
  }
  #at(0, 402, tag("Both save interfaces extend a shared read contract", mint))
  #pill(0, 423, 486, 33, mint, "ISaveReader.Load<T>(SaveKey<T>)")
  #down(117, 456, 20, c: mint)
  #down(368, 456, 20, c: mint)
  #pill(0, 476, 235, 36, blue, "PreferenceKey<T>   ·   settings")
  #pill(251, 476, 235, 36, lilac, "ProgressKey<T>   ·   economy")
]

#strip(mint, "One owner of player data", [
  `SaveKeys` names the typed keys. `ISaveService.Save` accepts a `PreferenceKey<T>` such as volume. Only the transaction path writes `ProgressKey<T>` values such as coins, XP or ownership. The Editor's “Add 10 Coins” shortcut is excluded from player builds.
])
#nav(1)

#pagebreak()
== What is inside the shared catalog? <catalog>

`EconomyConfig` is the Unity authoring asset. It contains one serializable C\# definition.
The branches below group that definition's fields by purpose. Each bold name is a type in the code.

#diagram(462)[
  #pill(30, 0, 188, 34, blue, "EconomyConfig")
  #rightward(218, 17, 50, c: blue)
  #pill(268, 0, 188, 34, blue, "Economy  ·  Version")
  #seg(362, 34, 0, 14)
  #seg(243, 48, 119, 0)
  #seg(243, 48, 0, 350)
  #for y in (123, 261, 398) {
    seg(229, y, 28, 0)
    at(240, y - 3, circle(radius: 3pt, fill: wire))
  }
  #card(0, 61, 229, 124, blue, "Courses", "CourseRules[]",
    [Move limits, star thresholds, coin pickups and sticker positions for each course.\
    `CoursesVerified` is false while those limits are provisional.])
  #card(257, 61, 229, 124, mint, "Earnings", "WinRewards  ·  Gift[]",
    [*XpRewards*, *CoinRewards* and *AlbumRewards* produce a *WinPayout*. *StickerSet* identifies new stickers and completed pages. Seven *Gift* entries define the daily cycle.])
  #card(0, 199, 229, 124, lilac, "Progression", "Progression  ·  ClubUpgrades",
    [Saved XP maps to a *Rank* and level progress. The saved club tier selects a *ClubTier* with a price and aiming guide. The catalog defines the curve and tiers.])
  #card(257, 199, 229, 124, coral, "During a hole", "BoosterOffer  ·  ContinueOffer",
    [Undo and Hole Magnet each have a price and free-use allowance. Continue defines the extra moves and the diamond cost by use. *AttemptState* tracks uses during play.])
  #card(0, 336, 229, 124, coral, "Shop", "ShopCatalog",
    [A purchase ID selects a *ShopOffer*. Its resource ID names a *Skin* or coins. *Currency* pairs a *CurrencyType* with an amount. The catalog also defines diamond packs and *TimedOffer* values.])
  #card(257, 336, 229, 124, gold, "Advertising", "AdPolicy",
    [Defines placement limits and rewards. An ad policy cannot confirm an ad view. A future server callback must verify the event before granting its reward.])
]

#strip(coral, "Why a purchase ID differs from a resource ID", [
  Two offers can point to the same skin. `Buy` looks up the offer price and checks ownership by skin ID before spending. A coin bundle credits a quantity and can be bought again.
])
#strip(mint, "Worked example   /   a first clear", [
  Two stars, two coin pickups and one new sticker pay *#(T.star-coins.at(1) + 2 * T.coins-per-pickup) coins* and *#win-xp(2, first: true, stickers: 1) XP*. The authority saves the best stars and merges the sticker into the existing set. A replay cannot earn the same first-clear or new-sticker bonus.
])
#nav(2)

#pagebreak()
== How does one action change a balance? <decision>

`EconomyRequests` builds the command from the current rules and last receipt.
Follow the left column down. Each exit on the right finishes without a new grant.

#diagram(463)[
  #for (i, c, title, note, outcome, reason) in (
    (0, blue, "Check the command", [Validate the action and fields. Hash the request with the player ID. Load the last receipt and relevant keys.], "Invalid", [Malformed commands stop before the save is read.]),
    (1, gold, "Compare ID and revision", [The expected revision must still be current. The new command must have a fresh request ID.], "Replay or Conflict", [Latest ID and hash match? Return its receipt. Otherwise a stale or reused ID conflicts.]),
    (2, gold, "Check attempt, version and proof", [Match the active attempt and applicable rules version. Ask IEconomyVerifier to verify the command.], "No authorization", [Wrong attempt → Rejected. Wrong rules → RulesChanged. Missing required proof → Unverified.]),
    (3, lilac, "Evaluate against saved progress", [Check eligibility and affordability. Compute the payout or cost and collect only changed keys.], "Rejected", [Examples include insufficient coins, an owned skin or a gift already claimed today.]),
    (4, mint, "Commit against the revision", [TryCommitAsync writes the changes together with the next revision and the new receipt.], "Another writer won", [Read the latest receipt again. Return the matching result or Conflict.]),
  ) {
    let y = 86 * i
    rect-node(0, y, 266, 68, c, stack(spacing: 7pt, face(str(i + 1) + "    " + title, c: c), note))
    rightward(266, y + 34, 22)
    rect-node(288, y, 198, 68, wire, stack(spacing: 7pt, face(outcome, c: gold, size: 10.5pt), reason))
    down(133, y + 68, 18, c: c)
  }
  #pill(0, 430, 266, 32, mint, "Applied   →   return EconomyReceipt")
]

#strip(mint, "Worked example   /   the first daily gift", [
  On a fresh save, `HomeScreen` requests `DailyGift`. The authority checks UTC and credits the day-one coins. The save updates the balance, streak, last claim day and receipt. `ProgressChanged` refreshes the wallet. After the map reveal, `DailyReward` and `RewardDay` display the saved streak. Previewing the popup never grants a gift.
])

The receipt carries the active `AttemptState`, balance changes and any `WinPayout`. Only the latest request can return a saved result. After a conflict, refresh confirmed progress before deciding whether to act again.
#nav(3)

#pagebreak()
== Where would Unity Gaming Services connect? <deployment>

The proposed online path keeps the three client interfaces. Cloud Code assembles the authority’s dependencies and runs it on the server.
*Solid frames* identify existing library code. *Dashed frames* identify integrations still to build.

#diagram(477)[
  #at(0, 0, tag("Player's device  /  display and input", blue))
  #for (x, title, note) in (
    (0, "IConfigService", [Fetch a published catalog for display. Keep the bundled asset for offline play.]),
    (165, "IEconomyService", [Send the command and fresh proof to an authenticated Cloud Code endpoint.]),
    (330, "ISaveService", [Cache confirmed account values. Apply a revision once. Refresh on gaps.]),
  ) {
    card(x, 18, 156, 95, blue, "Online client", title, note, future: true)
  }
  #down(243, 113, 40, c: lilac)
  #at(0, 129, tag("Server  /  trusted decisions", lilac))
  #card(0, 153, 486, 67, lilac, "UGS host  ·  planned", "Authentication  +  Cloud Code",
    [Take the player, project and environment from the authenticated context. Supply server UTC, the approved rules, the verifier and a save adapter scoped to this invocation.], future: true)
  #down(243, 220, 19, c: lilac)
  #pill(0, 239, 486, 32, lilac, "EconomyAuthority   ·   shared decision logic")
  #for (x, c, label, name, note, provider, detail) in (
    (0, blue, "Host loads rules via", "EconomyReader", [FromJson validates the server's Economy definition.], "Remote Config", [Publish approved versions. Retain the rules needed by active attempts.]),
    (165, gold, "Proof contract", "IEconomyVerifier", [The host chooses an approved verifier for the platform.], "Evidence providers", [Connect app and gameplay checks. Reject missing or invalid evidence.]),
    (330, mint, "Transaction adapter", "CloudSaveTransactions", [Implements ITransactionSaveService for protected data.], "Cloud Save", [Provision each account once. Deny client writes to progress and scores.]),
  ) {
    down(x + 78, 271, 18, c: c)
    card(x, 289, 156, 81, c, label, name, note, size: 10pt)
    down(x + 78, 370, 18, c: c)
    card(x, 388, 156, 89, c, "Connect to", provider, detail, future: true)
  }
]

#strip(mint, "Commit and return", [
  The adapter submits changed keys in one protected batch with a write lock on the existing `eco_receipt`. The lock prevents competing workers from overwriting each other. Return the receipt to the client and refresh its cache from confirmed data.
])

An offline PlayerPrefs flush is best effort. Never promote local balances, receipts or ownership into an online account. See @security for the release requirements.
#nav(4)

#pagebreak()
== What does each verifier prove? <proof>

The .NET library contains two independent verification paths. Neither is connected to a live service.
The Google Play adapters are replaceable. Dashed frames mark missing integrations.

#diagram(460)[
  #at(0, 0, tag("01   Game actions  /  includes virtual Buy", gold))
  #at(251, 0, tag("02   Store orders  /  real money", coral))
  #card(0, 22, 235, 90, gold, "Authority calls", "IEconomyVerifier",
    [Inputs include the authenticated player, command, request hash, attempt and fresh proof. A retry can refresh proof without changing the command.])
  #card(251, 22, 235, 90, coral, "Client and backend  ·  planned", "Unity IAP pending order",
    [Send provider evidence for the signed-in account. A transaction ID alone cannot prove payment. Leave the order unconfirmed until fulfillment.], future: true)
  #down(117, 112, 18, c: gold)
  #down(368, 112, 18, c: coral)
  #card(0, 130, 235, 98, gold, "Google Play implementation", "PlayIntegrityVerifier",
    [Checks a fresh verdict bound to the request hash, package, signing certificate and app version. Requires a recognized app, a license and device integrity.])
  #card(251, 130, 235, 98, coral, "Google Play implementation", "IPurchaseVerifier  →  GooglePlayPurchases",
    [Checks a one-time purchase token with Google. Requires a completed payment, expected product and quantity, and matching account binding.], size: 10pt)
  #down(117, 228, 18, c: gold)
  #down(368, 228, 18, c: coral)
  #card(0, 246, 235, 98, gold, "Gameplay implementation needed", "IGameplayVerifier",
    [Required for Win, Undo, Hole Magnet and Continue. Verify evidence against the attempt history and match its digest to the command. App integrity alone cannot prove a shot.], future: true)
  #card(251, 246, 235, 98, coral, "Verified result", "VerifiedPurchase",
    [Binds provider, purchase key, player and product. The Google adapter hashes the purchase token for the key. Verification grants no inventory.])
  #down(117, 344, 18, c: gold)
  #down(368, 344, 18, c: coral)
  #card(0, 362, 235, 98, mint, "Decision", "Resume the transaction",
    [Only verified actions reach evaluation. Begin, Abandon, Buy, Upgrade and DailyGift need no gameplay digest. Provisional course rules still block online starts.])
  #card(251, 362, 235, 98, mint, "Fulfillment  ·  planned", "Record once  →  grant  →  confirm",
    [Reserve the provider and purchase key across accounts. Resolve the catalog grant, save it durably, then confirm the order. Recover interrupted grants and confirmations.], future: true)
]

#strip(gold, "A third path   /   rewarded ads", [
  Planned LevelPlay callback → verify the signed event and placement limits → grant once per event ID. Neither an app verdict nor a store receipt proves an ad was completed.
])

*Before release.* Connect and test the online host, gameplay evidence, store fulfillment and refund handling. The demo verifier is excluded from production.
#link("https://github.com/ReKylee/Golfie/blob/7c09da9ac148ea19b17c6791a61d79a971d8bf38/Cloud/README.md")[Backend integration checklist and source references ↗]
#nav(5)
