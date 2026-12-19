# Install or update Crystal on Windows

The Windows server build includes the Bichon fixes. Crystal applies them when loading the database and NPC scripts. You need the .NET 8 SDK, the x64 .NET 8 Desktop Runtime, [the fork's source](https://github.com/HadyTagg/Crystal) and the Jev game data. Python is optional.

## Update an existing server

1. Stop the server, close Server.exe and back up the whole server directory, including accounts, guilds, configuration and world data.
2. Update the source in `C:\Mir2\Crystal`. For a Git clone, use `git pull --ff-only` on `master`. For a [source ZIP](https://github.com/HadyTagg/Crystal/archive/refs/heads/master.zip), extract the updated source separately and run the publish command from the directory containing `Server.MirForms`.
3. In PowerShell, publish to the existing server directory. Keep its Jev data in place.

```powershell
dotnet publish .\Server.MirForms\Server.csproj -c Release -r win-x64 --self-contained false -o "C:\Mir2\Server"
if ($LASTEXITCODE) { throw 'Server build failed.' }
Set-Location C:\Mir2\Server
.\Server.exe
```

4. In **Database → Map → Bichon Province → Safe Zones**, check that (328, 264) is the start. Create a test character and check its position after logging out and back in. An existing character keeps its saved location. To relocate one from (288, 616), sign in as that character with GM privileges in the original Crystal client and use `@MAPMOVE 0 328 264`. Log out before connecting with the remaster.

To roll back, shut down the server and restore the complete backup together. Crystal may upgrade database formats as part of normal operation.

## First installation

1. Extract [the pinned Crystal.Database archive](https://github.com/Suprcode/Crystal.Database/archive/a19f6dca8f5e238d4ed79801820777abbf0a9ca4.zip) so that `C:\Mir2\Jev` contains `Server.MirDB`, `Configs`, `Maps` and `Envir`. Use the original file bytes and line endings. Keep this source copy untouched.
2. From the fork's source directory, create a separate runtime directory once. Allow about 1.5 GB.

```powershell
if (Test-Path C:\Mir2\Server) { throw 'Use the update instructions for an existing server.' }
Copy-Item C:\Mir2\Jev C:\Mir2\Server -Recurse -ErrorAction Stop
```

3. Run the publish and start commands above. Keep testing private, configure the approved client version and use disposable characters until you verify the installation.
4. Try Merchant Bull’s five item links or Mir Guide Peter’s Assassin pages. For territories, ask Jamie for the list. An eligible guild leader can rent, visit the court and speak to the transporter to list or cancel a sale. A second eligible guild leader can review the listing and buy it.

The [older preparation tool](../Tools/prepare_bichon.py) can still verify and stage a fresh data copy. Existing installations prepared with it can use the normal update steps.

## How the built-in fixes work

The [server loader](../Server/MirEnvir/BichonPatches.cs) checks the Bichon map file and database records before changing world defaults. The editor and game server both see the result. Crystal saves the changes through its normal database save process. NPC replacements are embedded in Server.Library and read in memory for matching stock scripts. A customised script keeps its own contents and generates a server log entry. The scripts on disk stay untouched.

## Installed changes

| Location | What changes |
| --- | --- |
| Bichon Province (map file 0) | If (288, 616) is the only stock start, move the start flag to the existing safe zone at (328, 264). Both safe zones remain. Other configured starts take precedence. |
| Bichon Wall | [Eight corrected scripts](NPCs/BichonProvince/BichonWall) cover Bull, Peter, Jamie, Edward, Steven, Mogu, Joffrey and Luke. The [manifest](scripts.json) also lists 38 unchanged scripts. |
| NPCInfo 54 | Subjugation Manager James moves off the blocked tile (343, 182) to (339, 186). Trust Merchant James is a separate NPC. |
| GA0 through GA9 | The [court transporter menu](NPCs/GTTeleporter.txt) adds sale and cancellation while preserving travel. |
| Server and shared library | The packet reader now routes C148 to Crystal’s purchase handler. The server verifies one active lease, the seller, price, leader and balances before moving gold. Both guilds are marked for saving. |

Luke and the portal still require flags 951 and 542 respectively. Damian visits from 09:30 to 10:30 server time. The purchase request identifies the seller only. The server charges the current price at execution and retains Crystal’s 24-hour delay for buyer access.

## Development checks

Run from the repository root. The Bichon suite uses temporary copies of Jev files to test fresh installs, upgrades, customisations and all ten court menus. The other suites run in memory. None starts a listener.

```powershell
dotnet run -c Release --project Tests/Bichon -- C:\Mir2\Jev
dotnet run -c Release --project Tests/GuildTerritory
dotnet run -c Release --project Tests/ItemSecurity
```

The server fork starts from [Suprcode/Crystal 82ddafd](https://github.com/Suprcode/Crystal/commit/82ddafd57ca75b1430742365bfe1aae8da1af73a). The NPC files adapt [Jev a19f6dca](https://github.com/Suprcode/Crystal.Database/tree/a19f6dca8f5e238d4ed79801820777abbf0a9ca4/Jev) under its [public domain dedication](License-Jev.txt). See [Crystal licences](../LICENSE) for the server, shared library and test code. Keep account files, live data and credentials outside source control.
