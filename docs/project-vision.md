# Custom Crystal direction

The goal is a fully connected Mir 2 remaster. Bichon is the benchmark for the whole game. Verify its systems together before extending them to the first dungeon and then other regions. Follow the [shared priorities and playable limits](https://github.com/HadyTagg/mir/blob/test/docs/project-vision.md). The bundled world contains more content than Godot currently presents.

## Class priorities

Focus connected Bichon development on **Warrior, Wizard and Taoist**. Defer Archer and Assassin work. Preserve all five classes in saved characters, Jev records and the protocol. Keep [MirClass identifiers and RequiredClass flags](../Shared/Enums.cs) separate. In particular, replacing `RequiredClass.None` with `WarWizTao` would restrict who can wear existing items.

The [Godot client](https://github.com/HadyTagg/mir/blob/test/docs/project-vision.md#class-priorities) already shows five classes at selection. Its test creation flow and verified equipment rendering currently cover the male Warrior. For Wizard and Taoist, check creation, requirements, stats, casting, effects, observer updates and reconnect against existing server behaviour. Ask Hady before customising Crystal.

## Gameplay authority

Crystal validates requests and owns accounts, saves, movement, collision, transitions, visibility, combat, rewards, inventory, transactions, quests, guilds and territory. Godot owns input, presentation and feedback from confirmed state. Implement approved rule changes, fixes and new mechanics in this fork and include them in the standard publish. Keep existing installations safe on repeat loads.

Prioritise gaps observed in connected play. Check trade interruptions, shared loot and harvesting, full inventories, settlement and eligibility with ordinary player permissions. Verify quest prerequisites and territory access against the actual server clock and saved state. Consult [connected evidence](https://github.com/HadyTagg/mir/blob/test/docs/crystal-live.md) before treating an untested case as a defect.

## Bichon dialogue and labels

Crystal supplies [Bichon dialogue](../Bichon/README.md#bichon-dialogue), item identities and actor names. Godot owns wrapping and readable labels. Do not change server IDs, names or dialogue action keys to improve display. Recheck the [paired verifier](https://github.com/HadyTagg/mir/blob/test/docs/install-bichon.md#verify-the-server-data) when reviewed dialogue bytes change.

## Appearance and item data

The [client artwork coverage guide](https://github.com/HadyTagg/mir/blob/test/docs/artwork-fallback.md#current-coverage) gives compatible remastered art first priority, followed by exact original Mir 2 art, then matching Crystal art, with placeholders last. The client selects and packages art. Preserve the following distinctions when adding custom content.

- [ItemInfo](../Shared/Data/ItemData.cs) separates definition index, type, image, shape and effect. Preserve instance IDs, requirements, identification and stat values. Godot uses these for inspection, Worn hover and character stats. Crystal decides whether an item can be equipped.
- [Server packets](../Shared/ServerPackets.cs) distinguish world object IDs from visual selectors. A ground item's image, a player's weapon and armour, an NPC image and a monster enum belong to different contexts. Multiple IDs can legitimately share a picture. Preserve class, gender, facing and action information where applicable.
- Keep the correct identity when art is missing. Avoid renumbering a definition, changing a spawn or altering combat timing to fit a sprite. If a required distinction is absent from the wire, document the ambiguity, agree on compatibility and update [both sides](project-layout.md#protocol-changes) together.

Review a new binding through sign-in, appearance changes, neighbouring players, disappearance and reconnect. Cover missing or delayed definitions. Keep client archives, atlases and fallback logic in the Godot repository.
