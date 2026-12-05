# Hosting and operating costs

The deployment target is an ASP.NET Core 10 service on Cloud Run with [Cloud SQL for PostgreSQL in the same region](https://docs.cloud.google.com/sql/docs/postgres/connect-run). Unity Authentication supplies player identity. [Protected Cloud Save](https://docs.unity.com/en-us/cloud-save/concepts/player-data) holds balances and progress. PostgreSQL holds purchase records, account creation claims and approved rules.

| Host | Compatibility and security | Operational tradeoff |
| --- | --- | --- |
| Cloud Run | Runs the ASP.NET Core API. The server verifies Unity player tokens for the configured project and environment. Its service identity can access the database and Google APIs. | Replicas share one database. [Local files disappear](https://docs.cloud.google.com/run/docs/container-contract#file_system) when an instance stops. Cap instance count and connection pools to fit the database. |
| Unity Cloud Code C# | [Supports .NET 10](https://docs.unity.com/en-us/cloud-code/3.1.0/get-started) and supplies the authenticated execution context. Would need a module adapter and database access. | [15-second execution and 512 MB worker limits](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/reference/limits) constrain calls to external verifiers. |
| Local Unity checkout tool | Play Mode and simulated billing share a SQLite wallet. | Keep test credentials and balances isolated from live players. |

Cloud Run places the API beside its database and lets the team test the HTTP host locally. The team owns token validation, credential rotation and service configuration. Cloud Code would manage the host and player context, reducing that work. Either option needs access to the database and Google Play.

Putting balances in PostgreSQL too would let an order and its grant commit in one transaction. The [team's storage decision](../DECISIONS.md) keeps online balances in Cloud Save. This requires recovery across two stores. Never restore one independently and reopen sales without reconciling purchase records against grants.

## Service connections

Solid lines show server paths implemented locally. Dashed lines show planned connections. No service has been deployed.

```mermaid
flowchart TD
    Game["Unity Android game"] -.->|Sign in and link| Auth["Unity Authentication"]
    Game -.->|Bearer token and command| API["Golfie HTTP API"]
    Auth -->|Public signing keys| API
    API -->|Authenticated player| Session["Player session"]
    API -.->|Receipt and changed values| Game
    Session --> Rules["Shared C# rules"]
    Session <-->|Locked batch| Save["Protected Cloud Save"]
    Session <-->|Rules and orders| DB["PostgreSQL"]
    Session <-->|App and payment checks| Play["Google Play"]
```

```mermaid
flowchart TD
    Editor["Unity exports"] --> Review["Reviewed JSON pair"]
    Editor -.-> Config["Unity Remote Config"]
    Config -.->|Display settings| Game["Unity game"]
    Config -->|Default settings| Publish["Release approval"]
    Review -->|Expected version and content| Publish
    Publish --> Archive["Immutable SQL archive"]
    Archive --> API["Golfie HTTP API"]
    API -.->|Approved rules| Game
```

| Planned connection | Data and authority |
| --- | --- |
| Unity IAP to the store and Golfie | Start checkout with the server's account binding. The API checks the approved listing against the verified uSKU, grants each order once and acknowledges it. Unity consumes a consumable or fetches the confirmed non-consumable order. |
| Offline attempts to the live API | The client queues [win claims](README.md#offline-wins) in an account profile. Only server-confirmed rewards can fund purchases or unlock courses. |
| LevelPlay to Golfie | Require signed callbacks bound to eligible pending actions. Deduplicate by provider event ID. A client callback cannot grant an ad reward. |
| Golfie to Unity Leaderboards | Publish verified progress only. Deny direct player score writes and prevent stale retries from lowering scores. |
| Addressables and Cloud Content Delivery to Unity | Bundle submission courses. Download compatible cosmetics and later levels outside the transaction path. Keep owned items available after a sale. |
| Unity to Analytics | Send consented gameplay events separately. Never use telemetry as payment or gameplay proof. |

## Code and data boundaries

- [Golfie.Rules](../Shared/Golfie.Rules.csproj) contains the shared rules and contracts. Unity imports the [source package](../Shared/Rules) and the backend references the .NET project. Both check reported results against course limits. The backend cannot establish that the ball reached the hole.
- `Golfie.Backend` implements persistence and provider integrations. A permanent claim allows only one worker to initialize a protected account. A receipt write lock guards each subsequent batch. Order reservations and a protected purchase marker allow interrupted fulfillment to resume.
- `Golfie.Server` handles HTTP and authentication. Clients submit commands and evidence. Only the server selects the account and computes the grant. Limit the serving role to reading approved rules. Only the database owner sets up the tables.

An operator imports the default `economy_v2` and `courses_v2` from Unity Remote Config using separate read-only credentials. Publication validates both and archives them under one immutable version. A change in Remote Config takes effect on the server only after publication. The client can use the Unity SDK for display or fetch the approved pair through authenticated `GET /v1/rules`.

Each request that needs rules checks the latest version through an indexed SQL read and reuses the cached documents until publication. The server selects the current terms for checkout. An active attempt keeps its approved version, and a paid uSKU keeps its original grant even after retirement.

The split between snapshot reads and authorized commands follows Zoran Horvat's [EF Core aggregate example](https://www.youtube.com/watch?v=yvBECfWFX4Q). His [immutable invoice](https://github.com/zoran-horvat/immutable-domain-tools/blob/main/Demo/Models/Invoice.cs) illustrates preserving identity and validating related values together. The redemption outcomes follow his [worked purchase example](https://codinghelmet.com/articles/reduce-cyclomatic-complexity-special-case) and [error handling discussion](https://www.youtube.com/watch?v=K-fRYB3f4tg).

## Developer reports

| Project and source | Experience | Application to Golfie |
| --- | --- | --- |
| [Merc Storia, Happy Elements, slides 33, 46 and 99](https://www.slideshare.net/slideshow/cedec-2021/250046958) | The real-time service used Kestrel and shared C# with Unity. Under load, repeated Kubernetes lookups slowed discovery. Watching for changes fixed it. | Share rules with Unity. Measure the SQL version lookup under load before adding change notifications. |
| [PlayForOceans, Friedrich Wehrmann, §5.3](https://reposit.haw-hamburg.de/bitstream/20.500.12738/19148/1/MA_Design_and_development_of_a_hybrid_casual_game.pdf#page=39) | This hybrid-casual thesis project sent leaderboard updates to ASP.NET Core and MongoDB asynchronously at gameplay milestones. | Keep shots local. Wait for server confirmation before treating online rewards as spendable. |
| [FulFill, Pristn Technologies](https://pristntechnologies.com/en/fulfill/privacypolicy) and [Catchybara](https://www.catchybara.com/privacyPolicy.html) | The [iOS puzzle game](https://apps.apple.com/us/app/fulfill-paint-maze/id6810800943) and [Android collection game](https://play.google.com/store/apps/details?id=com.catchybara.catchybara) use Cloud Save for progress and Cloud Code for server logic. | Evidence of mobile adoption. Neither publisher identifies the module language or discloses purchase guarantees. |
| [Fusiomon, Matthias](https://discussions.unity.com/t/first-indie-game-launched-today-facing-widespread-cloud-code-503-errors-under-real-load/1673191) | At mobile WebGL launch, Unity support traced HTTP 503 errors in C# modules to a missing `await`. [Unity separately confirmed a service outage](https://discussions.unity.com/t/cloudcode-503-service-unavailable-outage/1702782). | Await durable writes and keep the original command for retries after disconnects. |
| [Cloud Run and Cloud SQL, p.magalhaes](https://stackoverflow.com/questions/78390596/how-to-implement-a-connection-pool-on-cloud-run-and-cloud-sql) | A Python service exhausted PostgreSQL connections. The developer suspected the combined size of its instance pools. | Budget connections across all replicas, including overlapping deployments. Reserve capacity for administration. |

## Cost per operation

[Unity's December 2026 USD list prices](https://unity.com/products/gaming-services/pricing) include Authentication and Remote Config at no charge. Cloud Save includes 1M reads, 1M writes and 5 GiB monthly. Above those allowances, reads cost $0.90/M, writes $2.50/M and storage $0.50/GiB. The table counts [batched calls](https://discussions.unity.com/t/curious-about-cloud-save-rate-and-logic-method/888204) on the successful path.

| Operation | Reads | Writes | Cloud Save per million, above allowances |
| --- | ---: | ---: | ---: |
| Single-page refresh or eligible IAP preflight | 1 | 0 | $0.90 |
| First account creation | 1 | 1 | $3.40 |
| Daily gift, wallet purchase, club upgrade or start of an attempt | 1 | 1 | $3.40 |
| New paid order, excluding preflight | 1 | 1 | $3.40 |
| Win, Undo, Continue or Hole Magnet | 1 | 1 | $3.40 |

Shots make no service calls. The server reads the requested course’s progress and the receipt in the same batch, then checks the course against the protected attempt. Large snapshots need more reads. Serve UI reads from confirmed client state and refresh on revision gaps. Never split the receipt and grants to save a write.

## Monthly budget example

Assume 30 days, unused free tiers and under 5 GiB stored. Each returning daily player refreshes one page, claims a gift and starts and wins four courses. This projects 10 API calls, 10 Cloud Save reads and 9 writes per player-day. Execution time and response size are estimates.

| Daily players | Monthly API calls | Cloud Save | Cloud Run + Save | Cloud Code + Save |
| ---: | ---: | ---: | ---: | ---: |
| 100 | 30,000 | $0 | $0 | $0 |
| 1,000 | 300,000 | $0 | $0 | $1.56 |
| 10,000 | 3,000,000 | $6.05 | $39.11 | $38.08 |

**Add the database to either hosting estimate.** In Iowa, [Cloud SQL Enterprise](https://cloud.google.com/sql/pricing) charges $0.0413/vCPU-hour, $0.007/GiB-hour of RAM and $0.000232877/GiB-hour of SSD for a zonal dedicated instance. At 1 vCPU, 3.75 GiB RAM and 10 GiB SSD for 720 hours, that is $50.31 zonal or $100.63 with regional high availability. A shared-core micro instance with the same disk costs about $9.24. The [99.95% Enterprise uptime objective](https://cloud.google.com/sql/sla) requires high availability and excludes shared-core and single-zone instances.

At low traffic, the fixed database cost dominates. [Serverless PostgreSQL](https://neon.com/faster) can suspend idle compute. Check region, backup retention and the plan's uptime terms. Measure wake-up latency and how often the version checks leave the database idle long enough to suspend.

- [Cloud Run](https://cloud.google.com/run/pricing) uses Iowa request-based billing, 1 vCPU, 512 MiB, zero minimum instances and 0.5 billed instance seconds per call. Monthly allowances are 2M requests, 180,000 vCPU-seconds and 360,000 GiB-seconds. Additional usage costs $0.40/M, $0.000024/vCPU-second and $0.0000025/GiB-second. If requests overlap enough to halve billed time, the $39.11 estimate falls to $20.17.
- [Cloud Code](https://docs.unity.com/en-us/cloud-code/3.1.0/modules/reference/cost) assumes 0.5 seconds and 1 KiB per successful call. Monthly allowances are 1M invocations, 20 compute hours and 1 GiB egress. Additional usage costs $1.50/M, $0.00002/second and $0.25/GiB.

These estimates exclude rule downloads, startup overhead, retries, Google network charges, backups, logs and taxes. At 10,000 daily players the modeled commands need 90,000 Play Integrity decryptions per day. [Request a quota increase](https://developer.android.com/google/play/integrity/setup) before approaching the default 10,000.
