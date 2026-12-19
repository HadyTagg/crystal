# Server checks

Run from the repository root with the .NET 8 SDK. Use the candidate `test` revision and record its commit alongside the matching Godot commit. The tests use temporary files or in-memory records. No listener or real account is needed.

```powershell
dotnet run -c Release --project Tests/Bichon
dotnet run -c Release --project Tests/GuildTerritory
dotnet run -c Release --project Tests/ItemSecurity
dotnet publish Server.MirForms/Server.csproj -c Release -r win-x64 --self-contained false -o "$env:TEMP\Crystal-BuildCheck"
```

- [Bichon](Bichon/Program.cs) checks the [bundled seed](Bichon/Seed.cs), all database map filenames using Windows case-insensitive lookup, database upgrade, repeat loads, custom starts, James, all 46 Bichon bindings, 44 embedded dialogue replacements and ten court menus. It copies the required inputs to a temporary workspace. An explicit external Jev argument tests compatibility without the complete seed checksum.
- [Guild territory](GuildTerritory/Program.cs) covers the purchase packet and settlement. [Item security](ItemSecurity/Program.cs) covers server-side inventory checks.
- For real sessions follow the [client acceptance guide](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md) with an isolated world and disposable accounts.

## Paired client checks

From the [Godot checkout](https://github.com/HadyTagg/mir/tree/test), with Python 3.10+ and Godot 4.7.2, run the following. Adjust the path to the server source.

```powershell
py -3 -B tests/crystal_server.py C:\Mir2\Crystal
godot --headless --import
godot --headless --script tests/crystal_loopback.gd
```

The Python check covers bundled data, dialogue paths and court menus. The Godot replay uses a local test peer. For a changed protocol or rule, run the relevant [isolated sessions](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md) with version checking enabled. For equipment, verify equip, refusal, removal, appearance, requirements, stats and reconnect. For harvesting, check the gain and ownership on the server even when the client hides its panel. Test fresh and upgraded worlds when persistence changes.

## Seed integrity

The [seed hashes](Bichon/Seed.cs) cover exact database bytes and one hash per directory. Each directory hash covers sorted UTF-8 records of lowercase file SHA-256, two spaces, slash-separated path relative to Jev and LF. A mismatch requires review of the data change or checkout settings.

Original tests here use [GPL-3.0-only](../LICENSE-GPL-3.0.txt). See [server distribution guidance](../Server/README.md) and [licensing scope](../LICENSE).

The Windows host is the installation target. A Linux lab also needs case and path separator handling. For example, the bundled database uses a different letter case for 63 map files. Every map record resolves on a Windows-style filesystem. Use a disposable runtime copy for lab-specific aliases and preserve the seed bytes.
