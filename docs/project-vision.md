# Custom Crystal direction

The goal is a fully connected Mir 2 remaster. Bichon is the benchmark for the whole game. Verify its systems together before extending them to the first dungeon and then other regions. Follow the [shared priorities and playable limits](https://github.com/HadyTagg/mir/blob/test/docs/project-vision.md). The bundled world contains more content than Godot currently presents.

## Class priorities

Finish one class at a time, starting with the **male Warrior** in connected Bichon. Defer dedicated work on the female Warrior, Wizard, Taoist, Archer and Assassin. Preserve all five classes in saves, Jev data and the protocol. Keep [MirClass identifiers and RequiredClass flags](../Shared/Enums.cs) separate. Replacing `RequiredClass.None` with `WarWizTao` would restrict who can wear existing items.

Use the [client baseline](https://github.com/HadyTagg/mir/blob/test/docs/project-vision.md#class-priorities) to distinguish selection portraits from playable forms. Check [Warrior training](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md#warrior-training) through ordinary player requests, observer updates and reconnects. Crystal decides book consumption, learned skills, training XP, readiness and hit outcomes.

## Gameplay authority

Crystal validates requests and owns accounts, saves, movement, collision, transitions, visibility, combat, rewards, inventory, transactions, quests, guilds and territory. Godot owns input, presentation and feedback from confirmed state. Implement approved rule changes, fixes and new mechanics in this fork and include them in the standard publish. Keep existing installations safe on repeat loads.

Protect the authoritative game loop and saved characters from malformed requests, worker failure and interrupted account saves; follow the [server reliability and recovery rules](project-layout.md#reliability-and-recovery).

Optimise server allocation, startup, idle work and multiplayer dispatch without reducing actor visibility, native action timing or gameplay fidelity. The target is responsive play for roughly 100–200 simultaneous players. Validate connection traffic at that scale and benchmark the actual active world with disposable players, including movement, combat and crowded maps, before claiming production capacity. Compare actual workloads and retain regression evidence in the [performance checks](../Tests/README.md#server-performance).

Prioritise gaps observed in connected play. Check trade interruptions, shared loot and harvesting, full inventories, settlement and eligibility with ordinary player permissions. Verify quest prerequisites and territory access against the actual server clock and saved state. Consult [connected evidence](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md) before treating an untested case as a defect.

## World dialogue and labels

Crystal supplies [world NPC and quest dialogue](../Bichon/README.md#bichon-dialogue), item identities and actor names. All stock NPC placements and active quests are reviewed in British English for distinct role-appropriate voices and gritty fantasy tone; administrative tools stay clear, and memorial quotations and operator-authored files stay protected. Godot owns wrapping and readable labels. Do not change server IDs, names or dialogue action keys to improve display. Recheck the [paired verifier](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md#verify-the-server-data) when reviewed dialogue bytes change.

## Appearance and item data

The [client artwork coverage guide](https://github.com/HadyTagg/mir/blob/test/docs/artwork-fallback.md#current-coverage) gives compatible remastered art first priority, followed by exact original Mir 2 art, then matching Crystal art, with placeholders last. The client selects and packages art. Preserve the following distinctions when adding custom content.

- [ItemInfo](../Shared/Data/ItemData.cs) separates definition index, type, image, shape and effect. Preserve instance IDs, requirements, identification and stat values. Godot uses these for inspection, Worn hover and character stats. Crystal decides whether an item can be equipped.
- [Server packets](../Shared/ServerPackets.cs) distinguish world object IDs from visual selectors. A ground item's image, a player's weapon and armour, an NPC image and a monster enum belong to different contexts. Multiple IDs can legitimately share a picture. Preserve class, gender, facing and action information where applicable.
- Keep the correct identity when art is missing. Avoid renumbering a definition, changing a spawn or altering combat timing to fit a sprite. If a required distinction is absent from the wire, document the ambiguity, agree on compatibility and update [both sides](project-layout.md#protocol-changes) together.

Review a new binding through sign-in, appearance changes, neighbouring players, disappearance and reconnect. Cover missing or delayed definitions. Keep client archives, atlases and fallback logic in the Godot repository.

### Remote helmets on test

Mir and Crystal use **protocol version 3**, retaining the version-2 appearance and explicit melee layouts and requiring authoritative owner attribute snapshots. Every client appends one little-endian unsigned 16-bit version (`03 00`) to `C.ClientVersion` after the existing length-prefixed executable hash. The hash length and bytes stay unchanged. Increment [CurrentProtocolVersion](../Shared/ClientPackets.cs) and the matching Godot version together for incompatible wire changes. Compatible art updates keep the current protocol version.

Crystal checks the protocol before the executable hash. A missing, truncated, oversized or incompatible version returns `S.ClientVersion.Result = 2` and disconnects before login, even when executable checking is disabled. With a compatible protocol, the existing digest check returns `0` on mismatch and `1` on success. Keep executable checking enabled. Neither value authenticates a build.

After the existing `LevelEffects` of `S.ObjectPlayer` (24) and `WingEffect` of `S.PlayerUpdate` (56), read one little-endian unsigned 16-bit `HelmetImage`. The latter payload is now 14 bytes. `S.ObjectHero` retains its previous layout. Warrior, Wizard and Taoist appearances use the resolved intact helmet’s `ItemInfo.Image` since the fitted helmets share shape zero. Zero clears the visual, including removal and breakage. Archer and Assassin keep their previous appearance. Only the image travels with the public appearance. Requirements, item instances, stats, durability and saves retain their existing handling.

Install the paired Godot client before switching the server. Older clients must upgrade to connect. Revert the pair together if necessary. The [paired checks](../Tests/README.md#remote-helmet-checks) cover the transition.
