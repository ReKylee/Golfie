#import "../common.typ": *
#import "@preview/fletcher:0.5.8" as fletcher: diagram, node, edge

= Core gameplay <core>

== Core loop

#figure(
  diagram(
    edge-stroke: 0.7pt + ctp.overlay2.rgb,
    spacing: (34pt, 18pt),
    node-stroke: 0.6pt + ctp.surface2.rgb,
    node-corner-radius: 4pt,
    node-inset: 6pt,
    node-shape: rect,
    node((0, 0), [*Read the course*\ #text(size: 7pt)[turn the camera, find a route]], fill: fill-play, name: <read>),
    node((1, 0), [*Aim*\ #text(size: 7pt)[aim guide, boosters]], fill: fill-play, name: <aim>),
    node((2, 0), [*Shoot*\ #text(size: 7pt)[uses 1 move]], fill: fill-play, name: <shoot>),
    node((2, 1), [*Ball rolls*\ #text(size: 7pt)[portals, buttons, wind,\ coins, stickers]], fill: fill-play, name: <roll>),
    node((1, 1), [*Ball stops*], fill: fill-check, name: <stop>),
    node((0, 1), [*Out of moves*\ #text(size: 7pt)[retry or Continue]], fill: fill-sink, name: <lose>),
    node((2, 2), [*Hole*\ #text(size: 7pt)[stars by moves left]], fill: fill-reward, name: <win>),
    node((1, 2), [*Rewards*\ #text(size: 7pt)[coins, XP, stickers]], fill: fill-reward, name: <rew>),
    edge(<read>, <aim>, "-|>"),
    edge(<aim>, <shoot>, "-|>"),
    edge(<shoot>, <roll>, "-|>"),
    edge(<roll>, <stop>, "-|>"),
    edge(<roll>, <win>, "-|>", label: text(size: 7pt)[drops in], label-side: left),
    edge(<stop>, <win>, "-|>", stroke: (dash: "dashed"), label: text(size: 7pt)[magnet on], label-side: right, label-pos: 35%),
    edge(<stop>, <aim>, "-|>", label: text(size: 7pt)[moves left], label-side: right),
    edge(<stop>, <lose>, "-|>", label: text(size: 7pt)[none left], label-side: right),
    edge(<lose>, <aim>, "-|>", label: text(size: 7pt)[Continue], label-side: left),
    edge(<lose>, <read>, "-|>", label: text(size: 7pt)[retry], label-side: left),
    edge(<win>, <rew>, "-|>"),
    edge(<rew>, (-0.75, 2), (-0.75, 0), <read>, "-|>"),
  ),
  caption: [The core loop. The outer arrow from Rewards leads to the next level.],
)

== Controls and camera <shot>

#grid(
  columns: (1fr, auto),
  gutter: 16pt,
  [
    - The camera is third-person, behind and above the ball, which stays in the lower part of the screen. It follows the
      ball while it rolls.
    - A drag that starts below a line just above the ball aims the shot, and releasing it shoots. The ball goes the
      opposite way to the drag, as seen on the screen. The length of the drag sets the power, shown by a ring around the
      ball.
    - Dragging back to where the drag started cancels the shot without using a move.
    - A drag that starts anywhere else turns the camera around the ball, so the player can look for a route and for
      stickers. Turning the camera never uses a move.
    - The aim guide is a dashed line on the ground that follows the ball's path up and down slopes and off walls, and
      ends where the ball will stop. When the ball would roll on past the guide's reach, the guide's end narrows. The
      starting guide is short and stops at the first wall. Club upgrades extend it (@club).
    - The next shot can be taken once the ball has stopped.
    - Every course is surrounded by an edge such as forest or water. A ball that crosses the edge returns to where the
      shot was taken from. Puzzle components, coins and stickers go back to how they were before the shot, and the move
      stays used.
  ],
  figure(
    cetz.canvas(length: 0.62cm, {
      import cetz.draw: *
      view-course()
      view-hole(0.45, 7.4)
      view-wall(-lane.half, 0.1, 4.6)
      // the guide points away from the thumb
      let aim = (0.22, 1)
      view-dots((aim.at(0) * 0.5, 0.5), (aim.at(0) * 2.6, 2.6), 8)
      let ball = seen(0, 0, z: 0.15)
      arc(ball, start: -90deg, stop: 150deg, radius: 0.48, anchor: "origin", stroke: 1.8pt + ctp.peach.rgb)
      view-ball()
      // drag on the ball
      let thumb = (-0.42, -3.35)
      line(ball, thumb, stroke: (paint: ctp.overlay2.rgb, thickness: 0.9pt))
      circle(thumb, radius: 0.3, fill: ctp.overlay0.rgb.transparentize(35%), stroke: 0.6pt + ctp.overlay2.rgb)
      content((-0.02, -3.35), text(size: 6.5pt)[aim and shoot], anchor: "west")
      content((0.62, -1.75), text(size: 6.5pt, fill: ctp.peach.rgb)[power], anchor: "west")
      content((0.75, -0.15), text(size: 6.5pt)[aim guide], anchor: "west")
      // drag elsewhere
      line((-2.35, -0.35), (-1.15, -0.35), stroke: 0.9pt + ctp.sky.rgb, mark: (start: ">", end: ">", fill: ctp.sky.rgb, size: 0.18))
      content((-1.75, -0.7), text(size: 6.5pt, fill: ctp.sky.rgb)[turn camera])
    }),
    caption: [Aiming a shot.],
  ),
)

== Feel <feel>

The ball rolls with weight and clicks into the hole. A portal pops it out with a whoosh. Buttons press down with a thunk
as the gate sinks into the ground, and arrows floating low over a Wind Field show which way it will push. At the end of the level the stars land
one by one and the coins fly to the counter. The phone ticks at every quarter of shot power and clicks when the ball
drops.

== Stars <stars>

Stars depend on how many moves are left when the ball drops. The move limit and the moves needed for 2 and 3 stars are
authored for each level. Holing the ball on the last move still wins.

#let ex = (limit: 6, three: 3, two: 1)
#figure(
  cetz.canvas(length: 1cm, {
    import cetz.draw: *
    let w = 1.6
    for i in range(ex.limit) {
      let used = i + 1
      let left = ex.limit - used
      let col = if left >= ex.three { ctp.yellow.rgb } else if left >= ex.two { ctp.peach.rgb } else { ctp.overlay1.rgb }
      rect((i * w, 0), ((i + 1) * w - 0.08, 0.7), fill: col.transparentize(55%), stroke: 0.5pt + col, radius: 0.06)
      content((i * w + w / 2 - 0.04, 0.35), text(size: 7pt)[shot #used])
      let stars = if left >= ex.three { "★★★" } else if left >= ex.two { "★★" } else { "★" }
      content((i * w + w / 2 - 0.04, -0.3), text(size: 8pt, fill: col)[#stars])
      content((i * w + w / 2 - 0.04, -0.7), text(size: 6.5pt, fill: ctp.subtext0.rgb)[#left left])
    }
  }),
  caption: [Example of one level's values: a move limit of #ex.limit, with #ex.three moves left for 3 stars and #ex.two
    for 2.],
)

== Retry and Continue <continue>

Retrying is free and there are no lives. A Continue adds #T.continue-moves moves to the same attempt. The first one costs
a rewarded ad or #T.continue-prices.first() #gem. The next two cost #T.continue-prices.at(1) #gem and #T.continue-prices.at(2) #gem. An attempt can use up to #T.continue-prices.len() Continues. Winning after a Continue pays at most one star and uses that star count for coins and XP. Undo can't take back a shot from before a Continue, and a lost level can't be undone.

Each coin pickup is worth #T.coins-per-pickup coins. Coins and stickers count only when the attempt that collected them finishes the level. After a lost attempt they are back
on the course.

The implemented reward effect uses pooled 3D coins that spin along a golf shot arc into the wallet after confirmed gains. Course pickup integration remains planned: coins fly from the pickup to the HUD's pending run tally, and enter the wallet only after Cloud Code confirms the win.

== Boosters <boosters>

Both buttons appear at the bottom of the screen when the level starts. With the ball at rest, tap a booster to use it.
Free uses come first. After that, each tap costs coins. Boosters are never stocked or sold in the shop.

#table(
  columns: (auto, 1.2fr, 1fr, auto),
  [Booster], [Effect], [Button], [Price],
  [Undo a shot], [Returns the ball, puzzle components, coins and stickers to their state before the last shot and gives the move back], [Greyed out when there is no shot to undo], [#T.undo-price #coin],
  [Hole Magnet], [A ball that stops next to the hole is pulled in without using a move. Stays on until the level is finished or retried.], [While the magnet is on, animated magnetic rings replace the price], [#T.magnet-price #coin],
)

Players start with #T.free-undos free Undos and #T.free-magnets free use of Hole Magnet. Every Monday at 00:00 UTC,
the server tops up each allowance to #T.weekly-free-uses free use if it falls below that amount. Players keep any
unused starting allowance. Missed weeks do not accumulate. A player who cannot afford an Undo can watch an ad for one (@ads).
