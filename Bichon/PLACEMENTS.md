# Stock placement corrections

The [world loader](../Server/MirEnvir/BichonPatches.cs) applies [reviewed placements](placements.json) in memory when the editor or server reads the database. The normal build embeds the manifest. Keep the existing working database, accounts, maps and scripts. Normal saves retain the corrected rows. Follow the [upgrade and rollback instructions](README.md#updating-an-existing-server) and keep a matched backup before installing the build.

## What changes

[Map.Load](../Server/MirEnvir/Map.cs) intersects the inclusive square around each spawn centre with the map’s walkable cells. A centre on a wall can work when the surrounding square contains a valid cell. The stock database has 48 rows whose entire square misses the walkable grid. They retain their counts, spreads, direction, routes, delays and timer settings. One other row has count zero.

| Map | Correction | Rows | Configured count after repair |
| --- | --- | ---: | ---: |
| 1 · 0 | Restore one Royal_Guard at (331,215) on the original Bichon layout | 1 | 1 |
| 203 · D714 | Move RedBoar, BlackBoar and BlackMaggot out of the blocked northern region | 3 | 17 |
| 254 · D501 | Move the three GiantRat centres with an axis at 660 onto this 400 × 400 floor | 3 | 60 |
| 278 · D501A | Apply the matching three centres to Ancient_GiantRat | 3 | 60 |
| 308 · D2075 | Move the eastern Prajna Temple rows with an axis at 350 onto this 200 × 200 floor | 18 | 147 |
| 309 · D2076 | Use the western floor’s own walkable grid for its corresponding rows | 18 | 147 |
| 343 · HELL206 | Return the two outlying ManectricStaff centres to the Ice Hell king room | 2 | 30 |
| 427 · GA31 | Move Guard1 from (12,73) to (12,23), matching the other nine third-floor courts | 1 | 1 |

These 49 rows account for 463 configured actors at a spawn multiplier of one. [Crystal](../Server/MirObjects/MonsterObject.cs) chooses actual spawn tiles and controls timing, combat, deaths and drops. Spread areas can overlap. The paired seed retains all 6,341 respawn rows. After loading they all have a positive count and at least one walkable candidate.

On map 150 (D422) the loader moves OldSkull, NPC 140, from the blocked (97,320) to the nearest walkable cell (96,319). This keeps the existing image 51, script, dialogue and quest link. The [previous Bichon adjustments](README.md#updating-an-existing-server) remain independent. All 375 NPC placements have walkable cells after the corrections.

## Selection and safeguards

The explicit destinations in the manifest were checked against Crystal’s decoded grids and connected to a transfer by walkable cells. For the 47 rows with nonzero spread, the selection favours the nearest clear 5 × 5 area, leaving at least five tiles between corrected centres and avoiding transfer approaches. The fixed guild guard uses its counterpart’s tile. OldSkull has six walkable cells in the surrounding 3 × 3 square including its own tile. No destination occupies a door.

[Placement matching](../Server/MirEnvir/BichonPlacements.cs) requires a unique map index, exact filename, title and matching SHA-256. Each change also requires the following conditions.

- The respawn index and monster index together identify one row on that map. Respawn indices alone repeat in Jev. The monster definition’s raw name, image and AI must match. The original centre, count, spread, delay and direction must match, with no route, random delay, saved respawn time or tick override.
- OldSkull must retain its stock identity, script reference, location, quest lists, rate, visibility and other saved NPC options.
- The destination must be clear of other NPC and respawn centres, safe zones, transfer sources and incoming landings.

A conflicting row is skipped independently. A missing or changed map skips its own corrections. The server logs applied changes. No map bytes, saved player positions or seed files are rewritten by this code.

## Checks

Run `dotnet run -c Release --project Tests/Bichon` from the repository root against the bundled seed. The [placement checks](../Tests/Bichon/PlacementChecks.cs) exercise repeat application, missing and changed layouts, edited definitions and timings, conflicting rows, occupied destinations and an edited NPC. They reopen the saved database and use the server’s actual spawn candidate lists to verify the repaired squares.

For an in-game check on a disposable paired server, inspect the two distinct Bichon guards at (331,213) and (331,215), then approach OldSkull at (96,319) in the Serpent Valley Dead Mine. Check a spread spawn against its live object ID and location. The manifest lists centres, so sightings can be anywhere in the configured square. The automatic checks do not establish a live encounter on every floor.
