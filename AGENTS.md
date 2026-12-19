# Working on HadyTagg/crystal

Read the [direction](docs/project-vision.md), [layout](docs/project-layout.md) and [guide index](docs/README.md). This is the custom server for [HadyTagg/mir](https://github.com/HadyTagg/mir/tree/test). Both repositories develop one online game. Check recent commits and the relevant source before relying on earlier reports.

Prioritise **Warrior, Wizard and Taoist** for connected Bichon work. Defer Archer and Assassin development while preserving existing compatibility. See [class priorities](docs/project-vision.md#class-priorities).

## Workflow

1. Fetch the current `test` branch explicitly. Start a local feature branch from it. Preserve unrelated work. Agree on the player outcome, ownership and changes to the client/server contract before parallel work.
2. Get Hady’s agreement before customising gameplay, persistence, world data or the protocol in this fork. Coordinate with the [client guide](https://github.com/HadyTagg/mir/blob/test/AGENTS.md). Keep changes in the repository that owns each responsibility.
3. Run [affected checks](Tests/README.md) and inspect the staged diff. Recheck remote heads, integrate on `test`, push normally and verify the remote revision. Promote the tested commit to `main` by fast-forward for release. Reconcile and retest diverged work. Keep feature branches local and avoid history rewrites.

## Ownership

- `Server.MirForms/` hosts the Windows UI. `Server/` owns gameplay, account saves and network handling. `Shared/` owns the wire contract. Coordinate any packet, enum, actor ID or item definition change with the Godot client. Check packet direction, ordering, version and reconnect behaviour on both ends. Follow the [appearance contract](docs/project-vision.md#appearance-and-item-data) when changing IDs, shapes or stats.
- `Jev/` is the read-only fresh-install seed. Never start a server in it. Use a separate working directory for binaries, settings, accounts, guilds and backups. Preserve raw script bytes and line endings. Check the [data provenance](THIRD-PARTY-NOTICES.md) before replacing data.
- Implement fixes in source and ship them in normal builds. Use [BichonPatches](Server/MirEnvir/BichonPatches.cs) for recognised world corrections. Include resources in [Server.Library](Server/Server.Library.csproj). Apply changes safely on repeat loads, support previous installations and respect custom scripts and saved positions. Avoid external patches and blanket database rewrites.
- The other solution projects are upstream clients, patchers, libraries and reference tools. Consult [monster methods](Server/MirObjects/MonsterObject.cs) for current signatures and [reference notes](docs/reference/) for upstream examples. Never put client assets, secret configuration, account databases or lab credentials here.

## Before handing off

1. Inspect the branch, staged changes and new files. Run the affected [checks](Tests/README.md) and the Windows publish check. For a deliberate seed change, inspect its provenance and diff before refreshing any expected hash. Test a fresh copy and an upgrade.
2. For connected changes use disposable characters on a private instance. Exercise normal player requests, failures and relogging. For transfers verify both players. Keep lab-only privileges and helper code out of production.
3. Update the canonical guide and matching client context where affected. Report the paired revisions, checks, compatibility limits and any untested Windows or device steps. Keep licensing and attribution intact.
