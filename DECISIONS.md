# Decision log

Record decisions and reasons supplied by the team. Keep coursework evidence under Milestones.

## Template

```text
### YYYY-MM-DD — [The decision, in a few words]
Options: [A] / [B] / [C]
Chose: [what] — [why]
AI: [what the AI suggested, and what you did with it — or "not used"]
Who: [name(s)]
```

---

## Decisions carried into Golfie

### 2026-11-11 - uGUI vs UI Toolkit

Chose: uGUI - We're familiar with it and our UI is nothing too crazy. We still
plan to work in a UI Toolkit-like way regarding data binding and such(Model View
and all that data driven goodness)

AI: Not Used
Who: Kylee & Peleg

### 2026-11-16 - Asynchronous ISaveService

Chose: Asynchronous ISaveService because it works for both Synchronous and Async
and cloud saves will need it later.

AI: Not Used
Who: Kylee & Peleg

### 2026-11-18 - Daily Reward Reset Time

Chose: Reset the daily reward at 00:00 UTC instead of the phone's local time so the player can't claim more than once by changing their device's time zone.

AI: Used to assist in code and explain.
Who: Peleg

## Golfie

### 2026-12-01 - Golfie pivot

Chose: We chose to pivot to a golf puzzle game that better matches the course's requirements.

AI: Not Used
Who: Kylee and Peleg

### 2026-12-03 - In-app purchases

Options: Google Play only / Unity IAP with verification for each store

Chose: Unity IAP - We haven't settled on a store. We'll verify the purchase
with the store that sold it and save what the player bought before confirming
the order, so closing the game halfway through won't cost them their purchase.

AI: Not Used
Who: Kylee

### 2026-12-03 - XP and account levels

Options: Change the XP needed to level up / Tune it along with XP per win

Chose: Tune both - We want a reason to try the next hole and a reason to go
back for a missed sticker. The first clear pays extra XP and replays still
count. We cap the XP needed per level so it doesn't keep taking more wins
to level up.

AI: Not Used
Who: Kylee

### 2026-12-04 - Scoring and rewards

Options: Put the course rules in the economy / Keep them separate

Chose: Keep them separate - We want to tune how hard it is to get 3 stars
on each hole, but only set what 3 stars pay once for the whole game.

AI: Not Used
Who: Kylee

### 2026-12-04 - Course order and replays

Options: Tie progress to the hole number / Tie it to the course

Chose: Tie it to the course. Completing a hole unlocks courses that require it.
If we rearrange the holes, players should still be able to replay the ones
they beat and keep their best star rating on each.

AI: Not Used
Who: Kylee

### 2026-12-04 - Art style for the level map

Options: Top-down / Three-quarter view

Chose: Three-quarter view - From above, the trees just looked like circles.
We wanted a country club with plush trees and greens that look like sewn-on
patches. We can show that depth and still keep the map in 2D.

AI: Not Used
Who: Kylee

### 2026-12-05 - Items and shop offers

Options: Make a new item for each offer / Let several offers share an item

Chose: Share the item. A ball skin can be in the regular shop and in a
skin bundle. Either way, the player owns the same skin. We give each item
a `uSKU` and each offer its own `catalogListingId`. We can put a pack on
sale without making a second copy of everything in it.

AI: Not Used
Who: Kylee

### 2026-12-05 - Seasonal shop catalogs

Options: Ship new shop content with an app update / Release it by catalog

Chose: Release it by catalog - We want to add a set of skins for an event
without making everyone update the game. We'll deliver the assets through
Cloud Content Delivery and schedule the sale with Game Overrides. Eligible
real-money offers remain visible while store metadata loads. Checkout needs
matching Unity IAP catalog IDs and the store's localized price.

AI: Not Used
Who: Kylee

### 2026-12-05 - Spending Coins on the Club

Chose: Club upgrades will let players see farther along a shot's path.
The first tier costs 100 Coins. We use a price multiplier of 1.38 and
save the new tier and the Coin balance together.

