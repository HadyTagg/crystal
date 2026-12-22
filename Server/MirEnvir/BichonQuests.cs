// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>Guarded repairs for the paired Jev quest chains; not a global quest migration.</summary>
internal sealed class BichonQuests
{
    private record Npc(int Id, int Map, int X, int Y, string Name, string Path, ushort Image, string Sha);
    private record Link(int Id, string Name, string Group, string Path, int Min, int Max, int Pre, string Goto,
        string Sha, int Source, int Finish)
    {
        public bool Authored => Sha.Length == 0;

        public bool Matches(QuestInfo quest) => quest.Index == Id && quest.Name == Name && quest.Group == Group
            && quest.FileName == Path
            && quest.RequiredMinLevel == Min && quest.RequiredMaxLevel == Max && quest.RequiredQuest == Pre
            && quest.GotoMessage == Goto && quest.RequiredClass == RequiredClass.None
            && quest.Type == QuestType.General && quest.TimeLimitInSeconds == 0
            && quest.KillMessage == "" && quest.ItemMessage == "" && quest.FlagMessage == "";

        public QuestInfo Create() => new()
        {
            Index = Id, Name = Name, Group = Group, FileName = Path, RequiredMinLevel = Min,
            RequiredMaxLevel = Max, RequiredQuest = Pre, RequiredClass = RequiredClass.None,
            Type = QuestType.General, GotoMessage = Goto
        };
    }
    private record Manifest(Npc[] Npcs, Link[] Links);

