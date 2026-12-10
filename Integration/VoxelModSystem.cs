using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.UI;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.Rendering;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed class VoxelModSystem : ModSystem
    {
        public const string Version = "0.7.7";

        private static bool _enabled = true;
        private static VoxelGame _game;
        private static VoxelRenderer _renderer;
        private static Hud _hud;
        private static TagCompound _pendingTag;
        private static double _lastTime = -1;
        private static string _status;
        private static int _fpsFrames;
        private static double _fpsTime;
        private static int _fps;
        private static bool _loggedCameraDebug;
        private static bool _loggedRenderDebug;
        private static double _lastWorldDiag;

        public static bool Active => _enabled && _game != null && !Main.gameMenu;
        internal static bool RendersVoxelScene => Active && _renderer != null;
        public static VoxelGame Game => _game;
        internal static bool TryOpenChat()
        {
            if (!Active) return false;
            if (_hud != null && !_hud.ChatOpen && !_hud.MenuOpen && _game.DeathTicks == 0 && _game.Screen == Screen.None)
                _hud.OpenChat(NativeControls.IsMobile && !TouchInput.MouseMode);
            return true;
        }

        public static string VoxelRoot => Path.Combine(Main.SavePath, "TerrariaVoxel_Dev");
        public static string PackRoot => Path.Combine(VoxelRoot, "pack");

        public static void TogglePreview()
        {
            _enabled = !_enabled;
            if (!_enabled && !Main.dedServ) JavaSoundBank.UnderwaterAmbience(false,1f);
            Main.NewText(_enabled ? "TerrariaVoxel_Dev: 3D on" : "TerrariaVoxel_Dev: 3D off (back to Terraria)", Color.LightGreen);
        }

        public static void CyclePerspective()
        {
            if (_game != null) _game.Perspective = (Perspective)(((int)_game.Perspective + 1) % 3);
        }

        public static void ToggleInventory()
        {
            if (_game == null) return;
            if (_game.Screen == Screen.None) _game.Screen = Screen.Inventory;
            else _game.CloseScreen();
        }

        // ------------------------------------------------------------- lifecycle

        public override void Load()
        {
            JavaSoundBank.Load(Mod);
            if (!Main.dedServ) TerrariaDrawHooks.Install();
        }

        public override void Unload()
        {
            if (!Main.dedServ) TerrariaDrawHooks.Uninstall();
            JavaSoundBank.Unload();
        }

        public override void OnWorldLoad()
        {
            DisposeGame();
            _status = null;
        }

        public override void OnWorldUnload()
        {
            DisposeGame();
            Main.QueueMainThreadAction(DisposeRenderer);
        }

        public override void OnModUnload()
        {
            DisposeGame();
            Main.QueueMainThreadAction(DisposeRenderer);
        }

        private static void DisposeGame()
        {
            if (!Main.dedServ) JavaSoundBank.UnderwaterAmbience(false,1f);
            if (_game != null)
            {
                try { _game.World.SaveAll(); } catch { }
                _game.Dispose();
            }
            _game = null;
            _pendingTag = null;
        }

        private static void DisposeRenderer()
        {
            _renderer?.Dispose();
            _renderer = null;
            _hud = null;
        }

        private static long WorldSeed()
        {
            try
            {
                if (Main.ActiveWorldFileData != null)
                {
                    long s = Main.ActiveWorldFileData.Seed;
                    // Spread Terraria's 32-bit seed into a 64-bit Java-style seed.
                    return s * 6364136223846793005L + 1442695040888963407L;
                }
            }
            catch { }
            return Main.worldID;
        }

        private static string WorldSaveDir()
        {
            string id;
            try { id = Main.ActiveWorldFileData?.UniqueId.ToString(); }
            catch { id = null; }
            if (string.IsNullOrEmpty(id) || id == Guid.Empty.ToString()) id = "world_" + Main.worldID;
            return Path.Combine(VoxelRoot, "worlds", id);
        }

        private void EnsureGame()
        {
            if (_game != null) return;
            try
            {
                string javaData = Path.Combine(PackRoot, "java", "data", "minecraft");
                _game = new VoxelGame(WorldSeed(), WorldSaveDir(), javaData);
                _game.PlaySound = PlaySound;
                _game.PlaySoundAt = PlaySoundAt;
                _game.PlayWaterSound = (sound, at, volume, pitch) =>
                {
                    if (sound.StartsWith("ambient.underwater.loop.additions",StringComparison.Ordinal))
                        JavaSoundBank.UnderwaterDetail(sound);
                    else JavaSoundBank.Play(sound,volume*MathHelper.Clamp(1f-Vector3.Distance(_game.Player.Pos,at)/16f,0f,1f),pitch);
                };
                _game.Player.OnFootSound = (block, landing, quiet) => JavaSoundBank.PlayFoot(Blocks.Get(block).Sound, landing, quiet);
                _game.PlayerName = string.IsNullOrWhiteSpace(Main.LocalPlayer.name) ? "Player" : Main.LocalPlayer.name;
                _game.Recipes = RecipeBook.Load(javaData);
                if (_pendingTag != null) ApplyTag(_pendingTag);
                _pendingTag = null;
                int blockCount = 0, itemCount = 0;
                foreach (BlockDef block in Blocks.All) blockCount++;
                foreach (ItemDef item in Items.All) itemCount++;
                var recipes = _game.Recipes;
                Mod.Logger.Info($"Java {Java26Registries.Version} registries: {blockCount} blocks, {itemCount} items, {Java26Registries.EntityNames.Length} entity types. Recipes: {recipes.Recipes.Count} crafting, {recipes.StonecuttingCount} stonecutting, {recipes.CookingCount} cooking, {recipes.SmithingCount} smithing, {recipes.Skipped} skipped. Vanilla output coverage: {recipes.LoadedOutputCount}/{recipes.VanillaOutputCount}.");
                Main.NewText($"TerrariaVoxel_Dev {Version}: infinite world, seed {_game.World.Gen.Seed}. Recipes loaded: {_game.Recipes.Recipes.Count}.", Color.LightGreen);
                if (!Directory.Exists(Path.Combine(PackRoot, "java")))
                    Main.NewText("TerrariaVoxel_Dev: texture pack folder not found, using placeholders: " + PackRoot, Color.Orange);
            }
            catch (Exception e)
            {
                _enabled = false;
                _status = e.Message;
                Mod.Logger.Error("TerrariaVoxel_Dev failed to start", e);
                Main.NewText("TerrariaVoxel_Dev failed to start: " + e.Message, Color.OrangeRed);
            }
        }

        // ------------------------------------------------------------- save / load

        public override void SaveWorldData(TagCompound tag)
        {
            if (_game == null)
            {
                if (_pendingTag != null) foreach (var kv in _pendingTag) tag[kv.Key] = kv.Value;
                return;
            }
            var p = _game.Player;
            tag["px"] = p.Pos.X; tag["py"] = p.Pos.Y; tag["pz"] = p.Pos.Z;
            tag["yaw"] = p.Yaw; tag["pitch"] = p.Pitch;
            tag["health"] = p.Health;
            if (_game.DeathTicks > 0) tag["deathMessage"] = _game.DeathMessage ?? "";
            tag["experiencePoints"] = _game.ExperiencePoints;
            tag["voxelWeather"] = (int)_game.Weather;
            tag["voxelWeatherTicks"] = _game.WeatherTicks;
            var experienceDrops = new List<TagCompound>();
            foreach (var mote in _game.ExperienceMotes)
                experienceDrops.Add(new TagCompound
                {
                    ["pos"] = mote.Position, ["vel"] = mote.Velocity, ["points"] = mote.Points,
                    ["life"] = mote.Life, ["dimension"] = mote.Dimension
                });
            tag["experienceDrops"] = experienceDrops;
            tag["food"] = p.Food.Level;
            tag["foodSaturation"] = p.Food.Saturation;
            tag["foodExhaustion"] = p.Food.Exhaustion;
            tag["foodTimer"] = p.Food.Timer;
            tag["air"] = p.Air;
            tag["hungerEffect"] = p.HungerTicks;
            tag["slownessEffect"] = p.SlownessTicks;
            tag["sx"] = _game.Spawn.X; tag["sy"] = _game.Spawn.Y; tag["sz"] = _game.Spawn.Z;
            tag["inv"] = _game.Inv.Serialize();
            tag["armor"] = Inventory.SerializeStacks(_game.Inv.Armor);
            var packedBoxes = new List<TagCompound>();
            foreach (var (id,slots) in _game.PackedShulkers)
                packedBoxes.Add(new TagCompound { ["id"]=id, ["slots"]=Inventory.SerializeStacks(slots) });
            tag["packedShulkers"] = packedBoxes;
            tag["enderChest"] = Inventory.SerializeStacks(_game.Inv.EnderChest);
            tag["freezeTicks"] = p.FreezeTicks;
            tag["fireTicks"] = p.FireTicks;
            if (_game.Screen != Screen.None)
            {
                tag["voxelScreen"] = (int)(_game.Screen is Screen.Furnace or Screen.Storage or Screen.Enchanting or Screen.Anvil or Screen.Brewing or Screen.Creative ? Screen.Inventory : _game.Screen);
                tag["craftGrid"] = Inventory.SerializeStacks(_game.Inv.Craft);
                tag["cursorStack"] = Inventory.SerializeStacks(new[] { _game.Inv.Cursor });
            }
            tag["sel"] = _game.Inv.Selected;
            tag["persp"] = (int)_game.Perspective;
            tag["format"] = 2;
            tag["dimension"] = _game.DimensionIndex;
            tag["portalArrival"] = _game.PortalArrival;
            tag["endDefeated"] = _game.EndDefeated;
            tag["dragonDefeatedOnce"]=_game.DragonDefeatedOnce;
            tag["dragonCrystalMask"]=(int)_game.DragonCrystalMask;
            tag["dragonRespawnTicks"]=_game.DragonRespawnTicks;
            tag["mode"]=(int)_game.Mode; tag["difficulty"]=(int)_game.Difficulty;
            tag["potions"]=p.StorePotions();
            tag["insomnia"]=_game.InsomniaTicks;
            tag["cheats"]=_game.CheatsEnabled; tag["mobGriefing"]=_game.MobGriefing; tag["timeOverride"]=_game.TimeOverride;
            tag["enchantSeed"] = _game.EnchantSeed;
            tag["raid"] = new[]{_game.BadOmenTicks,_game.RaidWarningTicks,_game.RaidWave,_game.RaidCooldown,_game.HeroTicks,
                _game.RaidAge,_game.RaidCenter.X,_game.RaidCenter.Y,_game.RaidCenter.Z};
            tag["sculk"] = new[]{_game.SculkWarnings,_game.SculkCooldown,_game.SculkForget};
            var dimensions = new List<TagCompound>();
            foreach (var (index, world, mobs, entities, furnaces, storage, landmarks) in _game.Dimensions())
            {
                if (world == null) continue;
                var saved = new TagCompound { ["id"] = index };
                var stations = new List<TagCompound>();
                foreach (var (pos, furnace) in furnaces)
                {
                    if (furnace.BurnRemaining == 0 && Array.TrueForAll(furnace.Slots, s => s.IsEmpty)) continue;
                    stations.Add(new TagCompound
                    {
                        ["x"] = pos.X, ["y"] = pos.Y, ["z"] = pos.Z, ["kind"] = (int)furnace.Kind,
                        ["slots"] = Inventory.SerializeStacks(furnace.Slots), ["burn"] = furnace.BurnRemaining,
                        ["burnTotal"] = furnace.BurnTotal, ["progress"] = furnace.CookProgress,
                        ["cookTotal"] = furnace.CookTotal, ["input"] = furnace.CookingInput, ["experience"] = furnace.StoredExperience
                    });
                }
                saved["furnaces"] = stations;
                var brewing=new List<TagCompound>();
                foreach(var (pos,brew) in _game.BrewingIn(index))
                    brewing.Add(new TagCompound { ["x"]=pos.X,["y"]=pos.Y,["z"]=pos.Z,["fuel"]=brew.Fuel,
                        ["ticks"]=brew.Remaining,["ingredient"]=brew.IngredientId,["slots"]=Inventory.SerializeStacks(brew.Slots) });
                saved["brewing"]=brewing;
                var spawners=new List<TagCompound>();
                foreach(var (pos,entry) in _game.SpawnersIn(index))
                    spawners.Add(new TagCompound { ["x"]=pos.X,["y"]=pos.Y,["z"]=pos.Z,["total"]=entry.Total,["delay"]=entry.Delay,
                        ["ominous"]=entry.Ominous });
                saved["spawners"]=spawners;
                var vaults=new List<int>();
                foreach(var pos in _game.OpenVaultsIn(index)) { vaults.Add(pos.X);vaults.Add(pos.Y);vaults.Add(pos.Z); }
                saved["vaults"]=vaults.ToArray();
                var commands=new List<TagCompound>();
                foreach(var (pos,code) in _game.CommandsIn(index))
                    commands.Add(new TagCompound{["x"]=pos.X,["y"]=pos.Y,["z"]=pos.Z,["text"]=code});
                saved["commandBlocks"]=commands;
                var hydration=new List<int>();
                foreach(var (pos,ticks) in _game.HydrationIn(index))
                { hydration.Add(pos.X);hydration.Add(pos.Y);hydration.Add(pos.Z);hydration.Add(ticks); }
                saved["ghastHydration"]=hydration.ToArray();
                var boxes = new List<TagCompound>();
                foreach (var (position, slots) in storage)
                    if (!Array.TrueForAll(slots, stack => stack.IsEmpty))
                        boxes.Add(new TagCompound { ["x"] = position.X, ["y"] = position.Y, ["z"] = position.Z,
                            ["slots"] = Inventory.SerializeStacks(slots) });
                saved["boxes"] = boxes;
                saved["landmarkColumns"] = PackKeys(landmarks);
                var residents = new List<TagCompound>();
                foreach (var mob in mobs.Mobs)
                {
                    if ((!mob.Persistent && mob.CarriedBlock == B.Air) || mob.Dead) continue;
                    var resident = new TagCompound
                    {
                        ["k"] = (int)mob.Kind, ["x"] = mob.Pos.X, ["y"] = mob.Pos.Y, ["z"] = mob.Pos.Z,
                        ["yaw"] = mob.Yaw, ["hp"] = mob.Health, ["sh"] = mob.Sheared, ["tamed"] = mob.Tamed,
                        ["sitting"] = mob.Sitting, ["owner"] = mob.Owner, ["profession"] = mob.Profession,
                        ["xp"] = mob.VillagerXp, ["restocks"] = mob.Restocks, ["restockDay"] = mob.LastRestockDay,
                        ["fire"] = mob.FireTicks, ["freeze"] = mob.FreezeTicks, ["carriedBlock"] = Blocks.Get(mob.CarriedBlock).Name, ["captain"] = mob.Captain,
                        ["raidMember"] = mob.RaidMember, ["variant"] = mob.Variant ?? "", ["collectionId"] = mob.HeldCollectionId, ["cure"]=mob.CureTicks, ["reputation"]=mob.Reputation,
                        ["gear"]=Inventory.SerializeStacks(mob.Armor), ["weapon"]=Inventory.SerializeStacks(new[]{mob.Weapon}),
                        ["gearRolled"]=mob.GearRolled,["mobIdentity"]=mob.Identity,["mount"]=mob.Mount?.Identity??0,
                        ["oxidation"]=mob.Oxidation,["mobAge"]=mob.Age
                    };
                    if (!string.IsNullOrEmpty(mob.HarnessColor)) resident["harnessColor"]=mob.HarnessColor;
                    if (mob.Kind==MobKind.Warden)
                    {
                        resident["wardenActivity"]=(int)mob.WardenState;
                        resident["wardenSince"]=mob.WardenStateSince;
                        resident["wardenAlert"]=mob.WardenLastAlert;
                    }
                    if(mob.SpawnAnchor is Point3 cage) resident["spawnAnchor"]=new[]{cage.X,cage.Y,cage.Z};
                    if (mob.Home is Point3 home) resident["home"] = new[] { home.X, home.Y, home.Z };
                    if (mob.JobSite is Point3 job) resident["job"] = new[] { job.X, job.Y, job.Z };
                    var uses = new List<TagCompound>();
                    foreach (var (name, count) in mob.TradeUses) uses.Add(new TagCompound { ["name"] = name, ["count"] = count });
                    resident["uses"] = uses;
                    residents.Add(resident);
                }
                saved["mobs"] = residents;
                var drops = new List<TagCompound>();
                foreach (var entity in entities.Entities)
                    if (entity is ItemEntity item && !item.Removed && !item.Stack.IsEmpty)
                        drops.Add(new TagCompound { ["x"] = item.Pos.X, ["y"] = item.Pos.Y, ["z"] = item.Pos.Z, ["age"] = item.Age,
                            ["id"] = item.Stack.Id, ["count"] = item.Stack.Count, ["damage"] = item.Stack.Damage,
                            ["effects"] = unchecked((long)item.Stack.Effects), ["payload"] = item.Stack.Payload });
                saved["drops"] = drops;
                saved["mobgen"] = PackKeys(mobs.GenSpawned);
                saved["villages"] = PackKeys(mobs.VillageResidents);
                saved["tick"] = world.TickCount;
                dimensions.Add(saved);
                try { world.SaveAll(); } catch (Exception e) { Mod.Logger.Warn("TerrariaVoxel_Dev save failed: " + e.Message); }
            }
            tag["dimensions"] = dimensions;
        }

        private static int[] PackKeys(IEnumerable<long> keys)
        {
            var packed = new List<int>();
            foreach (long key in keys) { packed.Add((int)(key >> 32)); packed.Add((int)(uint)key); }
            return packed.ToArray();
        }
        public override void LoadWorldData(TagCompound tag)
        {
            if (tag.GetInt("format") < 2) return; // 0.4.x data belonged to the old fixed-size world
            _pendingTag = tag;
            if (_game != null) { ApplyTag(tag); _pendingTag = null; }
        }

        private static void ApplyTag(TagCompound tag)
        {
            var p = _game.Player;
            _game.EndDefeated = tag.GetBool("endDefeated");
            _game.DragonDefeatedOnce=_game.EndDefeated||tag.GetBool("dragonDefeatedOnce");
            _game.DragonCrystalMask=(byte)Math.Clamp(tag.GetInt("dragonCrystalMask"),0,15);
            _game.DragonRespawnTicks=Math.Clamp(tag.GetInt("dragonRespawnTicks"),0,200);
            _game.Mode=(VoxelMode)Math.Clamp(tag.GetInt("mode"),0,2);
            if(tag.ContainsKey("difficulty")) _game.Difficulty=(VoxelDifficulty)Math.Clamp(tag.GetInt("difficulty"),0,3);
            _game.CheatsEnabled=tag.GetBool("cheats");
            p.LoadPotions(tag.GetIntArray("potions"));
            _game.InsomniaTicks=Math.Clamp(tag.GetInt("insomnia"),0,240000);
            _game.MobGriefing=!tag.ContainsKey("mobGriefing")||tag.GetBool("mobGriefing");
            if(tag.ContainsKey("timeOverride")) _game.TimeOverride=tag.GetFloat("timeOverride");
            _game.EnchantSeed=tag.GetInt("enchantSeed");
            int[] raid=tag.GetIntArray("raid");
            if(raid.Length==9)
            {
                _game.BadOmenTicks=Math.Max(0,raid[0]); _game.RaidWarningTicks=Math.Max(0,raid[1]);
                _game.RaidWave=Math.Clamp(raid[2],0,7); _game.RaidCooldown=Math.Max(0,raid[3]);
                _game.HeroTicks=Math.Max(0,raid[4]); _game.RaidAge=Math.Max(0,raid[5]);
                _game.RaidCenter=new Point3(raid[6],raid[7],raid[8]);
            }
            int[] sculk=tag.GetIntArray("sculk");
            if(sculk.Length==3)
            {
                _game.SculkWarnings=Math.Max(0,sculk[0]); _game.SculkCooldown=Math.Max(0,sculk[1]); _game.SculkForget=Math.Max(0,sculk[2]);
            }
            if (tag.ContainsKey("px"))
            {
                p.Pos = p.PrevPos = new Vector3(tag.GetFloat("px"), tag.GetFloat("py"), tag.GetFloat("pz"));
                p.Yaw = tag.GetFloat("yaw");
                p.Pitch = tag.GetFloat("pitch");
                _game._loadedPosition = true;
            }
            if (tag.ContainsKey("health")) p.Health = Math.Max(1f, tag.GetFloat("health"));
            if (tag.ContainsKey("voxelWeatherTicks"))
                _game.RestoreProgression(tag.GetInt("experiencePoints"), tag.GetInt("voxelWeather"), tag.GetInt("voxelWeatherTicks"));
            foreach (var mote in tag.GetList<TagCompound>("experienceDrops"))
                _game.RestoreExperienceMote(new ExperienceMote(mote.Get<Vector3>("pos"), mote.Get<Vector3>("vel"),
                    mote.GetInt("points"), mote.GetInt("life"), mote.GetInt("dimension")));
            if (tag.ContainsKey("food"))
                p.Food.Restore(tag.GetInt("food"), tag.GetFloat("foodSaturation"), tag.GetFloat("foodExhaustion"), tag.GetInt("foodTimer"));
            if (tag.ContainsKey("air")) p.Air = Math.Clamp(tag.GetInt("air"), -19, PlayerEntity.MaxAir);
            p.HungerTicks = Math.Max(0, tag.GetInt("hungerEffect"));
            p.SlownessTicks = Math.Max(0, tag.GetInt("slownessEffect"));
            if (tag.ContainsKey("sx")) _game.Spawn = new Vector3(tag.GetFloat("sx"), tag.GetFloat("sy"), tag.GetFloat("sz"));
            // Worldgen changed after this save was made: its stored spawn can now be inside an ocean.
            // Migrate only invalid ocean/river spawns, preserving valid saved positions and inventory.
            var savedSpawnClimate = _game.World.Gen.Climate((int)MathF.Floor(_game.Spawn.X), (int)MathF.Floor(_game.Spawn.Z));
            if (tag.GetInt("dimension") == 0 && !tag.ContainsKey("dimensions") &&
                (savedSpawnClimate.Height <= VoxelWorld.SeaLevel + 2 || BiomeInfo.IsOcean(savedSpawnClimate.Biome) || savedSpawnClimate.Biome == Biome.River))
            {
                var safeSpawn = _game.World.FindSpawnColumn(0, 0) ?? new Vector3(0.5f, 90f, 0.5f);
                _game.Spawn = safeSpawn;
                var playerClimate = _game.World.Gen.Climate((int)MathF.Floor(p.Pos.X), (int)MathF.Floor(p.Pos.Z));
                if (BiomeInfo.IsOcean(playerClimate.Biome) || playerClimate.Biome == Biome.River)
                {
                    p.Pos = p.PrevPos = safeSpawn + new Vector3(0, 1f, 0);
                    _game._loadedPosition = false;
                }
            }
            if (tag.ContainsKey("inv")) _game.Inv.Deserialize(tag.GetIntArray("inv"));
            if (tag.ContainsKey("armor")) Inventory.DeserializeStacks(tag.GetIntArray("armor"), _game.Inv.Armor);
            if (tag.ContainsKey("packedShulkers"))
                foreach (var box in tag.GetList<TagCompound>("packedShulkers"))
                {
                    var contents = new ItemStack[VoxelGame.StorageSize];
                    Inventory.DeserializeStacks(box.GetIntArray("slots"),contents);
                    _game.PackedShulkers[box.GetInt("id")]=contents;
                }
            if (tag.ContainsKey("enderChest")) Inventory.DeserializeStacks(tag.GetIntArray("enderChest"), _game.Inv.EnderChest);
            p.FreezeTicks = Math.Clamp(tag.GetInt("freezeTicks"), 0, 140);
            p.FireTicks = Math.Max(0, tag.GetInt("fireTicks"));
            if (tag.ContainsKey("deathMessage")) _game.RestoreDeath(tag.GetString("deathMessage"));
            if (tag.ContainsKey("voxelScreen"))
            {
                var screen = (Screen)tag.GetInt("voxelScreen");
                if (_game.DeathTicks == 0 && screen is Screen.Inventory or Screen.CraftingTable or Screen.Stonecutter or Screen.Smithing)
                {
                    _game.Screen = screen;
                    Inventory.DeserializeStacks(tag.GetIntArray("craftGrid"), _game.Inv.Craft);
                    var cursor = new ItemStack[1];
                    Inventory.DeserializeStacks(tag.GetIntArray("cursorStack"), cursor);
                    _game.Inv.Cursor = cursor[0];
                }
            }
            if (tag.ContainsKey("sel")) _game.Inv.Selected = Math.Clamp(tag.GetInt("sel"), 0, 8);
            if (tag.ContainsKey("persp")) _game.Perspective = (Perspective)Math.Clamp(tag.GetInt("persp"), 0, 2);
            if (tag.ContainsKey("dimensions"))
            {
                foreach (var dimension in tag.GetList<TagCompound>("dimensions"))
                {
                    int index = dimension.GetInt("id");
                    if (index is < 0 or > 2) continue;
                    _game.RestoreDimension(index, false);
                    LoadDimension(dimension);
                }
                _game.RestoreDimension(Math.Clamp(tag.GetInt("dimension"), 0, 2), tag.GetBool("portalArrival"));
            }
            else LoadDimension(tag);
        }

        private static void LoadDimension(TagCompound tag)
        {
            _game.World.RestoreClock(tag.GetLong("tick"));
            int[] generated = tag.GetIntArray("landmarkColumns");
            for (int i = 0; i + 1 < generated.Length; i += 2)
                _game.RestoreLandmarkColumn(generated[i], generated[i + 1]);
            foreach (var box in tag.GetList<TagCompound>("boxes"))
            {
                var slots = new ItemStack[VoxelGame.StorageSize];
                Inventory.DeserializeStacks(box.GetIntArray("slots"), slots);
                _game.RestoreStorage(new Point3(box.GetInt("x"), box.GetInt("y"), box.GetInt("z")), slots);
            }
            foreach(var row in tag.GetList<TagCompound>("spawners"))
                _game.RestoreSpawner(new Point3(row.GetInt("x"),row.GetInt("y"),row.GetInt("z")),new SpawnerProgress
                    { Delay=Math.Clamp(row.GetInt("delay"),0,36000),Total=Math.Clamp(row.GetInt("total"),0,8),Ominous=row.GetBool("ominous") });
            foreach(var command in tag.GetList<TagCompound>("commandBlocks"))
                _game.RestoreCommand(new Point3(command.GetInt("x"),command.GetInt("y"),command.GetInt("z")),command.GetString("text"));
            var hydration=tag.GetIntArray("ghastHydration");
            for(int i=0;i+3<hydration.Length;i+=4)
                _game.RestoreHydration(new Point3(hydration[i],hydration[i+1],hydration[i+2]),hydration[i+3]);
            var vaults=tag.GetIntArray("vaults");
            for(int i=0;i+2<vaults.Length;i+=3) _game.RestoreVault(new Point3(vaults[i],vaults[i+1],vaults[i+2]));
            foreach(var saved in tag.GetList<TagCompound>("brewing"))
            {
                var brew=new BrewingStand { Fuel=Math.Clamp(saved.GetInt("fuel"),0,20),Remaining=Math.Clamp(saved.GetInt("ticks"),0,400),
                    IngredientId=saved.GetInt("ingredient") };
                Inventory.DeserializeStacks(saved.GetIntArray("slots"),brew.Slots);
                _game.RestoreBrewing(new Point3(saved.GetInt("x"),saved.GetInt("y"),saved.GetInt("z")),brew);
            }
            if (tag.ContainsKey("furnaces"))
                foreach (var saved in tag.GetList<TagCompound>("furnaces"))
                {
                    if (!Enum.IsDefined(typeof(FurnaceKind), saved.GetInt("kind"))) continue;
                    var furnace = new FurnaceState((FurnaceKind)saved.GetInt("kind"))
                    {
                        BurnTotal = Math.Max(0, saved.GetInt("burnTotal")),
                        CookTotal = Math.Max(0, saved.GetInt("cookTotal")),
                        CookingInput = saved.GetInt("input"),
                        StoredExperience = Math.Max(0f, saved.GetFloat("experience"))
                    };
                    furnace.BurnRemaining = Math.Clamp(saved.GetInt("burn"), 0, furnace.BurnTotal);
                    furnace.CookProgress = Math.Clamp(saved.GetInt("progress"), 0, furnace.CookTotal);
                    Inventory.DeserializeStacks(saved.GetIntArray("slots"), furnace.Slots);
                    _game.RestoreFurnace(new Point3(saved.GetInt("x"), saved.GetInt("y"), saved.GetInt("z")), furnace);
                }
            if (tag.ContainsKey("persp")) _game.Perspective = (Perspective)Math.Clamp(tag.GetInt("persp"), 0, 2);
            if (tag.ContainsKey("mobs"))
            {
                _game.Mobs.Mobs.Clear();
                foreach (var t in tag.GetList<TagCompound>("mobs"))
                {
                    int k = t.GetInt("k");
                    if (k < 0 || k >= MobInfo.All.Length) continue;
                    var m = new Mob((MobKind)k, new Vector3(t.GetFloat("x"), t.GetFloat("y"), t.GetFloat("z")), t.GetFloat("yaw"))
                    { Persistent = true, Health = Math.Max(1f, t.GetFloat("hp")), Sheared = t.GetBool("sh") };
                    if (m.Kind == MobKind.Enderman && Blocks.TryGet(t.GetString("carriedBlock"), out ushort carried))
                        m.CarriedBlock = carried;
                    m.Captain=t.GetBool("captain"); m.RaidMember=t.GetBool("raidMember");
                    m.Variant=t.GetString("variant");
                    m.HarnessColor=t.GetString("harnessColor");
                    m.HeldCollectionId=t.GetInt("collectionId");
                    m.CureTicks=Math.Clamp(t.GetInt("cure"),0,6000); m.Reputation=Math.Clamp(t.GetInt("reputation"),-100,100);
                    Inventory.DeserializeStacks(t.GetIntArray("gear"),m.Armor);
                    var weapon=new ItemStack[1];
                    Inventory.DeserializeStacks(t.GetIntArray("weapon"),weapon);
                    m.Weapon=weapon[0];
                    m.GearRolled=t.GetBool("gearRolled");
                    m.Identity=Math.Max(0,t.GetInt("mobIdentity"));m.PendingMountIdentity=Math.Max(0,t.GetInt("mount"));
                    m.Oxidation=Math.Clamp(t.GetInt("oxidation"),0,3);m.Age=Math.Max(0,t.GetInt("mobAge"));
                    if (m.Kind==MobKind.Warden)
                    {
                        if (t.ContainsKey("wardenActivity"))
                        {
                            var activity=(WardenActivity)Math.Clamp(t.GetInt("wardenActivity"),0,(int)WardenActivity.Dig);
                            if (activity is WardenActivity.Emerge or WardenActivity.Dig)
                            {
                                m.WardenState=activity;
                                m.WardenStateSince=Math.Clamp(t.GetInt("wardenSince"),0,m.Age);
                            }
                            m.WardenLastAlert=Math.Clamp(t.GetInt("wardenAlert"),0,m.Age);
                        }
                        else m.WardenLastAlert=m.Age;
                    }
                    m.Tamed = t.GetBool("tamed");
                    m.Sitting = t.GetBool("sitting");
                    m.Owner = t.GetString("owner");
                    m.Profession = t.ContainsKey("profession") ? t.GetString("profession") : "none";
                    m.VillagerXp = Math.Max(0, t.GetInt("xp"));
                    m.Restocks = Math.Clamp(t.GetInt("restocks"), 0, 2);
                    m.LastRestockDay = t.ContainsKey("restockDay") ? t.GetInt("restockDay") : -1;
                    m.FireTicks = Math.Max(0, t.GetInt("fire"));
                    m.FreezeTicks = Math.Clamp(t.GetInt("freeze"), 0, 140);
                    var cage=t.GetIntArray("spawnAnchor");
                    if(cage.Length==3) m.SpawnAnchor=new Point3(cage[0],cage[1],cage[2]);
                    var home = t.GetIntArray("home");
                    var job = t.GetIntArray("job");
                    if (home.Length == 3) m.Home = new Point3(home[0], home[1], home[2]);
                    if (job.Length == 3) m.JobSite = new Point3(job[0], job[1], job[2]);
                    if (t.ContainsKey("uses"))
                        foreach (var offer in t.GetList<TagCompound>("uses")) m.TradeUses[offer.GetString("name")] = Math.Max(0, offer.GetInt("count"));
                    _game.Mobs.Mobs.Add(m);
                }
            }
            _game.Mobs.RestoreMobLinks();
            if (tag.ContainsKey("drops"))
            {
                _game.Entities.Entities.RemoveAll(e => e is ItemEntity);
                foreach (var t in tag.GetList<TagCompound>("drops"))
                {
                    var p0 = new Vector3(t.GetFloat("x"), t.GetFloat("y"), t.GetFloat("z"));
                    var stack = new ItemStack(t.GetInt("id"), t.GetInt("count"), t.GetInt("damage"),
                        unchecked((ulong)t.GetLong("effects")),t.GetInt("payload"));
                    if (stack.IsEmpty || stack.Def == null || !float.IsFinite(p0.X) || !float.IsFinite(p0.Y) || !float.IsFinite(p0.Z)) continue;
                    _game.Entities.SpawnItem(p0, stack);
                    _game.Entities.Entities[^1].Age = Math.Clamp(t.GetInt("age"), 0, 6000);
                    _game.Entities.Entities[^1].Vel = Vector3.Zero;
                }
            }
            if (tag.ContainsKey("mobgen"))
            {
                int[] g = tag.GetIntArray("mobgen");
                for (int i = 0; i + 1 < g.Length; i += 2) _game.Mobs.GenSpawned.Add(VoxelWorld.Key(g[i], g[i + 1]));
            }
            int[] villages = tag.GetIntArray("villages");
            for (int i = 0; i + 1 < villages.Length; i += 2) _game.Mobs.VillageResidents.Add(VoxelWorld.Key(villages[i], villages[i + 1]));
        }

        // ------------------------------------------------------------- update

        public override void PostUpdateEverything()
        {
            if (Main.gameMenu || Main.dedServ || Main.LocalPlayer == null || !_enabled) return;
            EnsureGame();
            if (_game == null) return;

            if (global::TerrariaVoxel_Dev.TerrariaVoxel_Dev.ToggleCameraKeybind?.JustPressed == true)
            {
                CyclePerspective();
                Mod.Logger.Info("Perspective changed to " + _game.Perspective);
            }

            double now = Main.gameTimeCache?.TotalGameTime.TotalSeconds ?? 0;
            double dt = _lastTime < 0 ? 1.0 / 60 : Math.Clamp(now - _lastTime, 0, 0.25);
            _lastTime = now;
            if (dt <= 0) dt = 1.0 / 60;

            bool openedHostSettings = Main.ingameOptionsWindow && _hud != null;
            if (openedHostSettings)
            {
                Main.ingameOptionsWindow = false;
                if (_hud.ChatOpen) _hud.CloseChat();
                else if (_game.DeathTicks == 0 && !_hud.HandleMenuEscape())
                {
                    if (_game.Screen != Screen.None) _game.CloseScreen();
                    else _hud.OpenPause();
                }
            }
            bool uiBlocking = openedHostSettings || Main.ingameOptionsWindow || Main.drawingPlayerChat || Main.editSign || Main.gamePaused;
            var c = new ControlState();
            if (_hud != null)
            {
                if (uiBlocking) _hud.CancelInput();
                else c = _hud.Process(_game, now);
            }

            // Keyboard / TML stick fallback (flags captured by VoxelModPlayer).
            var k = VoxelModPlayer.ConsumeInput();
            if (Main.gameMenu || _hud?.MenuOpen == true || openedHostSettings) return;
            if (!uiBlocking && _hud?.ChatOpen != true)
            {
                if (k.Up) c.Forward = 1f;
                if (k.Down) c.Forward = -1f;
                if (k.Left) c.Strafe = -1f;
                if (k.Right) c.Strafe = 1f;
                c.Jump |= k.Jump;
                var keys=Microsoft.Xna.Framework.Input.Keyboard.GetState();
                c.Sprint |= keys.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.LeftControl);
                c.Sink |= _game.Player.InWater && keys.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.LeftShift);
                if (!NativeControls.IsMobile)
                {
                    c.MineHeld |= k.UseItem;
                    c.UseHeld |= k.UseTileHeld;
                    c.UsePressed |= k.UseTilePressed;
                }
            }
            if (c.UsePressed) _game.QueueUse();

            // Terraria's own inventory key/button opens the voxel inventory instead.
            if (Main.playerInventory)
            {
                Main.playerInventory = false;
                if (_game.DeathTicks == 0) ToggleInventory();
            }

            int hb = Main.LocalPlayer.selectedItem;
            if (hb >= 0 && hb < 9 && hb != _lastTerrariaSlot) { _game.Inv.Selected = hb; }
            _lastTerrariaSlot = hb;

            _game.Daylight = JavaSky.At(JavaDayTime()).Daylight * (1f - (_game.InNether ? 0f : _game.Precipitation) * 0.46f);
            _game.Mobs.DayTime = JavaDayTime();
            if (_hud != null) _game.World.ViewRadius = _hud.ViewDistance;
            _game.Update(dt, c);
            JavaSoundBank.UnderwaterAmbience(_game.Player.HeadInWater && _game.Player.Health > 0,(float)dt);

        }

        private static int _lastTerrariaSlot = -1;

        private static void PlaySound(string name)
        {
            if (Main.dedServ || string.IsNullOrEmpty(name)) return;
            string ev = null;
            if (name.StartsWith("dig:", StringComparison.Ordinal))
            {
                string group = name.Substring(4);
                if (group == "cloth") group = "wool";
                ev = "block." + group + ".break";
            }
            else if (name.StartsWith("hit:", StringComparison.Ordinal))
            {
                string group = name.Substring(4);
                if (group == "cloth") group = "wool";
                ev = "block." + group + ".hit";
            }
            else if (name.StartsWith("place:", StringComparison.Ordinal))
            {
                string group = name.Substring(6);
                if (group == "cloth") group = "wool";
                ev = "block." + group + ".place";
            }
            else if (name == "hurt") ev = "entity.player.hurt";
            else if (name == "hurt_drown") ev = "entity.player.hurt_drown";
            else if (name == "attack") ev = "entity.player.attack.strong";
            else if (name == "attack_weak") ev = "entity.player.attack.weak";
            else if (name == "crit") ev = "entity.player.attack.crit";
            else if (name == "eat") ev = "entity.generic.eat";
            else if (name == "craft") ev = "ui.button.click";
            else if (name == "break_tool") ev = "entity.item.break";
            else if (name == "pop") ev = "entity.item.pickup";
            if (ev == null) return;
            if (name.StartsWith("hit:", StringComparison.Ordinal)) JavaSoundBank.Play(ev, 0.25f, -1f);
            else JavaSoundBank.Play(ev);
        }

        private static void PlaySoundAt(string sound, Vector3 at)
        {
            if (Main.dedServ || _game == null) return;
            var player = _game.Player;
            float distance = Vector3.Distance(player.Pos + Vector3.UnitY * player.EyeHeight, at);
            float radius = sound is "entity.generic.explode" or "entity.lightning_bolt.thunder" ? 80f : 16f;
            float volume = 1f - distance / radius;
            if (sound.EndsWith(".step", StringComparison.Ordinal)) volume *= 0.15f;
            JavaSoundBank.Play(sound, MathHelper.Clamp(volume, 0f, 1f));
        }

        // ------------------------------------------------------------- time of day (Terraria clock -> Java dayTime)

        private static float EntityLight(VoxelGame g, Vector3 q, float daylight)
        {
            int x = (int)MathF.Floor(q.X), y = (int)MathF.Floor(q.Y), z = (int)MathF.Floor(q.Z);
            float sky = WorldLight.Sky(g.World, x, y, z) / 15f;
            float blk = WorldLight.Block(g.World, x, y, z) / 15f;
            return MathHelper.Clamp(0.12f + sky / (4f - 3f * sky) * daylight + 1.4f * blk / (4f - 3f * blk), 0f, 1f);
        }

        internal static float JavaDayTime()
        {
            if(_game?.TimeOverride>=0f) return _game.TimeOverride;
            // Terraria day 4:30-19:30 (54000 ticks), night 32400 ticks. Java day 0-12000 is sunrise->sunset.
            double t = Main.time;
            return Main.dayTime ? (float)(-500 + t / Main.dayLength * 13000) : (float)(12500 + t / Main.nightLength * 11000);
        }

        internal static float CelestialAngle(float dayTime)
        {
            double d = dayTime / 24000.0 - 0.25;
            d -= Math.Floor(d);
            double e = 0.5 - Math.Cos(d * Math.PI) / 2.0;
            return (float)((d * 2.0 + e) / 3.0);
        }

        internal static float Daylight(float angle)
        {
            // Java Level.getSkyDarken / getSkyColor brightness.
            float f = MathF.Cos(angle * MathHelper.TwoPi) * 2f + 0.5f;
            return MathHelper.Clamp(f, 0f, 1f);
        }

        // ------------------------------------------------------------- drawing

        public override void PostDrawTiles()
        {
            if (!Active || Main.dedServ) return;
            GraphicsDevice device = Main.graphics?.GraphicsDevice;
            if (device == null) return;

            try
            {
                if (_renderer == null)
                {
                    var pack = new ResourcePack(device, PackRoot);
                    _renderer = new VoxelRenderer(device, pack);
                    _renderer.CreatureDrawLog=message=>Mod.Logger.Info(message);
                    int creatureCount=Enum.GetValues<MobKind>().Length-(int)MobKind.Wolf;
                    Mod.Logger.Info($"Local creature models with textures: {_renderer.ImportedCreatureModels}/{creatureCount}. " +
                        _renderer.CreatureImportStatus);
                    _hud = new Hud(pack, _renderer.ItemIcons);
                }

                var g = _game;
                var p = g.Player;
                float partial = g.Partial;
                Vector3 feet = Vector3.Lerp(p.PrevPos, p.Pos, partial);
                Vector3 eye = feet + new Vector3(0, p.CamEyeAt(partial), 0);
                float yaw = p.Yaw, pitch = p.Pitch;
                Vector3 look = p.Look;

                if (g.Perspective != Perspective.FirstPerson)
                {
                    Vector3 dir = g.Perspective == Perspective.ThirdPersonBack ? -look : look;
                    float dist = 4f;
                    // Java camera: pull back until something blocks the view.
                    for (float d = 0.1f; d < 4f; d += 0.1f)
                    {
                        Vector3 q = eye + dir * (d + 0.2f);
                        if (g.World.IsSolidForCollision((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), (int)MathF.Floor(q.Z))) { dist = d; break; }
                    }
                    eye += dir * dist;
                    if (g.Perspective == Perspective.ThirdPersonFront)
                    {
                        yaw += MathF.PI;
                        pitch = -pitch;
                    }
                }

                // Java view bobbing.
                float walk = MathHelper.Lerp(p.PrevWalkDist, p.WalkDist, partial);
                float bob = MathHelper.Lerp(p.PrevBob, p.Bob, partial);
                float bobX = MathF.Sin(walk * MathF.PI) * bob * 0.5f;
                float bobY = -MathF.Abs(MathF.Cos(walk * MathF.PI) * bob);
                float bobRoll = MathF.Sin(walk * MathF.PI) * bob * 3f * MathF.PI / 180f;
                float bobPitch = MathF.Abs(MathF.Cos(walk * MathF.PI - 0.2f) * bob) * 5f * MathF.PI / 180f;

                float dayTime = JavaDayTime();
                float angle = CelestialAngle(dayTime);
                var sky = JavaSky.At(dayTime);
                float daylight = sky.Daylight;
                float lightHere = EntityLight(g, feet + Vector3.UnitY, sky.SkyLight);

                int cameraX = (int)MathF.Floor(eye.X), cameraY = (int)MathF.Floor(eye.Y), cameraZ = (int)MathF.Floor(eye.Z);
                ushort cameraBlock = g.World.GetBlock(cameraX, cameraY, cameraZ);
                bool cameraUnderwater = g.World.IsSubmerged(eye, B.Water);
                bool cameraInLava = !cameraUnderwater && g.World.IsSubmerged(eye, B.Lava);
                if (!_loggedCameraDebug)
                {
                    Mod.Logger.Info($"Voxel camera diagnostic: eye={eye}, block={cameraBlock}, headWater={p.HeadInWater}, cameraWater={cameraUnderwater}, pitch={pitch}, yaw={yaw}, perspective={g.Perspective}");
                    _loggedCameraDebug = true;
                }

                var frame = new FrameParams
                {
                    Eye = eye, Yaw = yaw, Pitch = pitch,
                    Fov = Math.Clamp((_hud?.FieldOfView ?? 70f) * p.FovAt(partial), 20f, 125f),
                    Clouds = _hud?.Clouds ?? CloudMode.Fancy,
                    CloudDistance = _hud?.CloudDistance ?? 128,
                    Daylight = daylight, Sky = sky, CelestialAngle = angle, MoonPhase = Main.moonPhase,
                    Time = (float)(Main.gameTimeCache?.TotalGameTime.TotalSeconds ?? 0),
                    Selection = g.Screen == Screen.None ? g.Target : null,
                    StorageA = g.OpenStoragePosition, StorageB = g.SecondStorage,
                    BreakStage = g.BreakProgress > 0f ? Math.Min(9, (int)(g.BreakProgress * 10f)) : -1,
                    Underwater = cameraUnderwater,
                    InLava = cameraInLava,
                    WaterBiome = cameraUnderwater ? g.World.BiomeAt(cameraX, cameraZ) : Biome.Plains,
                    WaterDistance = _hud.WaterDistance,
                    Hitboxes = _hud.ShowHitboxes,
                    Nether = g.InNether,
                    End = g.InEnd,
                    PlayerFireTicks = p.FireTicks,
                    FreezeTicks = p.FreezeTicks,
                    DarknessTicks = p.DarknessTicks,
                    Perspective = g.Perspective,
                    ShowInventoryAvatar = g.Screen == Screen.Inventory,
                    Held = g.Inv.Held,
                    SwingProgress = g.SwingProgress(partial),
                    EatingProgress = g.EatingProgress,
                    BowProgress = g.BowProgress,
                    CrossbowProgress = g.CrossbowProgress,
                    Chips = g.Chips.Active,
                    ExperienceMotes = g.ExperienceMotes,
                    Precipitation = g.DimensionIndex != 0 ? 0f : g.Precipitation,
                    LightningFlash = g.LightningFlash,
                    EquipProgress = g.EquipProgress,
                    BobX = bobX, BobY = bobY, BobRoll = bobRoll, BobPitch = bobPitch,
                    Entities = g.Entities.Entities,
                    Mobs = g.Mobs.Mobs,
                    WaterParticles = g.WaterParticles.Particles,
                    LightAt = q => EntityLight(g, q, sky.SkyLight),
                    Partial = partial,
                    ViewRadius = g.World.ViewRadius,
                    Pose = new PlayerPose
                    {
                        Feet = feet,
                        BodyYaw = p.Yaw,
                        HeadYaw = p.Yaw,
                        HeadPitch = -p.Pitch,
                        LimbSwing = walk * 4f,
                        LimbAmount = Math.Min(1f, bob * 10f),
                        AttackAnim = g.SwingProgress(partial),
                        WaveTicks = Math.Max(0f, g.WaveTicks - partial),
                        Sneaking = p.Sneaking, Swimming = p.Swimming,
                        Light = lightHere
                    }
                };
                _renderer.RenderScale = _hud?.ResolutionScale ?? 1f;
                _renderer.Render(g.World, frame);
                if (Main.hideUI) _renderer.Present();
                double diagTime = Main.gameTimeCache?.TotalGameTime.TotalSeconds ?? 0;
                if (_hud?.ShowDebug == true && diagTime - _lastWorldDiag >= 5)
                {
                    _lastWorldDiag = diagTime;
                    int px = (int)MathF.Floor(p.Pos.X), pz = (int)MathF.Floor(p.Pos.Z), py = (int)MathF.Floor(p.Pos.Y);
                    Mod.Logger.Info($"Voxel streaming: loaded={g.World.LoadedCount}, requested={g.World.PendingCount}, error={g.World.LastError ?? "none"}, col={g.World.HasColumn(px >> 4,pz >> 4)}, h={g.World.HeightAt(px,pz)}, blocks={g.World.GetBlock(px,py,pz)}/{g.World.GetBlock(px,py+1,pz)}/{g.World.GetBlock(px,py+8,pz)}/{g.World.GetBlock(px,py+16,pz)}, sections={_renderer.SectionsDrawn}, mobs={g.Mobs.Mobs.Count}, hostiles={g.Mobs.Mobs.FindAll(m => m.Info.Hostile && !m.Dead).Count}, target={g.TargetMob?.Kind.ToString() ?? "none"}, targetHp={g.TargetMob?.Health ?? -1f}, attacks={g.AttackCount}, mined={g.MinedCount}, miningProgress={g.BreakProgress:0.000}, targetBlock={g.Target?.ToString() ?? "none"}");
                }
                if (g.SpawnReady && !_loggedRenderDebug)
                {
                    var host = Main.LocalPlayer;
                    int px = (int)MathF.Floor(p.Pos.X), pz = (int)MathF.Floor(p.Pos.Z);
                    Mod.Logger.Info($"Voxel render diagnostic: ready={g.SpawnReady}, loaded={g.World.LoadedCount}, pendingColumns={g.World.PendingCount}, sections={_renderer.SectionsDrawn}, pendingMeshes={_renderer.PendingMeshes}, player={p.Pos}, spawn={g.Spawn}, climateHeight={g.World.Gen.Climate(px,pz).Height}, biome={g.World.Gen.Climate(px,pz).Biome}, inWater={p.InWater}, headWater={p.HeadInWater}, height={g.World.HeightAt(px,pz)}, worldError={g.World.LastError ?? "none"}, hostWet={host.wet}, hostLavaWet={host.lavaWet}, hostWetCount={host.wetCount}");
                    _loggedRenderDebug = true;
                }
            }
            catch (Exception e)
            {
                _enabled = false;
                Mod.Logger.Error("TerrariaVoxel_Dev renderer disabled after a draw error.", e);
                Main.NewText("TerrariaVoxel_Dev renderer error: " + e.Message, Color.OrangeRed);
                Main.QueueMainThreadAction(DisposeRenderer);
            }
        }

        public override void PostDrawInterface(SpriteBatch spriteBatch)
        {
            if (Main.gameMenu || !_enabled) return;
            if (_game == null || _hud == null || _renderer == null)
            {
                if (_status != null)
                    Utils.DrawBorderString(spriteBatch, "TerrariaVoxel_Dev: " + _status, new Vector2(20, 120), Color.OrangeRed);
                return;
            }

            _fpsFrames++;
            double now = Main.gameTimeCache?.TotalGameTime.TotalSeconds ?? 0;
            if (now - _fpsTime >= 1) { _fps = _fpsFrames; _fpsFrames = 0; _fpsTime = now; }

            // Drawing, hit testing and text's point sampling all share this unscaled viewport.
            spriteBatch.End();
            var device = Main.instance.GraphicsDevice;
            var vp = device.Viewport;
            _hud.SetViewport(vp, device.PresentationParameters);
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            try
            {
                var p = _game.Player;
                var w = _game.World;
                string debug = null;
                if (_hud.ShowDebug)
                {
                    int bx = (int)MathF.Floor(p.Pos.X), bz = (int)MathF.Floor(p.Pos.Z);
                    debug = $"TerrariaVoxel_Dev {Version}  {_fps} fps\n" +
                            $"XYZ {p.Pos.X:0.0} / {p.Pos.Y:0.0} / {p.Pos.Z:0.0}  {BiomeInfo.Name(w.BiomeAt(bx, bz))}\n" +
                            $"chunks {w.LoadedCount} (+{w.PendingCount} gen)  sections {_renderer.SectionsDrawn} (+{_renderer.PendingMeshes})  entities {_game.Entities.Entities.Count}  mobs {_game.Mobs.Count(true)}/{_game.Mobs.Count(false)}\n" +
                            $"touch {(TouchInput.EverTouched ? "sdl-multi" : _hud.TouchSeen ? "multi" : "single")} x{_hud.ActiveTouches}  native {NativeControls.Status}{(TouchInput.Error != null ? "  touchErr " + TouchInput.Error : "")}\n" +
                            $"screen {Main.screenWidth}x{Main.screenHeight}  HUD {vp.Width}x{vp.Height} +{vp.X},{vp.Y}" +
                            (_renderer.Pack.Missing.Count > 0 ? $"  missing textures: {_renderer.Pack.Missing.Count}" : "") +
                            (w.LastError != null ? "\nworld: " + w.LastError : "");
                    if (!_game.SpawnReady) debug += "\nGenerating terrain...";
                }
                _hud.Draw(spriteBatch, _game, debug, _renderer.InventoryAvatar);
            }
            finally
            {
                spriteBatch.End();
                spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
            }
        }

        private static readonly HashSet<string> HiddenLayers = new HashSet<string>
        {
            "Vanilla: Hotbar", "Vanilla: Resource Bars", "Vanilla: Inventory", "Vanilla: Info Accessories Bar",
            "Vanilla: Map / Minimap", "Vanilla: Builder Accessories Bar", "Vanilla: Radial Hotbars", "Vanilla: Mouse Item / NPC Head",
            "Vanilla: Interact Item Icon", "Vanilla: Smart Cursor Targets", "Vanilla: Entity Health Bars", "Vanilla: Laser Ruler",
            "Vanilla: Ruler", "Vanilla: Tile Grid Option", "Vanilla: Town NPC House Banners", "Vanilla: Wire Selection",
            "Vanilla: Invasion Progress Bars", "Vanilla: Mouse Over", "Vanilla: Cursor", "Vanilla: Death Text", "Vanilla: Emote Bubbles",
            "Vanilla: Entity Markers", "Vanilla: Sign Tile Bubble", "Vanilla: Settings Button", "Vanilla: Player Chat"
        };

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            if (!Active) return;
            foreach (var layer in layers)
                if (HiddenLayers.Contains(layer.Name)) layer.Active = false;
            // Cover the entire host world pass (including particles drawn after PostDrawTiles).
            // Keep the game interface, chat and our own HUD above the voxel frame.
            layers.Insert(0, new LegacyGameInterfaceLayer("TerrariaVoxel Dev: World", () =>
            {
                if (_renderer?.HasFrame != true) return true;
                Main.spriteBatch.End();
                try { _renderer.Present(); }
                finally { Main.spriteBatch.Begin(); }
                return true;
            }, InterfaceScaleType.None));
        }
    }
}
