// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using Server.MirDatabase;

namespace Server.MirEnvir;

/// <summary>Recognized blank Jev openings and one exact stock quest-drop typo.</summary>
internal static class BichonNpcRoutes
{
    private record Opening(int Id, int Map, int X, int Y, string Name, string Path, ushort Image,
        string Source, string Updated, string Resource);

    private static readonly Lazy<Dictionary<string, Opening>> Openings = new(() =>
    {
        using var stream = Resource("npc-openings.json");
        var rows = JsonSerializer.Deserialize<Opening[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return rows.ToDictionary(row => row.Path, StringComparer.OrdinalIgnoreCase);
    });

    private static Stream Resource(string name) =>
        typeof(BichonNpcRoutes).Assembly.GetManifestResourceStream("Bichon." + name)
        ?? throw new InvalidDataException($"Missing Jev NPC resource {name}");

    private static string Relative(string path) => Path.GetRelativePath(Settings.NPCPath, path).Replace('\\', '/');

    private static bool Matches(byte[] hash, string expected) =>
        Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);

    internal static bool IsKnownOpening(string path, byte[] hash) =>
        Openings.Value.TryGetValue(Relative(path), out var row) && (Matches(hash, row.Source) || Matches(hash, row.Updated));

    internal static bool TryReadOpening(string path, NPCInfo identity, out List<string> lines)
    {
        lines = null;
        if (identity == null || !Openings.Value.TryGetValue(Relative(path), out var row)
            || identity.Index != row.Id || identity.MapIndex != row.Map || identity.FileName + ".txt" != row.Path
            || identity.Location != new Point(row.X, row.Y) || identity.Name != row.Name || identity.Image != row.Image
            || identity.FlagNeeded != 0 || identity.MinLev != 0 || identity.MaxLev != 0 || identity.ClassRequired != ""
            || identity.TimeVisible || identity.Conquest != 0
            || identity.CollectQuestIndexes.Count != 0 || identity.FinishQuestIndexes.Count != 0)
            return false;

        // An already-installed copy is read as usual. Only replace the pinned
        // blank or development note; any other operator script has priority.
        using var file = File.OpenRead(path);
        if (!Matches(SHA256.HashData(file), row.Source)) return false;

        using var opening = Resource(row.Resource);
        if (!Matches(SHA256.HashData(opening), row.Updated))
            throw new InvalidDataException($"Incorrect embedded opening for {row.Path}");
        opening.Position = 0;
        using var reader = new StreamReader(opening);
        lines = new List<string>();
        while (reader.ReadLine() is string line) lines.Add(line);
        return true;
    }

    internal static List<string> ReadDropLines(string path, MonsterInfo stockCandidate)
    {
        var expected = Path.Combine(Settings.DropPath, "HiGreatGhoul.txt");
        if (stockCandidate == null || stockCandidate.Index != 135 || stockCandidate.Name != "HiGreatGhoul"
            || (int)stockCandidate.Image != 74 || stockCandidate.AI != 0 || stockCandidate.Level != 50
            || stockCandidate.DropPath != "" || !path.Equals(expected, StringComparison.Ordinal))
            return File.ReadAllLines(path).ToList();

        using var source = File.OpenRead(path);
        var stock = Matches(SHA256.HashData(source),
            "af39fda2bf1eda0b399832225f98910cece1aa36b8867165b4f87522ca16730b");
        source.Position = 0;
        using var reader = new StreamReader(source);
        var lines = new List<string>();
        while (reader.ReadLine() is string line) lines.Add(line);
        if (stock && lines.Count >= 32 && lines[31] == "1/1RedDagger Q")
            lines[31] = "1/1 RedDagger Q";
        return lines;
    }
}
