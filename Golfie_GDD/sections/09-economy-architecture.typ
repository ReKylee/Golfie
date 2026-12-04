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
== Services in the offline game <wiring>

In the Editor and offline demo, `Bootstrap` wires three services into `ServiceProvider`.
On the first visit of the day, `HomeScreen` requests the gift if no hole is in progress. `CurrencyLabel` reads the balance from the save and updates when it changes.

#diagram(519)[
  #for (x, c, title, iface, impl, desc) in (
    (0, blue, "Read rules", "IConfigService", "ScriptableObjectConfigService",
      [Exposes Courses and Economy from separate bundled assets.]),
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
    [Checks the request against the rules and saved progress. Uses UTC for time limits.])
  #for (x, c, label, name, note) in (
    (0, blue, "Rules", "CourseCatalog and Economy", [The map and the authority read the same course and reward definitions.]),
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
  #pill(0, 476, 235, 36, blue, "PreferenceKey<T>")
  #pill(251, 476, 235, 36, lilac, "ProgressKey<T>")
]

#strip(mint, "Write access", [
  `SaveKeys` names the typed keys. `ISaveService.Save` accepts a `PreferenceKey<T>` such as volume. Only the transaction path writes `ProgressKey<T>` values such as coins, XP or ownership. The Editor's "Add 10 Coins" shortcut is excluded from player builds.
])
#nav(1)

#pagebreak()
== Courses, prices and rewards <catalog>

The map numbers holes in the order set in the Inspector. Tapping a `LevelNode` raises `levelChosen(course)`. Saved stars follow the course ID even if its hole number changes. Loading playable layouts by address, locally or through Cloud Content Delivery, is still planned.

#diagram(462)[
  #pill(0, 0, 229, 34, blue, "CourseConfig")
  #down(114, 34, 27, c: blue)
  #pill(257, 0, 229, 34, lilac, [EconomyConfig #arrow Economy])
  #seg(371, 34, 0, 14)
  #seg(243, 48, 128, 0)
  #seg(243, 48, 0, 350)
  #seg(243, 123, 14, 0)
  #for y in (261, 398) {
    seg(229, y, 28, 0)
    at(240, y - 3, circle(radius: 3pt, fill: wire))
  }
  #card(0, 61, 229, 124, blue, "Map order", [CourseCatalog #arrow #("Course[]")],
    [Each *Course* has a stable ID, a content address and a verification flag. *TryScore* checks moves left, coin pickups and sticker IDs against that course's limits and computes the stars earned.])
  #card(257, 61, 229, 124, mint, "Earnings", "WinRewards and Gift[]",
    [*XpRewards*, *CoinRewards* and *AlbumRewards* produce a *WinPayout*. *StickerSet* identifies new stickers and completed pages. One or more *Gift* entries define the daily cycle.])
  #card(0, 199, 229, 124, lilac, "Progression", "Progression and ClubUpgrades",
    [Saved XP maps to a *Rank* and level progress. The saved club tier selects a *ClubTier* with a price and aiming guide. The catalog defines the curve and tiers.])
  #card(257, 199, 229, 124, coral, "During a hole", "BoosterOffer and ContinueOffer",
    [Undo and Hole Magnet each have a price and free-use allowance. Continue defines the extra moves and the diamond cost by use. *AttemptState* tracks uses during play.])
  #card(0, 336, 229, 124, coral, "Shop", "ShopCatalog",
    [A purchase ID selects a *ShopOffer*. Its resource ID names a *Skin* or coins. *Currency* pairs a *CurrencyType* with an amount. The catalog also defines diamond packs and *TimedOffer* values.])
  #card(257, 336, 229, 124, gold, "Advertising", "AdPolicy",
    [Defines placement limits and rewards. An ad policy cannot confirm an ad view. A future server callback must verify the event before granting its reward.])
]