AI: Not Used
Who: Kylee

### 2026-12-05 - Calculating the player's rank

Chose: Save total XP and calculate the player's level and title from it.
We can go straight to the right level even if one win takes the player
up several levels.

AI: Not Used
Who: Kylee

### 2026-12-06 - Android frame rate

Keep the 60 FPS target on Android. It gives us 16.7 ms per frame for
smooth map transitions and responsive aiming. A higher target would use
more battery for little benefit while the ball is still.

AI: Not Used
Who: Kylee

### 2026-12-06 - Player identity

Keep Unity Player Accounts for linking and recovery. Unity Authentication
owns the player ID and username. The username is the public player name;
browser credentials stay with the provider. Linking keeps the same player.

A profile key scopes that ID to its project and environment. Google Play
uses a derived account hash. Neither is another player identity.

AI: Not Used

### 2026-12-07 - Unity Cloud Code

Options: Maintain the custom ASP.NET Core backend / Use Unity Cloud Code

Chose: Unity Cloud Code. The game needs an economy that a human can maintain.
Unity handles hosting and authenticated execution.

AI: Not Used
Who: Kylee

### 2026-12-07 - Content delivery

Chose: Keep core assets local for now. CCD activation waits for billing and
bucket setup. Future event assets use native remote Addressables groups and
the same uSKU addresses. Publish content before enabling its offers.
An expired sale must leave owned items available.

AI: Not Used
Who: Kylee

## Rebuild decisions

### 2026-12-13 - Account progress and offline results

Open the map from local data. First launch without an account offers practice on included content.
A returning player can earn pending rewards under a server permit for up to six wins in seven days.
On reconnect, compare the relevant course area, reward and progression versions and any applicable
event terms. A shop discount does not change a course payout. Only online play affects rankings.

Cloud Code owns the protected wallet and progress. Save the original command batch on the device
before sending it. Retry an uncertain request with the original identity and payload so a lost
reply cannot pay twice. Spend only confirmed funds. Keep device settings in PlayerPrefs.

### 2026-12-13 - Economy versions and installation

Use one active Remote Config JSON value per domain, ability, area and shop. Keep the version
and any deadline with its data. Game Overrides replace that value for a chosen audience and time.
Use the signed-in Unity Editor to create and bind Remote Config Templates. Check references
between resources and verify the required assets before publishing.

Ship the initial EconomyDefinition with the game. Save changed definitions once per project and
environment. Commit each player's assigned versions only when all required files and assets are
ready. This keeps the last complete installation available for the next offline launch. Keep
versions needed by pending claims, active attempts and unresolved purchases.

Use the same Remote Config assignment for the protected session and the device installation.
A second runtime fetch would repeat the assignment. The SDK cache replaces its latest response,
while the game needs account separation, asset readiness and earlier versions for unfinished rounds.
Settle compatible offline results in the opening request before issuing a new permit.

### 2026-12-13 - Service boundaries

Bootstrap wires dependencies. Use one ServiceProvider and narrow service interfaces for accounts,
saving, content, the economy, purchases, advertising, rankings, analytics and settings. Give designers
one Golfie window. Keep server, test and Editor dependencies out of player code.

Apply confirmed results directly. Batch compatible commands and keep shots local. Use Cloud Save
Triggers for online rankings and purchase reviews. After a verified ad reward or a refund,
notify the affected player to refresh their progress.

Use the assigned deadline to end an event on the device. For new events, use Unity Scheduler
to trigger a Cloud Code project message once at the start of each Game Override or after a base
publication. Each connected device requests the player's own assignment. A device that misses
the message receives the change on its next sync.

### 2026-12-13 - Development and release

Use a fresh development environment within the same Unity project. Preserve production, linked
accounts and unresolved payment evidence. Determine integrity requirements on the server using
the trusted environment identity. Keep the policy out of Remote Config. Require provider verification
for real payments in every environment. Simulated orders and ad previews cannot grant cloud rewards.

## Gameplay

### 2026-12-08 - Aiming and turning the camera

