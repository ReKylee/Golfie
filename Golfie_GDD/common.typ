// Shared theme, helpers and tuning constants for the Golfie GDD.
// Numbers used in more than one section are defined here once.
// The economy constants have the same layout as the yellow cells of the team economy sheet.
#import "@preview/catppuccin:1.1.0": flavors
#import "@preview/cetz:0.5.2"

#let ctp = flavors.mocha.colors

// The team sheet models play frequency and spending. Remote Config supplies the playable values.
#let economy-sheet = link("https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970")[economy sheet (Google Sheets)]

// fletcher node fills, so every diagram uses the same colour for the same kind of thing
#let fill-play = ctp.blue.rgb.transparentize(80%)
#let fill-reward = ctp.green.rgb.transparentize(72%)
#let fill-sink = ctp.peach.rgb.transparentize(70%)
#let fill-hard = ctp.mauve.rgb.transparentize(72%)
#let fill-ads = ctp.red.rgb.transparentize(78%)
#let fill-check = ctp.yellow.rgb.transparentize(70%)
#let fill-neutral = ctp.surface0.rgb

#let coin = text(fill: ctp.yellow.rgb)[●]
#let gem = text(fill: ctp.sky.rgb)[◆]

// ---------------------------------------------------------------- baseline for the sheet projections
// One session = one level (the team's definition in the economy sheet).
#let T = (
  // Coins in
  star-coins: (50, 100, 150), // coins for a 1, 2 or 3 star win
  level-win-coins: 100, // the 2-star payout as the average win
  level-wins-per-session: 1,
  sessions-per-day: 6,
  daily-gift-avg: 100, // coins per day over the 7-day streak below
  daily-gift-times: 0.17, // once a day ÷ ~6 sessions
  coins-per-pickup: 5,
  pickups-per-session: 5, // projection average; placement belongs to each course
  pickup-times: 1,
  // Coins out
  undo-price: 50,
  free-undos: 3,
  undo-times: 0.15, // about 1 level in 7
  magnet-price: 200,
  free-magnets: 1,
  weekly-free-uses: 1, // refill floor for each booster
  magnet-times: 0.05, // about 1 level in 20
  // Upgrade curve: the Club
  upgrade-base: 100,
  upgrade-growth: 1.38,
  upgrade-count: 10,
  // Diamonds
  stickers-per-page: 5,
  album-page-gem: 1,
  daily-gem: 1, // day 7 before the optional ad
  daily-gem-times: 0.024, // once a week ÷ ~42 sessions
  ad-gem: 1,
  ad-gem-times: 0.17, // once a day ÷ ~6 sessions
  continue-prices: (1, 2, 3), // diamonds by use within the attempt
  continue-gem-times: 0.05, // 1 level in 20
  // Level rules
  continue-moves: 5,
  // Content of the submission. 11 stickers start a third album page on purpose.
  level-count: 6,
  sticker-total: 11,
  // XP
  win-xp: 40,
  extra-star-xp: 20,
  first-clear-xp: 40,
  sticker-xp: 20,
  first-level-xp: 100,
  xp-step: 50,
  xp-cap: 800,
)

#let win-xp(stars, first: false, stickers: 0) = if stars == 0 { 0 } else {
  T.win-xp + T.extra-star-xp * (stars - 1) + (if first { T.first-clear-xp } else { 0 }) + T.sticker-xp * stickers
}
#let xp-next(level) = calc.min(T.first-level-xp + T.xp-step * (level - 1), T.xp-cap)
#let ramp-length = calc.quo(T.xp-cap - T.first-level-xp + T.xp-step - 1, T.xp-step)
#let xp-at(level) = {
  let completed = level - 1
  let ramp = calc.min(completed, ramp-length)
  calc.quo(ramp * (2 * T.first-level-xp + (ramp - 1) * T.xp-step), 2) + (completed - ramp) * T.xp-cap
}
#let ranks = (
  (1, "Caddie"), (2, "Junior Member"), (4, "Member"), (7, "Senior Member"),
  (11, "Club Captain"), (16, "Club Champion"),
  (22, "Tour Pro"), (29, "Tour Champion"), (37, "Major Winner"), (46, "Golf Legend"),
)
#let pickup-coins = T.coins-per-pickup * T.pickups-per-session

#let level-count = T.level-count
#let sticker-total = T.sticker-total
#let album-pages = calc.quo(sticker-total, T.stickers-per-page) // full pages

// The default schedule pays coins on the days below and diamonds on the final day.
#let daily-gift = (50, 75, 100, 125, 150, 200)
#let gift-days = daily-gift.len() + 1
#assert(daily-gift.sum() / gift-days == T.daily-gift-avg, message: "daily gift average must match T")

