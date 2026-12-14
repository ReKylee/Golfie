#import "../common.typ": *

= Economy <economy>

The #economy-sheet models the default rewards and spending per win, including replays. Each win counts as one session.
Compare confirmed payouts with the sheet using the win reward version assigned to the round. A shop discount
changes spending without changing the Coins earned on a win (@catalog).

== Currencies

#table(
  columns: (auto, 1fr, 1fr),
  [Currency], [Sources], [Spent on],
  [Coins #coin (soft)], [Level wins, course pickups, gifts, ads, purchases], [Club upgrades, boosters, skins],
  [Diamonds #gem (hard)], [Album pages, day #gift-days of the daily gift, rewarded ads, purchases], [Skins, Continues],
)

A player can spend only confirmed currency while online. An accepted offline win pays the applicable normal rewards
(@save). Practice pays nothing. Coins and Diamonds cannot be exchanged. The estimates exclude purchases.

== Coins per session

#table(
  columns: (1fr, auto, auto, auto),
  align: (left, right, right, right),
  [Source or sink], [Coins], [Times per session], [Per session],
  ..coin-income.map(((name, each, times)) => ([#name], [#each], [#times], [#r1(each * times)])).flatten(),
  ..coin-spend.map(((name, each, times)) => ([#name], [-#each], [#times], [-#r1(each * times)])).flatten(),
  table.cell(colspan: 3)[*Left for Club upgrades and skins*], [*#r1(coins-net)*],
)

#let weekly-savings = T.weekly-free-uses * (T.undo-price + T.magnet-price)
The sheet assumes every booster use costs coins. The weekly refill (@boosters) saves up to #weekly-savings coins,
about #calc.round(weekly-savings / (7 * T.sessions-per-day)) per session over #(7 * T.sessions-per-day) sessions.
The sheet also excludes doubled win rewards from ads. Club upgrade $n$ costs
$#T.upgrade-base times #T.upgrade-growth^(n-1)$ coins (@club).

== Checks <economy-checks>

#let s10 = sessions-to(upgrades.last().total)
#table(
  columns: (1fr, auto, auto),
  [Check], [Value], [Pass],
  [First upgrade within the first session], [#r1(sessions-to(upgrade-price(1))) sessions], check(sessions-to(upgrade-price(1)) <= 1),
  [Upgrades 2–4 every 1–3 sessions], [#range(2, 5).map(n => str(r1(sessions-to(upgrade-price(n))))).join(", ")], check(range(2, 5).all(n => sessions-to(upgrade-price(n)) <= 3)),
  [Upgrade 10 within 1–3 weeks, at #T.sessions-per-day sessions a day], [#r1(s10 / T.sessions-per-day) days], check(s10 / T.sessions-per-day >= 7 and s10 / T.sessions-per-day <= 21),
  [A 1-star win pays for an Undo], [#T.star-coins.at(0) of #T.undo-price coins], check(T.star-coins.at(0) >= T.undo-price),
  [Diamonds earned from gifts and ads cover Continues], [#r3(gems-in) in, #r3(gems-out) out], check(gems-in >= gems-out),
)

== Diamonds per session <gems>

#table(
  columns: (1fr, auto, auto, auto),
  align: (left, right, right, right),
  [Source or sink], [Diamonds], [Times per session], [Per session],
  ..gem-income.map(((name, each, times)) => ([#name], [#each], [#times], [#r3(each * times)])).flatten(),
  ..gem-spend.map(((name, each, times)) => ([#name], [-#each], [#times], [-#r3(each * times)])).flatten(),
  table.cell(colspan: 3)[*Left for skins*], [*#r3(gems-net)*],
)

This is a player who watches the ads, and it comes to about #calc.round(gems-per-week) diamonds a week. Album pages are
left out because each one pays only once. Account XP follows @account-progression and has no currency exchange.
