# Install or update Crystal on Windows

Use Windows x64, PowerShell, [Git for Windows](https://git-scm.com/downloads/win), the [.NET 8 SDK and .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) and access to **[HadyTagg/mir](https://github.com/HadyTagg/mir/tree/main)**. Use `main` in both repositories for the online release. For development use `test` in both and follow the [paired checks](../Tests/README.md). A GitHub 404 for the private client can mean your account lacks access.

Already running Crystal? Use [Updating an existing server](#updating-an-existing-server). The steps below create a new world. The fork includes Jev and all Bichon corrections. No separate database download, Python patcher or stock client build is needed.

| Folder | Purpose |
| --- | --- |
| `C:\Mir2\Crystal` | This repository. Contains `Server.MirForms\Server.csproj` and the read-only `Jev` seed. |
| `C:\Mir2\Server` | Runtime binaries, working database, accounts, guilds and private settings. |
| `C:\Mir2\mir` | Separate Godot client checkout. It can run on another private machine. |

## Fresh installation

### 1. Get and check the source

```powershell
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force C:\Mir2 | Out-Null
Set-Location C:\Mir2
git clone --branch main https://github.com/HadyTagg/crystal.git Crystal
if ($LASTEXITCODE) { throw 'Clone failed' }
Set-Location C:\Mir2\Crystal
dotnet --list-sdks
dotnet --list-runtimes
dotnet run -c Release --project Tests\Bichon
if ($LASTEXITCODE) { throw 'Check the Jev seed and SDK before continuing' }
```

Look for SDK 8.x, Microsoft.WindowsDesktop.App 8.x and the successful seed and Bichon checks. Alternatively extract the [source ZIP](https://github.com/HadyTagg/crystal/archive/refs/heads/main.zip) with its contents directly under `C:\Mir2\Crystal`, skip the clone and run the same checks.

### 2. Create the runtime directory once

Run in the same PowerShell window. Allow at least 2 GB free for the checkout, build and working data, plus space for backups.

```powershell
Set-Location C:\Mir2\Crystal
$server = 'C:\Mir2\Server'
if (Test-Path -LiteralPath $server) { throw 'Destination exists. Use the update steps.' }
Copy-Item -LiteralPath .\Jev -Destination $server -Recurse -ErrorAction Stop
dotnet publish .\Server.MirForms\Server.csproj -c Release -r win-x64 --self-contained false -o $server
if ($LASTEXITCODE) { throw 'Publish failed' }
```

Check that `Server.exe`, `Server.Library.dll`, `Server.MirDB`, `Maps`, `Configs` and `Envir` sit directly inside `C:\Mir2\Server`. Keep all runtime changes there.

### 3. Configure version checking and network access

Use your approved client executable as the version reference. With a source project you can use the approved executable that runs it. Enter its path when prompted. The server only reads its bytes. Keep this copy private.

```powershell
Set-Location C:\Mir2\Server
$approved = Read-Host 'Full path of approved client executable, without quotes'
Copy-Item -LiteralPath $approved -Destination .\Mir2.exe -ErrorAction Stop
(Get-FileHash .\Mir2.exe -Algorithm MD5).Hash
```

Record the **32 hexadecimal characters** of the version value for Godot. Crystal’s MD5 comparison checks client compatibility. It does not authenticate a build or secure the network.

In `C:\Mir2\Server\Configs\Setup.ini` set a unique private GM password locally. Keep `CheckVersion=True`, `VersionPath=.\Mir2.Exe`, `TestServer=False` and `StartHTTPService=False`. The seed binds to `127.0.0.1` on TCP `7001`. For LAN play change `IPAddress` to this computer’s private IPv4 and allow that port only from trusted devices on the private network. Keep the server off the public internet. Use disposable account credentials.

### 4. Start and create an account

```powershell
Set-Location C:\Mir2\Server
.\Server.exe
```

1. Wait for **Network Started**. If stopped, select **Control → Start Server**. Always start from the runtime folder.
2. Choose **Account → Accounts → Create**. Select the new record, assign a unique alphanumeric account ID (3–15 characters) and choose **Set Password** (5–15 letters or digits). Clear **Require Change** after setting it. Leave **Administrator** off.
3. Use the client setup for the same branch, [main](https://github.com/HadyTagg/mir/blob/main/docs/install-bichon.md) or [test](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md). Enter the version digest when required. Current Mir test loads Bichon and supported rooms without a manual map hash. Guild-court setup is separate.
4. Create a male Warrior, enter Bichon and check the minimap for **328, 264**. Move a few tiles, log out and back in to confirm the saved position. On `test`, supported NPCs work by default. Try Merchant Bull’s item links within two tiles. Manual NPC filters are under Developer diagnostics. Luke and the portal require flags 951 and 542. Damian visits from 09:30 to 10:30 server time.

## Updating an existing server

Never copy the seed over a populated world. Keep the source checkout separate from the runtime. On the development MSI host use the exact verified Crystal `test` revision and the compatible Mir `test` revision; do not silently switch either to `main`. The normal retained-backup update below starts by stopping through **Control → Stop Server**, waiting for shutdown and closing the window. Back up the whole runtime directory together. For an explicitly approved replacement without a retained installation rollback, use the staged steps below instead.

For a checkout that tracks only the former `master` branch, run `git remote set-branches --add origin main test` and `git fetch origin` before the update. The source folder can keep its existing name. Use the current remote URL `https://github.com/HadyTagg/crystal.git` or its SSH equivalent. If local `main` contains unpublished commits, use a fresh source checkout to publish the release. ZIP users should unpack the release into a separate source directory and skip the Git commands.

```powershell
Set-Location C:\Mir2\Crystal
$server = 'C:\Mir2\Server'
if (!(Test-Path "$server\Server.MirDB")) { throw 'Check the runtime directory' }
$backup = "C:\Mir2\Backup-$(Get-Date -Format yyyyMMdd-HHmmss)"
if (Test-Path $backup) { throw 'Choose a unique backup folder' }
Copy-Item -LiteralPath $server -Destination $backup -Recurse -ErrorAction Stop
if (git status --porcelain) { throw 'Save your source changes before updating' }
if ($LASTEXITCODE) { throw 'Check the source checkout' }
$branch = 'main' # Use 'test' for a matched development pair.
git fetch origin "refs/heads/${branch}:refs/remotes/origin/${branch}"
if ($LASTEXITCODE) { throw 'Could not fetch the release' }
git switch $branch
if ($LASTEXITCODE) { throw 'Check the release branch' }
git merge --ff-only "origin/$branch"
if ($LASTEXITCODE) { throw 'Update the source checkout before publishing' }
if ((git rev-parse HEAD) -ne (git rev-parse "origin/$branch")) { throw 'Local branch differs from the selected remote' }
dotnet run -c Release --project Tests\Bichon
if ($LASTEXITCODE) { throw 'Bichon checks failed' }
dotnet publish .\Server.MirForms\Server.csproj -c Release -r win-x64 --self-contained false -o $server
if ($LASTEXITCODE) { throw 'Publish failed' }
Set-Location $server
.\Server.exe
```

Existing network, version, account and world settings stay in the runtime directory. The test pair requires protocol 3; update the Mir client to a compatible verified test revision before connecting. A compatible presentation-only client update does not require rebuilding or restarting Crystal. The embedded NPC and quest prose resources are pinned by SHA-256 and their Git paths require raw byte checkout on Windows. Never convert their line endings; use a fresh checkout after changes to their attributes and pass the Bichon checks before publishing.

The paired original-Bichon update is a deliberate migration, not part of a normal binary refresh. A fresh seed includes the original `Maps/0.map` (SHA-256 `146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d`). Upgrading an existing runtime to this layout requires the matched Mir client and an explicit replacement of just `Maps/0.map` in a stopped backup-based copy. Do not replace a custom map unless that is intended. Preserve the world database, accounts, settings, all other maps and the old runtime together for rollback. Existing saved positions are preserved, so a tile that became blocked can require a GM to relocate the affected character after review.

Crystal reads native doors only for the exact original Bichon file and the standard Bichon map record. Other V0 maps are unchanged. On the original layout the stock High Assassin Cloud (NPC 19) moves from (101, 411) to (100, 408). Custom Cloud positions and the prior stock V100 layout are preserved.

If changing the approved client version, refresh the reference file and digest before starting. Repeat the client verification after changes. Where a rollback installation is retained, close Crystal, preserve the failed installation separately and restore the entire matched backup. Database formats can change on save.

### Verified staged replacement (development host)

1. While the old server runs, obtain a clean checkout of the exact authorized revision, check its full commit and tree, run the required native tests, and publish the normal Windows x64 host to a unique temporary output directory. Do not publish directly onto the active runtime.
2. Stop only Crystal gracefully, wait for shutdown and confirm the old process has released its runtime. Create a separate sibling copy of the **complete stopped runtime** and verify its preserved file hashes before overlaying only the approved new publish artifacts. Preserve the world and account databases, maps, configurations, approved version-reference executable, scripts, guild/conquest data, logs and native `Back Up` account history; that native history is runtime data, not an installation rollback. Do not overlay Jev or reset any account, map or network settings.
3. Keep the previous installation available temporarily; replace the canonical runtime with the staged copy and start Crystal from that folder in its normal visible Windows UI. Check the build revision, full world startup (463 maps for the recognized stock world), expected accounts and private listener, protocol-3 handshake using the approved digest, and a real disposable login/connected check as appropriate. Record exact server and compatible client revisions and validated hashes/results in the local deployment record outside Git. A running process alone does not prove the paired build or routes are correct.
4. Keep a rollback installation by default. Only when the owner explicitly requests no retained installation rollback and the replacement has passed verification, remove the exact previous installation and redundant temporary source/build/staging directories. Never remove the active runtime or its native account backup history. On a failed verification retain the previous installation until resolved. A new compatible client-only shader or art update does not trigger another server install.


See [stock placements](PLACEMENTS.md) for OldSkull, the Bichon Royal Guard and 48 blocked spawn centres. The editor and server match the layout and stock records on load. Normal saves persist these corrections.

### Stock map routes

On database load the editor and server apply [the same corrections](../Server/MirEnvir/BichonPatches.cs) to fresh and existing worlds. Normal saves persist them. Keep your working database. Each correction is scoped to its own verified layouts.

- On the paired CastleGi-Ryoong map, remove the stock exits from (70,191) and (71,190) to (77,74) only while map 388 is absent. Both sources are low walls.
- On the paired HellFire maps, HF1 (284,281) now leads to HF2 (14,386). The old landing at (25,43) is a high wall. The three return triggers still lead to HF1 (282,279). The landing restores the [earlier Jev route](https://github.com/Suprcode/Crystal.Database/blob/2ec8ab8e41b722a7aa63581de352b61e97d8c6a2/Jev/Server.MirDB).

- On the paired native Bichon map and original Academy interiors, use the walkable columns of gates 59 and 60. The centre threshold moves from (399,225) to (401,225) and the east from (403,221) to (405,221). Both still land at (10,16) in their respective Academies, 0111 and 0112. The other openings, exits, map bytes and door groups are unchanged.
- On stock Bichon and Tavern layouts, the upper (289,292) entrance lands inside at (17,13), and the lower (286,296) entrance lands at (9,22). The matching returns (18,14) to (290,294) and (10,22) to (286,297), the already-correct duplicate lower entry and the Kitchen route remain unchanged.
- The Bichon border village Library (0132) now returns from staircase strips (14,16) and (15,15) to the existing walkable apron (284,638) in map 0. The third strip (16,14) and both map files remain unchanged. The entrance now keeps (283,636) only.

- Complete three existing walkable dungeon entrance lanes without adding apron or floor triggers: SoleSpiritHall D2009 (18,21) and (17,22) through its existing barred gate 2 to D2010 (287,279); and PrisonHall D2012 (17,22) through its existing gate 2 to D2013 (81,84). The established arrivals and return strips still work and have the same icons and permissions.
- Accessories keeps one trigger per physical entrance: west (295,285) and east (305,276). Both east and west interior return strips remain unchanged; the former sibling treads stay walkable floor. The cap at (305,274) and jamb at (306,275) still block movement.
- Restore 24 verified Oma movement rows plus one existing West Oma Pass arrival, the matching Viper Maze hatch, two Zuma Maze rows and the three local DogYo Smithy exits. The stock map and ordered route fingerprints must match for each affected group. Keep native collision, flags, icons, permissions and unaffected rows. The Viper hatch uses stock cooldown; the adjusted Oma arrival avoids landing on the restored return trigger. This does not unlock DogYo or add a route from the main world.

- Complete four additional paired interior return strips without changing collision or an existing return: 0110 Academy (12,15) to map 0 (397,230); 0115 Mage House (16,21) to map 0 (315,476); 0127 Prison (13,17) to map 0 (311,601); 0136 Border Restaurant (3,20) to map 0 (294,650). Existing routes, map files, permissions and door groups stay intact. No strip may already be another route’s landing.

- Complete the walkable left tread on four ordinary Angled Stone Tomb stairs: D711 (363,229) to D712 (364,226); D712 (30,193) to D713 (31,191); D714 (15,200) to D715 (29,344); and D716 (24,26) to D717 (26,74). Their existing markers, returns and landings stay intact. The new treads do not duplicate the big-map icons. No terrain change, new access to Ancient variants or added lane at D713's unverified reciprocal.

- Complete the matching rock-mouth or stair strip at D618 (159,170) to D606 (10,26), 0144 (8,20) out to Mongchon (256,336), and 0145 (7,3) up to 0146 (7,7). Each old return and its landing remain intact. A nearby Woomyon (206,318) tread is intentionally not a new trigger: the original lane requires native Door 1 while that tread has no door tag.

- Six blocked arrivals now reuse a safe landing from the same opening: Hell Overpass rows (277,27) and (275,26) land in Ice Hell Cavern at (54,32); Black Dragon Dungeon 2F (77,77) lands in 1F at (30,81); HwanMaJin (95,23) lands in Purgatory Hall at (29,30); Seokcho Valley (458,198) lands in Woomyon Woods at (157,402); and Mongchon (305,368) lands inside the Inn at (7,17). The source tiles, return routes, access flags, route count and map bytes are unchanged.

Map identities, file digests, source coordinates, movement requirements and big-map flags must match. Conflicting source rows and customised destinations are preserved. The [route checks](../Tests/README.md#stock-route-checks) include upgrade and reload cases. The seed, map files and saved character positions are unchanged.

### Single functional exterior building entrances

The recognized bundled world now retains one native transfer tile per 31 reviewed physical exterior building openings across Bichon, Gi-Ryoong, Serpent Valley, Mongchon, Prajna and DogYoHyun. The guarded migration removes 36 redundant sibling lanes from the previously widened profile (1,979 total movement rows across 463 maps after all repairs). It preserves every retained landing, distinct doors to the same building, interior return routes, collision, native door groups, dungeon and stair transitions, conditional routes, and the Contest PvP gates. Bookshop uses (322,247), Warehouse (295,251), Accessories west/east (295,285)/(305,276), Armour west/east (307,311)/(317,302), Weapon west/east (335,300)/(345,308), Palace (347,189), Academies (396,229)/(401,225)/(405,221), and border Library (283,636). The Weapon east and Academy secondary selections avoid landing on the other existing return trigger where possible.

[The exact reviewed source/landing profile](../Server/MirEnvir/BichonSingleBuildingEntrances.cs) applies only with matching map identity, exact layout hashes and ordinary forward and reciprocal rows. Edited gates, maps, scripts, NPC locations, conflicting sources and unrelated arrivals remain operator-owned. The migration is repeatable on fresh and previously widened databases; map bytes and wire protocol are unchanged. The matching Mir client transfer and marker data on test must be used together with the migrated server.

## Troubleshooting

- **Missing project or blank world** — verify the folder table above. Avoid an extra `Crystal-main`, `server` or `Jev` level. Launch from the directory containing the working database.
- **Cannot connect** — confirm the bound IPv4 and port in the server log and run `Test-NetConnection 127.0.0.1 -Port 7001` with the actual endpoint. On a second machine use the server’s LAN address.
- **Version rejected** — on `test`, use the matching [protocol 3 Mir client](../docs/project-layout.md#required-owner-effective-attributes-protocol-3). An update request (result 2) means the protocol is incompatible even if the digest matches. For an executable rejection (result 0), recheck the MD5 of the file in `VersionPath` and restart Crystal after changing it. Use that same value in Advanced LAN setup.
- **Outside the HD view** — new characters use the town safe zone when (288, 616) was the only stock start. Check **Database → Map → Bichon Province → Safe Zones**. Existing characters keep their saved tile. Try a new test account. An authorised GM with a compatible command-capable client can use `@MAPMOVE 0 328 264` on their own character.
- **Custom data** — [the loader](../Server/MirEnvir/BichonPatches.cs) checks recognised map bytes and records. It preserves custom starts and scripts. See [Bichon dialogue](#bichon-dialogue) for the in-memory replacements and custom file rules. Review warnings before enabling client options.

[Developer checks](../Tests/README.md) · [Client repository](https://github.com/HadyTagg/mir/tree/main) · [Data provenance](../THIRD-PARTY-NOTICES.md)

## Bichon dialogue

The `test` build embeds the approved British-English dialogue for 44 Bichon town and interior scripts in Server.Library alongside the ten court menus. The [manifest](scripts.json) pins the stock and replacement bytes. Crystal applies the replacement in memory when the disk file matches the stock script. No ZIP, post-build patch or write to the live Envir folder is required. Custom files take precedence, except exact recognised earlier approved prose which upgrades to the latest reviewed text.

The 46-entry roster includes the unchanged Crafting Village Portal and Damian's travelling merchant script. Damian shares his script with spawns outside Bichon; the world prose layer reviews that shared travelling merchant script once. The alternate Jamie variant is not interchangeable with the bundled script. The server leaves that custom file alone. The wording changes do not alter menu links, prices, quest actions or quoted memorial text. Follow [paired verification](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md#verify-the-server-data) on a disposable instance. The files alone cannot establish which library is running.

### World dialogue copy pass

The [world prose manifest](world-prose.json) binds 345 reviewed NPC scripts, covering the bundled Jev roster of 375 placements and 364 distinct scripts. The [NPC review inventory](npc-prose-review.json) records each placement, its source and effective text hash, shared system dependencies, generated pages, protected memorials, silent actors, and all 268 unplaced legacy templates plus three automatic dispatchers. The native seed has no dynamically generated conquest flag or control-point script bindings. Every placed actor was reviewed, including the 24 administrative utilities, seven identity-guarded openings, two memorials and nine silent/action-only placements. Shared scripts deliberately retain a common voice for the same role, including Grace and Emily's jewellery shop and the travelling Damian. The Mud Wall and Bichon lottery keep distinct voices and their original stakes and eight choices.

The [shared system prose manifest](world-system-prose.json) covers twelve dependency scripts, including the Tavern insert, and the [quest prose manifest](world-quest-prose.json) covers 150 reviewed quest files; all 157 active quest descriptions (154 seed and three authored favours) were reviewed. British-English copy keeps service options concise and differentiates merchants, guards, scholars, adventurers and other roles. Memorial identities and quotes are not rewritten.

The second quality pass rechecked the published effective speech, not just the source bindings. Sixty-eight identical high-PK refusals now have individual voices appropriate to the actor, service and region. Lottery Eddie explains the range of eight choices conversationally, without a change to stake, prize or resolution. The Infinite Bout guides identify themselves correctly, state the actual native level predicates (Miss Do up to 30, Miss Mi 40 or higher, Miss Re 41 or higher), and explain the one-hour recall; the quest wording leaves the existing overlapping/missing level ranges unchanged. Captain Andrew's legacy raw instruction under #SAY is replaced by speech, not executed. Quest prose specifies each required count, fixes awkward grammar and describes only the three resolved native targets in Prajna quest 132. The unresolved stock task remains unmodified. Administrative placeholders and memorial quotations remain distinct from ordinary story dialogue; no assertion of subjective perfection is implied.

Exact stock, existing approved repairs, or exact earlier approved prose may receive the latest text in memory. An operator's custom or near-match copy is untouched, including shared inserts and quest files. Menu targets, colours, variables, prices, item identities, conditions, quest actions and line indices are preserved; no seed or running-server file is edited. The new library takes effect on normal deployment. The native Bichon tests enumerate each stock actor and quest, prove structural equivalence and custom-file protection, and execute both lottery NPCs' real dialog and delayed win/loss routes without a live server.

### World dialogue repairs

The [world manifest](world-scripts.json) applies the same in-memory checks to ten additional Jev scripts on `test`. Publish the updated server and use the matching client. Both fresh and existing installations keep their NPC files. Only the original bytes at each listed path select the embedded version. A custom file takes precedence, even if only the line endings differ. Review any **keeping custom NPC script** messages with the operator before relying on these choices.

- Merchant Harry in Sabuk’s Reagent Store (map 248, tile 14, 7) can now greet players. Removing one stray digit restores his existing eligibility check, potion sales and buyback. His goods, quantities and accepted item types are unchanged.
- Mir Guides James in Serpent Valley, Stephen in Mongchon and Edward on Prajna Island each answer seven existing links. Ask about combat techniques, item shops, special structures, special NPCs, chat, groups or guilds. The pages explain the topics and offer **Back** and **Close**. They grant no services or permissions.
- Mysterious Grim in the Hidden Room at Oma Cave (map 41, tile 4, 6) answers **Talk** about Bichon Castle. His new page follows the trade list to preserve the line numbers Crystal uses for shop item IDs.
- GT merchants Graeme in Mongchon, Robert on Prajna Island and Roger in Past Bichon offer rental, travel and trading options. Check the displayed guild bank fee before confirming rent. The existing guild rules govern leadership, funds, availability, ownership and access. **Trading options** opens the route to the territory directory. Listings and withdrawals still require the guild leader to visit their own territory.
- On Tree Path (map 120, tile 50, 52), examine the Ancient Post Piece socket or inspect the passage directly. Jev defines no matching item. Inspection explains the open passage without consuming anything or granting a reward. Only **Move** leads to the original one-way destination on Lunar 1F (map 135, tile 272, 275).
- OddOldMan on Prajna Island (map 289, tile 343, 597) buys TimeStonePiece. His existing purchase offer costs 20,000 gold. Selling an ordinary piece returns 12,500 gold under Crystal’s half-price resale rule. The usual eligibility and wallet checks apply.

OddOldMan’s script uses `[SellItems]` to restrict sales to exact internal names, one per line, alongside the existing `[Types]` filter. A present but empty list rejects all offers. Scripts without this section retain their existing type rules. The [service checks](../Tests/Bichon/ServiceChecks.cs) cover the five service scripts, repeated loads and operator overrides.

### Quest routes

The server restores the stock Peter–Jang–Peter–Brian–Nicole routes (quests 22–27 and 35–37) and Peter and Alice's CanniTea route (51–53). Existing levels, prerequisites, item quantities and rewards remain stock. The Serpent Valley task now names Nicole, and Wine Delivery gives its stated BrokenSword rather than treating the source line's trailing space as a zero count. The normal save and progress handlers are unchanged, including existing item progress and completed quest history.

Three new one-time Bichon favours use reserved IDs 155–157: A Smith's Word (Vincent to Richard), The Price of a Rumour (Bull to Brittney), and The Last Word (Brittney to Anne). These have no experience, gold, credits or item rewards. They don't alter the old Emperor's Problem quest (154), existing flags or any NPC's merchant options. Normal Crystal visibility, range and hand-in rules still apply.

The server checks the stock definitions, task-file fingerprints, NPC identities and source or recognized repaired/prose scripts before enabling a route. Custom definitions or conflicting links are left alone. The world seed, local quest/script files and character saves are not replaced; the server's ordinary save path retains new definitions. Keep a matched backup before updating or rolling back. Run the focused server tests with `dotnet run -c Release --project Tests/Bichon -- --quests-only`.

### Bichon and Taoist School openings

Cook Book Delivery (50) is offered by Sarah and handed in to Jim in the meat shop. Crystal still requires two CookBooks at level 16 and awards the original 2,634 experience and 3,480 gold at stock rates, with no item reward. Jim has no shop service. Bloody Sword (76) keeps its existing quest route and rewards; the verified HiGreatGhoul drop now correctly gives one RedDagger in quest inventory to an eligible player, not as ordinary loot.

Five Taoist apprentices and the second trainer have distinct dialogue-only openings. Jim has a new opening as well. The patch checks the exact NPC identity, map, tile and stock script fingerprint before using that dialogue. Local custom scripts remain untouched. Jude’s Shinsu remains silent, and the Commander Luke and Crafting Village Portal flags are unchanged. The matching Mir build restricts Talk to the verified placements.

### Hero storage and shop stock

The Bichon Wall Board at (334, 259) offers **Manage Heroes** through Crystal's existing NPC action. Each request returns a fresh selected hero and full storage roster. The board does not create, switch, recover or seal a hero as a side effect. No wire format or hero limits change.

Librarian Steven offers **Fire Bounce** (#1639, 5,000 gold, level 15 Wizard) and the existing **Blink** book (#1013, 100,000 gold, level 41 Wizard). Both genders can learn them through the normal book check. Fire Bounce uses the original spell (154), not a new cast or damage rule. Fast Move (54) stays unchanged. Fire Bounce is created through the normal database load/save path only if its reserved ID, name and spell binding are free and Steven matches his known script; custom definitions are not replaced.

Skeleton, Baekdon, Wimaen, Baby Dragon, Olympic and Snow Man eggs are sold through GameShop (offer IDs 108–113), for 1,500,000 gold each. There is no credit price. Andy retains his original Baby Pig and Kitten offers. All 105 original GameShop offers, including Chick, Black Kitten and Frog, stay unchanged. GameShop posts the purchase to the buyer. Under stock mail settings, use **Collect Parcels** at an innkeeper such as Bichon’s Mary before claiming the attachment in Mail. All existing hatch requirements still apply.

The six offers are registered at account load on a verified stock catalogue and verified Andy placement/script. A changed catalogue, item or reserved ID in purchase history takes precedence. The ordinary database save preserves the offers and their IDs, with no duplicate registrations on reload.
