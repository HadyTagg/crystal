// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server;
using Server.MirEnvir;
using Server.MirDatabase;
using Server.MirObjects;

internal static class NpcProseChecks
{
    private static string Hash(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static string Text(JsonElement row, string key) => row.GetProperty(key).GetString();
    private static IEnumerable<string> Matches(string line, string regex, int group = 0) =>
        Regex.Matches(line, regex).Select(match => match.Groups[group].Value);
    private static string[] Tokens(string line) =>
        Matches(line, @"<.*?/(\@.*?)>", 1)
        .Concat(Matches(line, @"<\$[^>]+>|%ARG\([^)]*\)|%[A-Za-z][0-9]|\{\{[^}]+\}\}"))
        .Concat(Matches(line, @"\{[^{}]*?/([^{}]+)\}", 1))
        .Concat(Matches(Regex.Replace(line, @"(?<=\d),(?=\d{3}\b)", ""), @"\d+(?:\.\d+)?"))
        .ToArray();

    private static readonly Regex MessageAction = new(@"^(\s*(?:LOCALMESSAGE|GLOBALMESSAGE)\s+)""[^""]*""(.*)$",
        RegexOptions.IgnoreCase);

    private static bool MessageShellSame(string left, string right)
    {
        var a = MessageAction.Match(left);
        var b = MessageAction.Match(right);
        return a.Success == b.Success && (!a.Success ||
            a.Groups[1].Value == b.Groups[1].Value && a.Groups[2].Value == b.Groups[2].Value);
    }

    private static void Structural(string source, string updated, bool quest, Action<bool, string> check)
    {
        string[] before = File.ReadAllLines(source), after = File.ReadAllLines(updated);
        check(before.Length == after.Length, $"Preserve exact script line indices in {updated}");
        if (before.Length != after.Length) return;
        string mode = "";
        for (int i = 0; i < before.Length; i++)
        {
            string line = before[i], trimmed = line.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                mode = quest
                    ? (new[] { "[@DESCRIPTION]", "[@TASKDESCRIPTION]", "[@RETURNDESCRIPTION]", "[@COMPLETION]" }
                        .Contains(trimmed.ToUpperInvariant()) ? "say" : "")
                    : trimmed.StartsWith("[@") ? "say"
                        : trimmed.Equals("[SPEECH]", StringComparison.OrdinalIgnoreCase) ? "speech" : "";
            }
            else if (quest && trimmed.StartsWith("//")) mode = "";
            else if (!quest && trimmed.StartsWith('#'))
            {
                mode = trimmed.Split(' ')[0].ToUpperInvariant() switch
                {
                    "#SAY" or "#ELSESAY" => "say",
                    "#IF" or "#ACT" or "#ELSEACT" => "logic",
                    _ => mode
                };
            }
            if (before[i] == after[i]) continue;
            bool visible = trimmed.Length != 0 && !trimmed.StartsWith('[') && !trimmed.StartsWith('#') &&
                !trimmed.StartsWith(';') && !trimmed.StartsWith("//") && trimmed is not "{" and not "}" &&
                (mode == "say" || mode == "speech" || (!quest && mode == "logic" && MessageAction.IsMatch(line)));
            check(visible, $"Change only displayed prose: {updated}:{i + 1}");
            check(Tokens(before[i]).SequenceEqual(Tokens(after[i])) && MessageShellSame(before[i], after[i]),
                $"Keep exact link targets, variables, colours, numeric values, message action and channel: {updated}:{i + 1}");
        }
    }

