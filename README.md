# Crystal server for Mir 2 Remaster

This fork runs the private Bichon world for **[HadyTagg/mir · test](https://github.com/HadyTagg/mir/tree/test)**. The remaster requires that custom Godot client. Its repository is private and requires access. The upstream C# client in this solution is a reference implementation.

**[Install or update on Windows](Bichon/README.md)** · [Client setup](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md) · [Agent guide](AGENTS.md) · [Contributing](CONTRIBUTING.md)

The repository includes [Jev world data](Jev/), the Windows host and the server library. A standard publish includes the Bichon start at **328, 264**, James at **339, 186**, eight NPC dialogue corrections, ten guild court menus and guild territory purchase handling. Existing characters retain their saved positions.

| Task | Source |
| --- | --- |
| Run the Windows server | [Server.MirForms](Server.MirForms/Server.csproj) |
| Change world rules, persistence or NPC loading | [Server](Server/) and [Bichon loader](Server/MirEnvir/BichonPatches.cs) |
| Check packet definitions | [Shared](Shared/) |
| Update corrected dialogue | [Reviewed scripts](Bichon/NPCs/) and [manifest](Bichon/scripts.json) |
| Verify seed or gameplay changes | [Tests](Tests/README.md) |

Keep the world you run **outside the checkout**. Use the bundled seed only for a new installation. An update publishes binaries into a stopped, backed-up server.

## Origins and licensing

Based on [Suprcode/Crystal](https://github.com/Suprcode/Crystal/tree/82ddafd57ca75b1430742365bfe1aae8da1af73a). The Windows host, server and tests are GPL-3.0-only. Shared and upstream client code are MIT. When distributing server binaries provide the corresponding source under the [server licence](Server/README.md). See [licensing scope](LICENSE), [third-party notices](THIRD-PARTY-NOTICES.md) and the [Jev dedication](Bichon/License-Jev.txt).
