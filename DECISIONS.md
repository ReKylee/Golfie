# Decision log

Add an entry every time the team makes a real choice: a tool, a design, a trade-off.
About 1–2 entries a week. Append new entries at the end of the file. Write the reasoning yourselves; AI may fix the wording.

## Template

```text
### YYYY-MM-DD — [The decision, in a few words]
Options: [A] / [B] / [C]
Chose: [what] — [why]
AI: [what the AI suggested, and what you did with it — or "not used"]
Who: [name(s)]
```

---

## Snake Post

### 2026-11-03 - Snake length limit

Options: Restrict / Unrestricted  

Chose: Restrict - Unlimited length will disrupt controls, gameplay choices(such
as what's my next package) and visuals  

AI: Not Used
Who: Kylee & Peleg

### 2026-11-03 - Number of perk slots and which are permanent

Chose: The player has a starting passive perk slot, but stronger upgrades
require taking up a precious package slot that could've been used to deliver
more packages.  

AI: Not Used
Who: Kylee & Peleg

### 2026-11-03 - Daily mail sorting minigame

Chose: Once a day the player can take the mail sorting minigame where they throw
envelopes into one of six matching bins. Depending on various factors they get
rewarded. They can take the challenge again with an IAP.  

AI: Not Used
Who: Kylee & Peleg

### 2026-11-03 - Upgrade your upgrades in the shop

Chose: In the shop you can choose to invest and upgrade the various random
upgrades that appear throughout the run, as well as the passive perks. rewarded.

AI: Not Used
Who: Kylee & Peleg

### 2026-11-03 - Introduce a tier/level system in the game

Chose: Player will earn XP, compete on the leaderboard and climb up the ranks by
doing various in game challenges, daily challenges, playing session  

AI: Not Used
Who: Kylee & Peleg

### 2026-11-11 - Initial art style for UI

Options: Regular 2D / Pre-rendered 3D models / 3D Models

Chose: Pre-rendered 3D Models - We wanted a sketchy, toon artstyle to make it
feel like the snake is living in a diorama, but regular 3D scenes aren't
responsive for different screen sizes so we compromised on pre-rendering using
an editor tool to have control over how the models look but to still use uGUI.
We also tried putting the meshes in unity's Canvas and that technically worked
but wasn't properly responsive.

AI: Used to create the editor tool for faster design iterations.
Who: Kylee & Peleg

### 2026-11-11 - Screen transition

Options: Different scenes(which means some inter-scene transition) / One screen
slide in / One scene dive in

Chose: We initially took inspiration from Jetpack
Joyride's "tap to play" and the game screen always being visible with you
jumping into action, so we wanted a similar experience and a snake diving in to
deliver mail is hilarious. We use Kylee's preferred tweening library LitMotion for our coded animations.

AI: Not Used
Who: Kylee & Peleg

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

### 2026-11-16 - Initial Assembly Definitions

Chose: Services and Currency since those are ones that we're pretty sure will
stay for the rest of the project, unlike Menu/Menu3D and the Upgrades folder
which are temporary.

AI: Not Used
Who: Kylee & Peleg

### 2026-11-18 - Daily Reward Reset Time

Chose: Reset the daily reward at 00:00 UTC instead of the phone's local time so the player can't claim more than once by changing their device's time zone.

AI: Used to assist in code and explain.
Who: Peleg

### 2026-11-18 - Meta Assembly Definition

Chose: A Meta assembly definition, because meta features like the daily reward will stay for the rest of the project.

AI: Used.
Who: Peleg

---

## Golfie

### 2026-12-01 - Golfie pivot

Chose: We chose to pivot to a golf puzzle game that better matches the course's requirements.

AI: Not Used
Who: Kylee and Peleg

### 2026-12-03 - Playing offline

Options: Sync the phone's save / Verify each win when the player reconnects

Chose: Verify each win. We want players to be able to finish a downloaded
course offline. Their rewards and leaderboard scores will wait for the
server to check the win, since anyone can edit a local save.

AI: Not Used
Who: Kylee

### 2026-12-03 - In-app purchases

Options: Google Play only / Unity IAP with verification for each store

Chose: Unity IAP - We haven't settled on a store. We'll verify the purchase
with the store that sold it and save what the player bought before confirming
the order, so closing the game halfway through won't cost them their purchase.

AI: Not Used
Who: Kylee

### 2026-12-03 - Save format

Options: One string for the whole profile / A key per value

Chose: A key per value - Buying a skin changes what the player owns and how
much currency they have left. We can save both changes together without
rewriting the rest of the profile.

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
Cloud Content Delivery and set the sale dates in Remote Config. Eligible
real-money offers remain visible while store metadata loads. Checkout needs
matching Unity IAP catalog IDs and the store's localized price.

AI: Not Used
Who: Kylee

### 2026-12-05 - Opening the map offline

Chose: Open the map from the player's saved profile. Bootstrap loads the
rules and starts the services first. The server connects in the background
so an outage doesn't keep us on the loading screen.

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

Keep the 60 FPS target in Bootstrap. It gives us 16.7 ms per frame for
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

### 2026-12-07 - Critical saves and offline play

Chose: Read critical player data directly through Unity Cloud Save in
ISaveService. Cloud Code validates commands and writes protected data.
Device settings stay in PlayerPrefs through ISettingsService.

Keep confirmed progress and pending offline commands on the device so the
game opens without a connection. Sync the commands in batches. The server
checks them against its rules and grants each accepted result once. Never
upload a local wallet balance or let pending rewards fund a purchase.

Retry uncertain batches with the same ID and payload. After a revision
conflict, read cloud progress and receipts first. Rebase a result once only
if its original attempt or permit still matches; never reissue spending
automatically. Keep unresolved commands visible for review.

AI: Not Used
Who: Kylee

### 2026-12-07 - Economy authoring and cached rules

Chose: Remote Config owns independently versioned rules and whole catalogs.
CoreCatalog contains the default items; event catalogs own their additions
and may offer core items by uSKU. A manifest pins the exact resource versions.
Shared types and validation serve both Cloud Code and the client. Course
areas group ordered definitions with stable string IDs. CourseCatalog is
a thin view of its area in the assigned graph, not another rule list.

EconomyConfig supplies bundled defaults and caches the player's latest
assigned definition. Keep IEconomyService for gameplay actions. Use a visual
Odin Editor to edit the canonical resources, preview payouts and pull changes.
Native Deployment publishes resources before their manifest and active pointer.
Retain versions needed by attempts, offline results and unresolved purchases.

AI: Not Used
Who: Kylee

### 2026-12-07 - Content delivery

Chose: Keep core assets local for now. CCD activation waits for billing and
bucket setup. Future event assets use native remote Addressables groups and
the same uSKU addresses; publish their content before enabling their offers.
An expired sale must leave owned items available.

AI: Not Used
Who: Kylee

### 2026-12-07 - Development and production

Chose: Run the same authentication, save and economy logic in both
environments. Environment values select the deployment. Separate build
profiles keep development tools out of the production app.

Use Unity's service controls and store verification for sensitive operations.
The trusted development environment may disable app integrity through
golfie_require_integrity for Editor and service testing. Other environments
always require integrity; the client cannot change this policy. Course
approval and purchase-provider verification remain enforced.

Batch commands to control request cost; individual shots stay on the device.

AI: Not Used
Who: Kylee