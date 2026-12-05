# Golfie

Kylee Benisty and Peleg Ben Dor · Mobile Game Development, Shenkar

Golfie is a portrait mini-golf puzzle game for Android. Drag back from the ball and release to shoot. Use portals, buttons and wind fields to reach the hole before you run out of moves.

The **current demo** includes the level map, daily rewards, shop and skin previews. The six courses aren't playable yet. Live checkout is disabled.

[Game design document](Golfie_GDD/Golfie_GDD.pdf) · [Typst source](Golfie_GDD/Golfie_GDD.typ) · [Economy sheet](https://docs.google.com/spreadsheets/d/1v08xqfFJy3RNB0_azuhgwivjPj4YYFMfA38YLg2nCNc/edit?gid=2000618970#gid=2000618970)

## Run the demo

Open `Unity/Golfie` in **Unity 6000.6.8f1** and play the `Bootstrap` scene. Keep `Shared` and `Cloud` beside `Unity`. Install the **.NET 10 SDK** to use the [local test wallet](#local-purchases).

For Android, install Android Build Support and build with the **Android™ DEMO** profile. It includes `GOLFIE_DEMO` and uses a separate offline save. Keep that define out of release builds.

## Local purchases

Play Mode and the **Local Purchases** editor window share a test wallet. You can simulate a [Coin pack purchase](Unity/Golfie/Assets/_Project/Data/Shop/Listings/coin_bundle_small.ucat) and spend the Coins in the game without making a payment. The map opens while the server connects. [Offline rewards](Cloud/README.md#offline-wins) stay pending until confirmed.

## Tests

Run the Edit Mode and Play Mode suites in Unity Test Runner. For backend checks, run `dotnet run --project Cloud/Checks -c Release` from the repository root.

## Project links

| Area | Resources |
| --- | --- |
| Unity | [Scripts and tests](Unity/Golfie/Assets/_Project/Scripts) · [Configuration](Unity/Golfie/Assets/_Project/Data/Config) · [Gameplay items](Unity/Golfie/Assets/_Project/Data/Economy/Items) · [Shop assets](Unity/Golfie/Assets/_Project/Data/Shop) |
| Shared rules | [Unity package](Shared/Rules) · [.NET project](Shared/Golfie.Rules.csproj) · [Courses](Shared/Rules/Courses) · [Economy](Shared/Rules/Economy) · [Shop catalog](Shared/Rules/Economy/Shop/ShopCatalog.cs) |
| Backend | [Source](Cloud) · [Setup and API](Cloud/README.md) |
| Store and content delivery | [Unity IAP catalogs](https://docs.unity.com/en-us/iap/catalogs-and-catalog-listings) · [Remote Catalog](https://docs.unity.com/en-us/iap/payment-providers/configure-remote-catalog) · [Google Play offers](https://developer.android.com/google/play/billing/one-time-product-multi-purchase-options-offers) · [Cloud Content Delivery](https://docs.unity.com/en-us/ccd/faq) |
| Coursework | [Milestone 2](https://github.com/ReKylee/Golfie/tree/main/Milestones/Milestone%202) · [Milestone 3](https://github.com/ReKylee/Golfie/tree/milestones/milestone-3) |
