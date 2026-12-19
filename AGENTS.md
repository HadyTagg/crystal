# Working on HadyTagg/Crystal

This is the server for the private [Godot remaster on test](https://github.com/HadyTagg/mir/tree/test). Read [Windows setup](Bichon/README.md) and [test commands](Tests/README.md) first. Work from current `master`. Check the remote head before integrating, preserve unrelated edits and verify the published commit.

## Ownership

- `Server.MirForms/` hosts the Windows UI. `Server/` owns gameplay, account saves and network handling. `Shared/` owns the wire contract. Coordinate any packet, enum, actor ID or item definition change with the Godot client. Check packet direction, ordering, version and reconnect behaviour on both ends.
- `Jev/` is the read-only fresh-install seed. Never start a server in it. Use a separate working directory for binaries, settings, accounts, guilds and backups. Preserve raw script bytes and line endings. Check the [data provenance](THIRD-PARTY-NOTICES.md) before replacing data.
- Implement fixes in source and ship them in normal builds. Use [BichonPatches](Server/MirEnvir/BichonPatches.cs) for recognised world corrections. Include resources in [Server.Library](Server/Server.Library.csproj). Apply changes safely on repeat loads, support previous installations and respect custom scripts and saved positions. Avoid external patches and blanket database rewrites.
- The other solution projects are upstream clients, patchers, libraries and reference tools. Consult [monster methods](Server/MirObjects/MonsterObject.cs) for current signatures and [reference notes](docs/reference/) for upstream examples. Never put client assets, secret configuration, account databases or lab credentials here.

## Before handing off

1. Inspect the branch, staged changes and new files. Run the affected [checks](Tests/README.md) and Windows publish. For a deliberate seed change, inspect its provenance and diff before refreshing any expected hash. Test a fresh copy and an upgrade.
2. For connected changes use disposable characters on a private instance. Exercise normal player requests, failures and relogging. For transfers verify both players. Keep lab-only privileges and helper code out of production.
3. Update the canonical guide and matching client context where affected. Report commit, checks, compatibility limits and any untested Windows or device steps. Keep licensing and attribution intact.
