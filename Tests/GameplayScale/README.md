# Synthetic gameplay scale (disposable loopback world)

This is not a production load test and must never run against an existing game
world. It starts the actual Crystal engine, authenticates native matching-protocol
TCP clients, creates one disposable account and male Warrior per connection,
enters the native starting district, and sends deterministic walk requests.

Use a fresh temporary copy of the bundled Jev seed. Do not copy any account
database or private configuration. The marker and missing account database
checks are guardrails; never add the marker to a real world.

Example on a Linux lab (run from source root):

```sh
world=$(mktemp -d)
cp -a Jev/. "$world/"
touch "$world/.disposable-perf-world"
dotnet build Tests/GameplayScale -c Release
dll="$PWD/Tests/GameplayScale/bin/Release/net8.0/GameplayScale.dll"
dotnet "$dll" "$world" --prepare
dotnet "$dll" "$world" 10 200 800
```

Windows callers can instead copy Jev into a uniquely named temporary directory
and create the same empty marker with PowerShell. `--prepare` resolves any
case-sensitive map aliases in the disposable copy only. Each sample run
creates accounts, so a second run needs another fresh temporary copy.

Arguments: sample seconds (5–120), maximum clients (1–200, default 200), and
walk pace milliseconds (400–2000, default 800). The default run starts 100
players, measures them, then admits 100 more and measures 200 together.
With protocol 3, all clients verify the initial owner/capacity snapshot and any subsequent reports automatically. The baseline harness still works with older matching protocol builds. Every movement uses native requests.

A 500ms pace intentionally stresses the native 600ms successful-move cooldown;
do not confuse deferred action confirmations with raw server/network latency.

The server listens only on an OS-assigned loopback port; clients use distinct
127.0.0.x source addresses, preserving the native per-IP limits. The only
capacity override is MaxUser=250 (in-memory lab configuration). No approved
client executable is needed; executable hash checking is disabled for this
disposable fixture only, while the protocol version is still checked. All
account creation, login, character creation, enter-game, movement, collision
and keepalive requests use the actual native TCP and packet dispatcher.

The test requires every issued movement request to receive a location
confirmation, classifies legal adjacent moves vs unchanged collision/cooldown
corrections, compares every client's final confirmed position to the engine,
counts nearby synthetic peer-move broadcasts, and reports connection failures
and server error/timeout messages. Process CPU, RSS, allocation, observed
LastRunTime samples and sampled queue pressure are reported. CPU/RSS include
the server and synthetic clients in the same process; loopback excludes real
WAN delay, client rendering and hardware limits. Nearby update counts are
observed traffic, not a proof of every required observer delivery. This
scenario covers crowded starter-district walk/collision workloads, not
combat, guild wars, inventory transactions, long-lived sessions or 200
actual human players.

## 25 December 2026 cloud lab results

One fresh 10-second, 800ms-paced sample per population on each server build.
The previous server was `f98ce5bb`; the ordered/bounded network revision was
`7e4933d0`. Both loaded all 463 maps and approximately 76,200 monsters. Native
per-IP throttles were retained using unique loopback addresses. Both runs
completed every native join and every commanded move, with no errors or
disconnects and zero unexpected location changes.

| Population | Build | Walk confirmations | Legal moves / corrections | Peer movement frames | Final positions matching | p50 / p95 / p99 / max (ms) |
|---:|---|---:|---:|---:|---:|---|
| 100 | Previous | 1,200 / 1,200 | 348 / 852 | 34,452 | 100 / 100 | 11.03 / 23.96 / 29.69 / 43.49 |
| 100 | Candidate | 1,200 / 1,200 | 348 / 852 | 34,452 | 100 / 100 | 13.75 / 23.39 / 27.67 / 30.78 |
| 200 | Previous | 2,400 / 2,400 | 665 / 1,735 | 132,292 | 200 / 200 | 11.86 / 24.63 / 34.03 / 65.61 |
| 200 | Candidate | 2,400 / 2,400 | 667 / 1,733 | 132,689 | 200 / 200 | 13.37 / 25.17 / 29.81 / 39.49 |

