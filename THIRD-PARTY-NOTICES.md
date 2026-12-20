# Third-party notices

The component licences in [LICENSE](LICENSE) apply to original Crystal material.
They do not relicense third-party dependencies or assets.

This repository includes or references third-party software, including binaries
under `Components/` and packages declared in project files. Examples include
SlimDX, Squish, Ionic.Zlib, Microsoft Visual Basic PowerPacks, WebView2, NAudio
and log4net. This list is not a complete dependency or licence audit.

Retain upstream copyright and licence notices and include the notices and
licence texts required for the versions you redistribute. Check dependency
licence compatibility, including for the GPL-covered server; this document
does not grant exceptions or establish that every bundled binary is compatible.

Game artwork, sounds, maps, logos and other third-party content are not licensed
under MIT or GPL merely because they are included in, or used with, Crystal.
Obtain the permissions required for the content you redistribute.

## Jev world data

`Jev/` and the NPC scripts in `Bichon/NPCs/` derive from
[Suprcode/Crystal.Database at a19f6dca](https://github.com/Suprcode/Crystal.Database/tree/a19f6dca8f5e238d4ed79801820777abbf0a9ca4/Jev).
See the [upstream dedication](Bichon/License-Jev.txt). The seed uses private test settings
and local notices. The fork ships the active map directory, configuration, database,
environment and editor previews. It omits the alternate map archive, an archived GM script
bundle, legacy setup notes and change logs. The data licence does not grant separate
third-party game or trademark rights.

The paired original-Bichon build replaces the upstream `Jev/Maps/0.map` with the
operator-supplied original Bichon map, SHA-256
`146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d`.
This specific map is not claimed under the upstream Jev dedication or the server’s GPL.
