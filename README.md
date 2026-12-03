# Golfie

**Team:** Kylee Benisty | Peleg Ben Dor
**Course:** Mobile Game Development, Shenkar

## The game in one sentence

Go through portals, activate buttons and tread through windy terrains in this golf-based puzzle game.
Earn and spend coins on club upgrades, find hidden stickers, and finish every level with 3-star rating.

## How to open and build

1. Open `Unity/Golfie` in Unity 6000.6.8f1. Use the Bootstrap scene to play in the Editor.
2. In File → Build Profiles, create and activate a dedicated Android demo profile. Add `GOLFIE_DEMO` to that profile's scripting defines.
3. Build and run the offline demo on an Android phone.

The demo stores progress in PlayerPrefs. Production builds are blocked until an authenticated economy client is connected. Keep `GOLFIE_DEMO` out of shared player settings and release profiles. See [Cloud](Cloud/README.md) for integration requirements.

## Milestones

| Milestone | Folder Link |
| --------------- | --------------- |
| Milestone 2 | [Here](https://github.com/ReKylee/Golfie/tree/main/Milestones/Milestone%202) |
| Milestone 3 | [Here](https://github.com/ReKylee/Golfie/tree/milestones/milestone-3)
