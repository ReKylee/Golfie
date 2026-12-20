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
    node((2, 1), [*Hidden stickers*\ #text(size: 7pt)[album page = #T.album-page-gem #gem]], fill: fill-hard, name: <stick>),
    node((-0.35, 2.2), [*Club upgrades*\ #text(size: 7pt)[longer aim guide]], fill: fill-sink, name: <club>),
    node((0.55, 2.2), [*Boosters*\ #text(size: 7pt)[used during a level]], fill: fill-sink, name: <boost>),
    node((1.35, 2.2), [*Skins*\ #text(size: 7pt)[ball, club]], fill: fill-sink, name: <skins>),
    node((2.2, 2.2), [*Leaderboard*\ #text(size: 7pt)[XP, stars, stickers]], fill: fill-neutral, name: <lb>),
    edge(<play>, <coins>, "-|>"), edge(<play>, <stars>, "-|>"), edge(<play>, <stick>, "-|>"),
    edge(<coins>, <club>, "-|>"), edge(<coins>, <boost>, "-|>"), edge(<coins>, <skins>, "-|>"),
    edge(<stick>, <skins>, "-|>", label: text(size: 7pt)[#gem]),
    edge(<stars>, <lb>, "-|>"), edge(<stick>, <lb>, "-|>"),
    edge(<club>, <play>, "-|>", bend: 55deg, label: text(size: 7pt)[easier to aim], label-side: left),
    edge(<lb>, <play>, "-|>", bend: -55deg, label: text(size: 7pt)[replay for XP, stars\ and stickers], label-side: right),
  ),
  caption: [The meta loop.],
)

== Club upgrades <club>

Club upgrades are bought with coins in the shop, and each one extends the aim guide. Until the matching upgrade is bought, the guide stops at the
first wall or portal it meets and draws the path as if there were no wind. It shows gates as they are now and never shows which route is best. Lengths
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

Replaying a finished level pays coins and XP again, and its coin pickups return. Each course keeps its best star count. The first-clear bonus is granted once per course, and collected stickers disappear from later attempts.

== Account level and titles <account-progression>

A successful course pays #T.win-xp XP, plus #T.extra-star-xp for each star above one, #T.first-clear-xp on the first clear, and #T.sticker-xp for each sticker added to the album on that win. A Continue caps the awarded stars at one. Failed attempts, ads, purchases and daily gifts award zero XP.

#table(
  columns: (auto, 1fr, 1fr),
  [Awarded stars], [First clear], [Replay win],
  ..range(1, 4).map(stars => ([#stars], [#win-xp(stars, first: true) XP], [#win-xp(stars) XP])).flatten(),
)

The table excludes new stickers. A two-star first clear with one new sticker pays #win-xp(2, first: true, stickers: 1) XP.

The account starts at level 1 with zero XP. Advancing from level $L$ requires $min(#T.first-level-xp + #T.xp-step times (L - 1), #T.xp-cap)$ XP. Excess XP counts toward the next level. The per-level cost reaches #T.xp-cap XP at level 15. At that pace, a level takes 10 three-star or 20 one-star replays without sticker bonuses.

#table(
  columns: (auto, 1fr, 1fr, 1fr),
  [Account level], [Total XP], [XP to next level], [Title milestone],
  ..ranks.map(((level, name)) => ([#level], [#fmt(xp-at(level))], [#xp-next(level)], [#name])).flatten(),
)

Titles and badge colors are provisional cosmetic milestones. The membership card shows the title, account level and XP toward the next account level. Course numbers track which holes are unlocked. Paid Club tiers extend the aim guide.

== Sticker album <album>

#grid(
  columns: (1.2fr, 1fr),
  gutter: 12pt,
  [
    The #level-count levels hide #sticker-total stickers (@level-plan), collected by rolling the ball over them. A sticker
    goes into the album when the player collects it and finishes the level in the same attempt. It then stays there for
    good: replays of that level no longer show it, and never take it away.

    Every #T.stickers-per-page stickers fill a page of the album and pay #T.album-page-gem #gem. The #sticker-total stickers fill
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
        content((page * 4.4 + 2, -0.5), text(size: 6.5pt, fill: ctp.green.rgb)[full, #T.album-page-gem ◆ paid])
      }
      content((album-pages * 4.4 + 2, -0.5), text(size: 6.5pt, fill: ctp.subtext0.rgb)[for later levels])
    }),
    caption: [The album with all #sticker-total stickers found.],
  ),
)

== Daily gift <daily-gift>

#table(
  columns: (auto, ..range(gift-days).map(_ => 1fr)),
  align: center,
  [Day], ..range(1, gift-days + 1).map(d => [#d]),
  [Gift], ..daily-gift.map(v => [#v #coin]), [#T.daily-gem #gem],
)

The default schedule above runs for #gift-days days. The first online visit to the map each UTC day claims the next gift.
After the last gift or a missed day, the next claim starts at day 1. Doubling requires a verified rewarded ad (@ads).

== Leaderboard <leaderboards>

Tap the membership card for the global top 100 or select *Near me* for nearby ranks. The boards track XP, the sum
of each course's best stars and unique stickers. The XP board shows each player's membership title.
Cloud Code awards offline wins on reconnect after checking the permit and reward rules.
The earlier Cloud Save commit breaks ties, including for wins played offline.
