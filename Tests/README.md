# Server checks

Run from the repository root with the .NET 8 SDK. Use the candidate `test` revision and record its commit alongside the matching Godot commit. The tests use temporary files or in-memory records. Quest checks use an ephemeral loopback socket; no running server or real account is needed.

```powershell
dotnet run -c Release --project Tests/Bichon
dotnet run -c Release --project Tests/GuildTerritory
dotnet run -c Release --project Tests/ItemSecurity
dotnet run -c Release --project Tests/ServerReliability
dotnet run -c Release --project Tests/CellStorage
dotnet run -c Release --project Tests/SpawnSelection
dotnet run -c Release --project Tests/DoorIndex
dotnet run -c Release --project Tests/NetworkPerformance
dotnet run -c Release --project Tests/EffectiveAttributes -- --benchmark
dotnet run -c Release --project Tests/SendPump
dotnet run -c Release --project Tests/FrameSafety
dotnet run -c Release --project Tests/InboundQueue
dotnet run -c Release --project Tests/NetworkResponsiveness
dotnet run -c Release --project Tests/SpatialQueries
dotnet run -c Release --project Tests/IdlePerformance
dotnet publish Server.MirForms/Server.csproj -c Release -r win-x64 --self-contained false -o "$env:TEMP\Crystal-BuildCheck"
```

