#import "../common.typ": *

= Overview <overview>

== Summary

Golfie is a hybrid-casual puzzle mini-golf game for Android, played in portrait with one thumb from a third-person camera.
Each of its #level-count levels is a small, hand-made 3D course with a move limit. The player drags back from the ball to
aim, releases to shoot, and looks for a route to the hole through portals, buttons, doors and wind fields, past coins and
hidden stickers.

Sinking the ball earns 1 to 3 stars depending on how many moves are left, and more stars pay more coins and XP. A player
who runs out of moves can retry for free or buy #T.continue-moves extra moves. Boosters are bought and used during a
level: Undo a shot takes back the last shot, and Hole Magnet stays on for the rest of the level and pulls in a ball that stops
next to the hole.

Between levels, coins buy Club upgrades that extend the aim guide. Coins and diamonds buy ball and club skins. Every
#T.stickers-per-page stickers found fill an album page, which pays #T.album-page-gem diamond. XP advances the account level and earns titles and badges (@account-progression).

== Audience and goals

#table(
  columns: (auto, 1fr),
  [Topic], [Details],
  [Audience], [Players who like short, clever puzzles and the satisfaction of a perfect shot],
  [Session], [One level, 1–3 minutes],
  [Player goals], [Earn 3 stars on every level, find every sticker, fill album pages, max out the Club and collect every skin],
  [Reasons to return], [The daily gift grows with the streak (@daily-gift). The level map marks levels that still hide a sticker (@album). The leaderboard compares XP, stars and stickers (@leaderboards).],
)

== Design pillars <pillars>

+ Every level is a small puzzle. The player wins by planning a route and judging power, and there is no timer.
+ The next level is one tap away, and the result screen says how close the next star was.
+ Coins mark the main route. Stickers are hidden away from it.
+ Every level can be finished with 3 stars without upgrades or boosters.

== Vocabulary

#table(
  columns: (auto, 1fr),
  [Term], [Meaning],
  [Move], [One shot. The level is lost when no moves remain and the ball is not in the hole.],
  [Attempt], [One play of a level. Retrying starts a new attempt.],
  [Puzzle component], [A reusable part that changes the ball's path: Portal, Button, Door or Wind Field],
  [Booster], [Undo a shot or Hole Magnet, bought with coins during a level],
  [Continue], [#T.continue-moves extra moves in the same attempt, after running out],
  [Club], [The player's club. Its upgrades extend the aim guide.],
  [Aim guide], [The dotted line that previews the ball's path],
  [Sticker, album], [A collectible hidden in a level, and the book it goes into],
  [Account level], [The player's level across all courses, based on total XP],
)
