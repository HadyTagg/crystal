# Contributing

Follow the [branch workflow](AGENTS.md#workflow) and [server layout](docs/project-layout.md). Use `test` for integration and `main` for verified online releases. Coordinate protocol and content changes with the [Godot client](https://github.com/HadyTagg/mir/tree/test).

## Server updates for this fork

Ship gameplay fixes in the server source. The normal Windows build and publish must include them. For data fixes, follow [BichonPatches](Server/MirEnvir/BichonPatches.cs) and embed the required resources in Server.Library. Recognise the stock data and any supported earlier releases, preserve operator edits and make repeated loads safe. Avoid manual patch steps and writes to a running installation during the build.

Test both a fresh Jev copy and an upgrade. Include regression coverage and update [the setup guide](Bichon/README.md) if installation or migration behaviour changes.

## Licence of contributions

Read the component mapping in [LICENSE](LICENSE) before contributing:

- Client, shared code and other original tools/documentation: MIT.
- Server, server Windows Forms application and tests: GPL-3.0-only.
- Material carrying an explicit third-party notice retains its existing terms.

By submitting a new contribution for inclusion, you agree to license your
original contribution under the licence applicable to its component. You retain
your copyright. Submit only material you have permission to contribute under
those terms, and identify any third-party material and its licence explicitly.

Do not copy GPL-only server code into MIT components. Shared code needed by
both client and server belongs under MIT only when its copyright holders have
authorized that licence. Moving existing code does not change its licence.

This policy applies to new submissions; it does not retroactively obtain
permission to relicense earlier contributions or assign copyright.
