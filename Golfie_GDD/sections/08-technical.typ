#import "../common.typ": *

= Technical design <technical>

== Planned Unity services <cloud>

#link("https://docs.unity.com/en-us/economy")[Unity Economy] closed enrollment for new projects on 8 September 2026. Golfie's online design uses the following services.

#table(
  columns: (auto, 1fr),
  [Service], [Use],
  [Authentication], [Start anonymously. Link a supported sign-in provider to recover the same Unity account.],
  [Remote Config], [Minimum app version and versioned rules for rewards, ad limits, prices and offers],
  [Cloud Code], [Verify attempts, determine eligibility, charge purchases and grant rewards using server rules and UTC.],
  [Cloud Save], [Protected balances, inventory, active attempts, progress and transaction receipts],
  [Cloud Content Delivery], [Skins and later levels as Addressables. The #level-count levels ship inside the app.],
  [Leaderboards], [Server-confirmed XP, stars and stickers under the player's display name],
  [Analytics], [Shots, wins and losses per level, boosters, ads and purchases],
)

== Rewards, purchases and cheating <security>

@architecture maps the shared interfaces, transaction flow and planned UGS connections. In the offline demo, PlayerPrefs batches changed settings and economy keys with the latest receipt in one flush. An interrupted save may be incomplete. Players can edit memory, the app and local saves. Never import demo progress into online accounts.

*Online transactions.* Cloud Code takes the player ID from Authentication and the price from the offer. Skin ownership follows the skin ID across offers. Each action has a request ID, rules version and expected account revision. Retries reuse the ID and payload. Commit the debit, grant, next revision and receipt in one #link("https://docs.unity.com/en-us/oas-cloud-save-data-admin/1.0.0")[protected batch] with a #link("https://docs.unity.com/en-us/cloud-save/concepts/write-locks")[write lock] on the existing revision. An identical retry of the latest request returns its receipt. Reject stale requests and refresh the account. #link("https://docs.unity.com/en-us/cloud-code/server-access-control")[Block client writes] to protected state and scores.

*Level wins.* Bind each attempt to the player, course and rules version. Track booster and Continue use. Before paying out, #link("https://docs.unity.com/en-us/cloud-code/cheat-prevention")[verify the win], including moves and pickups, against the course rules. The prototype checks limits but cannot prove the ball reached the hole. Online rewards require a trusted verifier. Replaying a level starts a fresh attempt.

*App integrity.* The server selects an approved verifier for each platform and checks fresh proof bound to the request. Reject sensitive actions if proof is missing or invalid. #link("https://developer.android.com/google/play/integrity/standard")[Play Integrity] is one option. App or device checks cannot prove a win or payment.

*Daily gifts and ads.* Allow one gift per account per UTC day. Verify each #link("https://docs.unity.com/en-us/grow/levelplay/platform/settings/server-to-server-callback")[LevelPlay server callback] and grant its reward once per event ID, subject to the placement limits.

*Store purchases.* The backend #link("https://docs.unity.com/en-us/iap/receipt-validation")[verifies store evidence], payment and account binding. Map the verified store product to the shared offer catalog. Grant once across all accounts using the store and its verified purchase identity, such as a #link("https://developer.android.com/google/play/billing/security")[Google Play purchase token]. #link("https://docs.unity.com/en-us/iap/purchases")[Confirm the Unity IAP order] after saving the grant. A client transaction ID alone cannot prove payment.

== Offline play and updates <save>

In the online release, downloaded courses remain playable offline. Queue attempt evidence under its original ID and show rewards as pending until verified. Daily gifts, rewarded ads, paid boosters, Continues and the shop require a connection. Check the minimum version at startup and load only compatible content.

== Performance targets <budgets>

60 fps on a mid-range Android phone and at least 30 fps on one with 3 GB of RAM, up to 40 draw calls in a level, 350 MB of
memory, a 5 s cold start and 1 s to load the next level.
