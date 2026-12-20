// Golfie: game design document.
// Build:  typst compile Golfie_GDD/Golfie_GDD.typ   (Typst 0.15+; packages are fetched on first build)
#import "@preview/catppuccin:1.1.0": catppuccin, flavors
#import "common.typ": *

#show: catppuccin.with(flavors.mocha)

#set document(title: "Golfie: game design document", keywords: ("GDD", "mobile", "puzzle", "golf", "Unity"))
#set page(paper: "a4", margin: (x: 0.75in, y: 0.8in), numbering: "1")
#set par(justify: true)
#set text(font: ("Literata", "Libertinus Serif"), size: 9.5pt, lang: "en")
#set smartquote(enabled: false)
#set heading(numbering: "1.1")

#show heading.where(level: 1): it => {
  set text(fill: ctp.mauve.rgb, size: 17pt)
  v(1.2em, weak: true)
  it
  v(0.3em)
}
#show heading.where(level: 2): set text(fill: ctp.blue.rgb, size: 12pt)
#show table: set text(size: 8.5pt)
#show table: set par(justify: false)
#show table: set table(
  fill: (col, row) => if row == 0 { ctp.surface0.rgb } else if calc.rem(row, 2) == 0 { ctp.mantle.rgb } else { ctp.base.rgb },
  stroke: (paint: ctp.surface2.rgb, thickness: 0.5pt),
  inset: 5pt,
)
#show table.cell.where(y: 0): set text(weight: "bold")
#show table: it => block(breakable: false, it)
#show figure: set block(breakable: false)
#show link: set text(fill: ctp.blue.rgb)

// ---------------------------------------------------------------- title page
#align(center)[
  #v(2em)
  #text(size: 30pt, weight: "bold", fill: ctp.green.rgb)[Golfie]
  #v(0.2em)
  #text(size: 14pt)[Game design document]
  #v(1em)
  #cetz.canvas(length: 1.15cm, {
    import cetz.draw: *
    view-course()
    // far to near: hole, second portal, wall, first portal, ball
    view-hole(0, 9.2)
    view-dots((0, 6.1), (0, 8.8), 7, col: ctp.peach.rgb)
    view-portal(0, 5.6, ctp.blue.rgb)
    view-wall(-lane.half, lane.half, 4.6)
    view-portal(0, 3.4, ctp.peach.rgb)
    view-dots((0, 0.5), (0, 2.85), 8)
    for y in (1.1, 1.7, 2.3) { view-coin(0, y) }
    view-ball()
    // a sticker tucked behind a short wall
    let (sx, sy) = seen(-0.95, 2.45, z: 0.3)
    draw-sticker((sx, sy))
    view-wall(-lane.half, -0.6, 1.9)
    // labels
    let tag(p, body, col: ctp.text.rgb, anchor: "west") = content(p, text(size: 7pt, fill: col)[#body], anchor: anchor)
    tag((0.35, seen(0, 0).at(1)), [ball])
    tag((0.3, seen(0, 1.1).at(1) + 0.15), [coins], col: ctp.yellow.rgb)
    tag((0.6, seen(0, 3.4).at(1)), [portal in], col: ctp.mauve.rgb)
    tag((-1.2, seen(0, 4.6).at(1) + 0.13), [wall], anchor: "west")
    tag((0.5, seen(0, 5.6).at(1) + 0.2), [portal out], col: ctp.mauve.rgb)
    tag((0.3, seen(0, 9.2).at(1) - 0.02), [hole])
    tag((sx, sy + 0.4), [sticker], col: ctp.pink.rgb, anchor: "center")
  })
  #v(0.4em)
  #text(size: 8.5pt, fill: ctp.subtext0.rgb)[The view from behind the ball. A wall blocks the direct shot, so the ball goes through the portals and rolls on to the hole.]
  #v(1em)
  #grid(
    columns: (auto, auto),
    column-gutter: 14pt,
    row-gutter: 7pt,
    align: (right, left),
    text(fill: ctp.subtext0.rgb)[Team], [Kylee Benisty and Peleg Ben Dor],
    text(fill: ctp.subtext0.rgb)[Date], [13 December 2026],
    text(fill: ctp.subtext0.rgb)[Platform], [Android, portrait, one thumb, 3D third-person camera (Unity 6)],
    text(fill: ctp.subtext0.rgb)[See also], [#economy-sheet],
  )
]

#v(1fr)
#outline(depth: 1, indent: auto)
#pagebreak()

#include "sections/01-overview.typ"
#include "sections/02-core-gameplay.typ"
#include "sections/03-puzzle-components.typ"
#include "sections/04-meta.typ"
#include "sections/05-economy.typ"
#include "sections/06-monetisation.typ"
#include "sections/07-screens.typ"
#include "sections/08-technical.typ"
#include "sections/09-economy-architecture.typ"
