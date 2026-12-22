# Server repository layout

| Location | Responsibility |
| --- | --- |
| [Server.MirForms](../Server.MirForms/) | Windows host, operator UI and publish entry point |
| [Server](../Server/) | [Connections](../Server/MirNetwork/), [world loading](../Server/MirEnvir/), [actors and gameplay](../Server/MirObjects/), [database records](../Server/MirDatabase/) |
| [Shared](../Shared/) | Packet framing, enums, data types and serialisation shared by the C# projects |
| [Jev](../Jev/) | Fresh-install seed. Preserve exact bytes, paths, case and line endings |
| [Bichon](../Bichon/) | Setup, [script manifest](../Bichon/scripts.json) and [reviewed NPC scripts](../Bichon/NPCs/) embedded by [Server.Library](../Server/Server.Library.csproj) |
| [Tests](../Tests/README.md) | Seed, migration, territory and item regression checks |
| [Client](../Client/), [LibraryEditor](../LibraryEditor/), [LibraryViewer](../LibraryViewer/), patchers and [reference notes](reference/) | Upstream C# behaviour and format references. The [Godot project](https://github.com/HadyTagg/mir/tree/test) owns remastered play and the two reference archives |

## World changes

Use [BichonPatches](../Server/MirEnvir/BichonPatches.cs) for recognised world corrections. Check the original record or script before changing it. Preserve custom starts, operator edits, saved positions and unrelated scripts. Test against a fresh copy, a supported upgrade and a second load. Inspect manifest changes and compiled resources together. [Bichon dialogue](../Bichon/README.md#bichon-dialogue) ships in the normal build and does not rewrite the seed or custom scripts. Only refresh [seed hashes](../Tests/Bichon/Seed.cs) after reviewing an intentional seed change and its provenance.

The live directory contains mutable maps, database, accounts, guilds, private settings and logs. Keep it and backups outside Git. Use a separate disposable copy for integration tests.

## Protocol changes

1. Trace [client requests](../Shared/ClientPackets.cs) through validation and persistence to [server replies](../Shared/ServerPackets.cs). Check [packet framing](../Shared/Packet.cs), [enums](../Shared/Enums.cs) and [data records](../Shared/Data/).
2. Compare the exact packet IDs, field order, signedness, optional data and lengths with the [Godot network code](https://github.com/HadyTagg/mir/tree/test/scripts/network). Record the compatible revisions and rollout order. Plan version handling before any incompatible change.
3. Verify success, refusal, malformed or stale input, disconnect and relogging. For paired actions check both receipts and saved state. Repeat the [client data checks](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md#verify-the-server-data) for map, NPC and court changes. Report live, simulated and untested cases separately.


### Hero helmet appearance

Protocol 1 keeps the original `ObjectHero` (S25) owner-name suffix
unchanged. When a supported hero has a visible helmet, the connection
queues the existing `PlayerUpdate` (S56) for that same hero after S25,
including for a viewer entering sight or signing back in. Equipment
updates retain their normal S56 route. Broken or removed helmets clear to
zero. These packets expose the public look, never the hero’s inventory,
and do not require a new protocol version. Ordinary player sight is
unchanged.
