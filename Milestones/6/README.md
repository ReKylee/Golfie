# Milestone 6: Unity Cloud Code

Golfie uses Unity Authentication, Cloud Code, protected Cloud Save and Remote Config. The [verification record](cloud-verification.json) contains the deployed artifact, accepted requests and independent Cloud Save readbacks. Device gameplay evidence uses the development-only manual Scorecard.

## Acceptance checklist

| Requirement | Implementation and evidence |
| --- | --- |
| Linked UGS project | Project `e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f`; the Development build selects the development environment. |
| Startup sign-in | Bootstrap starts Unity Authentication before Home, restoring the cached identity or signing in anonymously when online. Home can open after the bounded connection wait; Settings shows the current Player ID. |
| Real cloud progress | `ISaveService` reads protected Cloud Save through Unity's SDK. Cloud Code validates commands and atomically commits wallet, XP, course progress and receipts. The phone confirmed a Win, Club upgrade and unrewarded Abandon. |
| Remote Config | Bootstrap opens the assigned session after sign-in. Its immutable manifest supplies Remote Config values; `EconomyConfig` supplies the bundled ScriptableObject default. Examples below show distinct tuning values. |
| Offline play | After initial sign-in, the phone started offline and queued two Scorecard wins. Confirmed balances stayed unchanged. Reconnect submitted both in one batch and restored an empty queue. |
| Account recovery | Unity Player Accounts restored the original phone identity and confirmed progress after reinstall. The [recovery clip](recovery.mp4) is 36.5 seconds. |
| Data flow | The linked root diagram includes identity, local save and Cloud Save. |
| Conflict rule | The dated [critical-save decision](../../DECISIONS.md#2026-12-07---critical-saves-and-offline-play) defines cloud authority, receipt recovery and bounded retry. The stale-client check below verifies rejection without another charge. |

**Account design:** Unity Player Accounts browser sign-in links and restores the account. The rubric's separate username/password form is not implemented.

## Remote tuning

| Value | Development manifest 12 | Targeted variant 13 |
| --- | --- | --- |
| Coins for one/two/three stars | 50 / 100 / 150 | 60 / 120 / 180 |
| Completion XP | 40 | 40 |
| First Club upgrade | 100 Coins | 100 Coins |

The native Game Override targets only designated proof accounts using a server-derived player identity. The control SDK account earned 150 Coins for a three-star result; the phone earned 180. Both observed arms shared a configuration hash, so accepted rules version 12 or 13 identifies the arm. Untargeted clients could not request variant 13 directly.

## Data flow

See the [current data-flow diagram](../../README.md#data-flow), including Unity sign-in, the local account cache and Cloud Save.

`ISettingsService` keeps device preferences in PlayerPrefs. The account cache belongs to one environment and player. It stores confirmed progress, retained definitions, pending commands and the exact in-flight request.

An online round captures its assigned rules when it starts. An offline permit pins its rules, ordered claim slots and expiry. Pending rewards cannot be spent. The server writes a result receipt with each accepted batch.

## Offline and conflict evidence

The phone queued two offline wins while confirmed progress stayed at 310 Coins and 240 XP. Reconnect committed one batch, reaching 670 Coins and 400 XP with permit slot 2. Restoring the authentic pre-acknowledgment cache simulated a crash; normal startup reconciled the existing receipt. Every protected value and write lock remained unchanged.

The native SDK also tested two requests captured from revision 4. The first Club upgrade committed revision 5, 200 Coins and tier 1. The stale request returned `Conflict/revision_changed`, preserved progress and history, and created no receipt. This used two captured snapshots on one test profile.

Cloud Save owns confirmed progress. A compatible Win or OfflineWin may be rebased once after a revision conflict if its attempt or permit still matches. Spending is not automatically resubmitted under a new request ID. Unresolved commands stay visible for review. Uninstalling before synchronization can erase local pending claims.

## Reinstall video

[Watch the recovery clip](recovery.mp4). It shows the first launch after a fresh reinstall and Unity Player Accounts recovery. Provider authorization and waiting are omitted. The recovered state in this recording is revision 13, 670 Coins and 400 XP.

## Final Android checks

The [29-second phone clip](android-smoke.mp4) shows shared shop previews, a development Scorecard Win and the pooled coin reward on returning Home. The confirmed 542 Coins and 640 XP survived a cold restart; the account stayed at Club tier 2 with no pending commands. Offline startup, Begin/Abandon and reconnect also passed.

Clean Development and Production packages from `71d7a99` passed environment, native symbol and asset checks. Production excludes the manual Scorecard and Editor/test code. The [verification record](cloud-verification.json) retains artifact hashes, build warnings and the phone's nonfatal native asset-delivery startup diagnostic. Release signing and real Play purchases remain provider setup work.

## Analytics

The application records assigned configuration and confirmed commands after consent. The canonical string course ID uses `course`. Event Manager mappings are verified in development and production. The [accepted Win event](analytics-event.json) matches the disposable native SDK proof: `core_01`, rules 12, +150 Coins and +120 XP. The original identity and denied consent were restored.

The exact deployment and test results are in [cloud-verification.json](cloud-verification.json). [Cloud setup](../../Unity/Golfie/Assets/_Project/Cloud/README.md) documents environment prerequisites. The proof override is ineligible, and obsolete Remote Config resources were removed without changing retained definitions or policies. Both environments retain the eight authored IAP listings.
