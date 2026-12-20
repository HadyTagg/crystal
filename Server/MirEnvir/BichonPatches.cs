using Server.MirDatabase;
using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;

namespace Server.MirEnvir;

// Ship fixes with Server.Library so the editor, game server and reloads agree.
// Apply only recognised inputs. Crystal's normal save path owns the database.
internal static class BichonPatches
{
    private const string TownMap = "ed4783215ffa989658f79892c2dd6720753fb111e1102cb14da8e6182d88d7f6";
    private const string OriginalTownMap = "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d";
    private static readonly Point OldStart = new(288, 616);
    private static readonly Point TownStart = new(328, 264);

    internal static void ApplyWorld(Envir world)
    {
        var town = world.MapInfoList.Find(m => m.Index == 1 && m.FileName == "0");
        var path = Path.Combine(Settings.MapPath, "0.map");
        if (town == null || !File.Exists(path)) return;
        using var map = File.OpenRead(path);
        var mapHash = SHA256.HashData(map);
        var isOriginalTown = Matches(mapHash, OriginalTownMap);
        if (!Matches(mapHash, TownMap) && !isOriginalTown) return;

        // Only relocate the stock Cloud record on the matching original town layout.
        // Custom NPC records and the previous bundled town retain their positions.
        if (isOriginalTown)
        {
            var cloud = world.NPCInfoList.Find(n => n.Index == 19 && n.MapIndex == town.Index
                && n.FileName == "BichonProvince/SinCloud" && n.Name == "HighAssassin_Cloud"
                && n.Location == new Point(101, 411));
            if (cloud != null)
            {
                cloud.Location = new Point(100, 408);
                MessageQueue.Instance.Enqueue("Bichon: moved High Assassin Cloud to (100, 408).");
            }
        }

        var james = world.NPCInfoList.Find(n => n.Index == 54 && n.MapIndex == town.Index
            && n.FileName == "BichonProvince/BichonWall/SubjagationManager"
            && n.Name == "SubjagationManager_James" && n.Location == new Point(343, 182));
        if (james != null)
        {
            james.Location = new Point(339, 186);
            MessageQueue.Instance.Enqueue("Bichon: moved Subjugation Manager James to (339, 186).");
        }

        // A custom start anywhere in the database takes precedence.
        var starts = world.MapInfoList.SelectMany(m => m.SafeZones).Where(z => z.StartPoint).Take(2).ToArray();
        var old = town.SafeZones.Find(z => z.Location == OldStart && z.Size == 10);
        var target = town.SafeZones.Find(z => z.Location == TownStart && z.Size == 10);
        if (old == null || target == null || starts.Length != 1 || starts[0] != old) return;

        old.StartPoint = false;
        target.StartPoint = true;
        MessageQueue.Instance.Enqueue("Bichon: new characters start at (328, 264).");
    }

    // The original source uses v0's native door field, not its animation byte.
    // Keep all other v0 sites and customized map copies on the existing decoder.
    internal static bool UsesOriginalTownDoors(MapInfo info, byte[] bytes) =>
        info.Index == 1 && info.FileName == "0" &&
        Matches(SHA256.HashData(bytes), OriginalTownMap);

    private record Script(string Source, string Updated, string Resource);
    private static readonly Dictionary<string, Script> Scripts = LoadScripts();

    private static Stream Resource(string name) =>
        typeof(BichonPatches).Assembly.GetManifestResourceStream("Bichon." + name)
        ?? throw new InvalidDataException($"Missing embedded Bichon resource {name}");

    private static Dictionary<string, Script> LoadScripts()
    {
        var scripts = new Dictionary<string, Script>(StringComparer.OrdinalIgnoreCase);
        using var manifest = Resource("scripts.json");
        using var document = JsonDocument.Parse(manifest);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            if (entry.Value.TryGetProperty("updated", out var updated))
                scripts.Add(entry.Name, new Script(entry.Value.GetProperty("source").GetString(),
                    updated.GetString(), Path.GetFileName(entry.Name)));
        }

        var transporter = new Script(
            "4e866f96b0f876b8808430ae31f86760f26aa353f8e60ee4aab138ca200fff23",
            "e8423dee6f606bbe1d352e8115f2a542f5c7e4e0881ea301874d2755614ffc74",
            "GTTeleporter.txt");
        for (int i = 0; i < 10; i++)
            scripts.Add($"GuildTerritory/GA{i}/GTTeleporter-GA{i}.txt", transporter);
        return scripts;
    }

    private static bool Matches(byte[] digest, string expected) =>
        Convert.ToHexString(digest).Equals(expected, StringComparison.OrdinalIgnoreCase);

    internal static List<string> ReadNpc(string path)
    {
        var name = Path.GetRelativePath(Settings.NPCPath, path).Replace('\\', '/');
        if (!Scripts.TryGetValue(name, out var script)) return File.ReadAllLines(path).ToList();

        using var file = File.OpenRead(path);
        var hash = SHA256.HashData(file);
        if (Matches(hash, script.Source))
        {
            using var replacement = Resource(script.Resource);
            if (!Matches(SHA256.HashData(replacement), script.Updated))
                throw new InvalidDataException($"Incorrect embedded Bichon script {name}");
            return ReadLines(replacement);
        }

        if (!Matches(hash, script.Updated))
            MessageQueue.Instance.Enqueue($"Bichon: keeping custom NPC script {name}.");
        return ReadLines(file);
    }

    private static List<string> ReadLines(Stream stream)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is string line) lines.Add(line);
        return lines;
    }
}
