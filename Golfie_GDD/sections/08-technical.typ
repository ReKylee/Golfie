#import "../common.typ": *

= Technical design <technical>

== Online services <cloud>

Golfie uses Unity Gaming Services for identity, critical player data and trusted economy execution. Unity Remote Config owns independently versioned rules and catalogs. An EconomyManifest pins those resources, which compose the shared EconomyDefinition. EconomyConfig is a native ScriptableObject with bundled defaults and the player's latest assigned snapshot; its lookups come from the shared EconomyIndex. Native course content and Addressables assets supply the playable scenes and visuals.

#table(
  columns: (auto, 1fr),
  [Service], [Use],
  [Authentication], [Start anonymously and link a Unity Player Account for recovery. The authenticated player ID identifies the save.],
  [Cloud Code], [Validate gameplay commands, calculate spending and rewards, verify store evidence and commit protected player data.],
  [Cloud Save], [Player-readable protected balances, ownership, attempts, progress and deduplication records. The app reads these directly through ISaveService.],
  [Remote Config], [Select an immutable manifest and its exact domain resources. Game Overrides assign A/B variants through the active version pointer.],
  [Unity IAP], [Fetch the store's price, open checkout, recover pending orders and confirm delivery after the verified grant.],
  [Analytics], [Opt-in session reporting, confirmed economy events and assignment identifiers for experiment analysis.],
  [Cloud Content Delivery], [Delivery activation is deferred pending billing and bucket setup. Core content stays local; future event assets use native remote Addressables groups.],
  [Leaderboards], [Planned rankings based on server-confirmed XP, stars and stickers.],
)

== Rewards, purchases and cheating <security>

@architecture maps service ownership and transaction flow. Local settings stay in PlayerPrefs through ISettingsService. ISaveService owns the confirmed account cache and pending commands. The cache helps the game open offline; it never authorizes a cloud reward.

*Online transactions.* The native `.ccmu` module generates `PlayerEconomyClient`, which calls `PlayerEconomy` in the authenticated #link("https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/state-scopes")[player scope]. `Access.Player` enforces scope ownership; each entry also checks that the execution identity matches the scope. Calls for one account run in order. Scheduled and administrative functions retain #link("https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/function-access-control")[service-only access]. Cloud Save owns durable wallet data.

Each batch has a stable ID, payload hash and expected revision. The server returns a recorded result for an identical retry. It commits changed values, the next revision and the deduplication record in one protected batch. A conflict requires a refresh. #link("https://docs.unity.com/en-us/cloud-save/concepts/player-data")[Protected player data] allows the owning player to read while reserving writes for trusted services.

*Level wins.* Bind an attempt to the authenticated player, course and rules version. Validate moves, pickups, sticker bounds and booster use before computing a payout. These checks cannot prove that a ball reached the hole. Remote Config controls course approval. Playable layouts and trustworthy completion validation remain release work. Manual result controls exist only in Editor and development builds and use the same Cloud Code checks.

*App integrity.* Android commands and checkout requests include fresh #link("https://developer.android.com/google/play/integrity/standard")[Play Integrity] proof bound to the request. Cloud Code checks the package, certificate, allowed app version, license and device verdict. Only the trusted development environment may disable this proof through its Remote Config policy for Editor and service tests. Other environments always require it. Purchase-provider checks and course approval remain enforced. App integrity does not prove a gameplay result or payment.

*Daily gifts and ads.* Gifts use server UTC and permit one claim per account per day. Rewarded ads remain planned; a trusted #link("https://docs.unity.com/en-us/grow/levelplay/platform/settings/server-to-server-callback")[LevelPlay callback] must be verified and deduplicated before an ad grants value.

*Store purchases.* Cloud Code authorizes one checkout flow for at most 15 minutes, ending no later than the sale. Google Play binds the payment to the account and flow. Verify that the order was created during this window, or that its exact pending token was recorded while authorization was valid. Consume authorization and save the grant and token receipt atomically before #link("https://docs.unity.com/en-us/iap/purchases")[confirming the Unity IAP order]. Interrupted delivery retries the same purchase. Paid orders rejected by delivery remain unconfirmed and expose a review reference.

== Offline play and updates <save>

An online session can issue a bounded offline permit. The device stores each completed offline round with its permit, slot and original command ID. Rewards remain pending until Cloud Code accepts the batch. Daily gifts, paid boosters, Continues and checkout require a connection. Local clocks and balances cannot create value.

A published manifest and its domain resources cannot change. Keep them available while attempts, offline permits or unresolved purchases can still refer to them. Pending payment resolution can outlast an offline permit. The server resolves those versions from trusted state; new actions use the player's current assignment. The structured economy Editor validates the shared model, publishes changed resources and their manifest, then activates the version. Pulling remote values requires a preview before local replacement. Minimum app version enforcement belongs to release policy.

== Designer and service tools

The economy Editor uses searchable catalog cards with native asset previews and selected item details. Grants, prices,
windows and manifest references edit the canonical Remote Config types. Progression, reward and Club charts preview the
same shared arithmetic used by the server. Publication rejects missing content as well as invalid economic references.

An Editor-only service window exposes the current identity, confirmed save, pending-command status and native store
availability. It uses the existing service interfaces for sign-in and synchronization. Local purchase tests run the
isolated native-order fixtures through Unity Test Runner and cannot grant cloud value or enable Analytics consent.

== Performance targets <budgets>

60 fps on a mid-range Android phone and at least 30 fps on one with 3 GB of RAM, up to 40 draw calls in a level, 350 MB of
memory, a 5 s cold start and 1 s to load the next level. Economy requests batch queued commands and send changed keys together. Individual shots stay on the device.
