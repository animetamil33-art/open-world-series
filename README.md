# Open World Series CS, b43 project

This is the source of the published b43 game. Today's experimental tree and grass artwork is not included.

Open project.godot with Godot 4.7 .NET (C# edition) on a computer. Install the .NET 9 SDK, let Godot import the assets, then build and run the project. The standard non-.NET editor and phone editors without C# support cannot run it.

Included: C# gameplay scripts, scenes, artwork, project and solution. Import/build caches, test helpers, installed saves, signing keys and credentials are excluded. Godot rebuilds the cache.

Available: saved seeded worlds, world options, walking/jump, creative flight, tree gathering/regrowth, wood and campfire crafting/placement, inventory and nine shortcuts, day clock, minimap, quality/input settings, terrain/biomes/ocean, layered home and loading artwork.

Not active: health, hunger, thirst, stamina, usable armor/equipment, enemies, animals, missions, block building, day/night lighting, in-game updater. The outfit preview is cosmetic. The clock is not a lighting cycle. Terrain streaming is bounded, not infinite.

Android export requires matching Godot .NET export templates and Android SDK. Create your own export preset. Original signing keys are not included. An APK signed with another key cannot update the installed game. Use a different package name for independent experiments; do not uninstall or clear the existing game's data.

Preserve inventoryItems, packedCampfires, hotbarItems and generator-version readers when editing, to keep saves compatible.
