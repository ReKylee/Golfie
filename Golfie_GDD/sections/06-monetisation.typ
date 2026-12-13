#import "../common.typ": *

= Shop and ads <monetisation>

== Shop <shop>

The shop opens from the level map and sells skins, currency packs and special offers. Club upgrades are described in
@club; boosters are bought during a level.

The plush shop uses forest-green felt, cream cards and brass controls. Each visible catalog forms a section: its first
offer has a larger card, followed by a responsive grid. All, Skins and Packs filters preserve catalog order. Artwork and
reward quantities lead each card. Known prices remain visible when checkout is unavailable, with the reason shown separately.
*View contents* opens a scrollable popup with the full reward list and artwork for packs and bundles.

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
  [Starter Pack], [30 #gem, #fmt(1250) #coin and Core's common ball skin. Once, for 72 hours after the first win on level #level-count.], [\$1.99],
  [Skin bundle], [Epic ball and club skins plus 30 #gem. Available for 7 days after release.], [\$4.99],
  [Weekend deal], [An Epic skin at 30% off, or a mixed pack with 50% extra coins and the same diamonds], [varies],
  [No Ads], [Removes interstitials and banners for good. Rewarded ads stay.], [\$3.99],
)

Of these offers, only the Starter Pack is configured. Contents are fixed. US prices are estimates.
Unity IAP supplies local prices. The Fake Store grants no cloud value. Google Play tests await setup.

== Price check <price-check>

Totals cover the full planned skin collection.

#table(
  columns: (1fr, auto),
  [Total], [Cost],
  [All Club upgrades and coin skins], [#fmt(all-coins) #coin, about #calc.round(sessions-to(all-coins)) sessions],
  [All diamond skins], [#all-gems #gem, about #calc.ceil((all-gems - album-pages) / gems-per-week) weeks of gifts and ads],
  [Cheapest diamond skin], [#cheapest-gem-skin #gem, about #calc.ceil((cheapest-gem-skin - album-pages) / gems-per-week) weeks of gifts and ads],
)

== Ads <ads>

The Advertising domain supplies the default LevelPlay limits below. A rewarded placement needs a connection and
a verified server callback. Production callbacks and provider setup remain release work.

#table(
  columns: (auto, 1fr, auto, auto),
  [Type], [Placement], [Reward], [Limit],
  [Rewarded], [Out-of-moves screen], [+#T.continue-moves moves], [First Continue of an attempt],
  [Rewarded], [Result screen after a win], [Level coins doubled], [10 a day],
  [Rewarded], [Daily gift], [Coins or diamond doubled], [1 a day],
  [Rewarded], [Shop], [#T.ad-gem #gem], [1 a day],
  [Rewarded], [During play if the player cannot afford Undo], [One Undo], [3 a day],
  [Interstitial], [Between a win and the next level], [None], [8 a day],
  [Banner], [Level map and shop], [None], [],
)

Only a requested Undo can interrupt play with an ad. An interstitial requires all of the following.

- the player has at least 12 wins, counting replays, and installed the game at least two days ago
- 3 levels and 150 seconds have passed since the last ad of any kind
- the account has no permanent No Ads entitlement and no purchase in the past 30 days

Ads and purchases grant zero account XP. No Ads leaves optional rewarded placements available.

== Audience and privacy <ads-compliance>

Ask for age once before sign-in, without suggesting an answer. Save only the age group on the device.

- *Under 13.* Practise all included holes and save the next hole locally. No accounts, rewards,
  spending, rankings, ads or Analytics.
- *13–17.* Allow cloud saves and account recovery. Keep ads and Analytics off. The family maths
  prompt before checkout cannot verify parental consent.
- *18 and up.* Check ad privacy on the map. Show ads where permitted. Players can review
  privacy choices in Settings. Analytics needs its own opt-in and can be turned off offline.

Google UMP shows required forms. LevelPlay needs permission for device storage where applicable.
Personalisation follows each player's choices. Disclose partners and data use in the privacy policy.
