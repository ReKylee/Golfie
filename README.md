# Golfie

Kylee Benisty and Peleg Ben Dor, Mobile Game Development, Shenkar

Golfie is a portrait mini-golf puzzle game for Android. The project includes the level map, shop, account and reward presentation. Playable courses and the Club aim guide remain in development. The development Scorecard exercises the economy without simulating a golf shot.

[Game design document](Golfie_GDD/Golfie_GDD.pdf) | [Typst source](Golfie_GDD/Golfie_GDD.typ) | [Economy sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970) | [Decisions](DECISIONS.md) | [Art credits](CREDITS.md)

## Run the project

1. Fetch Git LFS assets with `git lfs pull`. Open `Unity/Golfie` in Unity **6000.7.0f1** with Android Build Support. Let Unity resolve the packages and generate Cloud Code client bindings.
2. Open [Bootstrap](Unity/Golfie/Assets/_Project/Scenes/Bootstrap.unity) and enter Play Mode. The map uses installed data while the account connects. First launch without internet offers the included practice content.
3. For online work, select **development-next** in the linked Unity project. Check the [environment and deployment instructions](Unity/Golfie/Assets/_Project/Cloud/README.md) before publishing anything. Keep server secrets in UGS Secrets.
4. For Android, choose **Android Development** for an instrumented APK or **Android Production** for a release AAB. Production requires provider setup, a release signing key and the Google Cloud project number. Use a [clean build](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/build-clean-build) for release verification.

Unity Authentication starts anonymously. Link a Unity Player Account in Settings to recover confirmed progress after reinstalling or changing phones. Pending offline results stay on the original device. Sync before uninstalling.

## Play offline

A returning player sees the last complete economy installed for that account. A server permit covers up to six offline wins over seven days. The game stores results locally and submits them on reconnect. A change to the relevant course area, win rewards, progression or event eligibility can invalidate a claim. An unrelated shop discount cannot.

Only confirmed progress pays for purchases and unlocks courses. Spending, daily gifts, paid abilities, Continues and rewarded ads require a connection. Leaderboards count online results only.

## Edit the economy

Open **Services > Golfie** and confirm the environment. Compare the deployed versions with the [local resources](Unity/Golfie/Assets/_Project/Cloud/Economy). Edit the domain that changes and advance its version. Check references and assets, preview the change, then publish it with any required retained versions. Use Game Overrides for schedules, audiences and experiments. Generate the bundled defaults from the domains intended to ship.

Each course area, shop, ability and tuning domain has its own version. Cloud Code returns the selected versions and any missing definitions in the authenticated session. The save service prepares content and commits the assignment for that account. The next offline launch reuses it. [The GDD](Golfie_GDD/Golfie_GDD.pdf) includes the installation and transaction diagrams.

## Verification

Run the affected Edit Mode and Play Mode fixtures in Unity Test Runner. Server tests use the `GolfieEconomy.Tests` Edit Mode assembly. Use disposable development accounts for connected checks. Build the design document with `typst compile Golfie_GDD/Golfie_GDD.typ` using Typst 0.15 or later.

Google Play purchases, Play Integrity on a distributed build, verified LevelPlay callbacks and remote CCD assets need their respective provider setups. A development scorecard and app integrity checks cannot prove physical course completion. See [release checks](Unity/Golfie/Assets/_Project/Cloud/README.md#release-checks) and the [request budget](Unity/Golfie/Assets/_Project/Cloud/README.md#request-budget).

Earlier coursework evidence covers the builds named in each record. It does not verify the current revision.

[Milestone 4](Milestones/4/README.md) | [Device profiling](PERFORMANCE.md) | [Unity tests](Milestones/5/test-results.json) | [Milestone 6](Milestones/6/README.md) | [Account recovery video](Milestones/6/recovery.mp4)