Options: Drag from the ball / Drag below a fixed screen height / Drag below a line just above the ball

Chose: Drag below a line just above the ball - One finger both aims and turns the camera. A drag that starts above the line turns the camera, and one below it aims. The camera stays still while aiming.

AI: Claude wrote `ShotController`.
Who: Peleg

### 2026-12-08 - Shot direction

Chose: The ball goes the opposite way to the drag, flat with a small hop that grows with power.
Dragging up past the start gives no power, so the ball never comes back toward the camera.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-09 - World scale and gravity

Options: Real-size ball / Ten times real size

Chose: Ten times real size - One unit is a metre and the ball is 0.45 m across. We size pieces with ProBuilder's Shape Size and keep Transforms at scale 1. PhysX's default settings work well at this size. Gravity is -20, tuned by feel.

AI: Not Used.
Who: Peleg

### 2026-12-13 - Aim guide

Options: A fixed-length line / A line that ends where the ball stops

Chose: A line that ends where the ball stops - It follows the ball's path and narrows when the ball would roll past its length. The Club upgrade makes it longer. It's worked out from the ball's physics values, so it's cheap enough to redo while aiming. It's fairly accurate on flat ground, ramps and walls. Wind and portals will need adding to it.

AI: Claude wrote the path prediction and the tests that compare it with a real ball.
Who: Peleg

### 2026-12-14 - End of a move

Chose: The ball stops once it's slower than 0.05 m/s on nearly flat ground, and the next shot waits for it. A ball crawling near a stair edge used to let us aim while it was still moving. The aim  guide ends by the same rule.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-15 - Surfaces

Options: A surface component or asset / Presets / A look and a physics material with the same name

Chose: A look and a physics material with the same name - Each ProBuilder shape gets its look from `Art/Surfaces` on the Mesh Renderer and the physics material of the same name on the Mesh Collider. A component would only hold those two references. The aim guide already reads the physics material, so a new surface needs no code.

Who: Peleg

### 2026-12-15 - The hole

Options: A trigger the ball falls through / Cutting each green by hand in ProBuilder / A Hole prefab and a command that cuts the green around it

Chose: A Hole prefab and a Cut Hole command - The ball drops through a real opening, so the aim guide shows the same path as the shot. The hole is the same size in every level, and moving it only needs another cut. The cup is black and 1.5 m deep so it reads as a pit, not a cup.

AI: Claude compared how other golf games make holes and wrote `HoleCutter`. Peleg asked for a fixed-size hole that's easy to move, and for the black, deeper cup.
Who: Peleg

### 2026-12-15 - Out of bounds

Options: Trigger boxes around the course / One trigger over the course / The forest ground itself

Chose: The forest ground itself - The ball is out when it touches ground with the Forest physics material. There are no extra objects to place, and a ball in the cup can never set it off. The forest is level with the green, so the ball only touches it once its centre has crossed the edge, and a ball resting on the lip stays in. Forest goes behind the walls too, for balls that jump them.

AI: Claude suggested trigger boxes first. Peleg suggested detecting the forest, and Claude wrote the code.
Who: Peleg

### 2026-12-16 - Winning and losing

Options: Win when the ball drops into the cup / Win when it comes to rest in the cup

Chose: Win when it comes to rest in the cup - A ball that clips the cup and pops back out doesn't count. Like the forest, the cup's physics material tells us the ball is in, so the Hole prefab needs no trigger. A hole on the last move still wins. The player loses when the last move ends anywhere else, and a ball that went out of bounds on its last move loses once it's back.

AI: Claude suggested reading the cup's physics material instead of adding a trigger to the Hole prefab, and wrote the code. Peleg chose to wait until the ball comes to rest.
Who: Peleg

### 2026-12-16 - Retry

Options: Reload the scene / Reset the attempt in place

Chose: Reset the attempt in place - The ball goes back to the start and the move count resets without reloading anything. Pickups, stickers, Undo and Hole Magnet will each reset themselves when the attempt restarts, so adding them won't change Retry.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-16 - A ball that flies past the forest

