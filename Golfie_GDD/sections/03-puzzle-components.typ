#import "../common.typ": *

= Levels and puzzle components <levels>

== Puzzle components <components>

Levels are built from these reusable components, and a new level needs no new code.

#table(
  columns: (auto, 1.2fr, 1fr),
  [Component], [Behaviour], [Settings],
  [Portal #text(fill: ctp.mauve.rgb)[∩]], [An upright doorway with a blue and an orange side. The ball comes out of the partner portal on the side of the same colour, at the same speed, and its direction turns with the doorways. Every portal works both ways. Can be switched by a Button, and the ball rolls through the empty frame while it is off.], [Place and facing of each doorway, frame colour, on or off at start],
  [Button #text(fill: ctp.yellow.rgb)[◉]], [Switches the components linked to it each time the ball rolls onto it, and its icon flashes.], [What it switches. Its colour and icon match their kind: Portals (purple, spiral), Wind Fields (light blue, chevron) or Gates (yellow, hollow square)],
  [Gate #text(fill: ctp.yellow.rgb)[▮]], [A wall that a Button raises out of the ground or lowers into it], [Size, raised or lowered at start, slide time],
  [Wind Field #text(fill: ctp.sky.rgb)[≋]], [Pushes the ball with a constant force while it is inside. Can be switched by a Button.], [Size, direction, strength, on or off at start],
)

- A portal exit can sit inside a Wind Field, and the ball is pushed as soon as it comes out. No other components overlap.
- A gate that rises under the ball lifts or pushes it. What a Button switched goes back when the ball goes out of bounds or the shot is undone.
- Stickers can be hidden under a wall's overhang, behind a raised gate, upwind or beyond a portal, and must be reachable
  within the move limit.

== Example level

#figure(
  cetz.canvas(length: 0.74cm, {
    import cetz.draw: *
    draw-green((0, 0), (14, 9))
    // walls
    draw-wall((6.8, 0), (7.2, 5.6))
    draw-wall((0, 6.2), (4.0, 6.6))
    draw-gate((6.8, 5.6), (7.2, 9.0))
    // puzzle components
    draw-button((3.0, 4.6))
    draw-portal((1.2, 7.6), ctp.mauve.rgb, "A", facing: 0deg)
    draw-portal((12.2, 1.4), ctp.mauve.rgb, "A", facing: 90deg)
    draw-wind((8.4, 3.0), (13.6, 6.0), -1)
    draw-hole((10.0, 7.6))
    for p in ((2.18, 2.4), (2.42, 3.0), (2.67, 3.6), (9.0, 7.6), (12.0, 2.6)) { draw-coin(p) }
    draw-sticker((0.5, 8.5))
    draw-sticker((13.4, 0.5))
    draw-ball((1.6, 1.0))
    // the 3-shot route
    draw-shot((1.6, 1.0), (3.0, 4.4), col: ctp.peach.rgb, label: "1")
    draw-shot((3.0, 4.6), (6.0, 7.6), col: ctp.peach.rgb, label: "2")
    draw-shot((6.0, 7.6), (9.8, 7.6), col: ctp.peach.rgb, label: "3")
    // labels
    content((1.75, 4.6), text(size: 6pt)[Button])
    content((7.0, 9.3), text(size: 6pt)[Gate, lowered by the Button])
    content((11.0, 6.25), text(size: 6pt, fill: ctp.sky.rgb)[Wind])
    content((1.6, 0.45), text(size: 6pt)[Tee])
  }),
  caption: [Plan of an example level, drawn from above. Shot 1 rolls over the coins and the Button, which lowers the Gate. Shot 2 lines up with it
    and shot 3 rolls over it into the hole. Portal A opens a longer route, in and out by the blue sides, that crosses the wind, with a
    sticker hidden near each end. This level's move limit is 6, with 3 moves left for 3 stars and 1 for 2.],
)

== Level order and stickers <level-plan>

The game has #level-count levels, played in order. Winning a level with any number of stars opens the next one.

Each level hides 1 to 3 stickers, and the number does not follow the level order. The #level-count levels hide
#sticker-total in total.

== Building a level <level-asset>

Each level is a prefab assembled from puzzle component prefabs. An area resource such as `golfie_courses_core.rc` owns its
stable string ID, map order, move limit, star thresholds and allowed sticker bits. The map reads the selected area
directly from the installed economy. Each Button is linked
in the Inspector to what it switches, and a pair of portals is one prefab, so its two doorways are always linked. Before a course is approved for production rewards, the designer checks it for
broken links, illegal overlaps and unreachable stickers, and plays a three-star route with the starting aim guide and
no boosters.

Courses are built at ten times real size: one Unity unit is one metre, the ball is 0.45 m across, and gravity is tuned
by feel. Size level pieces against the ball and keep every Transform at a scale of 1.
