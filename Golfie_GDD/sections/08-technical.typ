#import "../common.typ": *

#pagebreak(weak: true)
= Technical design <technical>

== Online services <cloud>

The map opens from the device. Unity Authentication signs in anonymously in the background. A player can link a Unity Player Account for recovery on another device. Linking keeps the same player ID. Switching accounts restores the selected player's own progress, pending operations and assigned rules.

#table(
  columns: (auto, 1fr),
  [Service], [Responsibility],
  [Remote Config], [Keep a version and optional deadline in each domain, ability, course area or shop. A Game Override replaces the value for an audience and time window.],
  [Cloud Code], [Resolve the player's assignment, check eligibility and calculate changes. Only the server can award progress or spend currency.],
  [Cloud Save], [Store protected balances, progress, attempts, authorizations and receipts. The owner can read these records. Trusted services write them.],
  [Triggers], [Forward changed competitive totals to Leaderboards and flag private purchase reviews for operators.],
  [Unity IAP], [Fetch localized prices, open checkout and recover interrupted orders. Confirm delivery after the server records the grant.],
  [LevelPlay], [Request eligible placements. A verified server callback must precede any rewarded grant.],
  [Analytics], [With consent, record assignments and confirmed actions. Keep receipts, access tokens and credentials out of events.],
  [Addressables], [Keep core assets local. Remote event groups need Cloud Content Delivery (CCD) billing, a bucket and a verified release.],
)

== Rewards, purchases and cheating <security>

The generated `PlayerEconomyClient` calls the native Cloud Code module in the authenticated
#link("https://docs.unity.com/en-us/cloud-code/3.1.0/modules/stateful-cloud-code/state-scopes")[player scope].
The server checks the owner and handles commands for one account in order. A protected transaction writes the changes, revision and retry result together (@decision). The client never submits a replacement balance.

*Course results.* Bind each attempt to an account, a course and the accepted rules. Check moves, pickups, stickers and ability costs before paying a win. These checks limit a fraudulent claim but cannot establish that the ball reached the hole. Playable courses, the Club guide and trustworthy completion evidence remain development work.

*App integrity.* Require request-bound #link("https://developer.android.com/google/play/integrity/standard")[Play Integrity] proof for production mutations. The module identifies the isolated development environment from the execution context. A client or promotional setting cannot waive the proof requirement. Google must verify real payments in every environment.

*Provider callbacks.* A client animation or SDK callback cannot authorize a grant. Production needs authenticated ingress for #link("https://docs.unity.com/en-us/grow/levelplay/platform/settings/server-to-server-callback")[LevelPlay rewards] and #link("https://developer.android.com/google/play/billing/rtdn-reference")[Google Play notifications]. Verify the provider evidence and apply each outcome once. Reverse only an identifiable entitlement still held by the account. Keep ambiguous or spent purchases for private review.

#pagebreak()
== Offline play and updates <save>

A player without a saved account can practise with the included content. Signing in during a practice round leaves that round in practice. Returning players see their last complete installation and confirmed progress before the game contacts Unity. No connection is needed to restore these.

#table(
  columns: (1.05fr, 2fr),
  [Situation], [Player outcome],
  [Before disconnection], [Cloud Code issues a permit for up to six wins in seven days. It records eligible courses and the applicable area, payout and progression versions.],
  [Win offline], [Save the course result, command ID, permit and slot on the device. Show pending rewards separately. They cannot fund purchases or unlock another rewarded course.],
  [Permit unavailable or full], [Keep practice available. Spending, paid abilities, Continues, gifts, ads and checkout require a connection.],
  [Reconnect after a shop sale or a change in another area], [The unrelated change leaves the claim eligible. Check the account, expiry, unused slot and original result.],
  [Course, win or progression rules changed], [Decline affected claims. An expired applicable event or permit also ends eligibility. Explain the result and preserve unresolved evidence.],
  [Accepted result], [Apply Coins, XP, best stars, stickers and any album reward once. Competitive totals stay unchanged.],
)

The game estimates deadlines using server time and elapsed time while running. After a restart the device clock can guide presentation only. A new event needs a server assignment. End sales at their known deadlines and preserve owned items. An ongoing online attempt keeps the terms it started with.

== Designer workflow

Open *Services > Golfie*, choose the environment and compare local resources with deployed values. Change the version on the domain being edited. Preview payouts and check native assets and references. Retain earlier terms before activating new ones. Review incoming changes before replacing local files.

Use #link("https://docs.unity.com/en-us/remote-config/templates")[Unity Remote Config Templates] for JSON values. The Editor checks references across resources. A #link("https://docs.unity.com/en-us/services/solutions/seasonal-events")[Game Override] can change the shop and win rewards together. Separate keys allow events to overlap. Unity resolves competing overrides for a key by priority.

Publish required assets first. Publish base values in *Deployment* and individual campaigns in *Events*. The Editor retains earlier terms before activation. Players receive changes on their next sync. An open game refreshes at a known expiry, on reconnect or after 30 minutes in the background. @installation shows how updates reach offline play.

== Performance targets <budgets>

Target 60 fps on midrange Android phones and at least 30 fps on a 3 GB device. Budget 350 MB of memory, 40 draw calls in a level, 5 seconds for cold startup and 1 second between levels. Keep shots local. Reuse shop cards, pooled coin meshes and atlas textures. Measure on hardware after a change to the player build.