- [Bichon](Bichon/Program.cs) checks the [bundled seed](Bichon/Seed.cs), all database map filenames using Windows case-insensitive lookup, database upgrade, repeat loads, custom starts, James, all 46 Bichon bindings, 44 embedded dialogue replacements and ten court menus. It copies the required inputs to a temporary workspace. Run without an external Jev argument to include the seed checksum and all ten [world dialogue repairs](../Bichon/README.md#world-dialogue-repairs). These cases check stock, prepared and custom files, reload Harry’s 18 potion offers and parse the 22 help pages with Crystal’s NPC loader. [Service checks](Bichon/ServiceChecks.cs) cover the Pillar route, guild directory, rent, travel permissions and TimeStonePiece counter. [Placement checks](Bichon/PlacementChecks.cs) verify [the stock fixes](../Bichon/PLACEMENTS.md) against real grids and exercise the saved database, conflicting destinations and operator overrides.
- [Guild territory](GuildTerritory/Program.cs) covers the purchase packet and settlement. [Item security](ItemSecurity/Program.cs) covers server-side inventory checks including refinement. It verifies the material ID before the deposit receipt, cancellation with a full Bag, refused submissions and collections, and both outcomes of checking a weapon.
- For real sessions follow the [client acceptance guide](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md) with an isolated world and disposable accounts.

## NPC and quest dialogue

The full Bichon suite verifies [every stock NPC placement](../Bichon/npc-prose-review.json), all 364 distinct placed script identities and all 635 bundled NPC scripts as placed, unplaced or automatic dispatchers. It compares original and reviewed script line indices, links, substitutions, colour tokens, numeric values and logic. Shared INSERT/INCLUDE and quest overlays use exact-byte guards; an edited operator file must remain untouched. Both lottery routes execute via native NPC calls, with all eight choices and real virtual-gold win/loss, insufficient-funds and PK checks. This proves server-side output and mechanics, not live Godot wrapping.

The second quality pass also locks the three Infinite Bout guide identities and
their native level predicates, entry fee and 3,600-second recall; Captain
Andrew's legacy raw SET line remains speech; every old generic high-PK refusal
is gone, and representative quest counts are parsed natively. The narrow
literal-token exceptions are tied to exact reviewed lines and actual mechanics.
Exact earlier NPC and quest prose remains accepted in memory; custom edits win.
No change to the native quest task data, action keys, packet wire or seed.

## Server reliability

[ServerReliability](ServerReliability/Program.cs) runs without a live world,
real accounts or an opened game socket. Its 339 checks cover the real request
dispatcher with unknown map metadata, invalid hero selection, unsupported
ranking categories and negative or overflowing market-page requests; ordinary
map, hero, ranking and two-page market replies are also checked. The owner
C69 requests for the four persistent modes (Thrusting, Half Moon, Cross Half
Moon and Double Slash) verify exact S138 on/off state, duplicate-state
acknowledgements, and no false receipt for dead or unlearned players.
Prepared-state checks use the actual owner C69/C14 dispatcher with native
empty and occupied map cells, Counter buff/cast/expiry, Slaying cancellation
and immediate reproc order, invalid values, stale unlearned Slaying
fallback, legacy hero notifications, and owner snapshot/observer isolation. A deterministic random fixture restores the thread RNG after testing.
The 200-independent-owner check frames 1,200 receipts (12,000 bytes), then
runs 200,000 idle expiry checks with zero packets; it is a synthetic
packet-production bound, not a live-player or world-capacity result. Synthetic
monster workers exercise two healthy cycles, stop while parked, an injected
worker exception, bounded cycle and join timeouts, and restart refusal when
shutdown is unsafe. Temporary account files exercise snapshot identity, same-second
backups, staging/backup/serialization failures, retry and shutdown sequencing,
normal account loading and missing-primary recovery refusal. The idle worker
gate is also exercised with login/status connections, a player and return to
zero sessions. Newly due deadlines, worker ownership changes, atomic schedule
revision and real monitor wakeups are checked before idle parking.

The native [NPC visibility regression](ServerReliability/NpcVisibilityChecks.cs)
reproduces the character-1 missing sight-cache key that previously crashed
the server on Walk and Run (both traversed cells). It verifies authoritative
collision and correction for eligible NPCs with no/false cache, pass-through
for currently hidden or ineligible NPCs with no/true cache, separate character
records, flag/level/class/conquest requirements and invalid custom flags,
without creating notification entries during collision. First sight, removal
and restoration still suppress duplicate notifications. The Bichon quest suite
also verifies a stale positive sight record cannot open gated dialogue, accept
or hand in a newly ineligible quest; existing seen-recipient and range
requirements remain intact.

The short five-second native 800ms-paced gameplay-scale rerun after the NPC
collision correction logged 100/100 and 200/200 joins, 600/600 and 1,200/1,200
walk confirmations, respectively, all final positions matching the world,
zero unexpected positions/errors/disconnects, and p95 confirmation latency
21.02ms / 22.07ms (tick p95 23ms / 25ms). This is a regression smoke check,
not a sustained production-capacity claim.

See [reliability and recovery](../docs/project-layout.md#reliability-and-recovery)
for the operational behavior. Run these checks alongside the Bichon, guild
territory and item security suites on any change to the game loop or storage.
A passing synthetic worker test does not demonstrate stability in a busy live
world, and the Windows build check is separate from playing connected clients.

## Server performance

These checks cover changes without relaxing native gameplay timers or reducing
visibility. The historical performance baseline at `420a4b3f` predates the
protocol-3 upgrade; use matching frame/feature workloads and the same Release
SDK when comparing. Current native connected tests use protocol 3.
Benchmark timing is reported rather than used as a flaky CI threshold.

- [CellStorage](CellStorage/Program.cs) checks ordered, isolated cell contents,
  duplicate and missing removal diagnostics and reuse. `-- --benchmark` reports
  five-run median allocation, retained memory, construction and scans over
  800,000 cells at 0% and 1% occupancy; copy the test folder to the baseline
  checkout for the equivalent benchmark (benchmark mode only).
- [SpawnSelection](SpawnSelection/Program.cs) compares the old full-list filter
  to the actual cached-grid selection on three bundled maps and synthetic
  cases, preserving inclusive bounds, exact order, every indexed entry and
  seeded choices. It now compares the original materialized candidate lists
  with compact source slices, including retained array payload, construction
  allocation, and random selection cost.
- [DoorIndex](DoorIndex/Program.cs) compares dense and sparse native door
  indexes over all bundled maps and synthetic versions of all nine decoders.
  Exact indexed cells, shared family identity, invalid coordinates, group
  opening/timed closing and random/hot-map lookup costs are checked.
- [NetworkPerformance](NetworkPerformance/Program.cs) compares bytes with the
  original framing, test-receives split headers and bodies, checks real loopback
  version negotiation, ordered keepalives, maximum-size frames and malformed
  input. `-- --benchmark` adds identical batched send/receive workload medians.
  Copy it to the baseline checkout and use `-p:DefineConstants=BASELINE -- --benchmark`.
- [SpatialQueries](SpatialQueries/Program.cs) verifies original join order,
  exact 16/24/32-tile ranges, dense and sparse layouts, per-viewer NPC visibility,
  hidden/observer actors, map transfers and disconnect/rejoin. `-- --benchmark`
  uses actual dispatch and monster-nearby checks with synthetic player
  positions, not network latency. Copy the folder to baseline for comparison.
- [IdlePerformance](IdlePerformance/README.md) measures actual worker slices
  with synthetic monsters in connected and empty-session scenarios; no AI
  workload is simulated. Check actual world CPU separately.
- [WorldPerformance](WorldPerformance/README.md) boots the actual full seed on
  a disposable loopback-only copy and measures startup, process memory and
  no-client idle CPU. Do not run it in `Jev` or a deployed world.

### Effective owner attributes

[EffectiveAttributes](EffectiveAttributes/Program.cs) exercises the actual
native RefreshStats path, caps/rates, active and expired/paused buffs, debuffs,
broken and equipped gear, passive skills, paired set, level growth, character
replacement, owner-only packets, signed sparse serialization, duplicate and
burst coalescing. Skill gain fixtures cover the native `LevelMagic` call and
owner `MagicLeveled` receipts with deterministic base rolls at ×1 and ×3,
non-stacking equipment and socket modes, slot order, broken items/holders,
stale indicator and native removal, independent item/guild modifiers,
unequip, combined-rate cap and byte grant saturation. The optional five-run median benchmark runs 120 simulated
one-second rounds with 100/200 players, comparing native refresh with no publisher (baseline seam)
against mandatory protocol-3 refresh and real snapshot serialization; it does not
include socket delay or live player behavior. Normal mode changes one buff
per player per 12 seconds; burst mode changes five times per player per
round before the existing send queue drains once.

| Population / load | Native baseline CPU / protocol-3 CPU | Baseline / protocol-3 allocated | Protocol-3 frames / bytes over 120s |
| --- | --- | --- | --- |
| 100 normal | 40 / 40ms | 19.68 / 20.63MB | 1,000 / 67,500 (0.563KB/s) |
| 200 normal | 70 / 80ms | 46.27 / 54.27MB | 2,000 / 135,000 (1.125KB/s) |
| 100 burst | 130 / 200ms | 119.55 / 149.32MB | 12,000 / 840,000 (7KB/s) |
| 200 burst | 340 / 380ms | 239.10 / 298.63MB | 24,000 / 1,680,000 (14KB/s) |

Synthetic CPU timing is coarse (process CPU) and not a promise of live
capacity. At 200, the allocation increases were about 8MB/120s normal and
59.5MB/120s burst (about 67KB/s and 496KB/s respectively); one pending row
array is reused during a burst, and further allocation profiling would be
appropriate if real gameplay exhibits frequent changes. Unchanged refreshes
emit zero frames. No polling was added to the game loop.

The full disposable [GameplayScale](GameplayScale/README.md) fixture detects
the required protocol and, for version 3, validates owner/capacity snapshots
for every TCP client. The previous protocol-2 experimental mixed mode was
not published; old clients are now rejected before login. In the five-second
protocol-3 run, all 100/200 players’ initial snapshots matched, exactly one
50-byte frame each, with no repeated snapshots during walking. All 600/1,200
commands resolved and all final positions matched; p95 was 20.30/21.70ms.
The 104 focused authoritative-attribute checks passed.


### 25 December 2026 lab measurements

Release .NET 8.0.428, Linux cloud lab, same seed and default two monster
partitions for the world runs. Baseline `420a4b3f`. Lab timings vary with host
load; these figures are not production performance or network-latency claims.

| Workload | Baseline | Candidate | Change |
| --- | ---: | ---: | ---: |
| 800,000 fresh cells, allocation (five-run median) | 57.60 MB | 32.00 MB | 44.4% lower |
| 800,000 cells, 1% occupied | 58.05 MB | 32.90 MB | 43.3% lower |
| Bichon spawn candidate stage, 360 rows | 329.58 ms | 40.85 ms | 8.1× faster |
| 3 real maps, total spawn stage medians | 611.46 ms | 151.87 ms | 4.0× faster |
| 5,000 × 256 outgoing packet batch allocation | 1,206.92 MB | 81.88 MB | 93.2% lower |
| 2,000 × 512 incoming packet batch allocation | 3,217.73 MB | 345.20 MB | 89.3% lower |
| 100,000 × 4 incoming packet batch allocation | 125.60 MB | 105.60 MB | 15.9% lower |
| 20,000 synthetic idle monsters, average 2s CPU | 3,360 ms | 1,610 ms | 52.1% lower |
| 100,000 actor broadcasts + 10,000 moves, 256 players | 540.34 ms | 63.10 ms | 88.3% less time |
| 100,000 actor broadcasts + 10,000 moves, 1,024 players | 2,452.36 ms | 131.93 ms | 94.6% less time |
| 100,000 monster proximity checks, 1,024 players | 153.40 ms | 21.57 ms | 85.9% less time |

Full-world boot loaded 463 maps, 22,182,917 tiles and 6,341 respawn rows in both
builds, with 76,222–76,225 monsters after settling. Two runs per build, 5s
settling and 15s idle sample per run; averages below (GB/MB are decimal).

| Metric | Baseline | Candidate |
| --- | ---: | ---: |
| Startup wall time | 14.28 s (13.30–15.25) | 9.02 s (6.95–11.08) |
| Startup managed allocation | 4.90 GB | 3.97 GB |
| Process RSS after settling | 3.25 GB | 2.51 GB |
| Process CPU during 15s no-client sample | 20.26 s (18.79–21.73) | 20.55 s (20.54–20.55) |

The whole-world RAM reduction is approximately 742 MB (22.8%); startup took
about 37% less wall time and allocated 19% less managed memory. The synthetic
idle-scheduler CPU reduction did **not** translate into a demonstrated
whole-world idle CPU reduction in these short samples. Crowded-map benchmarks
measure dispatch and query work, not live player capacity. Do not add or
multiply the individual percentages. Test real connected players and a longer
soak before promotion.

### Second optimisation round (25 December 2026)

Baseline `a7d4dc4e`. The full-world inventory found 84,973,439 respawn candidate
points backed by capacity for 122,081,512 points (976,652,096 bytes of Point
array payload) and 22,182,917 dense door reference slots (177,463,336 bytes),
although only 3,785 cells actually contain doors. The candidate retains the
same 84,973,439 possible points in 529,617 ordered slices (4,236,936 bytes) plus
294,264 bytes of shared column indexes. All 3,785 door cells are retained with
zero dense door slots. These are payload/slot counts, not total heap sizes.

| Workload | Baseline | Candidate | Change |
| --- | ---: | ---: | ---: |
| Three native maps, spawn candidate construction | 140.76 ms | 7.01 ms | 20.1× faster |
| Three native maps, retained candidate array payload | 185.00 MB | 0.57 MB | 99.69% lower |
| Three native maps, construction allocations | 370.18 MB | 2.29 MB | 99.38% lower |
| All bundled maps, native dense/sparse door index allocation | 190.35 MB | 0.38 MB | 99.80% lower |
| All bundled maps, 1M scattered door queries | 30.96 ms | 3.91 ms | 87.4% less time |
| All bundled maps, 1M hot-map door queries | 1.58 ms | 3.60 ms | +2 ns/query |
| 76,000 synthetic idle monsters, average 3 s CPU | 4,680 ms | 2,520 ms | 46% lower |

Individual random spawn lookup adds approximately 35–48 ns (binary slice
lookup) but preserves the same random index, candidate order and coordinate.
Door lookup for concentrated accesses costs about 2 ns more per lookup, a
trade-off against the substantially lower memory. Source stage microbenchmarks
are not player latency measurements.

Same host, .NET 8.0.428, 463-map disposable worlds with two repetitions per
build, 5s settling and 15s idle measurement. Spawn/door counts were identical;
settled monster count varied slightly (76,222–76,227) with native randomness.

| Full-world metric | Baseline a7d4dc4e | Combined round two |
| --- | ---: | ---: |
| Startup wall time | 8.51 s (5.99–11.03) | 6.07 s (5.79–6.34) |
| Startup managed allocation | 3.97 GB | 1.86 GB |
| Working set (RSS) after settling | 2.48 GB | 1.44 GB |
| CPU during 15s idle sample | 18.62 s (18.20–19.04) | 16.91 s (16.62–17.20) |

Approximately 1.04 GB (42%) less resident memory, 53.2% less startup managed
allocation, 29% less startup wall time and 9% less idle CPU in these two-run
lab samples. Scheduler savings are larger in the synthetic isolated workload
than in the full world. A final run after the atomic revision increment and
connected-path proof-check bypass confirmed the exact same storage counts:
7.40 s startup, 1.86 GB startup allocation, 1.50 GB RSS, 16.65 s idle CPU
over 15 s. In three pinned alternating active synthetic 76,000-monster runs,
median CPU was 5.960→5.950 s per 3 s sample, both 271 cycles and 51 ms
median peak lateness; action counts differed by under 1%. One contended run
was noisier. All 74 reliability checks passed. No result implies better connected-player latency or
long-term live stability. No protocol, visibility, spawn or native game action
interval changes. Test actual connected sessions and a longer soak before
promotion.

## Networking reliability and responsiveness

Historical server-only protocol-2 hardening (benchmark baseline
`f98ce5bb`). It preserved existing valid bytes and game timings; protocol 3
retains that transport behavior with its separately required owner attributes. The send path
has one immediate FIFO writer per connection, handles partial writes, and
bounds the number of queued packets and retained send buffers. It never waits
on the world thread for a slow socket. Terminal frames follow preceding
accepted packets; if a peer cannot drain before the legacy bounded close,
connection cleanup proceeds with a diagnostic, not an indefinite wait.

Incoming limits count bytes and decoded frames rather than socket callbacks.
Defaults are 1,000 decoded frames and 4 MiB of received wire data per five
seconds. `MaxDecodedPacketsPer5Seconds` and `MaxInboundBytesPer5Seconds` are
explicit network settings; an older `MaxPacket` callback-count configuration
is read for migration, not treated as an exact frame count. Per-connection
backlog is 512 packets / 2 MiB including up to 128 deferred actions. A game
turn processes up to 64 entries or 2 ms (at least one entry); ordinary low
volume traffic is processed immediately. True abuse or malformed input fails
closed with diagnostics and the existing IP block; backlog overload does not
penalize the IP. Never silently discard inventory or transaction packets on
overload. Deferred cooldown actions retain their original actor, map and
session epoch, so they cannot replay in a different context or change from a
hero cast to a player cast. Expired still-current player input uses the native
location correction. This transport round did not introduce request IDs.
Current confirmed melee uses the separate C47/S279 request-ID contract;
movement and spell results are not all correlated.

- [SendPump](SendPump/Program.cs): deterministic partial writes, one outstanding
  send, FIFO order, zero/error, limits, abort, actual terminal/version reply
  order, and a slow loopback reader with exact bytes. The baseline benchmark
  can use `-p:DefineConstants=BASELINE -- --benchmark` where documented in the fixture.
- [FrameSafety](FrameSafety/Program.cs): exact maximum frame, overflow rollback,
  invalid opcode, fragmented unknown/valid frames, compressed frame parity and
  malformed internal lengths. Server rejects unknown inbound opcodes instead
  of losing neighboring frames; upstream C# client adapter skips exactly one
  valid-length unknown server frame. No Godot changes.
- [InboundQueue](InboundQueue/Program.cs): actual loopback connections with
  coalesced/fragmented input, rate vs callback count, hard packet/byte bounds,
  FIFO and fair dispatch, overload, normal cooldown retries, expired and
  stale actor/map/death/hero context, and authoritative position correction.
- [NetworkResponsiveness](NetworkResponsiveness/Program.cs): real `MirConnection`
  handshakes and ordered keepalive responses with synthetic loopback peers.
  The fixture approximates the existing 10 ms server slice without a real
  world, test-only packet pacing and deterministic fragmentation; it reports
  p50/p95/p99 request-to-confirmation time and validates every reply. Run
  `-- --scale` for 100/200 simultaneous connections. Copy this test folder to
  the baseline checkout and compare identical runs on an otherwise quiet host.
  The fixture deliberately bypasses normal listener limits and uses no real
  accounts. This measures connection handling, not 200 active player capacity.
- [GameplayScale](GameplayScale/README.md): disposable full-world native
  protocol benchmark with 100/200 synthetic characters, real movement and
  collision, nearby broadcasts, authoritative final-position parity and
  paced/over-paced stress measurements. Follow its disposable-world guardrails.

### Networking measurements (25 December 2026)

Release .NET 8.0.428, same Linux lab. Three alternating baseline/final runs,
median of individual run percentiles, 10 ms synthetic connection-processing
slice, TCP loopback, all exact responses verified. Scale workload uses 60
measured requests per connection after ten warmups; fragmented mode splits one
in three frames and inserts a deterministic 2–9 ms test-only inter-fragment
wait. There are no new delays in production code.

| Synthetic connections | Baseline p95 / p99 | Candidate p95 / p99 |
| --- | ---: | ---: |
| 100 | 9.29 / 16.55 ms | 9.15 / 11.20 ms |
| 200 | 9.89 / 19.06 ms | 9.22 / 10.80 ms |
| 200, fragmented | 17.89 / 21.63 ms | 16.58 / 20.63 ms |

All 90,000 measured scale replies per build were complete and in order. The
smaller 32-peer comparison was also effectively unchanged (ordinary p95
9.22→8.88 ms; fragmented 16.52→16.69 ms), all 11,700 replies confirmed per build.
The separate ordered-writer slow-reader fixture delivered 378,259 bytes in
exact order including the terminal frame. Three alternating isolated sequential
keepalive runs saw p95 75.1→51.7 microseconds. Controlled valid-frame framing
microbenchmarks added about 12 ns decode and 8 ns encode per frame without
additional allocations. All 129 inbound queue checks and 157 frame safety
checks passed, in addition to the ordered writer and existing regression suite.
These are lab network/dispatch measurements, not live internet latency or a
promise of 200 active combat players. Measure active synthetic gameplay and
real client responsiveness separately before adjusting live capacity limits.

## GM login persistence

The Bichon regression checks the exact stock default dispatcher and both
login script fingerprints, verifies that only the automatic login-to-R001
include is removed, and preserves customised dispatchers and includes.
For an isolated live check, sign in with an admin and an ordinary account
at valid saved tiles and reconnect. Check a blocked saved tile still falls
back to bind, and that an explicit admin map move to R001 still works.

## Quest routes

Run `dotnet run -c Release --project Tests/Bichon -- --quests-only` for the [focused quest checks](Bichon/QuestChecks.cs), also included in the full suite. They use Crystal's normal NPC sighting, quest binding, progress and hand-in functions against disposable Jev data. They verify both restored chains and the three zero-reward favours, refusal at the wrong level, missing prerequisite, distance, correct recipient visibility, duplicate prevention, and the actual rewards and quest carry items. They also cover character and database save/reload, partial Antidote progress, first-section INSERT handling, and operator script and quest conflicts. The same suite checks the Sarah-to-Jim cookbook delivery, exact quest-only HiGreatGhoul drop handling and duplicate prevention, six new Taoist School openings, Jim’s opening, and preservation of local dialogue and drop overrides. No live Godot session is implied.

## Special encounters

The [encounter audit](EncounterAudit/README.md) compares the 22 unplaced definitions and four missing bosses with the Jev database history. Run it before considering a restoration. It uses disposable copies and produces test evidence for the client.

## Paired client checks

From the [Godot checkout](https://github.com/HadyTagg/mir/tree/test), with Python 3.10+ and Godot 4.7.2, run the following. Adjust the path to the server source.

```powershell
py -3 -B tests/crystal_server.py C:\Mir2\Crystal --dialogue-corpus "$env:TEMP\crystal-dialogue-corpus.json"
godot --headless --import
godot --headless --script tests/crystal_loopback.gd
```

The Python command generates an optional dialogue fixture for the Godot replay. Run the Crystal Bichon and Guild Territory checks above for server-side data and court coverage. The Godot replay uses a local test peer. For a changed protocol or rule, run the relevant [isolated sessions](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md) with version checking enabled. For equipment, verify equip, refusal, removal, appearance, requirements, stats and reconnect. For harvesting, check the gain and ownership on the server even when the client hides its panel. Test fresh and upgraded worlds when persistence changes.

## Remote helmet checks

The bundled Bichon run includes [helmet checks](Bichon/HelmetChecks.cs) for the [required client revision](../docs/project-vision.md#remote-helmets-on-test), field order, unchanged hero payload, Jev aliases, swaps, breakage, repair, removal and the 24-tile appearance broadcast. Use a private server with version checking enabled for live acceptance. Confirm a missing or mismatched protocol revision gives result 2 with the correct digest. With protocol 3, check that a wrong digest gives result 0 and the approved digest gives result 1. The in-memory test also verifies that switching off executable checks cannot bypass the protocol requirement. With two updated ordinary clients in sight, equip BronzeHelmet, swap to SpiritHelmet and remove it. Re-enter view and sign back in with the helmet worn and again after removal. Check that a refused equip leaves both views unchanged.

## Stock route checks

Run the Bichon suite without an external Jev argument to exercise the stock route adjustments. It loads the seed, saves and reloads the corrected world, then loads an upgraded database containing the previous stock exits. It also checks repeat application, a custom map 388, edited flags and landings, changed maps and the actual HF2 collision grid. The stock world has 463 maps and 1,979 movement records after loading, including the [31 reviewed single exterior building triggers](../Bichon/README.md#single-functional-exterior-building-entrances). Width checks cover three precise dungeon additions, safe non-trigger landings, and preservation of custom conflicts, gate profiles and room hashes. Library checks retain its single entrance, preserve all three return rows, and redirect two blocked landing tiles to the third strip’s original walkable apron. Edited rows, occupied destinations and customized room layouts are left untouched. Academy checks retain one trigger per exterior door, use the two corrected secondary thresholds, verify same-group walkability and the adjacent room returns, and retain a custom conflicting source, requirement or room layout.

Tavern checks confirm the two stock entry landings correspond to their unchanged exterior-facing stair exits, preserve the harmless duplicate lower entry, test the Kitchen directions, and guard custom routes, flags and nonstock map bytes. The native grids and repeat/save/reload paths are checked.

The six landing checks retain their original entry tiles, the Seokcho Valley map icon, ordinary reciprocal routes where authored, and all existing condition flags. The native collision probe rejects the old arrival, accepts the exact reused landing off any transfer tile, and checks protected custom geometry, metadata and duplicate precedence.

For connected verification use separate disposable worlds with the original seed and a world saved by the previous build. Compare all movements with the earlier build. Only the [documented records](../Bichon/README.md#stock-map-routes) should differ. For Academy verification on the paired town map, walk north from (401,226) and (405,222) through the corrected thresholds, confirm the (10,16) landings in 0111 and 0112, then walk east onto the unchanged room exit at (11,16). For the Library, use an ordinary character to enter from (283,637) north to (283,636). From (14,15) inside, walk south to (14,16) and, after re-entering, east to (15,15). Each should return to (284,638) in Bichon. The original third strip still arrives there. Using a separate GM for staging, position an ordinary Warrior in HF1 at (283,281). Walk east to (284,281) and check the HF2 arrival at (14,386). Walk south to (14,387) and check the HF1 return at (282,279). Check the player marker and coordinates after each transfer. Test relog separately. Both floors set NoReconnect and specify n0, which is absent from the active map table. The route correction leaves that configuration and the existing sign-in checks alone.

## Bichon door closes

On the [paired native town map](../Bichon/README.md#updating-an-existing-server), groups 22, 55, 60 and 61 each span distant entrances. They share one state and timer per ID. After five seconds [Map.Process](../Server/MirEnvir/Map.cs) sends one existing `S.Opendoor` close to each viewer within 16 tiles of any flagged cell of that group. Single-site doors and other layouts retain the original first-cell broadcast. Open requests, movement, packets and saves are unchanged.

Run the Bichon suite above to check both sites, overlapping ranges, the 16/17-tile boundary and the original targeting on unrelated maps. For a connected check, station a second ordinary player nearby. From (295,252) step east once at Warehouse 55, or from (404,223) step north once at Academy 60. Stop before crossing into the room. Both players should see the door open and close once on the first server tick after five seconds. Repeat at Contest 45 from (415,245) facing north as a single-site control.

## Actor and ground-drop presentation range

Crystal streams visible players, monsters, NPCs, dropped items and ground gold to 24 tiles for the wider Mir view. The same [appearance packets](#remote-helmet-checks) apply at both ranges. The existing 16-tile gameplay constant, aggro, interactions, spell sight and authoritative collision are unchanged. Hidden and GM observer actors do not gain an outer broadcast band. NPC presentation still obeys each viewer’s quest flags, level, class, schedule and conquest state. The wider ground range sends only the existing drop appearance and removal packets. Pickup still requires the player’s own tile and existing ownership, group and capacity rules. Ordinary range and passive observation continue on the stock path for other object types.

Use the paired Mir build with disposable characters in a private world. Older stock clients cannot enter a server requiring helmet support. At 50% Mir zoom, verify login, movement across 16 and 24 tiles in cardinal and diagonal directions, moving players and monsters, NPC appearance and scripted visibility changes, hidden and observer activation, teleports, map switches, relog and despawn. Assert actual attack, dialogue, pickup, aggro and experience ranges do not change. Check item and gold appearance on entry, movement across the boundary, pickup by the owner, refusal to another viewer, pickup after ownership expiry and ground timeout. Use a busy area to check Mir’s actor and drop tracking capacity before promoting the server.


**Lab evidence.** The [temporary Windows runner](https://github.com/HadyTagg/crystal/actions/runs/50627033189) compiled the server and passed all 243 Bichon checks, guild territory and inventory checks. The private loopback session confirmed ordinary player updates at 17 and 24 tiles, removal at 25 and fresh sighting on return. A real gold drop appeared at 23 tiles, disappeared at 25 and returned at 24. The in-memory dispatch fixture covered 512 items and gold piles. The paired [Mir client checks](https://github.com/HadyTagg/mir/commit/11ef37af9b516c078116f39b8e068fac2f5d11c0) preserve nearby actions when presentation budgets are full. This does not establish handheld rendering or a crowded live NPC and monster frame budget.

## Seed integrity

The [seed hashes](Bichon/Seed.cs) cover exact database bytes and one hash per directory. Each directory hash covers sorted UTF-8 records of lowercase file SHA-256, two spaces, slash-separated path relative to Jev and LF. A mismatch requires review of the data change or checkout settings.

Original tests here use [GPL-3.0-only](../LICENSE-GPL-3.0.txt). See [server distribution guidance](../Server/README.md) and [licensing scope](../LICENSE).

The Windows host is the installation target. A Linux lab also needs case and path separator handling. For example, the bundled database uses a different letter case for 63 map files. Every map record resolves on a Windows-style filesystem. Use a disposable runtime copy for lab-specific aliases and preserve the seed bytes.

The quest-mode suite also exercises the actual Board action, a refreshed roster, Steven's spellbooks, and Fire Bounce's native cast and bounce. It verifies Andy's unchanged stock, all 105 original GameShop entries and the six relocated eggs, payment restrictions, mail and parcel collection, hatch, custom catalogue and purchase-history guards, and persistence without duplicate offers. The fixture uses the existing stock GameShop rows, a disposable database and a loopback-backed connection; it never touches a live server or an existing account.

The Accessories East check verifies both walkable treads with only one transfer, both interior returns on each side, unchanged solid edges, and preservation of customized rows or room layouts.

The eleven remaining additional physical-width checks, including the Angled Stone Tomb, Mongchon and D618 sites, preserve each original route and its reverse. They verify the same layout, that no added strip was another route’s landing, and that an ordinary one-step approach and the existing safe landing both remain open. The guard checks exercise a customized reverse, a pending landing conflict and changed layout bytes. The disconnected D713 reciprocal and the Ancient variant are not widened, and the Woomyon native door is not bypassed.

The passage regressions check the effective ordered stock tables and all 31 approved source/landing pairs against native collision, including a non-trigger cardinal approach and departure. They preserve row count and flags across save/reload, check the Viper reciprocal, and reject changed layouts, operator NPCs and customized routes.

[SingleBuildingEntranceChecks](Bichon/SingleBuildingEntranceChecks.cs) verifies 31 retained ordinary exterior building entrances and 36 removed trigger siblings on the exact native grids, including fresh, repeated and prior-width profiles. It checks the formerly triggered cells remain walkable, the selected landing remains valid, an adjacent clear approach still exists, and edited gates/reciprocal routes/map bytes are left unchanged. The native post-Walk CheckMovement path uses a disposable in-memory player on 31 actual maps and stubs packet delivery only. All 31 retained entries emit the correct MapChanged and move to the native landing; all 36 removed cells remain ordinary floor with no MapChanged; all 65 distinct ordinary reciprocal exits retain their precise destination. Paired graphical client testing and a socket-driven walk remain independent acceptance steps.
