# Server repository layout

| Location | Responsibility |
| --- | --- |
| [Server.MirForms](../Server.MirForms/) | Windows host, operator UI and publish entry point |
| [Server](../Server/) | [Connections](../Server/MirNetwork/), [world loading](../Server/MirEnvir/), [actors and gameplay](../Server/MirObjects/), [database records](../Server/MirDatabase/) |
| [Shared](../Shared/) | Packet framing, enums, data types and serialisation shared by the C# projects |
| [Jev](../Jev/) | Fresh-install seed. Preserve exact bytes, paths, case and line endings |
| [Bichon](../Bichon/) | Setup, [script manifest](../Bichon/scripts.json) and [reviewed NPC scripts](../Bichon/NPCs/) embedded by [Server.Library](../Server/Server.Library.csproj) |
| [Tests](../Tests/README.md) | Seed, migration, territory, item, server reliability and performance checks |
| [Client](../Client/), [LibraryEditor](../LibraryEditor/), [LibraryViewer](../LibraryViewer/), patchers and [reference notes](reference/) | Upstream C# behaviour and format references. The [Godot project](https://github.com/HadyTagg/mir/tree/test) owns remastered play and the two reference archives |

## World changes

Use [BichonPatches](../Server/MirEnvir/BichonPatches.cs) for recognised world corrections. Check the original record or script before changing it. Preserve custom starts, operator edits, saved positions and unrelated scripts. Test against a fresh copy, a supported upgrade and a second load. Inspect manifest changes and compiled resources together. [Bichon dialogue](../Bichon/README.md#bichon-dialogue) ships in the normal build and does not rewrite the seed or custom scripts. Only refresh [seed hashes](../Tests/Bichon/Seed.cs) after reviewing an intentional seed change and its provenance.

The live directory contains mutable maps, database, accounts, guilds, private settings and logs. Keep it and backups outside Git. Use a separate disposable copy for integration tests.

## Protocol changes

1. Trace [client requests](../Shared/ClientPackets.cs) through validation and persistence to [server replies](../Shared/ServerPackets.cs). Check [packet framing](../Shared/Packet.cs), [enums](../Shared/Enums.cs) and [data records](../Shared/Data/).
2. Compare the exact packet IDs, field order, signedness, optional data and lengths with the [Godot network code](https://github.com/HadyTagg/mir/tree/test/scripts/network). Record the compatible revisions and rollout order. Plan version handling before any incompatible change.
3. Verify success, refusal, malformed or stale input, disconnect and relogging. For paired actions check both receipts and saved state. Repeat the [client data checks](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md#verify-the-server-data) for map, NPC and court changes. Report live, simulated and untested cases separately.


### Hero helmet appearance

Protocol 3 retains the protocol-2 `ObjectHero` (S25) owner-name suffix
unchanged. When a supported hero has a visible helmet, the connection
queues the existing `PlayerUpdate` (S56) for that same hero after S25,
including for a viewer entering sight or signing back in. Equipment
updates retain their normal S56 route. Broken or removed helmets clear to
zero. These packets expose the public look, never the hero’s inventory,
and do not require a new protocol version. Ordinary player sight is
unchanged.


### Confirmed melee cadence

Current protocol 3 retains the protocol-2 C47 direction and spell bytes in
place. Mir appends a nonzero little-endian UInt32 request ID, increasing
for the lifetime of the connection (wrapping past zero). The original
six-byte frame remains valid with its original queuing. Crystal discards
repeated or older request IDs and does not queue a confirmed request
during cooldown. This keeps an old click from swinging later on
another map.

The requesting player receives one S279 reply per new request, after
S23 if a position reply was needed. Its 14-byte payload is the request
ID (UInt32), acceptance (Boolean), resolved spell (byte, zero on
refusal), interval and retry (Int32 milliseconds each, little-endian).
The interval comes from the same effective AttackSpeed that starts
Crystal's native melee cooldown; it includes equipment, buffs, rate
modifiers and the native 550 ms floor. A denial reports time left on the
native action/cooldown clocks, not permission to swing. When the native
CanAttack refusal clears a primed Slaying, a correlated request also
gets the ordinary S138 clear. A cooldown refusal does not consume it. The reply
confirms a swing, not a hit. Remote S72, damage, skill rules, movement
and saved data are unchanged.


### Stock GM login persistence

The approved stock player login hook omits only the automatic move to
R001. A valid saved map and tile stay in effect for both ordinary and GM
characters. The runtime applies this only when the default auto-player
dispatcher, its Login insert and the R001 include all match the bundled
scripts. Custom deployments keep their own login rules; Jev files and
saved character records are not rewritten by the correction. The [952]
flag for R001 NPC visibility and explicit GM travel still work, and
Crystal still uses its normal fallback for invalid or unavailable saved
locations and its configured no-reconnect maps.

The GUI's Game Master Effect checkbox controls the GM buff's visibility,
not character travel. There is no login-teleport checkbox.


### Required owner effective attributes (protocol 3)

Crystal and Mir now require protocol 3 via the unchanged
`C.ClientVersion` digest + UInt16 version field. A mismatched older client
(or a new client against an older server) receives result 2 before
authentication/gameplay. There is no feature advertisement, subscription,
extra round trip or optional legacy mode. The existing handshake and
all prior gameplay packet layouts remain unchanged apart from the required
version value.

S281 **EffectiveAttributes** is owner-only and non-observable: uint32 ObjectID,
uint16 row count (0–256), then strictly ascending byte `Stat` / signed int32
value rows. Omitted rows are zero. This is the entire final authoritative
`HumanObject.Stats` table after skills, equipment, sockets, sets, personal/guild
buffs, rate modifiers and caps; HP, MP, bag/hand/wear capacities are values from
the same table. It is not a damage prediction or a source-specific delta.
Stat 107 is the effective skill training multiplier. Usable equipment or
sockets carrying the binary Skill mode supply +2 once over the normal ×1
baseline, for ×3; independent item/guild modifiers remain additive. The
infinite Skill Bonus indicator advertises ×3 but is non-additive, even while
its native removal tick is pending. `LevelMagic` uses the same final rate
and clamps the multiplier to 0–255, then caps the byte experience grant
before conversion. No packet or protocol change is needed.
The first snapshot follows the owner's UserInformation, including after
relog. The connection checks the queued marker still belongs to the current
player; observers never get it. A client accepts only the current identity
and clears on logout/disconnect.

The existing RefreshStats completion path triggers an entered player's
publisher; unchanged values are allocation-free comparisons. One normal send
queue marker coalesces updates until serialization; pending rows can be reused,
but a handed-off snapshot is immutable. Reverting to the last transmitted
state before flush emits no data. No per-tick polling, new stat calculation,
database write or client requests on window opening. Current vital amounts
remain on their existing packets. Display effective totals and real capacities;
raw buff contributions and independent class/gear figures must not be presented
as additive post-cap totals. Snapshot publication itself changes no gameplay
rates, attack timing or save format. The separate Skill Gain correction above
intentionally fixes the native training rate and actual awarded experience. Deploy matching Mir and Crystal builds together.


## Confirmed persistent skill modes

The player C69 handler confirms the assigned saved state of Thrusting,
Half Moon, Cross Half Moon or Double Slash using the existing owner S138
SpellToggle packet, including idempotent on/off requests. Login already
sent these states; live changes now do too. No extra request, polling,
database field, network protocol revision or hero receipt is introduced.
The client may show an active mode only from the matching native owner
receipt, independently of finite recast timers. Invalid, dead or unlearned
actions must not produce a fabricated confirmation.

### Prepared skill state

The additional native owner S138 receipts report the actual transient
Twin Drake Blade, Counter Attack, Flaming Sword and Slaying booleans.
The login, death and both revive paths send these four snapshots in that
order, including false rows for unlearned spells even if a native boolean
is stale. A stale unlearned Slaying swing clears preparation and falls back
to ordinary melee without dereferencing a removed skill. Twin and Counter are
new S138 states and indicate support for this behaviour; Flame and Slaying
were already partially reported. Do not infer preparation merely from a
successful request or a generic attack receipt. Flame and Twin only clear
inside the actual eligible target processing path, not after an accepted
empty swing; Slaying follows its native swing consumption, cancellation and
immediate reproc order. Counter reports the real proc or expiry independently
of its defence buff and recast gate. Death/revive do not change native
booleans: the client hides unusable prepared modes while dead.

Only actual transitions and lifecycle snapshots add receipts. New entries
are sent to the owning connection, not heroes or spectators; historic
Flame/Slaying spectator notifications and hero virtual Enqueue call sites
remain unchanged. No polling, new
opcodes, data fields, action gates or damage changes. Deploy matching Mir
and Crystal builds together; the client retains an explicit legacy fallback.

## Reliability and recovery

NPC collision and access must use the actor's current visibility and per-player
flag, level, class and conquest eligibility. The sparse `VisibleLog` is notification
history, not proof of collision or authorization; a merchant may be encountered
before a sight notification. Walk and Run evaluate the actual rule on every
traversed merchant cell and never index an assumed cache key or seed history
to permit movement. Nearby dialogue checks current eligibility, and quests
retain the previously-seen recipient, current eligibility and normal distance
and gameplay checks. See the [native regression](../Tests/README.md#server-reliability).
This fixes a missing character key crash without changing the wire protocol,
seed, NPC ID or ordinary gameplay range.

- Unknown map metadata, invalid alternate hero indices, unsupported rankings
  and negative or overflowing market page requests are rejected before unsafe
  access or state mutation. The wire format, version 2 requirement and normal
  gameplay replies are unchanged.
- Each monster worker acknowledges each scheduled slice and publishes any
  failure before completion. The main loop waits on a coordinated barrier
  with a bounded timeout. A worker exception is reported and triggers a
  controlled server stop; an active worker is never interrupted or allowed
  to mutate the world during cleanup and account saves. If a blocked worker
  cannot join, stop listeners, retain the last durable saves and require a
  manual process restart rather than attempt an unsafe in-process restart.
- The account database still uses the existing byte format. Periodic saves
  serialize a snapshot on the game thread, stage and flush it to a file next
  to the primary, retain a completed previous-account backup and replace
  the primary only once the new snapshot is ready. Failed saves release the
  save gate, log the error, preserve the existing primary, and allow retry.
  If the primary is absent but prior staging, previous or dated backup
  artifacts exist, startup refuses to silently make an empty account
  database. Verify and restore the appropriate backup offline before starting.
- Run [ServerReliability](../Tests/README.md#server-reliability) and the
  existing suite before deployment. This is targeted hardening, not a
  guarantee that every exception, I/O failure or concurrency defect is covered.

## Server performance

- [Cell storage](../Server/MirEnvir/Map.cs) exposes a non-null ordered read-only
  object view; unoccupied cells share an immutable empty view. The first add
  creates private storage and empty used cells retain it to avoid allocation
  churn. Collision, ordering and diagnostics remain unchanged. Memory savings
  depend on occupancy and diminish as more cells have been visited.
- Spawn-area selection searches the original x-major/y-minor cached walkable
  list by cached column bounds. Each respawn shares compact source slices
  rather than another array of Point values. Logical indexing and enumeration
  retain the exact inclusive candidates and ordering for native RNG choices.
- [DoorCellIndex](../Server/MirEnvir/DoorCellIndex.cs) stores only populated
  door tiles, with a cheap untouched-column path. All map parsers initialise
  the index; bounds, shared door group identity, movement and close timing
  are preserved.
- The hardened monster scheduler briefly waits after an entire no-work pass
  only when no players, game connections or status connections are present.
  After a confirmed complete pass with no currently due work, an idle worker
  may park until the existing slice deadline. A newly due deadline, monster
  ownership change, spawn or despawn increments a revision and wakes parked
  workers, so an idle proof is never reused across a schedule change. Existing
  operate deadlines and worker fault/stop barriers remain in force;
  connected-player scheduling is unthrottled. No AI or respawn interval is changed.
- [MapPlayerCollection](../Server/MirEnvir/MapPlayerCollection.cs) maintains map
  join order and activates 32-tile spatial buckets at 64 players (drops them
  at 48). Position assignments update membership and bucket state. Nearby
  broadcasts use ordered pooled candidates, then the original exact ranges and
  per-viewer rules. Small/dense or inconsistent membership uses the list path.
  Monster proximity uses an indexed broad phase on busy maps; the 16-tile
  gameplay, 24-tile presentation and 32-tile monster wake ranges are unchanged.
- [Packet framing](../Shared/Packet.cs) writes into a connection-owned send
  batch; incoming frames read through one bounded connection buffer with a
  single compaction for a partial tail. Packet bytes, IDs, order, version and
  compressed-frame compatibility are unchanged; malformed sub-header lengths
  disconnect instead of pinning the input buffer. No shared mutable buffers or
  packet caching. The ordered [send pump](../Server/MirNetwork/OrderedSendPump.cs)
  completes partial socket writes before sending the next batch and never waits
  on the game thread. Bounded packet/byte queues, decoded-frame/byte rates,
  per-connection dispatch budgets and context-bound legacy cooldown retries
  protect responsive players from stalled or overloaded connections. Unknown
  client opcodes and invalid/oversized frames fail closed per connection.
  See [network reliability and responsiveness](../Tests/README.md#networking-reliability-and-responsiveness)
  for limits and tests. The original optimization preserved protocol-2 framing;
  protocol 3 retains those transport layouts.

Run the [performance checks](../Tests/README.md#server-performance) as well as
existing regression and Windows build checks. Lab measurements are not a
claim of live multiplayer capacity, latency or overnight stability.