#strip(coral, "Buying a skin", [
  If a player buys a skin through one offer, `Buy` rejects a second offer for the same skin before charging them. The offer ID selects the price. The skin ID determines ownership. Coin bundles can be bought repeatedly.
])
#strip(mint, "Course progress", [
  `save.Progress(course)` returns a read-only `CourseProgress`. A first clear with two stars, two pickups and one new sticker pays *#(T.star-coins.at(1) + 2 * T.coins-per-pickup) coins* and *#win-xp(2, first: true, stickers: 1) XP*. A one-star replay leaves `SaveKeys.Course(id).BestStars` untouched. A new sticker updates the shared album.
])
#nav(2)

#pagebreak()
== Transaction decisions and retries <decision>

`EconomyRequests` gives each new command an ID and includes the rules version and last saved revision. The left column follows a successful request. The branches on the right leave the save unchanged.

#diagram(463)[
  #for (i, c, title, note, outcome, reason) in (
    (0, blue, "Check the command", [Validate the action and fields. Hash the request with the player ID. Load the last receipt and relevant keys.], "Invalid", [Malformed commands stop before the save is read.]),
    (1, gold, "Compare ID and revision", [The expected revision must still be current. The new command must have a fresh request ID.], "Replay or Conflict", [Return the last receipt if its ID and hash match. Otherwise return Conflict.]),
    (2, gold, "Check attempt, version and proof", [Match the active attempt and applicable rules version. Ask IEconomyVerifier to verify the command.], "Failed check", [Wrong attempt #arrow Rejected\
      Wrong version #arrow RulesChanged\
      Failed proof #arrow Unverified]),
    (3, lilac, "Evaluate against saved progress", [Check eligibility and affordability. Compute the payout or cost and collect only changed keys.], "Rejected", [Examples include insufficient coins, an owned skin or a gift already claimed today.]),
    (4, mint, "Commit against the revision", [TryCommitAsync writes the changes together with the next revision and the new receipt.], "Concurrent update", [Read the latest receipt again. Return the matching result or Conflict.]),
  ) {
    let y = 86 * i
    rect-node(0, y, 266, 68, c, stack(spacing: 7pt, face(str(i + 1) + "    " + title, c: c), note))
    rightward(266, y + 34, 22)
    rect-node(288, y, 198, 68, wire, stack(spacing: 7pt, face(outcome, c: gold, size: 10.5pt), reason))
    down(133, y + 68, 18, c: c)
  }
  #pill(0, 430, 266, 32, mint, "Return EconomyReceipt with status Applied")
]

#strip(mint, "Day 1 on the map", [
  When `HomeScreen` initializes, `DailyRewardPopup` creates one `DailyRewardTile` per scheduled gift. The first claim credits *#daily-gift.first() coins* by default. The save records the balance, streak, claim date and receipt. After the map reveal, the popup highlights the saved day. It reuses all tiles on each opening and scrolls if they fill more than three rows. Previewing grants nothing.
])

*Starting a hole.* `Begin` and `AttemptState` identify the course by ID alone. The catalog builds one dictionary from the ordered array. A single lookup gives the authority the course and its predecessor, if any. The first hole is open. Clearing a hole unlocks the next one. Cleared holes stay playable.

*Lost reply.* Retry the same command with the same ID and expected revision. If it was the last command saved, the receipt includes its balance changes, `AttemptState` and any `WinPayout`. If another action has since changed the save, refresh the account after `Conflict`.
#nav(3)

#pagebreak()
== Planned connections to Unity Gaming Services <deployment>

The online game would keep the client interfaces and run `EconomyAuthority` in Cloud Code. Solid outlines show existing library code. Dashed outlines show connections still to build.

