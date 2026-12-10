using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.Rendering;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    /// <summary>Per-frame intent from touch controls / keyboard / TML's own stick.</summary>
    public struct ControlState
    {
        public float Forward, Strafe;
        public bool Jump, Sink, Sneak, Sprint;
        public bool MineHeld;        // touch hold recognized by the HUD, or desktop mining button
        public bool UseHeld;
        public bool UsePressed;      // tap to place / use
        public float LookDX, LookDY; // radians this frame
    }

    public enum Screen { None, Inventory, CraftingTable, Stonecutter, Furnace, Smithing, Trading, Storage, Enchanting, Anvil, Brewing, Creative }
    public readonly record struct VoxelChatLine(string Message, long Tick);

    /// <summary>Game state for one Terraria world's voxel dimension. Ticks at 20 Hz like Java Edition.</summary>
    public sealed partial class VoxelGame : IDisposable
    {
        public readonly PlayerEntity Player = new PlayerEntity();
        public readonly Inventory Inv = new Inventory();
        public Mob TargetMob;
        public int AttackCount { get; private set; }
        public int MinedCount { get; private set; }
        public float Daylight = 1f;          // set each frame from the Terraria clock
        private int _attackTicker = 100;     // ticks since last swing (Player.attackStrengthTicker)
        public RecipeBook Recipes;
        public Vector3 Spawn;
        public Perspective Perspective;
        public Screen Screen;
        public int StonecuttingSelection = -1;
        private int _stonecutterInput;

        public Point3? Target;
        public Point3 PlaceCell;
        public float BreakProgress;     // 0..1
        private const int DestroyDelayTicks = 5;
        private Point3? _breaking;
        private ushort _breakingBlockId;
        private ItemStack _breakingItem;
        private int _destroyTicks;
        private bool _mineStart;
        private int _destroyDelay, _useDelay;
        public int SwingTicks = -1;     // -1 = not swinging, else 0..5
        public int WaveTicks { get; private set; }
        public float EquipProgress;
        private int _lastSelected = -1;
        public string Toast;
        public int ToastTicks;
        public int DeathTicks;
        public const int DeathButtonDelay = 20;
        public string DeathMessage { get; private set; }
        public string PlayerName = "Player";
        private readonly List<VoxelChatLine> _chat = new();
        public IReadOnlyList<VoxelChatLine> Chat => _chat;
        private string _lastDamageCause = "";
        private double _accum;
        public float Partial;
        private ControlState _held;
        private bool _usePending;
        private bool _attackTapPending;
        private int _eatingTicks, _eatingSlot, _eatingItem;
        private bool _eatingRequiresHold;
        private Vector3 _targetPosition;
        public float EatingProgress => _eatingTicks == 0 ? 0f :
            1f - _eatingTicks / (float)Math.Max(1, Inv.Held.Def?.ConsumeTicks ?? 1);
        public Action<string> PlaySound;
        public Action<string, Vector3> PlaySoundAt;
        private readonly Random _rng = new Random();
        private bool _spawnSnapped;
        public bool _loadedPosition;

        public VoxelGame(long seed, string saveDir, string dataRoot = null)
        {
            _dataRoot = dataRoot;
            _dimensions[0].World = new VoxelWorld(seed, saveDir, dataRoot);
            _trades = new VillagerTrades(dataRoot);
            InitializeDimension(_dimensions[0], dataRoot);
            Player.OnDamage = (amount, cause) =>
            {
                _lastDamageCause = cause;
                if(Player.Health<=0 && cause!="void" && Inv.Held.Def?.Name=="totem_of_undying")
                {
                    Inv.ConsumeHeld();
                    Player.Health=1;
                    Player.PoisonTicks=Player.WitherTicks=Player.FireTicks=0;
                    Player.InvulnerableTicks=50;
                    Player.WaterBreathingTicks=0;
                    Toast="Totem of Undying"; ToastTicks=60;
                    PlaySoundAt?.Invoke("item.totem.use",Player.Pos);
                }
                PlaySound?.Invoke(cause == "drown" ? "hurt_drown" : "hurt");
            };
            Spawn = World.FindSpawnColumn(0, 0) ?? new Vector3(0.5f, 90, 0.5f);
            Player.Pos = Player.PrevPos = Spawn + new Vector3(0, 1, 0);
        }

        private void InitializeDimension(DimensionState state, string dataRoot)
        {
            state.Mobs.SpawnRules = new BiomeSpawnRules(dataRoot);
            state.Mobs.VillagerTick = TickVillager;
            state.World.OnFallingBlock = (x, y, z, id) => state.Entities.Entities.Add(new FallingBlockEntity(x, y, z, id));
            state.World.OnBlockDropped = (x, y, z, id) =>
            {
                Chips.Break(state.World, new Point3(x, y, z), id);
                DropBlock(x, y, z, id, null);
            };
            state.World.ContainerSignal = pos => state.Storage.TryGetValue(pos,out var contents) ? ChestSignal(contents) : 0;
            state.World.OnColumnIntegrated = column => IntegrateLandmarks(state, column);
            state.World.OnBlockReplaced = pos =>
            {
                OnStationReplaced(pos);
                OnStorageReplaced(pos);
                BreakBrewing(pos);
                if(!CommandTile(Blocks.Get(state.World.GetBlock(pos.X,pos.Y,pos.Z)).Name))
                { state.Commands.Remove(pos);state.ActiveCommands.Remove(pos); }
                if(Blocks.Get(state.World.GetBlock(pos.X,pos.Y,pos.Z)).Name is not ("spawner" or "trial_spawner"))
                    state.Spawners.Remove(pos);
            };
            state.Mobs.Entities = state.Entities;
            state.Mobs.Drop = (pos, stack) => state.Entities.SpawnItem(pos, stack);
            state.Mobs.Sound = (s, at) => PlaySoundAt?.Invoke(s, at);
            state.Mobs.WaterFeedback = MobWaterFeedback;
            state.Mobs.ApplyStatus = ApplyAdventureStatus;
            state.Mobs.CopperSorter=SortCopperChest;
            state.Mobs.Defeated = mob =>
            {
                if (mob.Kind == MobKind.EnderDragon) DefeatEndDragon(mob.Pos);
                if (mob.Kind == MobKind.EndCrystal && Vector3.DistanceSquared(Player.Pos,mob.Pos) < 6*6)
                    Player.Damage(8,"end_crystal");
            };
            state.Mobs.BlockDropped = (x, y, z, id) => DropBlock(x, y, z, id, null);
            state.Mobs.HurtPlayer = (amount, from, source) =>
            {
                if (Player.InvulnerableTicks > 0 || Player.Health <= 0) return;
                if (Player.Creative || Difficulty==VoxelDifficulty.Peaceful) return;
                float scaled = Difficulty switch
                {
                    VoxelDifficulty.Easy => Math.Min(amount,amount*.5f+1f),
                    VoxelDifficulty.Hard => amount*1.5f, _ => amount
                };
                Player.Damage(scaled, source);
                if (source == "mob:Husk") Player.HungerTicks = Math.Max(Player.HungerTicks, 140 * (int)Difficulty);
                if (source == "arrow:Stray") Player.SlownessTicks = Math.Max(Player.SlownessTicks, 600);
                // LivingEntity.knockback(0.4) away from the attacker.
                Vector3 d = Player.Pos - from; d.Y = 0;
                if (d.LengthSquared() > 1e-6f)
                {
                    d = Vector3.Normalize(d);
                    float push = .3f * (1f - Player.Equipment.KnockbackResistance);
                    Player.Vel.X = Player.Vel.X / 2f + d.X * push;
                    Player.Vel.Z = Player.Vel.Z / 2f + d.Z * push;
                    if (Player.OnGround) Player.Vel.Y = Math.Min(.4f,Player.Vel.Y/2f + push);
                }
            };
            state.Mobs.ExplodePlayer = (dmg, kb) => { Player.Damage(dmg, "explosion"); Player.Vel += kb; };
        }

        public bool SpawnReady => World.IsFinal((int)MathF.Floor(Player.Pos.X) >> 4, (int)MathF.Floor(Player.Pos.Z) >> 4);

        public void Update(double dt, ControlState c)
        {
            if (DeathTicks > 0) c = default;
            // Look is applied every frame for smoothness.
            Player.Yaw += c.LookDX;
            Player.Pitch = MathHelper.Clamp(Player.Pitch - c.LookDY, -1.55f, 1.55f);
            if (c.MineHeld && !_held.MineHeld) _mineStart = true;
            if (!c.MineHeld || Screen != Screen.None || DeathTicks > 0)
            {
                StopMining();
                _mineStart = false;
                _destroyDelay = 0;
            }
            _held = c;
            if (c.UsePressed) _usePending = true;

            World.UpdateStreaming(Player.Pos);
            _accum += Math.Min(dt, 0.25);
            int guard = 0;
            while (_accum >= 0.05 && guard++ < 5)
            {
                _accum -= 0.05;
                Tick();
            }
            Partial = (float)(_accum / 0.05);
        }

        private void Tick()
        {
            ApplyWorldRules();
            bool ready = SpawnReady;
            if (!ready)
            {
                // Hold the player in place until the ground under them exists.
                Player.PrevPos = Player.Pos;
                return;
            }

            if (!_spawnSnapped)
            {
                _spawnSnapped = true;
                int x = (int)MathF.Floor(Player.Pos.X), z = (int)MathF.Floor(Player.Pos.Z);
                if (!_loadedPosition)
                {
                    int y = VoxelWorld.Height - 1;
                    while (y > 0 && !Blocks.IsSolid(World.GetBlock(x, y, z))) y--;
                    Player.Pos.Y = Player.PrevPos.Y = y + 1.01f;
                    Spawn = Player.Pos;
                }
            }

            World.Tick();
            if (DeathTicks == 0 && TickPortal()) return;
            if (Screen == Screen.Trading && (TradingVillager == null || TradingVillager.Dead ||
                Vector3.DistanceSquared(TradingVillager.Pos, Player.Pos) > 36f)) CloseScreen();
            TickFurnaces();
            TickBrewing();
            TickSpawners();
            TickConstructs();
            TickSwitches();
            ReleaseButtons();
            TickCommandBlocks();
            WaterParticles.Tick(World);

            if (DeathTicks > 0)
            {
                if (DeathTicks <= DeathButtonDelay) DeathTicks++;
                Entities.Tick(World);
                Mobs.Tick(World, Player);
                return;
            }

            var input = new MoveInput();
            if (Screen == Screen.None)
            {
                input.Forward = _held.Forward;
                input.Strafe = _held.Strafe;
                input.Jump = _held.Jump;
                input.Sink = _held.Sink;
                input.Sneak = _held.Sneak;
                input.Sprint = _held.Sprint;
            }
            bool wasInWater = Player.InWater;
            Vector3 entryVelocity = Player.Vel;
            Player.LeatherProtected = Array.Exists(Inv.Armor, armor => armor.Def?.Name.StartsWith("leather_", StringComparison.Ordinal) == true);
            Player.LeatherBoots = Inv.Armor[3].Def?.Name == "leather_boots";
            Player.RespirationLevel=Inv.Armor[0].Level(Enchantment.Respiration);
            Player.FeatherFallingLevel=Inv.Armor[3].Level(Enchantment.FeatherFalling);
            Player.SwiftSneakLevel=Inv.Armor[2].Level(Enchantment.SwiftSneak);
            Player.ProtectionLevel=0;
            foreach(var armor in Inv.Armor) Player.ProtectionLevel+=armor.Level(Enchantment.Protection);
            Player.CanGlide=Inv.Armor[1].Def?.Name=="elytra" && Inv.Armor[1].Damage<431;
            Player.Tick(World, input);
            TickRiddenGhast();
            if(Player.Gliding&&World.TickCount%20==0) Inv.Armor[1].Damage++;
            TickConduit();
            TickFrostWalker();
            PlayerWaterFeedback(wasInWater, entryVelocity);
            if (OpenStoragePosition is Point3 box && Screen == Screen.Storage &&
                Vector3.DistanceSquared(box.ToVector3() + new Vector3(0.5f), Player.Pos) > 36f)
                CloseScreen();
            Chips.Tick(World);
            TickProgression();
            TickRaids();
            TickSculk();
            if (Mode!=VoxelMode.Creative && !Player.Flying && Player.Health > 0f && Difficulty!=VoxelDifficulty.Peaceful) Player.Food.Tick(Player);
            if (Player.Pos.Y < -40) Player.Damage(4f, "void");
            if (Player.Health <= 0f) { Die(); return; }

            Entities.Tick(World);
            Mobs.SkyDarken = (int)((1f - Daylight) * 11f);
            Mobs.HeldItem = Inv.Held.IsEmpty ? 0 : Inv.Held.Id;
            Mobs.PlayerWearsGold = Array.Exists(Inv.Armor, armor => armor.Def?.Name.StartsWith("golden_", StringComparison.Ordinal) == true);
            Mobs.PlayerWearsPumpkin = Inv.Armor[0].Def?.Name == "carved_pumpkin";
            Mobs.Tick(World, Player);
            if (Player.Health <= 0f) { Die(); return; }
            if (_attackTicker < 1000) _attackTicker++;
            PickupItems();

            if (Inv.Selected != _lastSelected)
            {
                _lastSelected = Inv.Selected;
                EquipProgress = 1f;
                ShowHeldName();
            }
            EquipProgress = Math.Max(0f, EquipProgress - 0.4f);
            if (ToastTicks > 0) ToastTicks--;
            if (WaveTicks > 0) WaveTicks--;
            if (SwingTicks >= 0 && ++SwingTicks >= 6) SwingTicks = -1;

            UpdateTarget();
            TickArchaeology();
            if (_held.UseHeld && !_held.MineHeld && Screen == Screen.None) BeginEating(true);
            TickEating();
            TickBow();
            if (Screen == Screen.None)
            {
                if (TargetMob != null && _attackTapPending)
                {
                    // Entity attacks are authorized ONLY by Hud.OnRelease after a short tap.
                    // TML controlUseTile/controlUseItem and all held inputs cannot attack mobs.
                    if (!InteractWithMob(TargetMob)) AttackMob(TargetMob);
                    _attackTapPending = false;
                    _usePending = false;
                    StopMining();
                }
                else
                {
                    Mining();
                    if (_useDelay > 0) _useDelay--;
                    if (_usePending && _useDelay == 0)
                    {
                        Use();
                        _useDelay = 4;
                    }
                }
            }
            else StopMining();
            _usePending = false;
            _attackTapPending = false;
        }

        public void SelectHotbar(int slot)
        {
            Inv.Selected = slot;
            ShowHeldName();
        }

        private void ShowHeldName()
        {
            Toast = Inv.Held.IsEmpty ? null : Potions.IsBottle(Inv.Held.Def?.Name)
                ? Potions.DisplayName(Inv.Held.Payload) : Inv.Held.Def?.DisplayName;
            ToastTicks = Toast == null ? 0 : 40;
        }

        public void QueueUse() => _usePending = true;
        public void QueueAttackTap() => _attackTapPending = true;

        public float SwingProgress(float partial) => SwingTicks < 0 ? 0f : (SwingTicks + partial) / 6f;

        public void Wave()
        {
            WaveTicks = 35;
            StartSwing();
        }

        private void StartSwing()
        {
            if (SwingTicks < 0 || SwingTicks >= 3) SwingTicks = 0;
        }

        private void UpdateTarget()
        {
            Vector3 eye = Player.Pos + new Vector3(0, Player.EyeHeight, 0);
            if (World.Raycast(eye, Player.Look, 4.5f, out var hit, out var place, out float blockDist, Inv.Held.Def?.Name is ("bucket" or "glass_bottle")))
            {
                Target = hit;
                PlaceCell = place;
                _targetPosition = eye + Player.Look * blockDist;
            }
            else Target = null;

            // Entity interaction range 3 (Java), closer than the block.
            TargetMob = null;
            float best = 3f;
            foreach (var m in Mobs.Mobs)
            {
                if (m.Dead) continue;
                float t = m.RayHit(eye, Player.Look, best);
                if (t >= 0 && t < best && t < blockDist) { best = t; TargetMob = m; }
            }
            if (TargetMob != null) Target = null;
        }

        /// <summary>Ticks for a full-strength attack: 20 / attack speed (Player.getCurrentItemAttackStrengthDelay).</summary>
        private float AttackDelay() => 20f / (Inv.Held.Def?.AttackSpeed ?? 4f);

        private void AttackMob(Mob m)
        {
            _eatingTicks = 0;
            AttackCount++;
            // Player.attack: damage scaled by charge (0.2 + c^2 * 0.8), crits x1.5 while falling, sprint knockback.
            float charge = MathHelper.Clamp((_attackTicker + 0.5f) / AttackDelay(), 0f, 1f);
            float dmg = (Inv.Held.Def?.AttackDamage ?? 1f) * (0.2f + charge * charge * 0.8f);
            bool crit = charge > 0.9f && Player.FallDistance > 0f && !Player.OnGround && !Player.InWater && !Player.Sprinting;
            if (crit) dmg *= 1.5f;
            dmg=Math.Max(0f,dmg+3f*Player.PotionLevel(PotionKind.Strength)-4f*Player.PotionLevel(PotionKind.Weakness));
            int sharpness=Inv.Held.Level(Enchantment.Sharpness);
            if(sharpness>0) dmg+=(.5f*sharpness+.5f)*charge;
            float kb = 0.4f+.42f*Inv.Held.Level(Enchantment.Knockback) + (Player.Sprinting && charge > 0.9f ? 0.5f : 0f);
            _attackTicker = 0;
            StartSwing();
            m.PlayerCredit=100;
            m.Looting=Inv.Held.Level(Enchantment.Looting);
            if (Mobs.Hurt(m, dmg, Player.Pos, kb))
            {
                Mobs.OwnerTarget = m;
                int aspect=Inv.Held.Level(Enchantment.FireAspect);
                if(aspect>0) m.FireTicks=Math.Max(m.FireTicks,aspect*80);
                if(m.Kind==MobKind.Villager)
                    foreach(var villager in Mobs.Mobs)
                        if(villager.Kind==MobKind.Villager&&!villager.Dead&&Vector3.DistanceSquared(villager.Pos,m.Pos)<256)
                            villager.Reputation=Math.Max(-100,villager.Reputation-15);
                if (m.Dead) GrantKillExperience(m);
                if (Player.Sprinting && charge > 0.9f) { Player.Vel.X *= 0.6f; Player.Vel.Z *= 0.6f; Player.Sprinting = false; }
                var d = Inv.Held.Def;
                if (d != null && d.Durability > 0 && Inv.DamageHeld(d.Tool == ToolType.Sword ? 1 : 2)) PlaySound?.Invoke("break_tool");
                PlaySound?.Invoke(crit ? "crit" : charge > 0.9f ? "attack" : "attack_weak");
            }
        }

        private void StopMining()
        {
            if (_breaking.HasValue) _attackTicker = 0;
            _breaking = null;
            _destroyTicks = 0;
            BreakProgress = 0f;
        }

        private void Mining()
        {
            if (Mode==VoxelMode.Adventure) { StopMining(); return; }
            bool starting = _mineStart;
            _mineStart = false;
            if (!_held.MineHeld || !Target.HasValue) { StopMining(); return; }
            if (_destroyDelay > 0) { _destroyDelay--; return; }
            Point3 t = Target.Value;
            ushort id = World.GetBlock(t.X, t.Y, t.Z);
            if (id == B.Air) { StopMining(); return; }
            BlockDef def = Blocks.Get(id);
            ItemStack held = Inv.Held;
            ItemDef tool = held.Def;
            float progress = Items.DestroyProgressPerTick(def,tool,Player.OnGround,Player.HeadInWater&&Inv.Armor[0].Level(Enchantment.AquaAffinity)==0);
            if (Player.MiningFatigueTicks > 0) progress *= .10f;
            progress*=1f+.2f*Player.PotionLevel(PotionKind.Haste);
            int efficiency=held.Level(Enchantment.Efficiency);
            if(efficiency>0&&tool!=null&&def.Tool==tool.Tool&&tool.Speed>1f)
                progress *= (tool.Speed+efficiency*efficiency+1f)/tool.Speed;
            if (Mode==VoxelMode.Creative) progress=1f;
            bool newTarget = !_breaking.HasValue || !_breaking.Value.Equals(t) || _breakingBlockId != id ||
                _breakingItem.Id != held.Id || _breakingItem.Damage != held.Damage;
            if (newTarget || SwingTicks < 0) StartSwing();
            if (newTarget)
            {
                _breaking = t;
                _breakingBlockId = id;
                _breakingItem = held;
                _destroyTicks = 0;
                BreakProgress = 0f;
                // Continuing the hold onto a new block starts it on this tick and damages it on the next.
                if (!starting && progress < 1f) return;
            }
            bool instant = newTarget && progress >= 1f;
            if (progress > 0f && (instant || _destroyTicks % 2 == 0))
                Chips.Hit(World, t, PlaceCell, _targetPosition, id);
            if (!instant && _destroyTicks++ % 4 == 0) PlaySound?.Invoke("hit:" + def.Sound);
            BreakProgress += progress;
            if (BreakProgress < 1f) return;

            StopMining();
            ushort replacement = B.Air;
            bool silk=held.Level(Enchantment.SilkTouch)>0;
            if (def.Name == "ice" && !InNether && !silk)
            {
                ushort below = World.GetBlock(t.X, t.Y - 1, t.Z);
                if (Blocks.IsSolid(below) || Blocks.IsFluid(below)) replacement = B.Water;
            }
            int packedBox = def.ShulkerBox ? PackShulker(t) : 0;
            byte brokenMeta = World.GetMeta(t.X,t.Y,t.Z);
            if (!World.SetBlock(t.X, t.Y, t.Z, replacement)) return;
            Chips.Break(World, t, id, brokenMeta);
            MakeSculkNoise(t.ToVector3()+new Vector3(.5f));
            if(!silk&&Mode!=VoxelMode.Creative) GrantMiningExperience(def, tool, t);
            MinedCount++;
            if (packedBox != 0)
                Entities.SpawnItem(t.ToVector3()+new Vector3(.5f),new ItemStack(id,1,payload:packedBox));
            else if (Mode!=VoxelMode.Creative) DropBlock(t.X, t.Y, t.Z, id, tool, held);
            if (Mode!=VoxelMode.Creative && tool != null && tool.Durability > 0 && def.Hardness > 0f && Inv.DamageHeld())
                PlaySound?.Invoke("break_tool");
            PlaySound?.Invoke("dig:" + def.Sound);
            _destroyDelay = instant ? 0 : DestroyDelayTicks;
        }

        private void DropBlock(int x, int y, int z, ushort id, ItemDef tool,ItemStack enchanted=default)
        {
            BlockDef def = Blocks.Get(id);
            bool silk=enchanted.Level(Enchantment.SilkTouch)>0&&def.Solid&&Items.Get(id)!=null&&Items.CanHarvest(def,tool);
            if (def.DropsNothing&&!silk) return;
            if ((def.Name is "seagrass" or "tall_seagrass") && tool?.Name != "shears") return;
            if (tool != null || def.RequiresTool)
                if (!Items.CanHarvest(def, tool)) return;
            if (!silk && _rng.NextDouble() > def.DropChance) return;
            int itemId = silk ? id : def.DropItem != null ? Items.IdOf(def.DropItem) : Items.Get(id) != null ? id : 0;
            if (itemId == 0) return;
            int count = silk?1:def.DropMin + (def.DropMax > def.DropMin ? _rng.Next(def.DropMax - def.DropMin + 1) : 0);
            int fortune=enchanted.Level(Enchantment.Fortune);
            if(fortune>0&&def.DropItem!=null&&def.Name.EndsWith("_ore",StringComparison.Ordinal))
                count*=Math.Max(1,_rng.Next(fortune+2));
            if (def.Name=="gravel" && !silk)
            {
                float odds=fortune switch { >=3=>1f,2=>.25f,1=>.142857f,_=>.10f };
                if (_rng.NextSingle()<odds) { itemId=Items.IdOf("flint"); count=1; }
            }
            if (count <= 0) return;
            Entities.SpawnItem(new Vector3(x + 0.5f, y + 0.25f, z + 0.5f), new ItemStack(itemId, count));
        }

        private void Use()
        {
            if (TargetMob != null && InteractWithMob(TargetMob)) return;
            if (Target is Point3 cell && !Player.Sneaking)
            {
                ushort block = World.GetBlock(cell.X, cell.Y, cell.Z);
                if (!InEnd && Inv.Held.Def?.Name == "flint_and_steel" && TryLightPortal(PlaceCell)) { StartSwing(); return; }
                if(TryUseHive(cell,block)||TryBeacon(cell,block)||TryCircuitUse(cell,block)||TryUseSpawnerOrVault(cell,block)||TryHingedBlock(cell,block)||TryEndCrystal(cell,block)||TryEndPortalItem(cell,block)||TryUseMarineItem(cell,block)||FillGlassBottle(cell,block)||TryUseBucket(cell,block)) return;
                if (DimensionIndex == 0 && Blocks.Get(block).Name.EndsWith("_bed", StringComparison.Ordinal))
                {
                    Spawn = cell.ToVector3() + new Vector3(0.5f, 1, 0.5f);
                    InsomniaTicks=0;
                    Toast = "Respawn point set"; ToastTicks = 40;
                    return;
                }
                if (Blocks.Get(block).Name == "smithing_table")
                {
                    Screen = Screen.Smithing;
                    _eatingTicks = 0;
                    StartSwing();
                    return;
                }
                if (OpenStorage(cell, block) || OpenBrewing(cell,block) || OpenFurnace(cell, block) || OpenEnchanting(cell,Blocks.Get(block).Name)) return;
                if (block == B.CraftingTable || Blocks.Get(block).Name == "stonecutter")
                {
                    _eatingTicks = 0;
                    Screen = block == B.CraftingTable ? Screen.CraftingTable : Screen.Stonecutter;
                    StonecuttingSelection = -1;
                    StartSwing();
                    return;
                }
            }
            ItemStack held = Inv.Held;
            ItemDef d = held.Def;
            if (d?.Name=="wind_charge"&&UseWindCharge()) return;
            if (Potions.IsBottle(d?.Name) && UsePotion()) return;
            if (d?.Name == "crossbow" && TryFireCrossbow()) return;
            if (d?.Name == "ominous_bottle" && TryDrinkOmen()) return;
            if (d?.Name == "ender_pearl" && TryThrowPearl()) return;
            if (d?.Name == "ender_eye" && PointToStronghold()) return;
            if (!_held.MineHeld && BeginEating(false)) return;
            if (Mode==VoxelMode.Adventure || Target is not Point3 t || d == null || !d.IsBlock) return;
            ushort targetId = World.GetBlock(t.X, t.Y, t.Z);

            Point3 p = PlaceCell;
            // Placing into a replaceable block (grass, water) replaces it, like Java.
            if (Blocks.Get(targetId).Replaceable && !Blocks.IsFluid(targetId) &&
                !(d.Name == "snow" && Blocks.Get(targetId).Name == "snow" && World.GetMeta(t.X,t.Y,t.Z) == 7)) p = t;
            ushort existing = World.GetBlock(p.X, p.Y, p.Z);
            if (TryStackSnow(t, d, targetId)) return;
            if (!Blocks.IsReplaceable(existing) || (uint)p.Y >= VoxelWorld.Height) return;
            BlockDef bd = Blocks.Get(d.PlacesBlock);
            if (!Java26Registries.IsGameplayItem(bd.Name)&&!(Mode==VoxelMode.Creative&&CheatsEnabled&&CommandTile(bd.Name))) return;
            if (bd.Solid && Player.Intersects(p)) return;
            if (bd.Solid && Mobs.IntersectsBlock(p)) return;
            ushort support = World.GetBlock(p.X, p.Y - 1, p.Z);
            if (bd.AquaticPlant)
            {
                if (existing != B.Water || World.GetFluidLevel(p.X, p.Y, p.Z) != 0 ||
                    !VoxelWorld.SupportsWaterPlant(bd.Name, support)) return;
            }
            else if (bd.NeedsSupport && !Blocks.IsSolid(support) && d.PlacesBlock != B.SugarCane && d.PlacesBlock != B.Cactus) return;

            ushort placed = d.PlacesBlock;
            if (placed == B.Furnace || placed == B.CraftingTable)
            {
                // nothing directional stored yet; front texture faces north
            }
            byte orientation=bd.RuntimeDevice || bd.StorageBox ?(byte)((int)MathF.Round(Player.Yaw/MathHelper.PiOver2)&3):(byte)0;
            if (bd.StorageBox) orientation=(byte)((orientation+2)&3);
            if (bd.ShulkerBox)
                orientation = p.Y < t.Y ? (byte)1 : p.X > t.X ? (byte)2 : p.X < t.X ? (byte)3 :
                    p.Z > t.Z ? (byte)4 : p.Z < t.Z ? (byte)5 : (byte)0;
            if (bd.Stairs || bd.Slab)
            {
                orientation = bd.Stairs ? (byte)((int)MathF.Round(Player.Yaw / MathHelper.PiOver2) & 3) : (byte)0;
                if (Target is Point3 anchor && (p.Y < anchor.Y ||
                    p.Y == anchor.Y && _targetPosition.Y - p.Y > .5f)) orientation |= 4;
            }
            if (!World.SetBlock(p.X,p.Y,p.Z,placed,orientation)) return;
            if (bd.ShulkerBox && PackedShulkers.TryGetValue(Inv.Held.Payload,out var contents))
            {
                State.Storage[p] = (ItemStack[])contents.Clone();
                if (Mode!=VoxelMode.Creative) PackedShulkers.Remove(Inv.Held.Payload);
            }
            TryConstruct(p,placed);
            if (Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
            StartSwing();
            PlaySound?.Invoke("place:" + bd.Sound);
        }

        private bool TryStackSnow(Point3 target, ItemDef item, ushort block)
        {
            if (item.Name != "snow" || Blocks.Get(block).Name != "snow") return false;
            int layers = World.GetMeta(target.X, target.Y, target.Z) & 7;
            if (layers >= 7) return false;
            World.SetBlock(target.X, target.Y, target.Z, block, (byte)(layers + 1));
            Inv.ConsumeHeld();
            PlaySound?.Invoke("place:snow");
            return true;
        }

        private bool TryUseBucket(Point3 cell, ushort block)
        {
            string item = Inv.Held.Def?.Name;
            if (!Blocks.TryGet("powder_snow", out ushort powder)) return false;
            if (item == "bucket" && (block == powder || Blocks.IsFluid(block) && World.GetMeta(cell.X, cell.Y, cell.Z) == 0))
            {
                if (!World.SetBlock(cell.X, cell.Y, cell.Z, B.Air)) return false;
                ReplaceHeldBucket(block == powder ? "powder_snow_bucket" : block == B.Lava ? "lava_bucket" : "water_bucket");
                return true;
            }
            if (item != "powder_snow_bucket" && item != "water_bucket" && item != "lava_bucket") return false;
            var p = PlaceCell;
            if (!Blocks.IsReplaceable(World.GetBlock(p.X, p.Y, p.Z))) return false;
            ushort placed = item == "powder_snow_bucket" ? powder : item == "water_bucket" ? B.Water : B.Lava;
            if (!(InNether && placed == B.Water) && !World.SetBlock(p.X, p.Y, p.Z, placed)) return false;
            ReplaceHeldBucket("bucket");
            PlaySoundAt?.Invoke(placed == B.Lava ? "item.bucket.empty_lava" : "item.bucket.empty", Player.Pos);
            return true;
        }

        private void ReplaceHeldBucket(string name)
        {
            int item = Items.IdOf(name);
            if (item == 0) return;
            if (Inv.Held.Count == 1) Inv.Slots[Inv.Selected] = new ItemStack(item, 1);
            else
            {
                Inv.ConsumeHeld();
                if (Inv.Add(item, 1) > 0) Entities.SpawnItem(Player.Pos, new ItemStack(item, 1));
            }
        }

        private bool BeginEating(bool requireHold)
        {
            ItemStack held = Inv.Held;
            if (held.IsEmpty || !Player.Food.CanEat(held.Def)) return false;
            if (_eatingTicks > 0) return true;
            _eatingTicks = held.Def.ConsumeTicks;
            _eatingItem = held.Id;
            _eatingSlot = Inv.Selected;
            _eatingRequiresHold = requireHold;
            return true;
        }

        private void TickEating()
        {
            if (_eatingTicks == 0) return;
            ItemStack held = Inv.Held;
            if (_held.MineHeld || (_eatingRequiresHold && !_held.UseHeld) || Screen != Screen.None || Inv.Selected != _eatingSlot ||
                held.IsEmpty || held.Id != _eatingItem)
            {
                _eatingTicks = 0;
                return;
            }
            if (--_eatingTicks > 0)
            {
                int elapsed = held.Def.ConsumeTicks - _eatingTicks;
                if (elapsed >= 8 && elapsed % 5 == 0) PlaySound?.Invoke("eat");
                return;
            }
            ItemDef item = held.Def;
            Player.Food.Eat(item);
            Inv.ConsumeHeld();
            if (item.ConsumeRemainder != null && Items.TryGet(item.ConsumeRemainder, out int remainder))
            {
                if (Inv.Held.IsEmpty) Inv.Slots[Inv.Selected] = new ItemStack(remainder, 1);
                else if (Inv.Add(remainder, 1) > 0)
                    Entities.SpawnItem(Player.Pos + new Vector3(0, 1f, 0), new ItemStack(remainder, 1));
            }
            PlaySound?.Invoke("eat");
        }

        private void PickupItems()
        {
            Vector3 p = Player.Pos;
            foreach (var e in Entities.Entities)
            {
                if (e is ArrowEntity { Removed:false, Stuck:true, RecoverableItem:>0 } arrow &&
                    Vector3.DistanceSquared(p+Vector3.UnitY*.5f,arrow.Pos)<1.15f*1.15f &&
                    Inv.Add(arrow.RecoverableItem,1)==0)
                {
                    arrow.Removed=true;
                    PlaySound?.Invoke("pop");
                }
                if (e is not ItemEntity ie || ie.Removed || ie.PickupDelay > 0) continue;
                Vector3 d = ie.Pos - p;
                if (Math.Abs(d.X) > 1.3f || Math.Abs(d.Z) > 1.3f || d.Y < -0.5f || d.Y > 2.3f) continue;
                int left = Inv.Add(ie.Stack);
                if (left != ie.Stack.Count) PlaySound?.Invoke("pop");
                if (left <= 0) ie.Removed = true;
                else ie.Stack.Count = left;
            }
        }

        private void Die()
        {
            StopMining();
            _eatingTicks = 0;
            _usePending = _attackTapPending = _mineStart = false;
            DeathTicks = 1;
            Screen = Screen.None;
            SpawnExperience(Player.Pos + Vector3.UnitY, Math.Min(100, ExperienceLevel().Level * 7));
            ExperiencePoints = 0;
            Drop(Inv.Slots);
            Drop(Inv.Armor);
            Drop(Inv.Craft);
            if (!Inv.Cursor.IsEmpty)
            {
                Entities.SpawnItem(Player.Pos + Vector3.UnitY, Inv.Cursor);
                Inv.Cursor = ItemStack.Empty;
            }
            DeathMessage = _lastDamageCause switch
            {
                "drown" => $"{PlayerName} drowned",
                "lightning" => $"{PlayerName} was struck by lightning",
                "ender_pearl" => $"{PlayerName} hit the ground too hard",
                "lava" => $"{PlayerName} tried to swim in lava",
                "fall" => $"{PlayerName} fell from a high place",
                "void" => $"{PlayerName} fell out of the world",
                "starve" => $"{PlayerName} starved to death",
                "freeze" => $"{PlayerName} froze to death",
                "fire" => $"{PlayerName} burned to death",
                "explosion" => $"{PlayerName} was blown up by Creeper",
                var s when s.StartsWith("arrow:", StringComparison.Ordinal) => $"{PlayerName} was shot by {s.Substring(6)}",
                var s when s.StartsWith("mob:", StringComparison.Ordinal) => $"{PlayerName} was slain by {s.Substring(4)}",
                _ => $"{PlayerName} died"
            };
            AddChat(DeathMessage);

            void Drop(ItemStack[] stacks)
            {
                for (int i = 0; i < stacks.Length; i++)
                {
                    if (stacks[i].IsEmpty) continue;
                    Entities.SpawnItem(Player.Pos + Vector3.UnitY, stacks[i]);
                    stacks[i] = ItemStack.Empty;
                }
            }
        }

        public void RestoreDeath(string message)
        {
            Player.Health = 0;
            DeathTicks = 1;
            DeathMessage = message;
            Screen = Screen.None;
            if (!string.IsNullOrEmpty(message)) AddChat(message);
        }

        public void AddChat(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (_chat.Count >= 100) _chat.RemoveAt(0);
            _chat.Add(new VoxelChatLine(message, World.TickCount));
        }

        public void Respawn()
        {
            if (DeathTicks <= DeathButtonDelay) return;
            DeathTicks = 0;
            DeathMessage = null;
            Player.Health = Player.MaxHealth;
            Player.Food.Restore(FoodData.MaxLevel, 5f, 0f, 0);
            Player.Air = PlayerEntity.MaxAir;
            Player.Vel = Vector3.Zero;
            Player.FallDistance = 0;
            Player.HurtTime = 0;
            Player.InvulnerableTicks = 20;
            Player.HungerTicks = Player.SlownessTicks = 0;
            Player.FreezeTicks = Player.FireTicks = 0;
            if (DimensionIndex != 0) SwitchDimension(0, Spawn, false);
            Player.Pos = Player.PrevPos = Spawn + new Vector3(0, 1, 0);
            int sy = World.HeightAt((int)MathF.Floor(Spawn.X), (int)MathF.Floor(Spawn.Z));
            if (sy > 0) Player.Pos.Y = Player.PrevPos.Y = sy + 0.01f;
        }

        // ------------------------------------------------------------- crafting UI helpers

        public int GridSize => Screen == Screen.CraftingTable ? 3 : 2;

        public ItemStack[] GridArray()
        {
            int n = GridSize;
            var g = new ItemStack[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                g[y * n + x] = Inv.Craft[y * 3 + x];
            return g;
        }

        public IReadOnlyList<StonecuttingRecipe> Stonecuts()
        {
            int id = Inv.Craft[0].IsEmpty ? 0 : Inv.Craft[0].Id;
            if (_stonecutterInput != id)
            {
                _stonecutterInput = id;
                StonecuttingSelection = -1;
            }
            return Recipes?.StonecutsFor(id) ?? Array.Empty<StonecuttingRecipe>();
        }

        public ItemStack StonecutResult()
        {
            var options = Stonecuts();
            if (StonecuttingSelection < 0 || StonecuttingSelection >= options.Count) return ItemStack.Empty;
            var recipe = options[StonecuttingSelection];
            return new ItemStack(recipe.ResultId, recipe.ResultCount);
        }

        private void TakeStonecutResult(bool maximum, bool toInventory)
        {
            var output = StonecutResult();
            if (output.IsEmpty) return;
            if (!toInventory && !Inv.Cursor.IsEmpty && !Inventory.Same(output, Inv.Cursor)) return;
            int space = toInventory ? Inv.SpaceFor(output.Id) : output.Def.MaxStack - Inv.Cursor.Count;
            int batches = Math.Min(Inv.Craft[0].Count, space / output.Count);
            if (!maximum) batches = Math.Min(batches, 1);
            if (batches <= 0) return;
            if (toInventory) Inv.Add(output.Id, output.Count * batches);
            else Inv.Cursor = new ItemStack(output.Id, Inv.Cursor.Count + output.Count * batches);
            Inv.Craft[0].Count -= batches;
            if (Inv.Craft[0].Count == 0) Inv.Craft[0] = ItemStack.Empty;
            PlaySound?.Invoke("craft");
        }

        public Recipe CurrentRecipe() => Screen is Screen.Stonecutter or Screen.Furnace or Screen.Smithing or Screen.Trading
            ? null : Recipes?.Match(GridArray(), GridSize, GridSize);

        public bool FillCraftGrid(Recipe recipe, bool preview = false)
        {
            int size = GridSize;
            if (recipe == null || !recipe.Fits(size) || !Inv.Cursor.IsEmpty) return false;
            var slots = (ItemStack[])Inv.Slots.Clone();
            var craft = (ItemStack[])Inv.Craft.Clone();
            var ingredients = new List<(int index, HashSet<int> ids)>();
            for (int row = 0; row < size; row++)
            for (int col = 0; col < size; col++)
            {
                int index = row * 3 + col;
                HashSet<int> ids = null;
                if (recipe.Shapeless != null)
                {
                    int key = row * size + col;
                    if (key < recipe.Shapeless.Count) ids = recipe.Shapeless[key];
                }
                else if (row < recipe.Height && col < recipe.Width) ids = recipe.Pattern[row * recipe.Width + col];
                if (ids == null)
                {
                    if (!craft[index].IsEmpty) return false;
                }
                else ingredients.Add((index, ids));
            }
            var units = new List<int>();
            for (int slot = 0; slot < slots.Length; slot++)
                for (int unit = 0; unit < Math.Min(slots[slot].Count, ingredients.Count); unit++)
                    if (!slots[slot].IsEmpty) units.Add(slot);
            var owner = new int[units.Count];
            Array.Fill(owner, -1);
            for (int i = 0; i < ingredients.Count; i++)
                if (!MatchIngredient(i, new bool[units.Count])) return false;
            if (preview) return true;
            for (int u = 0; u < units.Count; u++)
            {
                if (owner[u] < 0) continue;
                int slot = units[u], dest = ingredients[owner[u]].index;
                ItemStack source = slots[slot];
                craft[dest] = source.WithCount(craft[dest].Count + 1);
                slots[slot] = source.WithCount(source.Count - 1);
            }
            slots.CopyTo(Inv.Slots, 0);
            craft.CopyTo(Inv.Craft, 0);
            return true;

            bool MatchIngredient(int index, bool[] visited)
            {
                var ingredient = ingredients[index];
                ItemStack existing = craft[ingredient.index];
                if (!existing.IsEmpty && existing.Count >= (existing.Def?.MaxStack ?? 1)) return false;
                for (int u = 0; u < units.Count; u++)
                {
                    ItemStack source = slots[units[u]];
                    if (visited[u] || !ingredient.ids.Contains(source.Id) ||
                        (!existing.IsEmpty && (existing.Id != source.Id || existing.Damage != source.Damage))) continue;
                    visited[u] = true;
                    if (owner[u] >= 0 && !MatchIngredient(owner[u], visited)) continue;
                    owner[u] = index;
                    return true;
                }
                return false;
            }
        }

        public void TakeCraftResult(bool maximum = false, bool toInventory = false)
        {
            if(Screen==Screen.Anvil) { TakeAnvilResult(toInventory); return; }
            if (Screen == Screen.Stonecutter) { TakeStonecutResult(maximum, toInventory); return; }
            if (Screen == Screen.Furnace) { TakeFurnaceResult(toInventory); return; }
            if (Screen == Screen.Smithing)
            {
                var result = SmithingResult();
                if (result.IsEmpty) return;
                if (toInventory && Inv.SpaceFor(result) < result.Count) return;
                if (!toInventory && !Inv.Cursor.IsEmpty) return;
                if (toInventory) Inv.Add(result);
                else Inv.Cursor = result;
                for (int slot = 0; slot < 3; slot++)
                    if (--Inv.Craft[slot].Count == 0) Inv.Craft[slot] = ItemStack.Empty;
                PlaySoundAt?.Invoke("block.smithing_table.use", Player.Pos);
                return;
            }
            Recipe r = CurrentRecipe();
            if (r == null) return;
            ItemDef rd = Items.Get(r.ResultId);
            if (rd == null || r.ResultCount <= 0) return;
            int batches = maximum ? int.MaxValue : 1;
            int n = GridSize;
            int resultDamage = 0;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                ItemStack ingredient = Inv.Craft[y * 3 + x];
                if (!ingredient.IsEmpty) batches = Math.Min(batches, ingredient.Count);
                if (r.Transmute && !ingredient.IsEmpty && r.Shapeless[0].Contains(ingredient.Id))
                    resultDamage = ingredient.Damage;
            }
            if (!toInventory && !Inv.Cursor.IsEmpty && (Inv.Cursor.Id != r.ResultId || Inv.Cursor.Damage != resultDamage)) return;
            int space = toInventory ? Inv.SpaceFor(r.ResultId, resultDamage) : rd.MaxStack - Inv.Cursor.Count;
            batches = Math.Min(batches, space / r.ResultCount);
            if (batches <= 0) return;

            if (toInventory) Inv.Add(r.ResultId, batches * r.ResultCount, resultDamage);
            else if (Inv.Cursor.IsEmpty) Inv.Cursor = new ItemStack(r.ResultId, batches * r.ResultCount, resultDamage);
            else Inv.Cursor.Count += batches * r.ResultCount;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                ref ItemStack ingredient = ref Inv.Craft[y * 3 + x];
                if (ingredient.IsEmpty) continue;
                int remainder = CraftRemainder(ingredient.Def?.Name);
                ingredient.Count -= batches;
                if (ingredient.Count == 0) ingredient = ItemStack.Empty;
                if (remainder != 0) ReturnRemainder(ref ingredient, remainder, batches);
            }
            PlaySound?.Invoke("craft");
        }

        public ItemStack SmithingResult()
        {
            var recipe = Recipes?.Smithing(Inv.Craft);
            return recipe == null ? ItemStack.Empty : new ItemStack(recipe.ResultId, 1, Inv.Craft[1].Damage, Inv.Craft[1].Effects);
        }

        private static int CraftRemainder(string name) => name switch
        {
            "milk_bucket" or "water_bucket" or "lava_bucket" => Items.IdOf("bucket"),
            "honey_bottle" => Items.IdOf("glass_bottle"),
            _ => 0
        };

        private void ReturnRemainder(ref ItemStack slot, int id, int count)
        {
            var remainder = new ItemStack(id, count);
            if (slot.IsEmpty) Inventory.MoveTo(ref remainder, ref slot, count);
            if (remainder.IsEmpty) return;
            int left = Inv.Add(remainder.Id, remainder.Count);
            if (left > 0) Entities.SpawnItem(Player.Pos + Vector3.UnitY, new ItemStack(id, left));
        }

        public void CloseScreen()
        {
            _enchantPosition=null;
            TradingVillager = null;
            for (int i = 0; i < 9; i++)
            {
                if (Inv.Craft[i].IsEmpty) continue;
                int left = Inv.Add(Inv.Craft[i]);
                if (left > 0) Entities.SpawnItem(Player.Pos + new Vector3(0, 1.2f, 0), Inv.Craft[i].WithCount(left));
                Inv.Craft[i] = ItemStack.Empty;
            }
            if (!Inv.Cursor.IsEmpty)
            {
                int left = Inv.Add(Inv.Cursor);
                if (left > 0) Entities.SpawnItem(Player.Pos + new Vector3(0, 1.2f, 0), Inv.Cursor.WithCount(left));
                Inv.Cursor = ItemStack.Empty;
            }
            OpenFurnacePosition = null;
            BrewingPosition = null;
            CloseStorage();
            Screen = Screen.None;
        }

        public void Dispose()
        {
            foreach (var state in _dimensions)
            {
                state.World?.SaveAll();
                state.World?.Dispose();
            }
        }
    }
}