#let coin-income = (
  ("Level won, average (1, 2 or 3 stars pay " + T.star-coins.map(str).join(", ", last: " or ") + ")", T.level-win-coins, T.level-wins-per-session),
  ("Daily gift, average of the streak (once in about " + str(T.sessions-per-day) + " sessions)", T.daily-gift-avg, T.daily-gift-times),
  ("Coins picked up in the level", pickup-coins, T.pickup-times),
)
#let coin-spend = (
  ("Undo a shot (about 1 level in 7)", T.undo-price, T.undo-times),
  ("Hole Magnet (about 1 level in 20)", T.magnet-price, T.magnet-times),
)
#let sum-rows(rows) = rows.map(r => r.at(1) * r.at(2)).sum()
#let coins-in = sum-rows(coin-income)
#let coins-out = sum-rows(coin-spend)
#let coins-net = coins-in - coins-out

#let upgrade-price(n) = calc.round(T.upgrade-base * calc.pow(T.upgrade-growth, n - 1))
#let upgrades = range(1, T.upgrade-count + 1).map(n => (
  n: n,
  price: upgrade-price(n),
  total: range(1, n + 1).map(upgrade-price).sum(),
))
#let sessions-to(total) = total / coins-net

#let gem-income = (
  ("Diamond ad in the shop (once in about " + str(T.sessions-per-day) + " sessions)", T.ad-gem, T.ad-gem-times),
  ("Daily gift, day " + str(gift-days) + ", doubled with an ad (once in about " + str(gift-days * T.sessions-per-day) + " sessions)", 2 * T.daily-gem, T.daily-gem-times),
)
#let gem-spend = (
  ("Continue paid with a diamond (1 level in 20)", T.continue-prices.first(), T.continue-gem-times),
)
#let gems-in = sum-rows(gem-income)
#let gems-out = sum-rows(gem-spend)
#let gems-net = gems-in - gems-out
#let gems-per-week = gems-net * T.sessions-per-day * 7

// ---------------------------------------------------------------- shop
#let skins = (
  (slot: "Ball", count: 8, price: 400, icon: coin),
  (slot: "Ball", count: 6, price: 1000, icon: coin),
  (slot: "Ball", count: 4, price: 25, icon: gem),
  (slot: "Ball", count: 2, price: 40, icon: gem),
  (slot: "Club", count: 4, price: 500, icon: coin),
  (slot: "Club", count: 3, price: 1250, icon: coin),
  (slot: "Club", count: 2, price: 30, icon: gem),
  (slot: "Club", count: 1, price: 50, icon: gem),
)
#let mixed-packs = ((1250, 0.99), (3500, 2.49), (9000, 5.99)) // base coins, US dollars
#let diamond-packs = ((10, 0.99), (55, 4.99), (120, 9.99), (260, 19.99)) // diamonds, US dollars
#let coins-per-bonus-diamond = 250
#let skin-cost(icon) = skins.filter(s => s.icon == icon).map(s => s.count * s.price).sum()
#let all-coins = upgrades.last().total + skin-cost(coin)
#let all-gems = skin-cost(gem)
#let cheapest-gem-skin = calc.min(..skins.filter(s => s.icon == gem).map(s => s.price))

#let fmt(n) = if n < 1000 { str(n) } else {
  let r = str(calc.rem(n, 1000))
  str(calc.quo(n, 1000)) + "," + "0" * (3 - r.len()) + r
}
#let fixed2(v) = {
  let cents = calc.round(v * 100)
  let r = str(calc.rem(int(cents), 100))
  str(calc.quo(int(cents), 100)) + "." + "0" * (2 - r.len()) + r
}
#let r1(v) = calc.round(v, digits: 1)
#let r3(v) = calc.round(v, digits: 3)
#let check(ok) = if ok { text(fill: ctp.green.rgb, weight: "bold")[Yes] } else { text(fill: ctp.red.rgb, weight: "bold")[No] }

