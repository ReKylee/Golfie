#import "../common.typ": *
#import "@preview/fletcher:0.5.8" as fletcher: diagram, node, edge

= Screen flow <screens>

#figure(
  diagram(
    edge-stroke: 0.7pt + ctp.overlay2.rgb,
    spacing: (26pt, 16pt),
    node-stroke: 0.6pt + ctp.surface2.rgb,
    node-corner-radius: 4pt,
    node-inset: 5pt,
    node-shape: rect,
    node((0, 0), [Open app\ #text(size: 7pt)[restore local data]], fill: fill-neutral, name: <boot>),
    node((1, -0.8), [Daily gift\ #text(size: 7pt)[once online per UTC day]], fill: fill-reward, name: <gift>),
    node((2, 0), [*Level map*], fill: fill-play, name: <map>),
    node((3, -0.8), [Shop\ #text(size: 7pt)[skins, Club, packs]], fill: fill-sink, name: <shop>),
    node((3, 0.8), [Leaderboard, Album], fill: fill-neutral, name: <lb>),
    node((2, 1.3), [*Level*\ #text(size: 7pt)[boosters]], fill: fill-play, name: <level>),
    node((1, 2.2), [Result\ #text(size: 7pt)[stars, coins, XP, stickers]], fill: fill-reward, name: <result>),
    node((3, 2.2), [Out of moves\ #text(size: 7pt)[Continue, retry]], fill: fill-sink, name: <lose>),
    node((0, 2.2), [Interstitial\ #text(size: 7pt)[if allowed]], fill: fill-ads, name: <int>),
    edge(<boot>, <map>, "-|>"), edge(<map>, <gift>, "<|-|>"),
    edge(<map>, <shop>, "<|-|>"), edge(<map>, <lb>, "<|-|>"),
    edge(<map>, <level>, "-|>"),
    edge(<level>, <result>, "-|>"), edge(<level>, <lose>, "-|>"),
    edge(<lose>, <level>, "-|>", bend: 30deg),
    edge(<result>, <int>, "-|>", label: text(size: 7pt)[next]),
    edge(<int>, <level>, "-|>", bend: -55deg),
    edge(<result>, <map>, "-|>", bend: 20deg, label: text(size: 7pt)[map], label-side: left),
  ),
  caption: [Screen flow.],
)

The membership card on the level map shows the account title and badge, level and progress toward the next account level (@account-progression).

Use the number pad for age and purchase approval. Settings opens on Sound. Local players see a practice pass. Other players can switch to Member to edit their name or manage an account, and to Privacy to review analytics and advertising choices.

== Launch and reconnect

#table(
  columns: (auto, 1fr),
  [Player state], [On the map],
  [Under 13], [Show *Local player*. Offer every included hole for practice. After a practice win on the development Scorecard, remember the next hole on this device. After the last hole, suggest Hole 1 again.],
  [First launch offline], [Show the included area. Mark play as practice. Allow access to settings.],
  [Returning offline], [Restore the player's installed economy and confirmed account. Distinguish available offline claims from practice. Show pending results separately from spendable currency.],
  [Signed in], [Use the server response to update affected map nodes and offers. Show an earned daily gift at the next safe point outside a round.],
  [Account recovery], [Keep unsent results on the original device and account. Only confirmed progress travels across devices.],
)

The game signs in players aged 13 and up in the background. A connection returning during a practice round never turns that round into a rewarded attempt. The next eligible round uses the latest installed rules.

== Content changes

Keep the current map and shop usable while preparing an assignment. Display a new catalog only after its cards, prices and required assets are ready. Keep a visible product's artwork when payment is unavailable and disable checkout until the store confirms the price.

Preserve running map animations when an unrelated offer changes. After confirmation, coins fly from the completed
hole or the stamped daily gift to the wallet. Center the flight when no single source is visible. The game camera
draws the HUD and the pooled 3D coins. They share one mesh and material. Return coins to the pool as they land.
