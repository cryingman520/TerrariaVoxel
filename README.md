> Public source snapshot for TerrariaVoxel Dev 0.7.7. The Java Edition resource pack, music, sound effects, and game downloads are external dependencies. The original notes below describe the full local development environment.

# TerrariaVoxel Dev 0.7.7

Development branch copied from the preserved 0.6.0 baseline. The original `ModSources/TerrariaVoxel` directory and original runtime pack are not modified.

## Reference versions
- Java Edition: 26.2. The phone had the matching version metadata JSON but not the client JAR; the client JAR was fetched from the official Mojang object URL recorded by that metadata and SHA-1 verified.
- Bedrock Edition: installed package 1.26.62.1; vanilla resource-pack manifest reports 1.26.62.
- Runtime assets: `tModLoader/TerrariaVoxel_Dev/pack/`.
- Java assets are extracted from `assets/minecraft/` and `data/minecraft/` in the 26.2 client JAR. Legacy 1.20.1 assets are retained in `pack/java_1.20.1_backup/` for comparison only.
- Bedrock controls and HUD images are extracted from the installed 1.26.62.1 package's `controls.brarchive` and `ui.brarchive` into `pack/bedrock/`.

## Current 0.6.0-derived systems
- Chunked voxel world, terrain generation and player-modified chunk persistence.
- Java-style player physics, mining, item drops, inventory and JSON recipe parsing.
- Water/lava flow and falling blocks.
- Java-style block atlas, lighting, sky, sun/moon and Steve player model.
- Bedrock-style touch controls and mobile HUD layout.

## 0.6.4 changes
- Touch inventory selects a slot without picking the stack up. Tap a destination to move or swap, double-tap a stack to consolidate equal items up to their stack limit, and slide over empty cells to distribute from a selected stack. Hold a stack and slide horizontally to choose a partial amount. Mouse inventory retains a pointer stack and right-click splitting.
- Recipe book uses the 26.2 panel, five-column/four-row layout, category tabs, paging, search, craftable filter and ingredient previews. Default item images follow the original item model's texture layers where available.
- Standard play filters operator/technical items without renumbering saved block or item IDs. The registry is broader than the supported block behaviors and models.
- Pause and settings use Java widget art. FOV, touch sensitivity, clouds, render scale and audio controls are wired to the mod/host; the Java options unrelated to supported functionality are not reproduced.
- Flat clouds use the original overworld cloud height and an independent render radius. Leaf tint covers the underside. Host rain and thunder audio no longer play over the voxel scene.
- Saving preserves the crafting grid, pointer stack and dropped item stacks. Chunk streaming keeps a bounded queue and retains dirty columns if an unload save fails.

The Bedrock HUD reads `elipses.png`, `button_borderless_light*.png`, `pocket_ui_highlight_selected_slot.png`, and `stack_progress_bar_{down_arrow,fill}.png` from the existing runtime `pack/bedrock/ui/`. These come from the user's installed Bedrock `textures/ui.brarchive`; they are not bundled into the source archive. Existing Minecraft music and OGG files under the Android Dev ModSources directory are also needed for packaged audio.

## 0.6.5 changes
- The voxel frame is presented above the host world pass, with chat and HUD drawn above it.
- Zombie limb UVs and skeleton limb dimensions follow the Java 26.2 model. Skeletons have a held bow, pull stages, and ranged strafing. Hostile mobs use a bounded walking search over the voxel collision grid.
- Java model elements supply 3D inventory icons. Generated item sprites retain their flat icons.
- The touch HUD uses the original Bedrock `textures/gui/gui.png` sheet (installed into the runtime pack as `bedrock/ui/vanilla_gui.png`). Camera perspective is in Options → Controls.
- Video Settings includes the Java cloud modes and the 2–128 chunk Cloud Distance slider.

## 0.6.8 changes

- Add netherite upgrades, color conversion recipes, campfire cooking and crafting container remainders.
- Add climate-specific generated villages, villagers with trades and job sites, village cats and golems, and separate Nether saves with bidirectional portals.
- Add wolves and cats that can be tamed, fed, told to sit and brought along as companions.
- Share movement collision across entities, add entity pushing, prevent solid placements inside living creatures and expose hitboxes in video settings.
- Add snow layers, powder snow, leather freezing protection, fire and frost effects, water visibility settings, and distinct underwater and surface sounds.

## 0.6.7 changes

- Restore tagged crafting recipes and stonecutting. Load Java 26.2 smelting, blasting and smoking recipes using each station's inventory and fuel rates.
- Add missing vanilla item and block IDs while preserving the previous numeric IDs and furnace contents across saves.
- Use Bedrock assets for the pocket inventory key and supported block icon materials. Render wooden plank stacks as 3D blocks.
- Add player and mob water entry and swimming sounds, surface splashes and underwater bubbles.
- Use distance-based Bedrock water fog without a full-screen water texture. Show swim-up and swim-down touch controls in water.
- Generate seagrass and kelp in new aquatic terrain. Aquatic plant cells retain water for swimming and fog.