#diagram(477)[
  #at(0, 0, tag("On the player's device", blue))
  #for (x, title, note) in (
    (0, "IConfigService", [Fetch the matching course and economy definitions. Keep the bundled pair for offline play.]),
    (165, "IEconomyService", [Send the command and fresh proof to an authenticated Cloud Code endpoint.]),
    (330, "ISaveService", [Cache confirmed account values. Apply each revision once. Reload if a revision is missing.]),
  ) {
    card(x, 18, 156, 95, blue, "Online client", title, note, future: true)
  }
  #down(243, 113, 40, c: lilac)
  #at(0, 129, tag("On the server", lilac))
  #card(0, 153, 486, 67, lilac, "Planned UGS host", "Authentication and Cloud Code",
    [Take the player, project and environment from the authenticated context. Supply server UTC, the approved rules, the verifier and a save adapter scoped to this invocation.], future: true)
  #down(243, 220, 19, c: lilac)
  #pill(0, 239, 486, 32, lilac, "EconomyAuthority.ExecuteAsync")
  #for (x, c, label, name, note, provider, detail) in (
    (0, blue, "Rules reader", "EconomyReader", [FromJson validates both definitions together.], "Remote Config", [Publish both under one rules version. Keep the versions active attempts need.]),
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
  The adapter submits changed keys in one protected batch with a write lock on the existing `eco_v2_receipt`. The lock prevents competing workers from overwriting each other. Return the receipt to the client and refresh its cache from confirmed data.
])

An offline PlayerPrefs flush is best effort. Never promote local balances, receipts or ownership into an online account. See @security for the release requirements.
#nav(4)

#pagebreak()
== Verifying game actions and store purchases <proof>

Spending diamonds on a skin uses the game rules. Buying diamonds with real money requires proof of payment from the store. The Google Play adapters are replaceable and have no live connection. Dashed outlines show missing integrations.

#diagram(460)[
  #at(0, 0, tag("Game actions and virtual purchases", gold))
  #at(251, 0, tag("Store purchases", coral))
  #card(0, 22, 235, 90, gold, "Authority calls", "IEconomyVerifier",
    [Inputs include the authenticated player, command, request hash, attempt and fresh proof. A retry can refresh proof without changing the command.])
  #card(251, 22, 235, 90, coral, "Planned IAP integration", "Unity IAP pending order",
    [Send provider evidence for the signed-in account. A transaction ID alone cannot prove payment. Leave the order unconfirmed until fulfillment.], future: true)
  #down(117, 112, 18, c: gold)
  #down(368, 112, 18, c: coral)
  #card(0, 130, 235, 98, gold, "Google Play implementation", "PlayIntegrityVerifier",
    [Checks a fresh verdict bound to the request hash, package, signing certificate and app version. Requires a recognized app, a license and device integrity.])
  #card(251, 130, 235, 98, coral, "Store verification", "GooglePlayPurchases",
    [Implements *IPurchaseVerifier*. Checks the token with Google and matches the paid product and quantity to the signed-in account.])
  #down(117, 228, 18, c: gold)
  #down(368, 228, 18, c: coral)
  #card(0, 246, 235, 98, gold, "Gameplay implementation needed", "IGameplayVerifier",
    [Required for Win, Undo, Hole Magnet and Continue. Verify evidence against the attempt history and match its digest to the command. App integrity alone cannot prove a shot.], future: true)
  #card(251, 246, 235, 98, coral, "Verified result", "VerifiedPurchase",
    [Binds provider, purchase key, player and product. The Google adapter hashes the purchase token for the key. Verification grants no inventory.])
  #down(117, 344, 18, c: gold)
  #down(368, 344, 18, c: coral)
  #card(0, 362, 235, 98, mint, "Decision", "Resume the transaction",
    [Online play requires fresh proof and a course marked `Verified`. All bundled courses remain provisional. Begin, Abandon, Buy, Upgrade and DailyGift need no gameplay digest.])
  #card(251, 362, 235, 98, mint, "Planned fulfillment", [Reserve #arrow grant #arrow confirm],
    [Record the provider and purchase key across accounts. Save the catalog grant before confirming the order. If confirmation fails, retry it without granting again.], future: true)
]

#strip(gold, "Rewarded ads", [
  The backend would verify the signature on each LevelPlay callback and check the placement limits. A repeated event ID must never pay twice.
])

Production builds remain blocked until the authenticated client is connected. The backend also needs a way to reconcile refunds and revoked purchases.
#link("https://github.com/ReKylee/Golfie/blob/7c09da9ac148ea19b17c6791a61d79a971d8bf38/Cloud/README.md")[Backend integration checklist]
#nav(5)
