# Dormant encounter review

No complete restoration was verified for the 22 monster definitions or four missing bosses in [the paired seed](https://github.com/HadyTagg/crystal/tree/a3af73ba039bed7aada1a42e9d8bca4ddff00aa7/Jev). The review found no direct respawn for any of them in 48 distinct Jev databases. A working AI, a valid map cell and a named drop file tell us different things. A restoration needs evidence that they belong together, including the spawn trigger, population and timing.

## Findings by encounter

| Definitions | What Crystal can do | Missing evidence |
| --- | --- | --- |
| Pig 32 and Bull 33 | Both level 13, 20 HP, DC 1–3. They award 16 and 24 XP respectively. [Pig](../../Jev/Envir/Drops/Provinces/Pig.txt) and [Bull](../../Jev/Envir/Drops/Provinces/Bull.txt) each have independent 1/5 and 1/10 harvest rolls for Pork and Beef respectively. | No map, cell, count, spread or delay. The Provinces folder serves several maps. |
| TreeQueen 562 | Level 80, 25,000 HP, 250,000 XP and DC 100–350. [Her AI](../../Server/MirObjects/Monsters/TreeQueen.cs) uses roots. Her [current table](../../Jev/Envir/Drops/TreeQueen.txt) contains headings only. | No registered encounter, schedule or confirmed current reward. The historical gold rule was removed. |
| HornedCommander 541, HornedSorceror 538, BoulderSpirit 545, HornedArcher 540, HornedMage 542, HornedWarrior 544 | [Commander AI](../../Server/MirObjects/Monsters/HornedCommander.cs) names HY01_morae_chon. It calls the sorceror and boulder. Five records resolve loot under [Unused/Horned](../../Jev/Envir/Drops/Unused/Horned), including the [Commander's 13 rules](../../Jev/Envir/Drops/Unused/Horned/HornedCommander.txt). | All six have one HP and no combat stats. The AI's (26,32) is a phase centre. The arena is absent from the active map table. No ordinary source for the other three fighters. |
| [TurtleKing](../../Server/MirObjects/Monsters/TurtleKing.cs) with RedTurtle 512, GreenTurtle 513, BlueTurtle 514, TowerTurtle 515 and FinialTurtle 516 | The five names resolve in [Setup.ini](../../Jev/Configs/Setup.ini). | No boss definition with image 187 or AI 73. No usable combat stats or bound rewards on the five children. |
| [Behemoth](../../Server/MirObjects/Monsters/Behemoth.cs) with Hugger 517, PoisonHugger 518 and MutatedHugger 519 | The three configured summons resolve. MutatedHugger uses BombSpider AI. | No boss definition with image 158 or AI 71. Its loose loot file has 19 rejected rules. A RedCavern folder and a saved variable do not identify a spawn. |
| [KingHydrax](../../Server/MirObjects/Monsters/KingHydrax.cs) with Hydrax 537 | The boss would summon two Hydrax on death. A separate unbound KingHydrax table parses five rules. | No boss definition with image 337 or AI 162. Hydrax lacks combat stats and has lost its historical rewards. |
| [HoodedSummoner](../../Server/MirObjects/Monsters/HoodedSummoner.cs) with WarriorScroll 546, TaoistScroll 547, WizardScroll 548 and AssassinScroll 549 | Four configured names resolve. | No boss definition with image 418 or AI 211. All four effects are zero. [The four variants](../../Shared/Enums.cs) require 0, 1, 2 and 3. No usable combat stats or bound rewards. |

The 19 records other than Pig, Bull and TreeQueen have level zero, one HP and zero XP. Across all 22, seven definitions load 35 rules and 15 load none. [ReloadDrops](../../Server/MirEnvir/Envir.cs) uses the definition's DropPath when set. HornedSorceror and WizardScroll point to empty files named `.txt` inside their directories. Neither similarly named files nor files ending in `0.txt` supply replacements.

## Evidence and limits

- The [Jev history](https://github.com/Suprcode/Crystal.Database/tree/a19f6dca8f5e238d4ed79801820777abbf0a9ca4/Jev) contains 217 revisions with a database. The 48 distinct database files span database formats 83–111. The newest bytes match this fork. No parent matched by name, image or AI. A separate review of Jev settings, scripts and archived GM text found no placement trigger. [Saved spawn variables](../../Jev/Envir/Values/GlobalVariables.txt) contain no coordinates.
- [Jev's notes](https://github.com/Suprcode/Crystal.Database/blob/a19f6dca8f5e238d4ed79801820777abbf0a9ca4/Jev/README.md#L20-L28) say the turtles and Huggers were added to let the server start. The [June and July notes](https://github.com/Suprcode/Crystal.Database/blob/a19f6dca8f5e238d4ed79801820777abbf0a9ca4/Jev/README.md#L181-L211) defer stats for Hydrax and the horned group and give the same startup reason for the scrolls.
- [Jev change 491756a](https://github.com/Suprcode/Crystal.Database/commit/491756ae8f05cfd66a4ce69b01d1c44986a88fc4) cleared the bound TreeQueen and Hydrax tables. Older TreeQueen had base gold 50,000. Hydrax had a 1/10 roll for base gold 1,150 and two 1/15 potion rolls. Neither had a matching placement then. The [historical arena maps](https://github.com/Suprcode/Crystal.Database/tree/867f64270e99f5741bf723c7413ce6d8b174a438/Jev/Maps) were archived under Unused. See [paired layout checks](https://github.com/HadyTagg/mir/blob/test/docs/crystal-special-monsters.md#restoration-evidence) for independent clues.
- **Isolated server checks.** In a disposable in-memory map, 911 staged kills used input damage equal to each actor's HP, with 128 trials for each nonempty binding and one per empty binding. All 128 one-damage Commander kills yielded nine SunPotions, one BenedictionOil and between 12,639 and 37,459 gold. Three control trials covered a death without an XP owner, a pet monster and a map that forbids drops. All three yielded nothing. The 256 animal deaths left no floor rewards. The other player could not harvest. The owner's Bag and GainedItem packets agreed on 40 Pork and 54 Beef. In 47 additional staged trials the owner received 21 item units and 37,909 gold across 21 piles. Crystal denied another player all 42 pickups. A full Bag preserved the Commander item and both meat rewards for a later retry. These counts are observations from a random sample. No end-to-end player encounter, XP progression or live map placement is implied.

## Repeat the database check

From the Crystal root with .NET 8, use a scratch directory outside the repository. Run on trusted Jev snapshots only. The tool copies each database to a temporary directory, runs the versioned loader without map layouts and reads the current configured loot files with creation disabled. It starts no listener and never reads accounts. The paired client checks the effective placements separately.

```sh
dotnet build Tests/EncounterAudit -c Release
audit=Tests/EncounterAudit/bin/Release/net8.0/EncounterAudit.dll
dotnet "$audit" > "$scratch/encounters.json"
```

For the optional historical check, set `history` to a local Git checkout of [Crystal.Database](https://github.com/Suprcode/Crystal.Database). Export only the Jev database snapshots into a new directory. Duplicate database contents are counted once.

```sh
mkdir "$scratch/jev-history"
git -C "$history" log --full-history --format=%H a19f6dca8f5e238d4ed79801820777abbf0a9ca4 -- Jev/Server.MirDB |
while read -r revision
do
    git -C "$history" show "$revision:Jev/Server.MirDB" > "$scratch/jev-history/$revision.MirDB" || exit 1
done
dotnet "$audit" "$scratch/jev-history" > "$scratch/encounters.json"
```

The JSON includes shared-image candidates to expose alternate identities and retains zero-count rows. The history scan covers definitions and direct respawns. Loot bindings in the JSON refer to the current seed only. The script search, historical loot comparison, arena inspection and staged combat were separate investigations. Follow the [Mir cross-check](https://github.com/HadyTagg/mir/blob/test/docs/crystal-world-audit.md) with the same seed. A new match warrants reviewing its identity, ownership, route, stats and rewards before modifying the world.
