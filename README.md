# Crystal server for Mir 2 Remaster

**[Install or upgrade on Windows](Bichon/README.md)** · [Connect Godot on main](https://github.com/HadyTagg/mir/blob/main/docs/install-bichon.md) · [Development guides](docs/README.md) · [Agent instructions](AGENTS.md)

This is the custom, authoritative server for the online [Mir 2 Remaster](https://github.com/HadyTagg/mir/tree/main). Install `main` from both repositories. Develop and verify changes together on `test`. Specify the branch explicitly when cloning. Access to the private Godot client is required.

Develop [one class at a time](docs/project-vision.md#class-priorities), starting with the **male Warrior** in connected Bichon. Use the [paired client setup on test](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md) for this work.

## What runs the world

Publish [Server.MirForms](Server.MirForms/Server.csproj) with .NET 8. The host runs the [server library](Server/) with [Shared](Shared/) packet definitions. The C# client, patchers and library editors in this solution are reference tools. Godot is the player client.

For a new world copy [Jev](Jev/) once to a private runtime directory outside Git. The `test` build includes the Bichon start at **328, 264**, James at **339, 186**, [44 bundled dialogue replacements](Bichon/README.md#bichon-dialogue), ten guild court menus and territory purchases. Existing characters retain their saved positions. For upgrades stop the host, back up the entire runtime and update the binaries.

Start with [project direction](docs/project-vision.md) for gameplay and appearance decisions, [repository layout](docs/project-layout.md) for ownership and [server checks](Tests/README.md) for verification.

## Origins and licensing

Based on [Suprcode/Crystal](https://github.com/Suprcode/Crystal/tree/82ddafd57ca75b1430742365bfe1aae8da1af73a). The Windows host, server and tests are GPL-3.0-only. Shared and upstream client code are MIT. When distributing server binaries provide the corresponding source under the [server licence](Server/README.md). See [licensing scope](LICENSE), [third-party notices](THIRD-PARTY-NOTICES.md) and the [Jev dedication](Bichon/License-Jev.txt).