Chose: The ball is also out of bounds once it falls 5 m below where the shot started. A fast ball could fly over the forest without touching it and fall forever, and the move never ended. Measuring from the shot works wherever a level sits in the world. A level with a deeper drop needs a bigger Fall Depth on the ball.

AI: Peleg found the bug. Claude wrote the fix and its test.
Who: Peleg

### 2026-12-16 - Where the ball starts

Options: The ball's spot in the scene / A tee in each level

Chose: A tee in each level - Every level prefab has an empty Tee object on the ground where the ball starts. The ball goes onto it when the attempt starts and on every Retry, so where the ball sits in the scene doesn't matter.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-18 - The aim guide and the wind

Options: Stop at the field / Ignore the wind / Bend with the wind

Chose: Ignore the wind until the Club upgrade - Before the club's tier with the wind upgrade the guide draws the path as if there were no wind. With the upgrade, the guide bends with the wind.

AI: Not Used
Who: Peleg

### 2026-12-19 - The camera when the ball goes through a portal

Options: The camera's normal damping / A smoothed glide / A cut

Chose: The camera's normal damping - The view turns to the ball at once and slides over to it in about a second. The ball stays in the middle of the screen, and the player can still see where it went on the course.

AI: Not Used.
Who: Peleg

### 2026-12-19 - Out of bounds is measured from the lowest ground

Options: 5 m below where the shot started / 2 m below the lowest object in the level

Chose: 2 m below the lowest object in the level (this replaces the earlier 5 m rule) - this is for the case that the ball somehow flies beyond the forest without touching the floor. so we can still catch the out of bounds.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-20 - What a Button switches

Options: Link each Button to its targets in the Inspector / One Button switches everything of its kind in the level

Chose: Everything of its kind - A Button can be for Gates, Wind Fields or portals, and its color and icon should match. The ball can press it again to switch on/off. The icon glows while its targets are on.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-20 - A gate that rises under the ball

Options: Wait until the ball has left / Rise and push the ball out

Chose: Rise and push the ball out - The gate blocks the ball at once and only the visible block slides up, so the ball gets pushed out to the side.

AI: Not Used.
Who: Peleg

### 2026-12-20 - Where the ball sits on the screen

Chose: Below the middle, with a wider view - Better feel, gives the player a bigger view of the screen and still leaves enough room for a full-power drag below it.

AI: Not Used.
Who: Peleg

### 2026-12-22 - Buttons list what they switch (fix)

Chose: In the Inspector, a button lists what it switches. When the ball rolls over, the icon lights up for a moment. (This replaces the 2026-12-20 entry).

AI: Claude wrote the code.
Who: Peleg

### 2026-12-22 - The whole gate slides (fix)

Chose: The gate is a mesh block that slides into the ground (this replaces the 2026-12-20 entry). The collider gets turned off only while the gate is lowered all the way, so there's no bump when a ball rolls over it.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-22 - Retry restarts the puzzle components (fix)

Chose: The round collects the level's components once and restarts them on Retry (this changes the 2026-12-16 entry). Each component has a checkbox in the Inspector for how it starts.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-24 - A ball that flies past the forest (fix)

Chose: The ball is "out of bounds" once it touches the forest or falls below Y=-10 (this replaces the 2026-12-19 entry). No need to find the lowest object, this is simpler.

AI: Claude wrote the code.
Who: Peleg

### 2026-12-24 - Undo and Out of bounds put the level back

Chose: Before every shot, save in a stack where the ball was which puzzle components were on. Undo and out of bounds put everything back. Undo doesn't work after a loss (Must buy Continue or restart). If a Continue is bought, it clears the stack (so you can't go further back than that with Undo).

AI: Claude wrote the code.
Who: Peleg

### 2026-12-24 - The camera jumps with the ball

Chose: On Retry, Undo and out of bounds the camera jumps with the ball instead of following it (better feel).

AI: Claude wrote the code.
Who: Peleg