// ---------------------------------------------------------------- level plan, drawn from above
#let draw-wall(a, b) = {
  import cetz.draw: *
  rect(a, b, fill: ctp.surface2.rgb, stroke: 0.5pt + ctp.overlay0.rgb, radius: 0.04)
}
#let draw-green(a, b) = {
  import cetz.draw: *
  rect(a, b, fill: ctp.green.rgb.transparentize(80%), stroke: 0.8pt + ctp.green.rgb.darken(20%), radius: 0.15)
}
#let draw-ball(p, label: none) = {
  import cetz.draw: *
  circle(p, radius: 0.16, fill: ctp.text.rgb, stroke: 0.5pt + ctp.overlay2.rgb)
  if label != none { content((p.at(0), p.at(1) - 0.38), text(size: 6pt)[#label]) }
}
#let draw-hole(p) = {
  import cetz.draw: *
  circle(p, radius: 0.22, fill: ctp.crust.rgb, stroke: 0.6pt + ctp.overlay2.rgb)
  line((p.at(0) + 0.05, p.at(1)), (p.at(0) + 0.05, p.at(1) + 0.75), stroke: 0.7pt + ctp.text.rgb)
  line((p.at(0) + 0.05, p.at(1) + 0.75), (p.at(0) + 0.42, p.at(1) + 0.62), (p.at(0) + 0.05, p.at(1) + 0.5), fill: ctp.red.rgb, stroke: none)
}
// A doorway seen from above: two posts with the blue side towards facing and the orange side behind it.
#let draw-portal(p, col, label, facing: 0deg) = {
  import cetz.draw: *
  let at(along, out) = (
    p.at(0) + out * calc.cos(facing) - along * calc.sin(facing),
    p.at(1) + out * calc.sin(facing) + along * calc.cos(facing),
  )
  line(at(-0.4, 0.05), at(0.4, 0.05), stroke: 2pt + ctp.blue.rgb)
  line(at(-0.4, -0.05), at(0.4, -0.05), stroke: 2pt + ctp.peach.rgb)
  for along in (-0.45, 0.45) {
    line(at(along - 0.08, -0.12), at(along + 0.08, -0.12), at(along + 0.08, 0.12), at(along - 0.08, 0.12), close: true, fill: col, stroke: none)
  }
  content((p.at(0), p.at(1) + 0.4 + 0.3 * calc.abs(calc.cos(facing))), text(size: 6pt, fill: col)[#label])
}
#let draw-button(p) = {
  import cetz.draw: *
  circle(p, radius: 0.25, fill: ctp.yellow.rgb.transparentize(40%), stroke: 0.8pt + ctp.yellow.rgb.darken(30%))
  rect((p.at(0) - 0.11, p.at(1) - 0.11), (p.at(0) + 0.11, p.at(1) + 0.11), fill: none, stroke: 1pt + white, radius: 0.03)
}
#let draw-gate(a, b, lowered: false) = {
  import cetz.draw: *
  if lowered {
    rect(a, b, fill: none, stroke: (paint: ctp.yellow.rgb, dash: "dashed", thickness: 0.8pt))
  } else {
    rect(a, b, fill: ctp.yellow.rgb.transparentize(55%), stroke: 0.8pt + ctp.yellow.rgb.darken(30%))
  }
}
#let draw-wind(a, b, dir) = {
  import cetz.draw: *
  rect(a, b, fill: ctp.sky.rgb.transparentize(85%), stroke: (paint: ctp.sky.rgb, dash: "dotted", thickness: 0.7pt))
  let (x0, y0) = a
  let (x1, y1) = b
  let n = calc.max(1, calc.floor((y1 - y0) / 0.55))
  for i in range(n) {
    let y = y0 + (i + 0.5) * (y1 - y0) / n
    let xm = (x0 + x1) / 2
    let len = (x1 - x0) * 0.32
    line((xm - len * dir, y), (xm + len * dir, y), stroke: 0.7pt + ctp.sky.rgb, mark: (end: ">", fill: ctp.sky.rgb, size: 0.12))
  }
}
#let draw-coin(p) = {
  import cetz.draw: *
  circle(p, radius: 0.1, fill: ctp.yellow.rgb, stroke: 0.4pt + ctp.yellow.rgb.darken(30%))
}
#let draw-sticker(p) = {
  import cetz.draw: *
  let (x, y) = p
  line((x, y + 0.2), (x + 0.07, y + 0.07), (x + 0.21, y + 0.06), (x + 0.1, y - 0.04), (x + 0.13, y - 0.19), (x, y - 0.1), (x - 0.13, y - 0.19), (x - 0.1, y - 0.04), (x - 0.21, y + 0.06), (x - 0.07, y + 0.07), close: true, fill: ctp.pink.rgb, stroke: 0.4pt + ctp.pink.rgb.darken(30%))
}
#let draw-shot(..pts, col: ctp.text.rgb, label: none) = {
  import cetz.draw: *
  let ps = pts.pos()
  line(..ps, stroke: (paint: col, thickness: 0.9pt, dash: "dashed"), mark: (end: ">", fill: col, size: 0.14))
  if label != none {
    let p = ps.at(1)
    circle(p, radius: 0.15, fill: col, stroke: none)
    content(p, text(size: 6pt, weight: "bold", fill: ctp.crust.rgb)[#label])
  }
}

// ---------------------------------------------------------------- third-person drawing
// A perspective view from behind the ball. Course points are x (right), y (forward) and z (up), with the ball at 0, 0.
#let eye = (y: -3.6, z: 4.0, pitch: 35deg, zoom: 9)
#let eye-depth(y, z) = (y - eye.y) * calc.cos(eye.pitch) - (z - eye.z) * calc.sin(eye.pitch)
#let seen(x, y, z: 0) = {
  let d = eye-depth(y, z)
  let up = (y - eye.y) * calc.sin(eye.pitch) + (z - eye.z) * calc.cos(eye.pitch)
  (eye.zoom * x / d, eye.zoom * up / d)
}
#let seen-size(y, r, z: 0) = eye.zoom * r / eye-depth(y, z)
#let view-disc(x, y, r, ..style) = {
  import cetz.draw: *
  line(..range(0, 360, step: 15).map(a => seen(x + r * calc.cos(a * 1deg), y + r * calc.sin(a * 1deg))), close: true, ..style)
}
#let view-tree(x, y) = {
  import cetz.draw: *
  line(seen(x - 0.45, y), seen(x, y, z: 1.4), seen(x + 0.45, y), close: true, fill: ctp.teal.rgb.darken(62%), stroke: 0.5pt + ctp.teal.rgb.darken(45%))
}
#let lane = (half: 1.25, near: -1.1, far: 11)
#let view-course() = {
  import cetz.draw: *
  rect((-2.75, -3.95), (2.75, 4.6), fill: ctp.teal.rgb.darken(78%), stroke: 1.6pt + ctp.surface2.rgb, radius: 0.25)
  for x in (-1.4, -0.5, 0.4, 1.3) { view-tree(x, lane.far + 0.5) }
  for y in (9.5, 8, 6.5, 5, 3.5) { view-tree(-1.8, y); view-tree(1.8, y) }
  line(
    seen(-lane.half, lane.near), seen(lane.half, lane.near), seen(lane.half, lane.far), seen(-lane.half, lane.far),
    close: true, fill: ctp.green.rgb.darken(58%), stroke: 0.8pt + ctp.green.rgb.darken(25%),
  )
}
#let view-wall(x0, x1, y, h: 0.3) = {
  import cetz.draw: *
  let edge = 0.5pt + ctp.overlay1.rgb
  line(seen(x0, y), seen(x1, y), seen(x1, y, z: h), seen(x0, y, z: h), close: true, fill: ctp.surface1.rgb, stroke: edge)
  line(seen(x0, y, z: h), seen(x1, y, z: h), seen(x1, y + 0.3, z: h), seen(x0, y + 0.3, z: h), close: true, fill: ctp.surface2.rgb, stroke: edge)
}
#let view-ball(x: 0, y: 0, r: 0.15) = {
  import cetz.draw: *
  circle(seen(x, y, z: r), radius: seen-size(y, r, z: r), fill: ctp.text.rgb, stroke: 0.5pt + ctp.overlay2.rgb)
}
// An upright doorway, with the colour of the side that faces the viewer.
#let view-portal(x, y, side) = {
  import cetz.draw: *
  let (half, post, top) = (0.4, 0.09, 0.8)
  let panel(x0, x1, z0, z1, ..style) = line(
    seen(x + x0, y, z: z0), seen(x + x1, y, z: z0), seen(x + x1, y, z: z1), seen(x + x0, y, z: z1), close: true, ..style,
  )
  panel(-half, half, 0, top, fill: side.transparentize(45%), stroke: none)
  for (x0, x1, z0, z1) in ((-half - post, -half, 0, top + post), (half, half + post, 0, top + post), (-half, half, top, top + post)) {
    panel(x0, x1, z0, z1, fill: ctp.mauve.rgb, stroke: none)
  }
}
#let view-hole(x, y) = {
  import cetz.draw: *
  view-disc(x, y, 0.26, fill: ctp.crust.rgb, stroke: 0.6pt + ctp.overlay2.rgb)
  line(seen(x, y), seen(x, y, z: 1.3), stroke: 0.9pt + ctp.text.rgb)
  line(seen(x, y, z: 1.3), seen(x + 0.55, y, z: 1.12), seen(x, y, z: 0.94), close: true, fill: ctp.red.rgb, stroke: none)
}
#let view-coin(x, y) = {
  import cetz.draw: *
  circle(seen(x, y, z: 0.16), radius: seen-size(y, 0.11, z: 0.16), fill: ctp.yellow.rgb, stroke: 0.4pt + ctp.yellow.rgb.darken(30%))
}
#let view-dots(from, to, n, col: ctp.text.rgb) = {
  import cetz.draw: *
  for i in range(n + 1) {
    let (x, y) = from.zip(to).map(((a, b)) => a + (b - a) * i / n)
    circle(seen(x, y), radius: seen-size(y, 0.05), fill: col, stroke: none)
  }
}
