#import "../common.typ": *

= Technical design <technical>

== Unity cloud services <cloud>

#table(
  columns: (auto, 1fr),
  [Service], [Use],
  [Authentication], [Anonymous sign-in, linked to Google Play Games so progress moves to a new phone. Names for the leaderboard.],
  [Remote Config], [Minimum app version, ad limits, prices and offers],
  [Economy], [Coins, diamonds, owned skins, Club upgrades and checking Google Play purchases],
  [Cloud Code], [Level rewards on every win, stickers and album pages, daily gift, ad rewards, and charges for boosters, Continues, Club upgrades, skins and coin bundles],
  [Cloud Save], [Best stars per level, XP and stickers, plus data the client may not write],
  [Cloud Content Delivery], [Skins and later levels as Addressables. The #level-count levels ship inside the app.],
  [Leaderboards], [XP, stars and stickers],
  [Analytics], [Shots, wins and losses per level, boosters, ads and purchases],
)

Unity IAP handles Google Play Billing, and LevelPlay handles ads.

== Rewards, purchases and cheating <security>

After a win the client sends the level, the number of shots and the stickers found. Cloud Code works out the stars, coins,
XP and diamonds from its own copy of the level rules, accepts each claim once, and updates the leaderboard. The client
cannot write balances, owned skins or scores. The existing `DailyReward` uses the device clock and has to switch to server
time.

A purchase is verified with Google by the Economy service and confirmed only after the server has granted it. A crash
cannot lose a purchase, and a receipt cannot be used twice.

== Offline play and updates <save>

Progress is saved on the device first and merged with Cloud Save, keeping the best result for each level. Offline, all
levels are playable and reward claims wait for a connection. Boosters, Continues and the shop need one.

At startup the app compares its version with Remote Config and asks for an update when it is too old. Each version loads
only the content made for it.

== Performance targets <budgets>

60 fps on a mid-range Android phone and at least 30 fps on one with 3 GB of RAM, up to 40 draw calls in a level, 350 MB of
memory, a 5 s cold start and 1 s to load the next level.
