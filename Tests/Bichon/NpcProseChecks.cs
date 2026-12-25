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
    private static string[] Tokens(string line, bool includeNumbers = true) =>
        Matches(line, @"<.*?/(\@.*?)>", 1)
        .Concat(Matches(line, @"<\$[^>]+>|%ARG\([^)]*\)|%[A-Za-z][0-9]|\{\{[^}]+\}\}"))
        .Concat(Matches(line, @"\{[^{}]*?/([^{}]+)\}", 1))
        .Concat(includeNumbers
            ? Matches(Regex.Replace(line, @"(?<=\d),(?=\d{3}\b)", ""), @"\d+(?:\.\d+)?")
            : Enumerable.Empty<string>())
        .ToArray();

    // Only these exact displayed legacy errors may change numeric tokens.
    // The native scripts' unchanged level predicates and time recall are
    // asserted separately; this is not a general relaxation of the guard.
    private static readonly Dictionary<(string File, int Line), (string Source, string Target)> FactualSpeechCorrections = new()
    {
        [("npc-prose-88517c508cf934b5.txt", 3)] = ("Hello, I am Miss Do. I will be guiding the people of Level 1~30.", "I'm Miss Do. I admit challengers up to level 30."),
        [("npc-prose-2be23b39613bb8b0.txt", 3)] = ("Hello, I am Miss Do. I will be guiding the people of Level 1~30.", "I'm Miss Mi. Challengers must be level 40 or higher."),
        [("npc-prose-da582486667703c1.txt", 3)] = ("Hello, I am Miss Do. I will be guiding the people of Level 1~30.", "I'm Miss Re. My arena opens at level 41."),
        [("npc-prose-88517c508cf934b5.txt", 6)] = ("Time Limit is 2 hours. I hope you will pass all stages and", "You have 1 hour to survive every stage."),
        [("npc-prose-2be23b39613bb8b0.txt", 6)] = ("Time Limit is 2 hours. I hope you will pass all stages and", "You have 1 hour to survive every stage."),
        [("npc-prose-da582486667703c1.txt", 6)] = ("Time Limit is 2 hours. I hope you will pass all stages and", "You have 1 hour to survive every stage."),
        [("npc-prose-2be23b39613bb8b0.txt", 53)] = ("Your level is to high to fight here.", "You're not yet level 40."),
        [("npc-prose-da582486667703c1.txt", 53)] = ("Your level is to high to fight here.", "You're not yet level 41."),
        [("npc-prose-29cfa0d8223143a6.txt", 11)] = ("SET [526] 1", "You know the danger in the Snow Cavern. Stay alert."),
    };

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
            bool factualCorrection = FactualSpeechCorrections.TryGetValue((Path.GetFileName(updated), i + 1), out var correction) &&
                before[i] == correction.Source && after[i] == correction.Target;
            // The legacy ElecMinotaur task cannot be resolved by the native
            // loader. Remove only its displayed, incorrectly promised target,
            // not the stock task line. The native parsed targets are asserted below.
            bool unresolvedTargetCorrection = Path.GetFileName(updated) == "quest-prose-f2a91cc3ce1ae65a.txt" && i + 1 == 4 &&
                before[i] == "Eliminate 20 {WindMinotaur/Crimson}, {ElecMinotaur/Crimson}, " &&
                after[i] == "Eliminate 20 each of {WindMinotaur/Crimson},";
            check((unresolvedTargetCorrection || Tokens(before[i], !factualCorrection).SequenceEqual(Tokens(after[i], !factualCorrection))) &&
                MessageShellSame(before[i], after[i]),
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
        // Confirm the identity, native arena predicates and exactly one-hour
        // recall. Do not repair the stock overlapping/gap in level eligibility.
        foreach (var arena in new[] {
            (Id: 247, Name: "Miss Do", Predicate: "LEVEL <= 30"),
            (Id: 248, Name: "Miss Mi", Predicate: "LEVEL >= 40"),
            (Id: 249, Name: "Miss Re", Predicate: "LEVEL >= 41")
        })
        {
            var row = placements.Single(r => r.GetProperty("id").GetInt32() == arena.Id);
            var lines = File.ReadAllLines(Path.Combine(repository, Text(row, "effective")));
            check(lines[2].Contains(arena.Name) && lines[5] == "You have 1 hour to survive every stage." &&
                lines[26] == arena.Predicate && lines[62] == "TIMERECALL 3600" &&
                lines[58] == "CHECKGOLD 3000" && lines[60] == "TAKEGOLD 3000",
                $"Infinite Bout guide {arena.Name} describes actual level, entry cost and timer.");
        }
        var captain = placements.Single(r => r.GetProperty("id").GetInt32() == 241);
        var captainLines = File.ReadAllLines(Path.Combine(repository, Text(captain, "effective")));
        check(captainLines[9] == "#SAY" && captainLines[10] == "You know the danger in the Snow Cavern. Stay alert.",
            "White Valley captain no longer exposes a raw SET instruction as dialogue; it remains speech.");
        check(placements.All(r => !File.ReadAllLines(Path.Combine(repository, Text(r, "effective")))
            .Contains("Take your business elsewhere.")), "No former templated refusal remains in a placed NPC.");
        foreach (var id in new[] { 5, 92, 118, 132 })
        {
            var row = quests.Single(r => r.GetProperty("id").GetInt32() == id);
            var quest = new QuestInfo();
            quest.ParseFile(File.ReadAllLines(Path.Combine(repository, Text(row, "effective"))).ToList());
            var counts = quest.KillTasks.Select(task => task.Count).ToArray();
            var expected = id switch {
                5 => new[] { 10, 10 }, 92 => new[] { 4, 5, 5, 5 },
                118 => new[] { 50, 30, 25 }, _ => new[] { 20, 20, 20 }
            };
            check(counts.SequenceEqual(expected), $"Quest {id} retains native task counts clarified in prose: {string.Join(", ", quest.KillTasks.Select(task => $"{task.Monster.Name}:{task.Count}"))}");
            if (id == 132)
                check(quest.KillTasks.Select(task => task.Monster.Name).SequenceEqual(new[] { "FireMinotaur", "IceMinotaur", "WindMinotaur" }) &&
                    File.ReadAllLines(Path.Combine(repository, Text(row, "effective"))).Contains("ElecMinotaur 20"),
                    "Prajna quest prose lists only resolved native objectives; the unresolved stock task is untouched.");
        }

        // Representative exact prior approved NPC and quest resources remain
        // recognized, while a subsequent operator edit keeps ownership.
        const string arenaPriorPath = "BichonProvince/Event/MissMi-EM000.txt";
        var arenaPrior = Path.Combine(repository, "Tests", "Bichon", "Fixtures", "miss-mi-second-pass-prior.txt");
        var arenaEntry = npcManifest.RootElement.GetProperty(arenaPriorPath);
        var arenaDestination = Path.Combine(Settings.NPCPath, arenaPriorPath);
        check(arenaEntry.GetProperty("previous").EnumerateArray().Any(value => value.GetString() == Hash(arenaPrior)),
            "Previous accepted Miss Mi revision is pinned.");
        File.Copy(arenaPrior, arenaDestination, true);
        check(BichonPatches.ReadNpc(arenaDestination).SequenceEqual(File.ReadAllLines(Path.Combine(fixes, "NPCs", Text(arenaEntry, "resource")))),
            "Prior approved Miss Mi receives corrected arena wording in memory.");
        File.AppendAllText(arenaDestination, "\n; Operator customisation");
        check(BichonPatches.ReadNpc(arenaDestination).SequenceEqual(File.ReadAllLines(arenaDestination)),
            "Custom Miss Mi text remains operator-owned.");
        File.Copy(Path.Combine(jev, "Envir", "NPCs", arenaPriorPath), arenaDestination, true);

        const string questPriorPath = "WoomyonWoods/TaoistVillage/Tao Village/10.txt";
        var questPrior = Path.Combine(repository, "Tests", "Bichon", "Fixtures", "deep-woods-second-pass-prior.txt");
        using var questManifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "world-quest-prose.json")));
        var questEntry = questManifest.RootElement.GetProperty(questPriorPath);
        var questDestination = Path.Combine(Settings.QuestPath, questPriorPath);
        check(questEntry.GetProperty("previous").EnumerateArray().Any(value => value.GetString() == Hash(questPrior)),
            "Previous accepted Deep into the Woods revision is pinned.");
        File.Copy(questPrior, questDestination, true);
        check(BichonPatches.ReadQuestProse(questDestination).SequenceEqual(File.ReadAllLines(Path.Combine(fixes, "Quests", Text(questEntry, "resource")))),
            "Prior approved quest copy receives clarified counts in memory.");
        File.AppendAllText(questDestination, "\n// Operator customisation");
        check(BichonPatches.ReadQuestProse(questDestination).SequenceEqual(File.ReadAllLines(questDestination)),
            "Custom Deep into the Woods quest text remains operator-owned.");
        File.Copy(Path.Combine(jev, "Envir", "Quests", questPriorPath), questDestination, true);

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
