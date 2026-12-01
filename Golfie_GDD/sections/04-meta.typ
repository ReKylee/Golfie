#import "../common.typ": *
#import "@preview/fletcher:0.5.8" as fletcher: diagram, node, edge

= Meta game <meta>

== Meta loop

#figure(
  diagram(
    edge-stroke: 0.7pt + ctp.overlay2.rgb,
    spacing: (30pt, 22pt),
    node-stroke: 0.6pt + ctp.surface2.rgb,
    node-corner-radius: 4pt,
    node-inset: 6pt,
    node((1, 0), [*Play levels*], fill: fill-play, name: <play>),
    node((0, 1), [*Coins* #coin\ #text(size: 7pt)[wins, coins on the course, daily gift]], fill: fill-reward, name: <coins>),
    node((1, 1), [*Stars and XP*\ #text(size: 7pt)[1–3 stars per level]], fill: fill-reward, name: <stars>),
    node((2, 1), [*Hidden stickers*\ #text(size: 7pt)[album page = 1 #gem]], fill: fill-hard, name: <stick>),
    node((-0.35, 2.2), [*Club upgrades*\ #text(size: 7pt)[longer aim guide]], fill: fill-sink, name: <club>),
    node((0.55, 2.2), [*Boosters*\ #text(size: 7pt)[used during a level]], fill: fill-sink, name: <boost>),
    node((1.35, 2.2), [*Skins*\ #text(size: 7pt)[ball, club]], fill: fill-sink, name: <skins>),
    node((2.2, 2.2), [*Leaderboard*\ #text(size: 7pt)[XP, stars, stickers]], fill: fill-neutral, name: <lb>),
    edge(<play>, <coins>, "-|>"), edge(<play>, <stars>, "-|>"), edge(<play>, <stick>, "-|>"),
    edge(<coins>, <club>, "-|>"), edge(<coins>, <boost>, "-|>"), edge(<coins>, <skins>, "-|>"),
    edge(<stick>, <skins>, "-|>", label: text(size: 7pt)[#gem]),
    edge(<stars>, <lb>, "-|>"), edge(<stick>, <lb>, "-|>"),
    edge(<club>, <play>, "-|>", bend: 55deg, label: text(size: 7pt)[easier to aim], label-side: left),
    edge(<lb>, <play>, "-|>", bend: -55deg, label: text(size: 7pt)[replay for stars\ and stickers], label-side: right),
  ),
  caption: [The meta loop.],
)

== Club upgrades <club>

Club upgrades are bought with coins in the shop, and each one extends the aim guide. Until the matching upgrade is bought, the guide stops at the
first wall, portal or Wind Field it meets. It shows doors as they are now and never shows which route is best. Lengths
are compared with the starting guide. A session is one level won.

#table(
  columns: (auto, 1fr, auto, auto, auto),
  align: (center, left, right, right, right),
  [Tier], [The aim guide reaches], [Price #coin], [Total spent], [Sessions from the start],
  ..upgrades.map(u => (
    [#u.n],
    (
      [20% further],
      [40% further],
      [past the first bounce],
      [60% further],
      [through portals],
      [through Wind Fields, bending with the wind],
      [80% further],
      [past the second bounce],
      [past the third bounce],
      [twice as far, and the club turns gold],
    ).at(u.n - 1),
    [#fmt(u.price)], [#fmt(u.total)], [#r1(sessions-to(u.total))],
  )).flatten(),
)

== Replays <replays>

Replaying a finished level pays its coins and XP again, and the coins lying on the course come back. Stickers that are
already in the album do not appear again. A win pays #T.star-xp.at(0), #T.star-xp.at(1) or #T.star-xp.at(2) XP for 1, 2 or
3 stars, and a new sticker pays #T.sticker-xp XP.

== Sticker album <album>

#grid(
  columns: (1.2fr, 1fr),
  gutter: 12pt,
  [
    The #level-count levels hide #sticker-total stickers (@level-plan), collected by rolling the ball over them. A sticker
    goes into the album when the player collects it and finishes the level in the same attempt. It then stays there for
    good: replays of that level no longer show it, and never take it away.

    Every #T.stickers-per-page stickers fill a page of the album and pay 1 #gem. The #sticker-total stickers fill
    #album-pages pages and start the next one, which is left open for later levels.

    The level map shows a sticker outline on every level that still hides one.
  ],
  figure(
    cetz.canvas(length: 0.45cm, {
      import cetz.draw: *
      for page in range(album-pages + 1) {
        let x0 = page * 4.4
        rect((x0, 0), (x0 + 4, 3), fill: ctp.mantle.rgb, stroke: 0.6pt + ctp.surface2.rgb, radius: 0.1)
        for i in range(T.stickers-per-page) {
          let p = (x0 + 0.7 + calc.rem(i, 3) * 1.3, 2.1 - calc.floor(i / 3) * 1.2)
          if page * T.stickers-per-page + i < sticker-total {
            draw-sticker(p)
          } else {
            circle(p, radius: 0.24, fill: none, stroke: (paint: ctp.overlay0.rgb, dash: "dotted"))
          }
        }
      }
      for page in range(album-pages) {
        content((page * 4.4 + 2, -0.5), text(size: 6.5pt, fill: ctp.green.rgb)[full, 1 ◆ paid])
      }
      content((album-pages * 4.4 + 2, -0.5), text(size: 6.5pt, fill: ctp.subtext0.rgb)[for later levels])
    }),
    caption: [The album with all #sticker-total stickers found.],
  ),
)

== Daily gift <daily-gift>

#table(
  columns: (auto, ..range(7).map(_ => 1fr)),
  align: center,
  [Day], ..range(1, 8).map(d => [#d]),
  [Gift], ..daily-gift.map(v => [#v #coin]), [1 #gem],
)

The gift is claimed the first time the level map opens each day, using server time. After day 7, or after a missed day,
the streak starts again at day 1. A rewarded ad doubles the gift, including the diamond.

== Leaderboard <leaderboards>

Players compare XP, stars and stickers on separate tabs, each showing the global top 100 and the places around the
player. Ties go to whoever got there first.
