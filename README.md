# Golfie

Kylee Benisty and Peleg Ben Dor, Mobile Game Development, Shenkar

Golfie is a portrait mini-golf puzzle game for Android. The project includes the level map, shop, accounts, rankings and reward presentation. Playable courses and the Club aim guide remain in development. The development Scorecard exercises the economy without simulating a golf shot.

[Game design document](Golfie_GDD/Golfie_GDD.pdf) | [Typst source](Golfie_GDD/Golfie_GDD.typ) | [Economy sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970) | [Decisions](DECISIONS.md) | [Art credits](CREDITS.md)

## Run the project

1. Fetch Git LFS assets with `git lfs pull`. Open `Unity/Golfie` in Unity **6000.7.0f1** with Android Build Support. Let Unity resolve the packages and generate Cloud Code client bindings. Import the SVG icons with graphics enabled. On a build machine, omit `-nographics` to avoid blank textures in the UI atlas.
2. Open [Bootstrap](Unity/Golfie/Assets/_Project/Scenes/Bootstrap.unity) and enter Play Mode. The map uses installed data while the account connects. First launch without internet offers the included practice content.
3. For online work, sign in to Unity, open **Services > Golfie** and select **development-next** in the environment menu. Check the [deployment instructions](Unity/Golfie/Assets/_Project/Cloud/README.md) before publishing. Keep server secrets in UGS Secrets.
4. For Android, choose **Android Development** for an instrumented APK or **Android Production** for a release AAB. Production requires provider setup, a release signing key and the Google Cloud project number. Use a [clean build](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/build-clean-build) for release verification.

Unity Authentication starts anonymously. Link a Unity Player Account in Settings to recover confirmed progress after reinstalling or changing phones. Pending offline results stay on the original device. Sync before uninstalling.

## Play offline

A returning player sees the last complete economy installed for that account. A server permit covers up to six offline wins over seven days. The game stores results locally and submits them on reconnect. A change to the relevant course area, win rewards, progression or event eligibility can invalidate a claim. An unrelated shop discount cannot.

Only confirmed progress pays for purchases and unlocks courses. Spending, daily gifts, paid abilities, Continues and rewarded ads require a connection. Leaderboards count online results only.

## Edit the economy

In **Services > Golfie**, choose **Overview > Refresh environment** to compare [local resources](Unity/Golfie/Assets/_Project/Cloud/Economy) with published versions and Game Overrides. Edit only the affected domains, increase their versions and save.

1. In **Schemas**, choose **Compare templates**. Use **Create missing** to register missing Remote Config Templates or **Bind Templates** to link existing ones. Both use your Unity Editor sign-in.
2. In **Deployment**, choose **Compare for publication**. Review the target environment, changes and retained versions before choosing **Publish and activate**. For a scheduled Game Override, use **Events > Deploy** to retain the Template bindings on overridden values.
3. To include the saved values in a build, choose **Deployment > Update bundled defaults**. This updates the Bootstrap scene.

Cloud Code sends each player the assigned versions and any missing definitions. The game keeps the last complete installation for offline play. The [GDD](Golfie_GDD/Golfie_GDD.pdf) diagrams show how updates and pending results survive a restart.

## Verification

Run the affected Edit Mode and Play Mode fixtures in Unity Test Runner. Server tests use the `GolfieEconomy.Tests` Edit Mode assembly. Use disposable development accounts for connected checks. Build the design document with `typst compile Golfie_GDD/Golfie_GDD.typ` using Typst 0.15 or later.

Google Play purchases, Play Integrity on a distributed build, verified LevelPlay callbacks and remote CCD assets need their respective provider setups. A development scorecard and app integrity checks cannot prove physical course completion. See [release checks](Unity/Golfie/Assets/_Project/Cloud/README.md#release-checks) and the [request budget](Unity/Golfie/Assets/_Project/Cloud/README.md#request-budget).

The 13 December verification covered 227 Edit Mode, 75 UI Play Mode and seven live UGS cases, including focused reruns. See the [current UGS checks](Unity/Golfie/Assets/_Project/Cloud/README.md#development-verification) and [Android measurements](PERFORMANCE.md). Earlier coursework evidence covers the builds named in each record.

[Milestone 4](Milestones/4/README.md) | [Unity tests](Milestones/5/test-results.json) | [Milestone 6](Milestones/6/README.md) | [Account recovery video](Milestones/6/recovery.mp4)
