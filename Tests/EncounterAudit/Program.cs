// SPDX-License-Identifier: GPL-3.0-only
// Read trusted Jev snapshots with Crystal's own versioned loader. Never start a world.
using System.Security.Cryptography;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

if (args.Length > 1) throw new ArgumentException("Optional argument: directory of historical *.MirDB files");
var root = Directory.GetCurrentDirectory();
var jev = Path.Combine(root, "Jev");
var current = Path.Combine(jev, "Server.MirDB");
var archives = args.Length == 0 ? Array.Empty<string>() :
    Directory.GetFiles(Path.GetFullPath(args[0]), "*.MirDB").Order(StringComparer.Ordinal).ToArray();
if (args.Length == 1 && archives.Length == 0) throw new InvalidDataException("No historical snapshots");

int[] indices = [32, 33, 512, 513, 514, 515, 516, 517, 518, 519, 537, 538, 540, 541, 542, 544, 545,
    546, 547, 548, 549, 562];
var missing = new Dictionary<Monster, byte>
{
    [Monster.TurtleKing] = 73, [Monster.Behemoth] = 71, [Monster.KingHydrax] = 162,
    [Monster.HoodedSummoner] = 211
};
var temp = Directory.CreateTempSubdirectory("crystal-encounters-");
try
{
    Directory.SetCurrentDirectory(temp.FullName);
    Settings.Load();
    var world = Envir.Main;
    void Load(string path)
    {
        File.Copy(path, "Server.MirDB", true);
        if (!world.LoadDB()) throw new InvalidDataException($"Could not load {path}");
    }

    Load(current);
    var records = indices.Select(id => world.MonsterInfoList.Single(m => m.Index == id)).ToArray();
    var names = records.Select(m => m.GameName).Concat(missing.Keys.Select(k => k.ToString()))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    var images = records.Select(m => m.Image).Concat(missing.Keys).ToHashSet();
    // Shared images (e.g. TowerTurtle) and changed IDs are leads, never automatic matches.
    bool Candidate(MonsterInfo m) => images.Contains(m.Image) || names.Contains(m.GameName.Replace(" ", ""))
        || missing.ContainsValue(m.AI) || m.AI == 171;

    var drops = Path.Combine(jev, "Envir", "Drops");
    var files = Directory.EnumerateFiles(drops, "*", SearchOption.AllDirectories)
        .ToDictionary(path => Path.GetRelativePath(drops, path).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
    // Mirror ReloadDrops' path choice. Resolve only existing files, including paths ending in /.txt.
    var stock = records.Select(m =>
    {
        var key = (string.IsNullOrEmpty(m.DropPath) ? m.Name : m.DropPath).Replace('\\', '/') + ".txt";
        var rules = new List<DropInfo>();
        DropInfo.Load(rules, m.Name, files[key], createIfNotExists: false);
        return new
        {
            id = m.Index, name = m.Name, image = (int)m.Image, ai = m.AI, effect = m.Effect,
            level = m.Level, hp = m.Stats[Stat.HP], xp = m.Experience, drop_path = key,
            stats = m.Stats.Values.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
            attack_ms = m.AttackSpeed, movement_ms = m.MoveSpeed,
            rules = rules.Select(d => new { chance = d.Chance, item = d.Item?.Index ?? 0,
                gold = d.Gold, quest = d.QuestRequired }).ToArray()
        };
    }).ToArray();

    object Snapshot(string hash)
    {
        var byMonster = world.MapInfoList.SelectMany(map => map.Respawns.Select(r =>
            new { monster = r.MonsterIndex, map = map.Index, file = map.FileName, x = r.Location.X,
                y = r.Location.Y, count = r.Count, spread = r.Spread, delay = r.Delay,
                random_delay = r.RandomDelay, ticks = r.RespawnTicks })).ToLookup(r => r.monster);
        var matches = world.MonsterInfoList.Where(Candidate).Select(m => new
        {
            id = m.Index, name = m.Name, image = (int)m.Image, ai = m.AI, level = m.Level,
            hp = m.Stats[Stat.HP], xp = m.Experience, rows = byMonster[m.Index].ToArray()
        }).ToArray();
        // Known placements exercise the same join, including a deliberately retired spawn.
        int Count(string name) => world.MonsterInfoList.Where(m => m.Name == name).Sum(m => byMonster[m.Index].Count());
        return new { hash, version = Envir.LoadVersion, matches, sheep = Count("Sheep"), sandstorm = Count("SandStorm") };
    }

    string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    var seed = Snapshot(Hash(current));
    var seen = new HashSet<string>();
    var history = new List<object>();
    foreach (var path in archives)
    {
        string hash = Hash(path);
        if (!seen.Add(hash)) continue;
        Load(path);
        history.Add(Snapshot(hash));
    }
    Console.WriteLine(JsonSerializer.Serialize(new { stock, seed, history }));
}
finally
{
    Directory.SetCurrentDirectory(root);
    temp.Delete(true);
}