| Population | Build | Combined process CPU (s) | End RSS (decimal GB) | Sample allocated (decimal MB) | Sampled LastRunTime p95 / max (ms) |
|---:|---|---:|---:|---:|---|
| 100 | Previous | 15.67 | 1.514 | 15.18 | 31 / 71 |
| 100 | Candidate | 15.64 | 1.499 | 12.86 | 29 / 31 |
| 200 | Previous | 16.10 | 1.531 | 35.20 | 32 / 85 |
| 200 | Candidate | 15.86 | 1.516 | 28.95 | 30 / 117 |

The candidate 200-player cohort had accepted-walk p95 25.29ms and correction
p95 25.14ms, sampled peak outgoing high-water 107,326 bytes, seven queued send
packets and two queued inbound packets; it read about 2.41 MB of server frames
in 10.16 seconds. Old code lacks these queue counters: absent metrics must not
be read as zero. The sample allocated about 17.8% less at 200 and 15.3% less at
100. p95 was broadly similar; p99/max were lower in this single sample, not
proof of a repeatable latency gain. The dense random-walk workload was closely
matched but not byte-identical because player/monster state is live.

An initial deliberately over-paced 500ms run omitted the client's native
keepalive while admitting the second 100 players. The first cohort completed
2,400/2,400 movements (100/100 location parity; p95 613ms, consistent with
the 600ms successful-move cooldown), all 200 subsequently joined, but one
client reported a TCP reset before that second sample completed. Its exact
cause was not captured; the fixture's missing keepalive against the native
10-second timeout is a confound, not a proven server defect or explanation.
The normal paced runs above include keepalive and completed without resets.

The 500ms stress run was then repeated in another fresh world with native
keepalive and connection diagnostics. Both populations completed:

| Population | Walk confirmations | Legal moves / corrections | Peer movement frames | Final positions matching | p50 / p95 / p99 / max (ms) |
|---:|---:|---:|---:|---:|---|
| 100 | 2,400 / 2,400 | 1,214 / 1,186 | 120,186 | 100 / 100 | 22.04 / 614.54 / 620.56 / 636.51 |
| 200 | 4,800 / 4,800 | 2,605 / 2,195 | 515,197 | 200 / 200 | 113.81 / 616.91 / 624.17 / 632.79 |

At 200, about 9.17 MB was received in 14.66 seconds, combined process CPU
was 23.83 seconds, RSS 1.519 GB, and sampled LastRunTime p95/max was 27/46ms.
Peak send high-water was 107,326 bytes, peak queued send packets 16,
peak inbound packets two. No errors, disconnects or unexpected position
changes occurred. The original reset was not reproduced with the corrected
fixture; its specific cause remains unknown. The stress latency includes
native action deferral and is not a measure of unthrottled networking.


## Required protocol 3 owner snapshot (five-second cloud sample)

Same fresh seed and 800ms pacing, 463 maps and approximately 76,230 monsters.
Every client received exactly one initial 50-byte S281 frame matching the
authoritative owner, with no repeated frames during movement.

| Population | Native joins | Snapshot matches / frames | Walk confirmations | Legal / corrections | Position parity | p50 / p95 / p99 / max (ms) |
|---:|---:|---:|---:|---:|---:|---|
| 100 | 100 | 100 / 100 | 600 / 600 | 181 / 419 | 100 / 100 | 12.62 / 20.30 / 24.44 / 26.53 |
| 200 | 200 | 200 / 200 | 1,200 / 1,200 | 269 / 931 | 200 / 200 | 12.17 / 21.70 / 26.59 / 31.29 |

No unexpected movement, errors or disconnects. At 200 players, sampled tick
p95/max was 29/32ms and peak queued send/inbound packets were 6/2.
This short native movement sample validates initial attributes and unchanged
movement traffic; the focused EffectiveAttributes benchmark separately
measures changing buffs and coalescing on 100/200 players. The samples are
not equivalent-duration latency comparisons to the earlier protocol-2 runs.