    private static string FindCaseInsensitive(string root, string path)
    {
        var exact = Path.Combine(root, path);
        if (File.Exists(exact)) return exact;
        return Directory.EnumerateFiles(root, "*.txt", SearchOption.AllDirectories)
            .Single(file => Path.GetRelativePath(root, file).Replace('\\', '/').Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    internal static void Run(string jev, string fixes, Envir world, Action<bool, string> check)
    {
        string repository = Path.GetDirectoryName(fixes)!;
        using var review = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "npc-prose-review.json")));
        var data = review.RootElement;
        var placements = data.GetProperty("placements").EnumerateArray().ToArray();
        var dynamic = data.GetProperty("stockDynamicConquestScripts");
        check(world.ConquestInfoList.Count == dynamic.GetProperty("conquests").GetInt32() &&
            world.ConquestInfoList.Sum(c => c.ConquestFlags.Count) == dynamic.GetProperty("flags").GetInt32() &&
            world.ConquestInfoList.Sum(c => c.ControlPoints.Count) == dynamic.GetProperty("controlPoints").GetInt32(),
            "All stock dynamically generated conquest flag and control-point NPC script bindings are classified.");
        check(placements.Length == 375 && world.NPCInfoList.Count == placements.Length,
            "Every stock NPC placement appears in the review.");
        check(placements.Select(row => row.GetProperty("id").GetInt32()).Distinct().Count() == 375,
            "No duplicate or missing NPC placement identifiers.");
        var npcPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in placements)
        {
            int id = row.GetProperty("id").GetInt32();
            var npc = world.NPCInfoList.Single(n => n.Index == id);
            string script = Text(row, "script");
            check(npc.Name == Text(row, "name") && npc.MapIndex == row.GetProperty("map").GetInt32() &&
                (npc.FileName.Replace('\\', '/') + ".txt").Equals(script, StringComparison.OrdinalIgnoreCase),
                $"Placement {id} retains its exact NPC identity, map and reviewed script binding.");
            npcPaths.Add(script);
            string stock = Path.Combine(repository, Text(row, "source"));
            string effective = Path.Combine(repository, Text(row, "effective"));
            check(Hash(stock) == Text(row, "sourceSha") && Hash(effective) == Text(row, "effectiveSha"),
                $"Placement {id} source and effective copy match the reviewed bytes.");
            // Use the native script filename, not a source-tree alias.
            string installed = Path.Combine(Settings.NPCPath, npc.FileName.Replace('\\', '/') + ".txt");
            Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
            File.Copy(stock, installed, true);
            check(BichonPatches.ReadNpc(installed, npc).SequenceEqual(File.ReadAllLines(effective)) &&
                Hash(installed) == Hash(stock), $"Placement {id} serves its reviewed text without a disk edit.");
        }
        check(npcPaths.Count == 364, "All 364 distinct placed script paths are represented.");
        var unused = data.GetProperty("unplacedNpcTemplates").EnumerateArray().Select(x => x.GetString())
            .Concat(data.GetProperty("automaticDispatchers").EnumerateArray().Select(x => Text(x, "script")));
        var allNpcPaths = npcPaths.Concat(unused).ToHashSet(StringComparer.OrdinalIgnoreCase);
        check(allNpcPaths.Count == 635 && allNpcPaths.SetEquals(Directory.EnumerateFiles(Path.Combine(jev, "Envir", "NPCs"), "*.txt", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Path.Combine(jev, "Envir", "NPCs"), f).Replace('\\', '/'))),
            "Every bundled NPC script is classified as placed, auto-dispatcher or unplaced legacy template.");

        var repairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in new[] { "scripts.json", "world-scripts.json" })
        {
            using var file = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, name)));
            foreach (var row in file.RootElement.EnumerateObject())
                if (row.Value.TryGetProperty("updated", out _))
                    repairs[row.Name] = Path.Combine(fixes, "NPCs",
                        row.Value.TryGetProperty("resource", out var resource) ? resource.GetString() : row.Name);
        }
        for (int i = 0; i < 10; i++)
            repairs[$"GuildTerritory/GA{i}/GTTeleporter-GA{i}.txt"] = Path.Combine(fixes, "NPCs", "GTTeleporter.txt");
        using var npcManifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "world-prose.json")));
        foreach (var row in npcManifest.RootElement.EnumerateObject())
        {
            string source = repairs.GetValueOrDefault(row.Name) ?? FindCaseInsensitive(Path.Combine(jev, "Envir", "NPCs"), row.Name);
            string target = Path.Combine(fixes, "NPCs", Text(row.Value, "resource"));
            check(Hash(source) == Text(row.Value, "source") && Hash(target) == Text(row.Value, "updated"),
                $"Reviewed NPC overlay hashes for {row.Name}");
            Structural(source, target, false, check);
        }
        foreach (var row in data.GetProperty("systemScripts").EnumerateArray())
        {
            string key = Text(row, "script");
            string stock = Path.Combine(repository, Text(row, "source"));
            string effective = Path.Combine(repository, Text(row, "effective"));
            check(Hash(stock) == Text(row, "sourceSha") && Hash(effective) == Text(row, "effectiveSha"),
                $"Shared script review hashes for {key}");
            string installed = Path.Combine(Settings.EnvirPath, key["Envir/".Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
            File.Copy(stock, installed, true);
            check(BichonPatches.ReadNpcDependency(installed).SequenceEqual(File.ReadAllLines(effective)) &&
                Hash(installed) == Hash(stock), $"Shared script {key} uses guarded prose.");
            if (stock == effective) continue;
            Structural(stock, effective, false, check);
            File.Copy(effective, installed, true);
            check(BichonPatches.ReadNpcDependency(installed).SequenceEqual(File.ReadAllLines(effective)),
                $"Already prepared shared script {key} is idempotent.");
            File.AppendAllText(installed, "\n; Operator customisation");
            check(BichonPatches.ReadNpcDependency(installed).SequenceEqual(File.ReadAllLines(installed)),
                $"Custom shared script {key} wins.");
            File.Copy(stock, installed, true);
        }
        // This legacy Tavern script is intentionally unplaced, but explicitly
        // exercises the exact same native include parser as a stock NPC.
        string tavernRoot = Path.Combine(Settings.NPCPath, "BichonProvince", "BichonWall", "Sir.MoguBW.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(tavernRoot)!);
        File.Copy(Path.Combine(jev, "Envir", "NPCs", "BichonProvince", "BichonWall", "Sir.MoguBW.txt"), tavernRoot, true);
        var tavern = Server.MirObjects.NPCScript.GetOrAdd(0, "BichonProvince/BichonWall/Sir.MoguBW", NPCScriptType.Normal);
        var buy = tavern.NPCPages.Single(p => p.Key.Equals(Server.MirObjects.NPCScript.BuyKey, StringComparison.OrdinalIgnoreCase));
        check(buy.SegmentList.SelectMany(s => s.Say).Any(line => line.Contains("Wine warms the bones.")),
            "Native #INCLUDE parser serves the guarded shared Tavern dialogue.");
        string tavernInclude = Path.Combine(Settings.EnvirPath, "SystemScripts", "SharedNPCS", "Tavern.txt");
        var originalTavern = File.ReadAllBytes(tavernInclude);
        File.WriteAllText(tavernInclude, "[@MAIN]\n{\n#SAY\nCustom wine list.\n<Close/@exit>\n}\n");
        tavern.LoadInfo();
        check(tavern.NPCPages.Single(p => p.Key.Equals(Server.MirObjects.NPCScript.BuyKey, StringComparison.OrdinalIgnoreCase))
            .SegmentList.SelectMany(s => s.Say).Contains("Custom wine list."),
            "Native #INCLUDE parser preserves custom dependency text.");
        File.WriteAllBytes(tavernInclude, originalTavern);

        var quests = data.GetProperty("quests").EnumerateArray().ToArray();
        check(quests.Length == 157 && quests.Select(row => row.GetProperty("id").GetInt32()).Distinct().Count() == 157,
            "Review every 154 seed quest and three authored morale quests.");
        foreach (var row in quests)
        {
            string stock = Path.Combine(repository, Text(row, "source"));
            string effective = Path.Combine(repository, Text(row, "effective"));
            check(Hash(stock) == Text(row, "sourceSha") && Hash(effective) == Text(row, "effectiveSha"),
                $"Quest reviewed source and text hashes: {Text(row, "script")}");
            if (Text(row, "status") == "reviewed-authored") continue;
            var quest = world.QuestInfoList.Single(q => q.Index == row.GetProperty("id").GetInt32());
            check(quest.FileName.Replace('\\', '/') + ".txt" == Text(row, "script"),
                $"Quest identity and file are unchanged: {quest.Index}");
            string installed = Path.Combine(Settings.QuestPath, Text(row, "script"));
            Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
            File.Copy(stock, installed, true);
            check(BichonPatches.ReadQuestProse(installed).SequenceEqual(File.ReadAllLines(effective)) &&
                Hash(installed) == Hash(stock), $"Quest {quest.Index} serves reviewed copy without rewriting its source.");
            if (stock == effective) continue;
            Structural(stock, effective, true, check);
            File.Copy(effective, installed, true);
            check(BichonPatches.IsRecognizedQuestProse(installed, Hash(stock)) &&
                BichonPatches.ReadQuestProse(installed).SequenceEqual(File.ReadAllLines(effective)),
                $"Exact approved quest copy {quest.Index} retains stock identity.");
            File.AppendAllText(installed, "\n// Operator customisation");
            check(!BichonPatches.IsRecognizedQuestProse(installed, Hash(stock)) &&
                BichonPatches.ReadQuestProse(installed).SequenceEqual(File.ReadAllLines(installed)),
                $"Custom quest copy {quest.Index} is untouched.");
            File.Copy(stock, installed, true);
        }
        const string lottery = "MongchonProvince/MudWall/Lottery.txt";
        string prior = Path.Combine(repository, "Tests", "Bichon", "Fixtures", "mud-wall-lottery-prior.txt");
        var latest = npcManifest.RootElement.GetProperty(lottery);
        check(latest.GetProperty("previous").EnumerateArray().Any(hash => hash.GetString() == Hash(prior)),
            "Exact earlier approved Mud Wall lottery is pinned for updates.");
        string destination = Path.Combine(Settings.NPCPath, lottery);
        File.Copy(prior, destination, true);
        check(BichonPatches.ReadNpc(destination).SequenceEqual(File.ReadAllLines(Path.Combine(fixes, "NPCs", Text(latest, "resource")))),
            "Existing installation of earlier approved Mud Wall prose gets the new in-memory wording.");
        File.AppendAllText(destination, "\n; Owner customisation");
        check(BichonPatches.ReadNpc(destination).SequenceEqual(File.ReadAllLines(destination)),
            "An edited prior lottery copy remains entirely operator-owned.");
        File.Copy(Path.Combine(jev, "Envir", "NPCs", lottery), destination, true);
    }
}
