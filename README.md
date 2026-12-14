# Golfie

Kylee Benisty and Peleg Ben Dor, Mobile Game Development, Shenkar

Golfie is a portrait mini-golf puzzle game for Android. The project includes the level map, shop, accounts, rankings and reward presentation. Playable courses and the Club aim guide remain in development. The development Scorecard exercises the economy without simulating a golf shot.

[Game design document](Golfie_GDD/Golfie_GDD.pdf) | [Typst source](Golfie_GDD/Golfie_GDD.typ) | [Economy sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970) | [Decisions](DECISIONS.md) | [Art credits](CREDITS.md)

## Run the project

1. Fetch Git LFS assets with `git lfs pull`. Open `Unity/Golfie` in Unity **6000.7.0f1** with Android Build Support. Let Unity resolve the packages and generate Cloud Code client bindings. Import the SVG icons with graphics enabled. On a build machine, omit `-nographics` to avoid blank textures in the UI atlas.
2. Open [Bootstrap](Unity/Golfie/Assets/_Project/Scenes/Bootstrap.unity) and enter Play Mode. The map uses installed data while the account connects. First launch without internet offers the included practice content.
3. For online work, sign in to Unity, open **Services > Golfie** and select **development-next** in the environment menu. Check the [deployment instructions](Unity/Golfie/Assets/_Project/Cloud/README.md) before publishing. Keep server secrets in UGS Secrets.
4. For Android, choose **Android Development** for an instrumented APK or **Android Production** for a release AAB. Production requires provider setup, a release signing key and the Google Cloud project number. Use a [clean build](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/build-clean-build) for release verification.

After the age prompt, eligible players sign in anonymously. In **Settings > Member**, choose **Link guest progress** to keep this player on a new Unity Player Account. Choose **Restore existing account** to load a previous player. Switching replaces guest progress on this device. Rewards stay with the player who earned them. Sync pending results before switching or uninstalling.

Under-13 profiles can select every included hole. A local win moves the Play button to the next hole on this device. Local play keeps cloud rewards, purchases, standings, ads and Analytics off. Teens can save online. Ads are adult-only. Configured builds check ad privacy automatically and show any required forms. Analytics needs a separate adult opt-in.

To retest onboarding, open **Services > Golfie** and click **Reset age group** on **Overview** or **Development**. The age prompt returns the next time you enter Play Mode. You can reset during play without changing the current session, saved progress or privacy choices.

## Play offline

A returning player sees the last complete economy installed for that account. A server permit covers up to six offline wins over seven days. The game stores results locally and submits them on reconnect. A change to the relevant course area, win rewards, progression or event eligibility can invalidate a claim. An unrelated shop discount cannot.

Only confirmed progress pays for purchases and unlocks courses. Spending, daily gifts, paid abilities, Continues and rewarded ads require a connection. Offline wins count toward leaderboards once Cloud Code accepts them on reconnect.

## Edit the economy

In **Services > Golfie**, choose **Overview > Refresh environment** to compare [local Remote Config rules](Unity/Golfie/Assets/_Project/Data/RemoteConfig) with published versions and Game Overrides. Edit only the affected domains, increase their versions and save.

1. In **Schemas**, choose **Compare templates**. Use **Create missing** to register missing Remote Config Templates or **Bind Templates** to link existing ones. Both use your Unity Editor sign-in.
2. In **Services > Deployment**, select all changed `.rc` files and review the environment and versions before publishing. For a detailed comparison or changes to IAP listings and XP tiers, use **Services > Golfie > Deployment > Compare for publication**. Both paths preserve Template bindings. Use **Services > Golfie > Events > Deploy** for scheduled Game Overrides.
3. For a paid offer, choose **Shop > Inspect listing** to edit its [Unity IAP listing](Unity/Golfie/Assets/_Project/Data/IAP). Check that its uSKU matches the [item asset](Unity/Golfie/Assets/_Project/Data/Items). After **Compare for publication**, choose **Compare IAP listings** to review differences with the selected environment. Publishing a shop or a shop override also checks its listings before activation.
4. To include the saved values in a build, choose **Deployment > Update bundled defaults**. This checks that the required assets are local and updates the Bootstrap scene.

Cloud Code sends each player the assigned versions and any missing definitions. The game keeps the last complete installation for offline play. The [GDD](Golfie_GDD/Golfie_GDD.pdf) diagrams show how updates and pending results survive a restart.

## Verification

Run the affected Edit Mode and Play Mode fixtures in Unity Test Runner. Server tests use the `GolfieEconomy.Tests` Edit Mode assembly. Use disposable development accounts for connected checks. Build the design document with `typst compile Golfie_GDD/Golfie_GDD.typ` using Typst 0.15 or later.

Google Play purchases, Play Integrity on a distributed build, verified LevelPlay callbacks and remote CCD assets need their respective provider setups. A development scorecard and app integrity checks cannot prove physical course completion. See [release checks](Unity/Golfie/Assets/_Project/Cloud/README.md#release-checks) and the [request budget](Unity/Golfie/Assets/_Project/Cloud/README.md#request-budget).

The 13 December UGS checks passed in 130 server and 33 client Edit Mode cases and 27 Play Mode cases. Six Play Mode checks used disposable **development-next** accounts for save recovery, offline settlement and access control. The [development verification record](Unity/Golfie/Assets/_Project/Cloud/README.md#development-verification) also covers rankings, Game Overrides, purchase reviews and Analytics. [Android measurements](PERFORMANCE.md) identify the build and device used for each capture.

[Milestone 4](Milestones/4/README.md) | [Unity tests](Milestones/5/test-results.json) | [Milestone 6](Milestones/6/README.md) | [Account recovery video](Milestones/6/recovery.mp4)