## 0.6.6 changes
- The death screen waits for Respawn or Title Screen and posts the cause to the local Java-style chat. The chat pane has input history and mobile send/close controls.
- HUD rendering and input use the same viewport pixels. The inventory interaction clears the previous touch selection after a second tap. The Bedrock pocket inventory button uses the native art, button and glyph proportions.
- Walking and landing play Java surface clips. The voxel mode suppresses the host's menu tick/open/close sounds.
- The stonecutter uses the Java 26.2 recipe pack and vanilla container sprites. Shapeless recipes with overlapping ingredient tags use full matching.
- Added jungle, savanna, swamp, badlands, dark forest and deep ocean. New eligible chunks can place original ruined portal and shipwreck templates using the vanilla random-spread candidate seed. Placement uses the mod's terrain and block grid. Existing edited columns are excluded from structure placement.
- Per-biome group weights come from the original spawn tables. Husks and strays use original textures and apply hunger and slowness. Farm animals can follow food from their original tags. Husk and stray sounds currently use the shared zombie and skeleton banks.

## 0.6.9 changes

- Add readable first-person tool silhouettes, bow draw and release, touch hold-to-eat, and short-lived inventory item details. Slot selection is silent.
- Add textured mining chips during a hit and when a block breaks. Storage boxes use their own three-dimensional model, with 27 slots and persistent contents for ordinary, trapped, and copper chests.
- Animate fluids, direct flow toward nearby drops, add currents and dimension-specific lava rates, and join fluid corners in the mesh. Ice and water use separate surface rules. Packed and blue ice are solid opaque blocks with their own friction, while frosted ice uses an age-dependent texture and can melt.
- Generate independent snow deposits with varying layers and occasional powder snow. Generate strata and biome-weighted ore veins that can cross column boundaries. New terrain rules apply as columns generate.
- Add clear, rainy, snowy, and thunder conditions by biome. Save weather state, experience levels and dropped experience, and award experience from ore, kills, and furnace results.
- Add Enderman gaze, pumpkin protection, melee, teleportation, wet damage, block carrying and pearl drops. Throw pearls to teleport and occasionally spawn Endermites. Surface strokes, submerged strokes and water entry have separate audio handling.

## 0.7.0 changes

- Add original structure layouts for pillager outposts, Nether fortresses, bastions, strongholds, End cities, ocean ruins and monuments, swamp huts, igloos, and ancient cities. Use `/locate village`, `/locate stronghold`, `/locate monument` or the other landmark name in local chat to see candidate coordinates. New structures and biomes generate in fresh chunks.
- Add patrols, captains, Bad Omen and five-wave raids, village sheltering, and Hero of the Village trade discounts. Village materials, roofs, villagers, and work sites vary by climate.
- Add an independent End save, the eye frame and portal, dragon and healing crystals, End exit and outer island gateways, chorus, shulkers, and an Elytra cache. To glide, equip Elytra and press jump again while falling.
- Add cave biome decoration, sculk shriekers, Warden warnings and pursuit, and coral reefs, warm and cold oceans, drowned, guardians, and fish. Use water buckets to capture eligible fish, feed a dolphin to find a nearby ruin, and brush suspicious blocks in underwater ruins.
- Add persistent crossbow ammunition, Quick Charge, Multishot, and Piercing. Hold use to load a crossbow and tap use to fire. The enchanting table takes gear and lapis, while an anvil combines compatible gear or applies an enchanted book. Enchantments survive inventory moves, storage, dropped items and saves. Frost Walker freezes exposed water and the ice melts back into water.
- Add shared personal Ender chests, per-landmark chest loot, looting on supported mob drops, enchanted books, and one-time structure loot initialization.

## 0.7.1 changes

- Refill the End altar with four End Crystals to respawn the dragon. The pillar crystals return, and repeat victories award less experience.
- Brew potions, apply splash Weakness, and use a golden apple to cure a zombie villager. Cured villagers keep a positive reputation.
- Locate dungeons, trial chambers and woodland mansions in fresh chunks. Fortresses include Blaze cages. Trial spawners include Breeze encounters, ominous trials, keys and vaults.
- In local chat, use /cheats on to enable commands. Use /gamemode creative or /gamemode adventure, /difficulty normal, and /help. Creative inventory includes a paged catalog. Place a command block in Creative, configure it with /commandblock x y z <command>, and supply redstone.
- Add basic wire attenuation, levers, buttons, pressure plates, repeaters, comparators, pistons, observers and lamps, with scheduled updates.
- Add Wither and beacon construction, copper and snow golems, bees, frogs, phantoms, and Happy Ghast growth and harness use. Add rare armed and mounted undead, Hard zombie reinforcements, Nether ore veins, giant fungi and more biome variants.
- Add mining affinity, fall protection, weapon enchantments, trident Loyalty, improved armor, toughness, knockback resistance and gravel flint drops.

## 0.7.2 changes

- Fix a rendering error when mining first shows a crack. The overlay uses the crack texture directly.

## 0.7.3 changes

