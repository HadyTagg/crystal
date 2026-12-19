# Set up the Bichon server on Windows

This fork includes the guild territory purchase fix in the C# source. The [setup tool](../Tools/prepare_bichon.py) builds a **new** Jev data folder with the corrected NPC files. You do not need a remaster source checkout or a separate C# patch.

## Fresh installation

1. Install the .NET 8 SDK, .NET 8 Desktop Runtime for Windows x64 and Python 3.10 or newer. Download or clone [HadyTagg/Crystal](https://github.com/HadyTagg/Crystal) and open PowerShell in its root.
2. Extract the [pinned Crystal.Database ZIP](https://github.com/Suprcode/Crystal.Database/archive/a19f6dca8f5e238d4ed79801820777abbf0a9ca4.zip). Use its untouched **Jev** directory containing `Server.MirDB`, `Configs`, `Maps` and `Envir`. An archive preserves the exact file bytes needed for verification.
3. Change the first two paths below. Choose an unused output folder outside both source trees. Its parent must exist. Allow about 1.5 GB for a separate installation.

```powershell
$jev = 'C:\Crystal.Database\Jev'
$server = 'C:\Bichon-Test'
py -3 Tools\prepare_bichon.py $jev $server
if ($LASTEXITCODE) { throw 'Data preparation failed. Check the Jev revision and output folder.' }
dotnet publish Server.MirForms\Server.csproj -c Release -r win-x64 --self-contained false -o $server
if ($LASTEXITCODE) { throw 'Server build failed.' }
```

4. Look for the verification message covering 46 scripts, eight replacements, ten court menus and James at (339, 186). Start `Server.exe` from the new folder with that folder as the working directory. Configure the server for private testing and keep version checking enabled. Use disposable characters until you have verified the installation.
5. Try Merchant Bull’s five item links or Mir Guide Peter’s Assassin pages. For territories, ask Jamie for the list. An eligible guild leader can rent, travel to the court and speak to the transporter to list or cancel a sale. A second eligible guild leader can review the listing and buy it.

**Existing worlds** require a separate migration. This tool refuses existing output folders and requires the original v111 database. Crystal upgrades the database on use. Keep your current installation and backups separate. To roll back a test, stop the new instance and return to the previous folder. Never overwrite a live database with the fresh copy.

## Installed changes

| Location | What changes |
| --- | --- |
| Bichon Wall | [Eight corrected scripts](NPCs/BichonProvince/BichonWall) cover Bull, Peter, Jamie, Edward, Steven, Mogu, Joffrey and Luke. The [manifest](scripts.json) also checks 38 unchanged scripts. |
| NPCInfo 54 | Subjugation Manager James moves off the blocked tile (343, 182) to (339, 186). Trust Merchant James is a separate NPC. |
| GA0 through GA9 | The [court transporter menu](NPCs/GTTeleporter.txt) adds sale and cancellation while preserving travel. |
| Server and shared library | The packet reader now routes C148 to Crystal’s purchase handler. The server verifies one active lease, the seller, price, leader and balances before moving gold. Both guilds are marked for saving. |

Luke and the portal still require flags 951 and 542 respectively. Damian visits from 09:30 to 10:30 server time. The purchase request identifies the seller only. The server charges the current price at execution and retains Crystal’s 24-hour delay for buyer access.

## Development checks

Run the following from the repository root. These checks use in-memory player and guild records and need no database or network listener.

```sh
dotnet run -c Release --project Tests/GuildTerritory
dotnet run -c Release --project Tests/ItemSecurity
```

The server fork starts from [Suprcode/Crystal 82ddafd](https://github.com/Suprcode/Crystal/commit/82ddafd57ca75b1430742365bfe1aae8da1af73a). The NPC files adapt [Jev a19f6dca](https://github.com/Suprcode/Crystal.Database/tree/a19f6dca8f5e238d4ed79801820777abbf0a9ca4/Jev) under its [public domain dedication](License-Jev.txt). See [Crystal licences](../LICENSE) for the server, shared library and test code. Keep account files, live data and credentials outside source control.
