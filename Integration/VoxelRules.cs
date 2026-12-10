using System;
using System.Globalization;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public VoxelMode Mode { get; set; }
        public VoxelDifficulty Difficulty { get; set; } = VoxelDifficulty.Normal;
        public bool CheatsEnabled { get; set; }
        public bool MobGriefing { get; set; } = true;
        public float TimeOverride { get; set; } = -1f;

        private void ApplyWorldRules()
        {
            Mobs.Difficulty = (int)Difficulty;
            Mobs.MobGriefing = MobGriefing;
            Player.Creative = Mode == VoxelMode.Creative;
            if (!Player.Creative) Player.Flying = false;
            Player.Equipment = ArmorStats.From(Inv.Armor);
            if (TimeOverride >= 0) TimeOverride = (TimeOverride + 1) % 24000f;
            if (Difficulty == VoxelDifficulty.Peaceful)
            {
                if (World.TickCount % 20 == 0) Player.Health = Math.Min(Player.MaxHealth, Player.Health + 1f);
                if (World.TickCount % 10 == 0 && Player.Food.Level < 20)
                    Player.Food.Restore(Player.Food.Level + 1, Player.Food.Saturation, 0, 0);
            }
        }

        public bool HandleCheatCommand(string message)
        {
            if (string.IsNullOrWhiteSpace(message) || message[0] != '/') return false;
            if (message.StartsWith("/locate ", StringComparison.OrdinalIgnoreCase)) return false;
            string[] args = message.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (args[0].Equals("/cheats", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length == 2 && args[1] is "on" or "off") CheatsEnabled = args[1] == "on";
                AddChat(CheatsEnabled ? "Cheats enabled for this world." : "Cheats disabled for this world.");
                return true;
            }
            if (!CheatsEnabled)
            {
                AddChat("Cheats are off. Use /cheats on to enable world commands.");
                return true;
            }
            AddChat(ExecuteWorldCommand(message, Player.Pos, false));
            return true;
        }

        private static bool Coordinate(string raw, float relative, out int number)
        {
            number = 0;
            bool offset = raw.StartsWith("~", StringComparison.Ordinal);
            string value = offset ? raw[1..] : raw;
            double n = 0;
            if (value.Length > 0 && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out n)) return false;
            if (offset) n += relative;
            if (!double.IsFinite(n) || Math.Abs(n) > 1000000) return false;
            number = (int)Math.Floor(n);
            return true;
        }

        internal string ExecuteWorldCommand(string message, Vector3 origin, bool automation)
        {
            if (message.Length > 512) return "Command is too long.";
            string[] a = message.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0) return "Enter a command.";
            string command = a[0].TrimStart('/').ToLowerInvariant();
            int start = a.Length > 1 && a[1] is "@p" or "@s" ? 2 : 1;
            bool Position(int i, out Point3 cell)
            {
                cell = default;
                if (a.Length <= i + 2 || !Coordinate(a[i], origin.X, out int x) ||
                    !Coordinate(a[i + 1], origin.Y, out int y) || !Coordinate(a[i + 2], origin.Z, out int z) ||
                    y < -32 || y > VoxelWorld.Height + 32) return false;
                cell = new Point3(x,y,z);
                return true;
            }

            switch (command)
            {
                case "help":
                    return "/gamemode /difficulty /give /tp /summon /setblock /time /weather /effect /fly /gamerule /commandblock";
                case "gamemode" when !automation && a.Length > start && Enum.TryParse(a[start], true, out VoxelMode mode) && Enum.IsDefined(mode):
                    Mode = mode;
                    if (Mode != VoxelMode.Creative) Player.Flying = false;
                    return $"Game mode set to {Mode}.";
                case "difficulty" when !automation && a.Length == 2 && Enum.TryParse(a[1], true, out VoxelDifficulty difficulty) && Enum.IsDefined(difficulty):
                    Difficulty = difficulty;
                    return $"Difficulty set to {Difficulty}.";
                case "fly" when !automation && Mode == VoxelMode.Creative:
                    Player.Flying = !Player.Flying;
                    return Player.Flying ? "Creative flight on." : "Creative flight off.";
                case "give" when a.Length > start && Items.TryGet(Blocks.StripNs(a[start]), out int id):
                    int count = a.Length > start + 1 && int.TryParse(a[start + 1], out int n) ? Math.Clamp(n,1,2304) : 1;
                    int left = Inv.Add(id,count);
                    return $"Gave {count-left} {Items.Get(id).DisplayName}.";
                case "tp" or "teleport" when Position(start, out Point3 target):
                    Player.Pos = Player.PrevPos = target.ToVector3() + new Vector3(.5f,.02f,.5f);
                    Player.Vel = Vector3.Zero;
                    Player.FallDistance = 0;
                    return $"Teleported to {target.X}, {target.Y}, {target.Z}.";
                case "setblock" when a.Length == 5 && Position(1, out Point3 cell) && Blocks.TryGet(Blocks.StripNs(a[4]), out ushort block):
                    return World.SetBlock(cell.X,cell.Y,cell.Z,block) ? "Block placed." : "That chunk is unavailable.";
                case "summon" when a.Length >= 2:
                    string kindName = Blocks.StripNs(a[1]).Replace("_", "", StringComparison.Ordinal);
                    if (!Enum.TryParse(kindName,true,out MobKind kind) || !Enum.IsDefined(kind)) return "Unknown mob.";
                    if (Mobs.Mobs.Count >= 140) return "Too many mobs in this dimension.";
                    var where = origin + new Vector3(0,0,2);
                    if (a.Length == 5)
                    {
                        if (!Position(2,out Point3 spawn)) return "Invalid summon coordinates.";
                        where = spawn.ToVector3() + new Vector3(.5f,0,.5f);
                    }
                    Mobs.Mobs.Add(new Mob(kind,where,0));
                    return $"Summoned {kind}.";
                case "time" when a.Length == 3 && a[1]=="set":
                    int t = a[2] switch {"day"=>1000,"noon"=>6000,"night"=>13000,"midnight"=>18000,
                        _=>int.TryParse(a[2],out int parsed)?((parsed%24000)+24000)%24000:-1};
                    if (t<0) return "Unknown time.";
                    TimeOverride = t;
                    return $"Time set to {t}.";
                case "weather" when a.Length >= 2 && Enum.TryParse(a[1],true,out VoxelWeather weather) && Enum.IsDefined(weather):
                    Weather = weather;
                    WeatherTicks = a.Length > 2 && int.TryParse(a[2],out int seconds) ? Math.Clamp(seconds,1,60000)*20 : 6000;
                    return $"Weather set to {weather}.";
                case "effect" when a.Length > 1:
                    if (a[1] == "clear") { ClearPotionEffects(); return "Cleared potion effects."; }
                    int effect = a[1]=="give" ? (a.Length>2 && a[2] is "@p" or "@s" ? 3 : 2) : start;
                    if (a.Length<=effect) return "Specify an effect.";
                    int duration = a.Length>effect+1&&int.TryParse(a[effect+1],out int length)?Math.Clamp(length,1,12000)*20:600;
                    string effectName = Blocks.StripNs(a[effect]);
                    return ApplyNamedPotion(effectName,duration) ? $"Applied {effectName}." : "Unknown effect.";
                case "gamerule" when !automation && a.Length == 3 && a[1]=="mobGriefing" && bool.TryParse(a[2],out bool flag):
                    MobGriefing = flag;
                    return $"Mob griefing is {MobGriefing}.";
                case "commandblock" when !automation:
                    return ConfigureCommandBlock(a,origin);
                default:
                    return "Unknown command or arguments. Use /help.";
            }
        }
    }
}