- Creature meshes use skins from the local Java resource pack. An optional local `pack/java/entity_layers_26_2.bin.gz` can supply compatible model geometry and animation poses. The mod renders its own creature models when this file is absent.
- Render small mining debris with colors and texels from the block being mined. Use partial-block bounds for the cursor outline, debris and smooth movement over snow layers, stairs and slabs.
- Support single and paired chests, player-specific Ender storage, and portable shulker boxes, with moving lids and dedicated inventory screens.
- Sprint fully submerged to enter the swimming pose and follow the direction of view. Player stroke sounds follow active movement, underwater ambience fades across the waterline. Audio files can be read from `pack/audio/<event asset path>.ogg` before checking the mod's packaged sounds.

## 0.7.4 changes

- The creature renderer uses separate locomotion and action states, including swimming, flopping, sitting, riding, aiming, melee, spells, curing and death. Shulkers open their shells smoothly. Mob equipment and base models follow the same view distance.
- New creatures use the corresponding skins found in the local resource directory. State-specific skins and overlays include wolf variants, fox coats, frog climates, villager clothing, charged ghasts, bees carrying nectar, copper oxidation and emissive eyes.
- Missing imported meshes use authored fallback models. These have articulated limbs, independent head look and separate body proportions for long-necked, hooved and low-bodied animals. Startup logs count how many creature kinds have both a local mesh and its texture.

### Local creature model and pose resources

Place compatible mesh resources under `pack/java/entity_layers_26_2.bin.gz` within the Dev runtime pack. The `TVM1` mesh format uses names from `MobKind` and skin paths relative to `textures/entity`. Additional layers can be supplied under keys such as `PufferfishHalf`, `PufferfishFull`, `BreezeEyes` and `SlimeOuter`. Local resource files are read when the renderer starts.

An optional `pack/java/entity_animations.json` maps model keys to named clips. Each clip contains `ticks` (positive duration measured in world ticks), `loop` (boolean) and `tracks`. Each track key is a slash-separated path from `root` to a model part, and its value is an array of poses `[x,y,z,rx,ry,rz,sx,sy,sz,visible]`. Offsets use model pixels, angles use radians and visibility is 0 or 1. Use `idle`, `walk`, `swim`, `flop`, `fly`, `jump`, `sit` and `ride` for locomotion clips. Use `aim`, `attack`, `cast`, `hurt`, `cure` and `death` for action clips. Action tracks override locomotion for the same part, using the current action's progress to play the clip. A single frame may be used for a static pose.

## 0.7.5 changes

- Dragon joints and wing phase follow a rolling history of vertical motion and heading. Drowned blend between land and swimming poses. Wolf tail movement reflects anger, gait and health.
- The Warden uses separate emerge, sniff, roar, sonic boom and dig states. Local Warden clips can use the corresponding `emerge`, `sniff`, `roar`, `sonic_boom` and `dig` action keys. Its sonic boom charges for 34 ticks and rechecks range before dealing damage. Its particle trail uses the local 16-frame Java texture sequence.
- Authored animation fallbacks continue to run when the optional local mesh or animation pack is absent.

## 0.7.6 changes

- Creature skins now follow additional species and equipment states. This includes ghast fireball charge, vex charge, iron golem cracks, fish sizes, and the saved color of a happy ghast harness.
- Breeze charge and recovery, frog tongue and croak, armadillo rolling, bat perching, and copper golem sorting now drive the renderer. The imported model renderer supports `long_jump`, `inhale`, `shoot`, `tongue`, `croak`, `roll_up`, `unroll`, and `sort` action clips, plus `rest` and `statue` locomotion clips.
- Optional model pack layers can include `SalmonSmall`, `SalmonLarge`, `TropicalFishLarge`, `HappyGhastHarness`, `WardenBioluminescent`, `WardenHeart`, and `WitherArmor`. The game checks compatible local textures at runtime.

## 0.7.7 changes

- A locally supplied `pack/creatures.zip` can contain `entity_layers_26_2.bin.gz` and `entity_animations.json` at its root. On Android, it sits beside the existing `pack/java` directory. Existing loose files in `pack/java` take precedence. Keep the existing texture directory. Re-enter the world to recreate the renderer after updating the pack.
- `client.log` reports mesh and clip load status, the count of base creature meshes with textures, and the first mesh submitted for each creature and model route. Logs distinguish asset parsing and mesh submission from visual acceptance on a device.
- Fox sleeping/snowy sleeping variants and pouncing, camel sit down and stand up, and panda eating and rolling have gameplay state hooks and authored procedural poses. Optional local clips can use `sleep` for locomotion and `pounce`, `sit_down`, `stand_up`, `eat` or `roll` for actions. Exact vanilla mesh and animation coverage still depends on the supplied compatible assets and per-creature verification.

## Known gaps
- Not all Java block/item/entity registries or behaviors are implemented.
- Full Java world generation, structure placement, all biomes, dimensions, redstone, fluids, crafting stations, smelting, hunger, status effects, combat, AI, sounds and multiplayer remain incomplete or approximate.
- Bedrock UI is a visual/input reference; the goal is to keep Java gameplay rules while using Bedrock's touch-first control layout.
