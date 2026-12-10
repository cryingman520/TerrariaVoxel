using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    public enum RenderLayer : byte { None, Opaque, Cutout, Translucent, Cross, Liquid }
    public enum Tint : byte { None, Grass, Foliage, Water, Birch, Spruce }
    public enum ToolType : byte { None, Pickaxe, Axe, Shovel, Sword, Hoe }

    /// <summary>Block definition modelled on Java Edition 1.20.1 block properties.</summary>
    public sealed class BlockDef
    {
        public byte LightEmission, LightOpacity;
        public ushort Id;
        public string Name;          // java id without namespace, e.g. "grass_block"
        public string DisplayName;
        public RenderLayer Layer = RenderLayer.Opaque;
        public bool Solid = true;    // collision
        public float Hardness = 1f;  // Java hardness; < 0 unbreakable
        public ToolType Tool;        // preferred tool (Java mineable tag)
        public int HarvestTier;      // 0 = any/hand, 1 = wood, 2 = stone, 3 = iron (Java needs_*_tool)
        public bool RequiresTool;    // Java requiresCorrectToolForDrops
        public string TexTop, TexSide, TexBottom, TexFront;
        public Tint TintTop, TintSide;
        public string GrassSideOverlay; // grass_block_side overlay gets biome-tinted
        public bool Gravity;         // sand/gravel fall
        public bool Replaceable;     // plants, fluids
        public bool NeedsSupport;    // plants pop off without a block below
        public bool AquaticPlant;
        public string Sound = "stone";

        // Drops (Java loot table, simplified). DropItem == null => drops itself.
        public string DropItem;
        public int DropMin = 1, DropMax = 1;
        public float DropChance = 1f;
        public bool DropsNothing;

        public bool RuntimeDevice => Name is "dried_ghast" or "spawner" or "trial_spawner" or "vault" or "beacon" or "command_block"
            or "chain_command_block" or "repeating_command_block" or "redstone_wire" or "redstone_torch" or "redstone_wall_torch"
            or "redstone_lamp" or "redstone_lamp_lit" or "repeater" or "comparator" or "piston" or "sticky_piston" or "observer";
        public bool StorageBox => ShulkerBox || Name == "chest" || Name?.EndsWith("_chest", StringComparison.Ordinal) == true;
        public bool Slab, Stairs;
        public bool ShulkerBox => Name == "shulker_box" || Name?.EndsWith("_shulker_box", StringComparison.Ordinal) == true;
        public bool IsOpaqueCube => Layer == RenderLayer.Opaque && !StorageBox && !Slab && !Stairs && Name != "snow";
        public bool IsFluid => Layer == RenderLayer.Liquid;
        public bool IsFoliageTinted => TintSide is Tint.Foliage or Tint.Birch or Tint.Spruce;
    }

    public static class B
    {
        public const ushort Air = 0, Stone = 1, Grass = 2, Dirt = 3, Cobblestone = 4, OakPlanks = 5, BirchPlanks = 6, SprucePlanks = 7,
            Bedrock = 8, Water = 9, Lava = 10, Sand = 11, Gravel = 12, GoldOre = 13, IronOre = 14, CoalOre = 15,
            OakLog = 16, BirchLog = 17, SpruceLog = 18, OakLeaves = 19, BirchLeaves = 20, SpruceLeaves = 21, Glass = 22,
            LapisOre = 23, Sandstone = 24, ShortGrass = 25, DeadBush = 26, Dandelion = 27, Poppy = 28, Bricks = 29,
            DiamondOre = 30, RedstoneOre = 31, CopperOre = 32, CraftingTable = 33, Furnace = 34, Snow = 35, Ice = 36,
            SnowyGrass = 37, Cactus = 38, Clay = 39, SugarCane = 40, OakSapling = 41, Torch = 42, Obsidian = 43, WhiteWool = 44;
        public const int Count = 45;
    }

    public static class Blocks
    {
        private static readonly BlockDef[] Defs = new BlockDef[4096];
        private static readonly Dictionary<string, ushort> ByName = new Dictionary<string, ushort>();

        static Blocks()
        {
            Def(B.Air, "air", "Air", d => { d.Layer = RenderLayer.None; d.Solid = false; d.Hardness = 0; d.Replaceable = true; d.DropsNothing = true; });
            Def(B.Stone, "stone", "Stone", d => { d.Hardness = 1.5f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = 1; d.DropItem = "cobblestone"; Tex(d, "stone"); });
            Def(B.Grass, "grass_block", "Grass Block", d => { d.Hardness = 0.6f; d.Tool = ToolType.Shovel; d.DropItem = "dirt"; d.Sound = "grass";
                d.TexTop = "grass_block_top"; d.TexSide = "grass_block_side"; d.TexBottom = "dirt"; d.TintTop = Tint.Grass; d.GrassSideOverlay = "grass_block_side_overlay"; });
            Def(B.Dirt, "dirt", "Dirt", d => { d.Hardness = 0.5f; d.Tool = ToolType.Shovel; d.Sound = "gravel"; Tex(d, "dirt"); });
            Def(B.Cobblestone, "cobblestone", "Cobblestone", d => { d.Hardness = 2f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = 1; Tex(d, "cobblestone"); });
            Def(B.OakPlanks, "oak_planks", "Oak Planks", d => { d.Hardness = 2f; d.Tool = ToolType.Axe; d.Sound = "wood"; Tex(d, "oak_planks"); });
            Def(B.BirchPlanks, "birch_planks", "Birch Planks", d => { d.Hardness = 2f; d.Tool = ToolType.Axe; d.Sound = "wood"; Tex(d, "birch_planks"); });
            Def(B.SprucePlanks, "spruce_planks", "Spruce Planks", d => { d.Hardness = 2f; d.Tool = ToolType.Axe; d.Sound = "wood"; Tex(d, "spruce_planks"); });
            Def(B.Bedrock, "bedrock", "Bedrock", d => { d.Hardness = -1f; d.DropsNothing = true; Tex(d, "bedrock"); });
            Def(B.Water, "water", "Water", d => { d.Layer = RenderLayer.Liquid; d.Solid = false; d.Hardness = -1f; d.Replaceable = true; d.DropsNothing = true; Tex(d, "water_still"); d.TintTop = d.TintSide = Tint.Water; });
            Def(B.Lava, "lava", "Lava", d => { d.Layer = RenderLayer.Liquid; d.Solid = false; d.Hardness = -1f; d.Replaceable = true; d.DropsNothing = true; Tex(d, "lava_still"); });
            Def(B.Sand, "sand", "Sand", d => { d.Hardness = 0.5f; d.Tool = ToolType.Shovel; d.Gravity = true; d.Sound = "sand"; Tex(d, "sand"); });
            Def(B.Gravel, "gravel", "Gravel", d => { d.Hardness = 0.6f; d.Tool = ToolType.Shovel; d.Gravity = true; d.Sound = "gravel"; Tex(d, "gravel"); });
            Def(B.GoldOre, "gold_ore", "Gold Ore", d => { Ore(d, 3, "raw_gold"); Tex(d, "gold_ore"); });
            Def(B.IronOre, "iron_ore", "Iron Ore", d => { Ore(d, 2, "raw_iron"); Tex(d, "iron_ore"); });
            Def(B.CoalOre, "coal_ore", "Coal Ore", d => { Ore(d, 1, "coal"); Tex(d, "coal_ore"); });
            Def(B.OakLog, "oak_log", "Oak Log", d => { Log(d, "oak_log"); });
            Def(B.BirchLog, "birch_log", "Birch Log", d => { Log(d, "birch_log"); });
            Def(B.SpruceLog, "spruce_log", "Spruce Log", d => { Log(d, "spruce_log"); });
            Def(B.OakLeaves, "oak_leaves", "Oak Leaves", d => { Leaves(d, "oak_leaves", Tint.Foliage); });
            Def(B.BirchLeaves, "birch_leaves", "Birch Leaves", d => { Leaves(d, "birch_leaves", Tint.Birch); });
            Def(B.SpruceLeaves, "spruce_leaves", "Spruce Leaves", d => { Leaves(d, "spruce_leaves", Tint.Spruce); });
            Def(B.Glass, "glass", "Glass", d => { d.Layer = RenderLayer.Cutout; d.Hardness = 0.3f; d.DropsNothing = true; d.Sound = "glass"; Tex(d, "glass"); });
            Def(B.LapisOre, "lapis_ore", "Lapis Lazuli Ore", d => { Ore(d, 2, "lapis_lazuli"); d.DropMin = 4; d.DropMax = 9; Tex(d, "lapis_ore"); });
            Def(B.Sandstone, "sandstone", "Sandstone", d => { d.Hardness = 0.8f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = 1;
                d.TexTop = "sandstone_top"; d.TexSide = "sandstone"; d.TexBottom = "sandstone_bottom"; });
            Def(B.ShortGrass, "grass", "Grass", d => { Plant(d, "grass"); d.TintSide = d.TintTop = Tint.Grass; d.DropsNothing = true; });
            Def(B.DeadBush, "dead_bush", "Dead Bush", d => { Plant(d, "dead_bush"); d.DropItem = "stick"; d.DropMin = 0; d.DropMax = 2; });
            Def(B.Dandelion, "dandelion", "Dandelion", d => { Plant(d, "dandelion"); });
            Def(B.Poppy, "poppy", "Poppy", d => { Plant(d, "poppy"); });
            Def(B.Bricks, "bricks", "Bricks", d => { d.Hardness = 2f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = 1; Tex(d, "bricks"); });
            Def(B.DiamondOre, "diamond_ore", "Diamond Ore", d => { Ore(d, 3, "diamond"); Tex(d, "diamond_ore"); });
            Def(B.RedstoneOre, "redstone_ore", "Redstone Ore", d => { Ore(d, 3, "redstone"); d.DropMin = 4; d.DropMax = 5; Tex(d, "redstone_ore"); });
            Def(B.CopperOre, "copper_ore", "Copper Ore", d => { Ore(d, 2, "raw_copper"); d.DropMin = 2; d.DropMax = 5; Tex(d, "copper_ore"); });
            Def(B.CraftingTable, "crafting_table", "Crafting Table", d => { d.Hardness = 2.5f; d.Tool = ToolType.Axe; d.Sound = "wood";
                d.TexTop = "crafting_table_top"; d.TexSide = "crafting_table_side"; d.TexFront = "crafting_table_front"; d.TexBottom = "oak_planks"; });
            Def(B.Furnace, "furnace", "Furnace", d => { d.Hardness = 3.5f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = 1;
                d.TexTop = "furnace_top"; d.TexSide = "furnace_side"; d.TexFront = "furnace_front"; d.TexBottom = "furnace_top"; });
            Def(B.Snow, "snow_block", "Snow Block", d => { d.Hardness = 0.2f; d.Tool = ToolType.Shovel; d.RequiresTool = true; d.DropItem = "snowball"; d.DropMin = d.DropMax = 4; d.Sound = "snow"; Tex(d, "snow"); });
            Def(B.Ice, "ice", "Ice", d => { d.Layer = RenderLayer.Translucent; d.Hardness = 0.5f; d.Tool = ToolType.Pickaxe; d.DropsNothing = true; d.Sound = "glass"; Tex(d, "ice"); });
            Def(B.SnowyGrass, "snowy_grass_block", "Grass Block", d => { d.Hardness = 0.6f; d.Tool = ToolType.Shovel; d.DropItem = "dirt"; d.Sound = "grass";
                d.TexTop = "grass_block_top"; d.TexSide = "grass_block_side"; d.TexBottom = "dirt"; d.TintTop = Tint.Grass; });
            Def(B.Cactus, "cactus", "Cactus", d => { d.Layer = RenderLayer.Cutout; d.Hardness = 0.4f; d.NeedsSupport = true; d.Sound = "cloth";
                d.TexTop = "cactus_top"; d.TexSide = "cactus_side"; d.TexBottom = "cactus_bottom"; });
            Def(B.Clay, "clay", "Clay", d => { d.Hardness = 0.6f; d.Tool = ToolType.Shovel; d.DropItem = "clay_ball"; d.DropMin = d.DropMax = 4; d.Sound = "gravel"; Tex(d, "clay"); });
            Def(B.SugarCane, "sugar_cane", "Sugar Cane", d => { Plant(d, "sugar_cane"); d.TintSide = d.TintTop = Tint.Grass; });
            Def(B.OakSapling, "oak_sapling", "Oak Sapling", d => { Plant(d, "oak_sapling"); });
            Def(B.Torch, "torch", "Torch", d => { Plant(d, "torch"); d.Replaceable = false; d.Sound = "wood"; });
            Def(B.Obsidian, "obsidian", "Obsidian", d => { d.Hardness = 50f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = 4; Tex(d, "obsidian"); });
            Def(B.WhiteWool, "white_wool", "White Wool", d => { d.Hardness = 0.8f; d.Sound = "cloth"; Tex(d, "white_wool"); });

            RegisterJava26();
            Def(3500,"redstone_lamp_lit","Redstone Lamp",d=>{ Tex(d,"redstone_lamp_on"); d.DropItem="redstone_lamp";d.Hardness=.3f; });
            foreach (BlockDef d in All)
            {
                if (!Java26Registries.IsGameplayItem(d.Name)&&d.Name!="redstone_lamp_lit") d.DropsNothing = true;
                // These are still recognized in an old chunk, but their stand-in must not draw a purple cube.
                if (d.Name is "cave_air" or "void_air" or "barrier" or "light" or "structure_void" or "moving_piston")
                {
                    d.Layer = RenderLayer.None;
                    d.Solid = d.Name == "barrier";
                }
                d.LightOpacity = d.Id == B.Air ? (byte)0 : d.Layer == RenderLayer.Opaque ? (byte)15 :
                    d.Id == B.Water || d.AquaticPlant || d.Name.EndsWith("_leaves", StringComparison.Ordinal) ? (byte)1 : (byte)0;
                d.LightEmission = d.Name switch
                {
                    "lava" or "lava_cauldron" or "glowstone" or "sea_lantern" or "jack_o_lantern" or
                    "lantern" or "shroomlight" or "ochre_froglight" or "verdant_froglight" or "pearlescent_froglight" => 15,
                    "torch" or "wall_torch" => 14,
                    "soul_torch" or "soul_wall_torch" or "soul_lantern" => 10,
                    "nether_portal" => 11,
                    "beacon" or "redstone_lamp_lit" => 15,
                    "conduit" or "redstone_torch" or "redstone_wall_torch" => 10,
                    "fire" or "campfire" => 15,
                    "magma_block" => 3,
                    _ => 0
                };
            }
        }

        private static void RegisterJava26()
        {
            Register(Java26Registries.BlockNames, B.Count);
            // IDs 1000 onward are reserved for standalone inventory items in older saves.
            Register(Java26Registries.AdditionalBlockNames, 2048);

            static void Register(IEnumerable<string> names, int next)
            {
                foreach (string name in names)
                {
                    if (ByName.ContainsKey(name)) continue;
                    BlockDef d = CreateJavaBlock((ushort)next, name);
                    Defs[next] = d;
                    ByName[name] = (ushort)next;
                    next++;
                }
            }
        }

        private static BlockDef CreateJavaBlock(ushort id, string name)
        {
            bool coralPlant = (name.EndsWith("_coral",StringComparison.Ordinal) || name.EndsWith("_coral_fan",StringComparison.Ordinal))
                && !name.StartsWith("dead_",StringComparison.Ordinal);
            bool aquatic = coralPlant || name is "seagrass" or "tall_seagrass" or "kelp" or "kelp_plant";
            bool plant = aquatic || IsPlant(name);
            bool fluid = name == "water" || name == "lava";
            bool leaves = name.EndsWith("_leaves", StringComparison.Ordinal);
            bool glass = name.Contains("glass", StringComparison.Ordinal) || name == "frosted_ice"
                || name == "slime_block" || name == "honey_block";
            bool cutout = leaves || HasAny(name, "_pane", "iron_bars", "_rail", "_carpet", "_door", "_trapdoor",
                "_fence", "_wall", "_sign", "_banner", "_ladder", "_chain", "_candle", "_skull", "_head",
                "_button", "_pressure_plate", "_lever", "_torch", "_rod", "_wire", "_hook", "_pot", "_bud",
                "_cluster", "_coral", "_fan", "sculk_vein", "cobweb", "vine");

            RenderLayer layer = fluid ? RenderLayer.Liquid : plant ? RenderLayer.Cross
                : glass ? RenderLayer.Translucent : cutout ? RenderLayer.Cutout : RenderLayer.Opaque;
            bool nonSolid = fluid || plant || HasAny(name, "_torch", "_wall_sign", "_wall_hanging_sign", "_wall_banner",
                "_wall_head", "_wall_skull", "_button", "_lever", "_pressure_plate", "_rail", "_wire", "_hook",
                "_ladder", "_vine", "cobweb", "flower_pot", "_flower_pot", "_end_rod", "_rod", "_tripwire", "_carpet", "_fire",
                "glass_pane", "iron_bars", "_sign", "_banner", "_chain", "_candle", "_lantern") || name == "snow";

            var d = new BlockDef
            {
                Id = id, Name = name, DisplayName = Java26Registries.DisplayName(name), Layer = layer,
                Slab = name.EndsWith("_slab", StringComparison.Ordinal), Stairs = name.EndsWith("_stairs", StringComparison.Ordinal),
                Solid = !nonSolid, Replaceable = fluid || plant || name == "snow" || name == "fire" || name == "soul_fire",
                NeedsSupport = plant || HasAny(name, "_torch", "_wall_torch", "_button", "_lever", "_pressure_plate", "_rail", "_sign", "_banner", "_ladder"),
                AquaticPlant = aquatic,
                Hardness = plant ? 0f : 1f,
                Sound = "stone"
            };

            if (fluid) { d.Hardness = -1f; d.DropsNothing = true; d.Sound = name == "water" ? "water" : "lava"; }
            else if (leaves)
            {
                d.Hardness = 0.2f; d.Tool = ToolType.Hoe; d.Sound = "grass";
                d.TintTop = d.TintSide = name switch
                {
                    "azalea_leaves" or "flowering_azalea_leaves" or "cherry_leaves" or "pale_oak_leaves" => Tint.None,
                    _ => Tint.Foliage
                };
                d.DropChance = 0.02f; d.DropItem = "stick"; d.DropMin = 1; d.DropMax = 2;
            }
            else if (plant) { d.Hardness = 0f; d.DropsNothing = HasAny(name, "flower", "grass", "fern", "sapling", "mushroom", "fungus"); d.Sound = "grass"; d.TintTop = d.TintSide = Tint.Grass; }
            else if (glass) { d.Hardness = name.Contains("ice", StringComparison.Ordinal) ? 0.5f : 0.3f; d.Sound = "glass"; d.DropsNothing = name.Contains("ice", StringComparison.Ordinal); if (name.Contains("ice", StringComparison.Ordinal)) d.Tool = ToolType.Pickaxe; }
            else if (HasAny(name, "_ore", "deepslate", "stone", "cobblestone", "obsidian", "amethyst", "ancient_debris", "iron_block", "gold_block", "copper_block", "diamond_block", "emerald_block", "redstone_block", "lapis_block"))
            {
                d.Tool = ToolType.Pickaxe; d.Hardness = name == "obsidian" ? 50f : name == "ancient_debris" ? 30f : 2f;
                d.RequiresTool = true; d.HarvestTier = HasAny(name, "diamond", "emerald", "redstone", "gold", "obsidian", "ancient_debris") ? 3
                    : HasAny(name, "iron", "lapis", "copper") ? 2 : 1;
            }
            else if (HasAny(name, "_log", "_wood", "_planks", "_door", "_fence", "_sign", "_boat", "_chest", "barrel", "bookshelf", "crafting_table"))
            { d.Tool = ToolType.Axe; d.Hardness = 2f; d.Sound = "wood"; }
            else if (HasAny(name, "dirt", "sand", "gravel", "clay", "snow", "mud", "soul_soil", "soul_sand"))
            { d.Tool = ToolType.Shovel; d.Hardness = 0.6f; d.Sound = "gravel"; }
            else if (HasAny(name, "wool", "carpet", "banner")) { d.Hardness = 0.8f; d.Sound = "cloth"; }
            else if (HasAny(name, "iron", "gold", "copper", "chain", "anvil", "lantern")) { d.Sound = "metal"; }

            if (name.EndsWith("_log", StringComparison.Ordinal) || name.EndsWith("_stem", StringComparison.Ordinal))
            { d.TexTop = name + "_top"; d.TexSide = name; d.TexBottom = name + "_top"; }
            else if (name.EndsWith("_wood", StringComparison.Ordinal) || name.EndsWith("_hyphae", StringComparison.Ordinal))
            { d.TexTop = d.TexSide = d.TexBottom = name; }
            else
            { d.TexTop = d.TexSide = d.TexBottom = name; }
            d.TexFront = d.TexSide;
            if (aquatic)
            {
                d.Sound = "wet_grass";
                d.TintTop = d.TintSide = Tint.None;
                d.DropsNothing = false;
                if (name == "kelp_plant") d.DropItem = "kelp";
                else if (name == "tall_seagrass")
                {
                    d.TexTop = "tall_seagrass_top";
                    d.TexSide = d.TexFront = d.TexBottom = "tall_seagrass_bottom";
                    d.DropItem = "seagrass";
                    d.DropMin = d.DropMax = 2;
                }
            }
            if (name == "stonecutter")
            {
                d.TexTop = "stonecutter_top";
                d.TexBottom = "stonecutter_bottom";
                d.TexFront = d.TexSide = "stonecutter_side";
            }
            if (name is "blast_furnace" or "smoker")
            {
                d.Hardness = 3.5f;
                d.Tool = ToolType.Pickaxe;
                d.RequiresTool = true;
                d.HarvestTier = 1;
                d.TexTop = name + "_top";
                d.TexBottom = name == "smoker" ? "smoker_bottom" : d.TexTop;
                d.TexSide = name + "_side";
                d.TexFront = name + "_front";
            }
            if (name == "snow")
            {
                d.Layer = RenderLayer.Cutout;
                d.Solid = true;
                d.Replaceable = true;
                d.NeedsSupport = true;
                d.Tool = ToolType.Shovel;
                d.Hardness = 0.1f;
                d.Sound = "snow";
                Tex(d, "snow");
                d.DropItem = "snowball";
                d.RequiresTool = true;
            }
            if (name.StartsWith("deepslate_", StringComparison.Ordinal) || name is "emerald_ore" or "nether_quartz_ore" or "nether_gold_ore")
            {
                string baseOre = name.Replace("deepslate_", "", StringComparison.Ordinal);
                if (baseOre.EndsWith("_ore", StringComparison.Ordinal))
                {
                    d.Hardness = baseOre == name ? 3f : 4.5f;
                    d.HarvestTier = baseOre is "diamond_ore" or "emerald_ore" or "gold_ore" or "redstone_ore" ? 3 :
                        baseOre is "iron_ore" or "copper_ore" or "lapis_ore" ? 2 : 1;
                    d.DropItem = baseOre switch
                    {
                        "coal_ore" => "coal", "copper_ore" => "raw_copper", "iron_ore" => "raw_iron",
                        "gold_ore" => "raw_gold", "diamond_ore" => "diamond", "emerald_ore" => "emerald",
                        "redstone_ore" => "redstone", "lapis_ore" => "lapis_lazuli", "nether_quartz_ore" => "quartz",
                        "nether_gold_ore" => "gold_nugget", _ => null
                    };
                    (d.DropMin, d.DropMax) = baseOre switch
                    {
                        "copper_ore" => (2, 5), "redstone_ore" => (4, 5), "lapis_ore" => (4, 9),
                        "nether_gold_ore" => (2, 6), _ => (1, 1)
                    };
                }
            }
            if (d.StorageBox)
            {
                string palette = "storage_" + name;
                d.TexTop = palette + "_lid";
                d.TexBottom = d.TexSide = palette + "_side";
                d.TexFront = palette + "_front";
                d.Sound = "wood";
                d.Tool = ToolType.Axe;
                d.Hardness = 2.5f;
            }
            if (name is "packed_ice" or "blue_ice" or "frosted_ice")
            {
                d.Tool = ToolType.Pickaxe;
                d.Hardness = name == "blue_ice" ? 2.8f : 0.5f;
                d.Sound = "glass";
                d.DropsNothing = true;
            }
            if (name == "frosted_ice") Tex(d, "frosted_ice_0");
            if (name == "powder_snow")
            {
                d.Solid = false;
                d.Layer = RenderLayer.Cutout;
                d.Sound = "powder_snow";
                d.Hardness = 0.25f;
                d.DropsNothing = true;
            }
            if(name=="redstone_wire")
            {
                d.Layer=RenderLayer.Cross;d.Solid=false;d.NeedsSupport=true;d.Hardness=0f;d.DropItem="redstone";
                Tex(d,"redstone_dust_dot");
            }
            if(name is "repeater" or "comparator")
            {
                d.Layer=RenderLayer.Cutout;d.Solid=false;
                Tex(d,name);
            }
            if(name=="piston_head") Tex(d,"piston_top");
            if(name=="trial_spawner") Tex(d,"trial_spawner_side_inactive");
            if(name=="vault") Tex(d,"vault_side_off");
            if(name is "spawner" or "trial_spawner" or "vault")
            {
                d.Tool=ToolType.Pickaxe;d.Hardness=5;d.RequiresTool=true;d.HarvestTier=1;d.DropsNothing=true;
                d.Layer=RenderLayer.Cutout;
            }
            if(name is "command_block" or "chain_command_block" or "repeating_command_block")
            {
                d.TexTop=d.TexSide=d.TexBottom=name+"_side";
                d.TexFront=name+"_front";d.Hardness=-1;d.DropsNothing=true;
            }
            if (name=="ladder")
            {
                d.Layer=RenderLayer.Cross; d.Solid=false; d.NeedsSupport=false;
                Tex(d,"ladder");
            }
            if (name=="conduit")
            {
                d.Layer=RenderLayer.Cutout; d.Solid=false;
                Tex(d,"conduit_face");
                d.LightEmission=10;
            }
            if (name == "pointed_dripstone")
            {
                d.Layer=RenderLayer.Cross; d.Solid=false; d.NeedsSupport=false;
                d.Tool=ToolType.Pickaxe; Tex(d,"pointed_dripstone_up_tip");
            }
            if (name is "cave_vines" or "spore_blossom")
            {
                d.Layer=RenderLayer.Cross; d.Solid=false; d.NeedsSupport=false;
                Tex(d,name);
            }
            if (name is "sculk_sensor" or "sculk_shrieker")
            {
                d.TexTop=name+"_top"; d.TexSide=d.TexFront=name+"_side"; d.TexBottom=name+"_bottom";
                d.Tool=ToolType.Hoe; d.Sound="sculk";
            }
            if (name is "end_portal" or "end_gateway")
            {
                d.Solid = false;
                d.Layer = RenderLayer.Cross;
                d.NeedsSupport = false;
                d.Hardness = -1f;
                d.DropsNothing = true;
                Tex(d, "rift_field");
            }
            if (name == "end_portal_frame")
            {
                d.Hardness = -1f;
                d.DropsNothing = true;
                d.TexTop = "end_portal_frame_top";
                d.TexSide = d.TexFront = "end_portal_frame_side";
                d.TexBottom = "end_stone";
            }
            if (name == "nether_portal")
            {
                d.Solid = false;
                d.Layer = RenderLayer.Cross;
                d.NeedsSupport = false;
                d.Hardness = -1;
                Tex(d, "rift_field");
            }
            if (name == "red_sand")
            {
                d.Gravity = true;
                d.Sound = "sand";
            }
            return d;
        }

        private static bool IsPlant(string name)
        {
            if (name == "grass_block" || name == "dirt_path" || name == "rooted_dirt") return false;
            return name == "grass" || name == "short_grass" || name == "tall_grass" || name == "fern" || name == "large_fern"
                || name == "dead_bush" || name == "lily_pad" || name == "sugar_cane" || name == "bamboo"
                || name == "torch" || name == "redstone_torch" || name == "soul_torch" || name == "wall_torch"
                || name == "redstone_wall_torch" || name == "soul_wall_torch" || name == "fire" || name == "soul_fire"
                || name == "rail" || name == "redstone_wire" || name == "tripwire" || name == "end_rod" || name == "cobweb"
                || HasAny(name, "_sapling", "_flower", "_tulip", "_orchid", "_allium", "_bluet", "_poppy", "_daisy",
                    "_cornflower", "_roots", "_fungus", "_mushroom", "_seagrass", "_kelp", "_crop", "_stem", "_wart",
                    "_bush", "_vine", "_fern", "_petals", "_torchflower", "pitcher_plant", "cave_vines", "twisting_vines", "weeping_vines");
        }

        private static bool HasAny(string name, params string[] fragments)
        {
            foreach (string fragment in fragments)
                if (name.Contains(fragment, StringComparison.Ordinal)) return true;
            return false;
        }

        private static void Def(ushort id, string name, string display, System.Action<BlockDef> init)
        {
            var d = new BlockDef { Id = id, Name = name, DisplayName = display };
            init(d);
            d.TexSide ??= d.TexTop;
            d.TexBottom ??= d.TexTop;
            d.TexFront ??= d.TexSide;
            Defs[id] = d;
            ByName[name] = id;
        }

        private static void Tex(BlockDef d, string all) { d.TexTop = d.TexSide = d.TexBottom = all; }

        private static void Ore(BlockDef d, int tier, string drop)
        {
            d.Hardness = 3f; d.Tool = ToolType.Pickaxe; d.RequiresTool = true; d.HarvestTier = tier; d.DropItem = drop;
        }

        private static void Log(BlockDef d, string tex)
        {
            d.Hardness = 2f; d.Tool = ToolType.Axe; d.Sound = "wood";
            d.TexTop = tex + "_top"; d.TexSide = tex; d.TexBottom = tex + "_top";
        }

        private static void Leaves(BlockDef d, string tex, Tint tint)
        {
            d.Layer = RenderLayer.Cutout; d.Hardness = 0.2f; d.Tool = ToolType.Hoe; d.Sound = "grass";
            d.DropItem = "stick"; d.DropChance = 0.02f; d.DropMin = 1; d.DropMax = 2;
            Tex(d, tex); d.TintTop = d.TintSide = tint;
        }

        private static void Plant(BlockDef d, string tex)
        {
            d.Layer = RenderLayer.Cross; d.Solid = false; d.Hardness = 0f; d.Replaceable = true; d.NeedsSupport = true; d.Sound = "grass";
            Tex(d, tex);
        }

        public static BlockDef Get(ushort id) => id < Defs.Length && Defs[id] != null ? Defs[id] : Defs[B.Stone];
        public static IEnumerable<BlockDef> All
        {
            get { for (int i = 0; i < Defs.Length; i++) if (Defs[i] != null) yield return Defs[i]; }
        }
        public static bool TryGet(string name, out ushort id) => ByName.TryGetValue(StripNs(name), out id);
        public static string StripNs(string s) => s.StartsWith("minecraft:") ? s.Substring(10) : s;

        public static bool IsOpaque(ushort id) => id != 0 && Get(id).IsOpaqueCube;
        public static bool IsSolid(ushort id) => id != 0 && Get(id).Solid;
        public static bool IsFluid(ushort id) => id == B.Water || id == B.Lava;
        public static bool ContainsWater(ushort id) => id == B.Water || Get(id).AquaticPlant;
        public static bool IsTargetable(ushort id) => id != 0 && !IsFluid(id) && Get(id).Name != "nether_portal";
        public static bool IsReplaceable(ushort id) => id == 0 || Get(id).Replaceable;
        /// <summary>Blocks sky light for the heightmap (leaves do in Java only partially; treat them as blocking for shade).</summary>
        public static bool BlocksSkyLight(ushort id) => id != 0 && id != B.Glass &&
            (Get(id).Layer != RenderLayer.Cross || Get(id).AquaticPlant || Get(id).Name is ("ladder" or "pointed_dripstone" or "cave_vines" or "spore_blossom" or "redstone_wire"));
    }
}