    private static readonly Lazy<Manifest> Plan = new(() =>
    {
        using var input = Resource("quest-links.json");
        return JsonSerializer.Deserialize<Manifest>(input, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    });

    private readonly Dictionary<int, (Npc record, int[] signs)> _bindings = new();
    private bool _own156;

    private static Stream Resource(string name) =>
        typeof(BichonQuests).Assembly.GetManifestResourceStream("Bichon." + name)
        ?? throw new InvalidDataException($"Missing Bichon quest resource {name}");

    internal static bool TryReadAuthored(QuestInfo quest, out List<string> lines)
    {
        lines = null;
        if (quest.Index is < 155 or > 157 || !quest.FileName.StartsWith("BichonMorale/", StringComparison.Ordinal))
            return false;
        var row = Plan.Value.Links.FirstOrDefault(x => x.Authored && x.Matches(quest));
        if (row == null) return false;
        using var reader = new StreamReader(Resource(Path.GetFileName(row.Path) + ".txt"));
        lines = new List<string>();
        while (reader.ReadLine() is string line) lines.Add(line);
        return true;
    }

    private static string NpcPath(NPCInfo n) => Path.Combine(Settings.NPCPath, n.FileName.Replace('\\', '/') + ".txt");

    private static bool Matches(Npc target, NPCInfo installed) =>
        installed.Index == target.Id && installed.Name == target.Name && installed.FileName == target.Path
        && installed.MapIndex == target.Map && installed.Location == new Point(target.X, target.Y)
        && installed.Image == target.Image && installed.CollectQuestIndexes.Count == 0 && installed.FinishQuestIndexes.Count == 0
        && installed.FlagNeeded == 0 && installed.MinLev == 0 && installed.MaxLev == 0 && installed.ClassRequired == ""
        && !installed.TimeVisible && installed.Conquest == 0;

    private static bool HashMatches(string path, string expected) =>
        File.Exists(path) && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))
            .Equals(expected, StringComparison.OrdinalIgnoreCase);

    internal static BichonQuests Prepare(Envir world)
    {
        var resolved = new BichonQuests();
        if (!Directory.Exists(Settings.QuestPath) || !Directory.Exists(Settings.NPCPath)) return resolved;
        var targets = Plan.Value.Npcs.ToDictionary(n => n.Id);
        var links = Plan.Value.Links;
        resolved._own156 = world.QuestInfoList.Any(q => links.Any(row => row.Id == 156 && row.Matches(q)));

        // Existing custom links take precedence. Inspect the same first section and expanded
        // INSERT/INCLUDE source as the normal parser, before introducing missing definitions.
        var known = links.Select(x => x.Id).ToHashSet();
        var observed = new Dictionary<int, HashSet<int>>();
        try
        {
            foreach (var npc in world.NPCInfoList)
            {
                var path = NpcPath(npc);
                if (!File.Exists(path)) continue;
                foreach (var sign in NPCScript.ProbeQuestLinks(File.ReadAllLines(path)))
                {
                    if (sign == int.MinValue || !known.Contains(Math.Abs(sign))) continue;
                    if (!observed.TryGetValue(sign, out var ids))
                        observed[sign] = ids = new HashSet<int>();
                    ids.Add(npc.Index);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or IndexOutOfRangeException or FormatException)
        {
            MessageQueue.Instance.Enqueue("Bichon: kept custom quest routes; could not verify installed links.");
            return resolved;
        }

        bool ApprovedEndpoint(int id)
        {
            var candidates = world.NPCInfoList.Where(n => n.Index == id).ToArray();
            if (candidates.Length != 1 || !Matches(targets[id], candidates[0])) return false;
            var path = NpcPath(candidates[0]);
            return File.Exists(path) && BichonPatches.IsRecognizedQuestNpc(path, targets[id].Sha);
        }

        bool CanBind(Link row)
        {
            // Stock Anne has a dormant 156 link. It was not a working quest; when activating
            // the authored favours, replace only that known old link in her parser input.
            return (!observed.TryGetValue(row.Id, out var offers)
                    || offers.All(n => n == row.Source || (row.Id == 156 && n == 50)))
                && (!observed.TryGetValue(-row.Id, out var finishes) || finishes.All(n => n == row.Finish));
        }

        bool ApprovedQuest(Link row)
        {
            var entries = world.QuestInfoList.Where(q => q.Index == row.Id).ToArray();
            if (entries.Length > 1 || (entries.Length == 1 && !row.Matches(entries[0]))) return false;
            var path = Path.Combine(Settings.QuestPath, row.Path + ".txt");
            if (row.Authored) return !File.Exists(path);
            return entries.Length == 1 && HashMatches(path, row.Sha);
        }

        foreach (var group in links.GroupBy(q => q.Authored ? 3 : q.Id == 50 ? 4 : q.Id >= 51 ? 2 : 1))
        {
            var endpoints = group.SelectMany(q => new[] { q.Source, q.Finish }).Distinct();
            if (!endpoints.All(ApprovedEndpoint) || !group.All(row => ApprovedQuest(row) && CanBind(row)))
                continue;

            foreach (var row in group)
            {
                var quest = world.GetQuestInfo(row.Id);
                if (quest == null)
                {
                    // High-water allocator is already 312 in the paired Jev. Do not
                    // lower it or conflate newly supplied definitions with editor rows.
                    quest = row.Create();
                    quest.LoadInfo();
                    world.QuestInfoList.Add(quest);
                    world.QuestIndex = Math.Max(world.QuestIndex, row.Id);
                }
                if (row.Id == 35)
                {
                    // The stock note names Mary, but the stock destination and the
                    // continuation both identify the Serpent Valley innkeeper Nicole.
                    for (var i = 0; i < quest.TaskDescription.Count; i++)
                        quest.TaskDescription[i] = quest.TaskDescription[i].Replace(
                            "{Mary/LimeGreen}", "{Nicole/LimeGreen}", StringComparison.Ordinal);
                }
                if (row.Id == 37 && quest.FixedRewards.Count == 1 &&
                    quest.FixedRewards[0].Item.Name == "BrokenSword" && quest.FixedRewards[0].Count == 0)
                {
                    // In the exact pinned file, a lone terminal space was parsed
                    // as an empty explicit count. An omitted count means one.
                    quest.FixedRewards[0].Count = 1;
                }
                resolved.Add(targets[row.Source], row.Id);
                resolved.Add(targets[row.Finish], -row.Id);
            }
            if (group.Key == 3) resolved._own156 = true;
        }
        return resolved;
    }

    private void Add(Npc record, int sign) =>
        _bindings[record.Id] = (record, _bindings.TryGetValue(record.Id, out var current)
            ? current.signs.Append(sign).ToArray() : new[] { sign });

    /// <summary>Only the quest parser receives repaired lines. Goods use unchanged line positions.</summary>
    internal IList<string> LinkNpc(NPCInfo npc, IList<string> original)
    {
        var known = _bindings.TryGetValue(npc.Index, out var row);
        var removeUnusedAnneLink = _own156 && npc.Index == 50;
        if (!known)
        {
            if (!removeUnusedAnneLink) return original;
            row = (Plan.Value.Npcs.First(n => n.Id == 50), Array.Empty<int>());
        }
        if (!Matches(row.record, npc) || !BichonPatches.IsRecognizedQuestNpc(NpcPath(npc), row.record.Sha))
            return original;
        var result = original.ToList();
        var first = result.FindIndex(line => line.StartsWith("[QUESTS]", StringComparison.OrdinalIgnoreCase));
        if (first < 0)
        {
            result.Add("[Quests]");
            result.AddRange(row.signs.Select(x => x.ToString()));
        }
        else
        {
            var end = first + 1;
            while (end < result.Count && !result[end].StartsWith("["))
            {
                if (removeUnusedAnneLink && int.TryParse(result[end], out var value) && value == 156)
                    result.RemoveAt(end);
                else end++;
            }
            var present = result.Skip(first + 1).Take(end - first - 1).Select(x => int.TryParse(x, out var id) ? id : 0).ToHashSet();
            result.InsertRange(end, row.signs.Where(x => !present.Contains(x)).Select(x => x.ToString()));
        }
        return result;
    }
}
