#import "../common.typ": *

= Shop and ads <monetisation>

== Shop <shop>

The shop opens from the level map and sells skins, Club upgrades (@club), currency packs and special offers. Boosters
are bought during a level.

#table(
  columns: (auto, 1fr, 1fr, 1fr, 1fr),
  [Skins], [Common], [Rare], [Epic], [Legendary],
  ..("Ball", "Club").map(slot => (
    [#slot],
    ..skins.filter(s => s.slot == slot).map(s => [#s.count at #fmt(s.price) #s.icon each]),
  )).flatten(),
)

Common skins change colours and patterns, Rare skins change the material, Epic skins are animated, and Legendary skins
add their own trail and hole sound. Skins never change physics.

#grid(
  columns: (1fr, 1fr),
  gutter: 12pt,
  table(
    columns: (1fr, 1fr, 1fr),
    align: right,
    [Mixed pack #coin], [Bonus #gem], [Price],
    ..mixed-packs.map(((c, p)) => ([#fmt(c)], [#calc.quo(c, coins-per-bonus-diamond)], [\$#p])).flatten(),
  ),
  table(
    columns: (1fr, 1fr, 1fr),
    align: right,
    [Diamonds], [Price], [Price of 10 #gem],
    ..diamond-packs.map(((g, p)) => ([#g], [\$#p], [\$#fixed2(p / g * 10)])).flatten(),
  ),
)

At \$#diamond-packs.first().at(1), the mixed pack gives half the diamonds of the diamond-only pack. Each mixed pack includes
one bonus diamond per #coins-per-bonus-diamond base coins. Larger packs give more of each currency per dollar.

#table(
  columns: (auto, 1fr, auto),
  [Offer], [Contents], [Price],
  [Starter Pack], [30 #gem, #fmt(1250) #coin and an exclusive ball skin. Offered once, for 72 hours after level #level-count is first won.], [\$1.99],
  [Skin bundle], [An Epic ball skin, an Epic club skin and 30 #gem. Offered for 7 days when new skins arrive.], [\$4.99],
  [Weekend deal], [An Epic skin at 30% off, or a mixed pack with 50% extra coins and the same diamonds], [varies],
  [No Ads], [Removes interstitials and banners for good. Rewarded ads stay.], [\$3.99],
)

Nothing random is sold. US prices are estimates. Live checkout is still planned and will show the store's local price.

== Price check <price-check>

#table(
  columns: (1fr, auto),
  [Total], [Cost],
  [All Club upgrades and coin skins], [#fmt(all-coins) #coin, about #calc.round(sessions-to(all-coins)) sessions],
  [All diamond skins], [#all-gems #gem, about #calc.ceil((all-gems - album-pages) / gems-per-week) weeks of gifts and ads],
  [Cheapest diamond skin], [#cheapest-gem-skin #gem, about #calc.ceil((cheapest-gem-skin - album-pages) / gems-per-week) weeks of gifts and ads],
)

== Ads <ads>

#table(
  columns: (auto, 1fr, auto, auto),
  [Type], [Placement], [Reward], [Limit],
  [Rewarded], [Out-of-moves screen], [+#T.continue-moves moves], [First Continue of an attempt],
  [Rewarded], [Result screen after a win], [Level coins doubled], [10 a day],
  [Rewarded], [Daily gift], [Coins or diamond doubled], [1 a day],
  [Rewarded], [Shop], [#T.ad-gem #gem], [1 a day],
  [Rewarded], [During a level, when the player cannot afford an Undo], [One Undo], [3 a day],
  [Interstitial], [Between a win and the next level], [None], [8 a day],
  [Banner], [Level map and shop], [None], [],
)

Apart from the rewarded Undo, no ad appears during a level. An interstitial is shown only when all of these hold:

- the player has at least 12 wins, counting replays, and installed the game at least two days ago
- 3 levels and 150 seconds have passed since the last ad of any kind
- the player has not bought No Ads, or anything else in the last 30 days

Ad placement limits come from Remote Config. Ads and purchases grant zero account XP.

== Audience and privacy <ads-compliance>

The game targets ages 13 and up and uses a neutral age screen. Under-13s get
no personalised ads and no advertising ID, and their purchases are behind a parental gate. A certified consent platform
asks EEA, UK and Swiss players before any ad request. Disclose privacy, ads and content ratings to each store. Name Unity and all ad partners in the privacy policy.
