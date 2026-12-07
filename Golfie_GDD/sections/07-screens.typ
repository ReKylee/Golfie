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
    node((0, 0), [Boot\ #text(size: 7pt)[sign-in, version check]], fill: fill-neutral, name: <boot>),
    node((1, 0), [Daily gift\ #text(size: 7pt)[first open of the day]], fill: fill-reward, name: <gift>),
    node((2, 0), [*Level map*], fill: fill-play, name: <map>),
    node((3, -0.8), [Shop\ #text(size: 7pt)[skins, Club, packs]], fill: fill-sink, name: <shop>),
    node((3, 0.8), [Leaderboard, Album], fill: fill-neutral, name: <lb>),
    node((2, 1.3), [*Level*\ #text(size: 7pt)[boosters]], fill: fill-play, name: <level>),
    node((1, 2.2), [Result\ #text(size: 7pt)[stars, coins, XP, stickers]], fill: fill-reward, name: <result>),
    node((3, 2.2), [Out of moves\ #text(size: 7pt)[Continue, retry]], fill: fill-sink, name: <lose>),
    node((0, 2.2), [Interstitial\ #text(size: 7pt)[if allowed]], fill: fill-ads, name: <int>),
    edge(<boot>, <gift>, "-|>"), edge(<gift>, <map>, "-|>"),
    edge(<boot>, <map>, "-|>", bend: -25deg),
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

Planned HUD art: coin and diamond icons will match the interface's plush material style.
