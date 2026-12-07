#import "../common.typ": *

= Shop and ads <monetisation>

== Shop <shop>

The shop opens from the level map and sells skins, currency packs and special offers. Club upgrades are described in
@club; boosters are bought during a level.

The current Core catalog defines one ball skin, one club skin, three mixed currency packs, four Diamond packs and the
Starter Pack. Published products must have usable native content. The larger skin collection below is a design target;
additional skins and seasonal offers stay out of the active catalog until their assets are complete.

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
  [Starter Pack], [30 #gem, #fmt(1250) #coin and the Core catalog's common ball skin. Offered once, for 72 hours after level #level-count is first won.], [\$1.99],
  [Skin bundle], [An Epic ball skin, an Epic club skin and 30 #gem. Offered for 7 days when new skins arrive.], [\$4.99],
  [Weekend deal], [An Epic skin at 30% off, or a mixed pack with 50% extra coins and the same diamonds], [varies],
  [No Ads], [Removes interstitials and banners for good. Rewarded ads stay.], [\$3.99],
)

The Starter Pack has an authored offer. The skin bundle, weekend deal and No Ads rows are future designs and are not
published products. Nothing random is sold. US prices are estimates; Unity IAP supplies the localized store price.
The checkout and server-verification code is implemented, while Google Play provisioning and live purchase tests remain pending.

== Price check <price-check>

These totals describe the complete planned skin collection, rather than the smaller current Core catalog.

#table(
  columns: (1fr, auto),
  [Total], [Cost],
  [All Club upgrades and coin skins], [#fmt(all-coins) #coin, about #calc.round(sessions-to(all-coins)) sessions],
  [All diamond skins], [#all-gems #gem, about #calc.ceil((all-gems - album-pages) / gems-per-week) weeks of gifts and ads],
  [Cheapest diamond skin], [#cheapest-gem-skin #gem, about #calc.ceil((cheapest-gem-skin - album-pages) / gems-per-week) weeks of gifts and ads],
)

== Ads <ads>

Ads are not integrated in the current build. The placements and limits below are the planned design; rewarded-ad grants
must be verified before they can affect critical progress.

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

When ads are integrated, Remote Config will own their placement limits. Ads and purchases grant zero account XP.

== Audience and privacy <ads-compliance>

The game targets ages 13 and up. The planned ad integration includes a neutral age screen. Under-13s get
no personalised ads and no advertising ID, and their purchases are behind a parental gate. A certified consent platform
asks EEA, UK and Swiss players before any ad request. Disclose privacy, ads and content ratings to each store. Name Unity and all ad partners in the privacy policy.
