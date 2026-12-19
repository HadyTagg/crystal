// SPDX-License-Identifier: GPL-3.0-only
// Exercise both the editor and the server with disposable copies of Jev data.
using System.Drawing;
using System.Text.Json;
using Server;
using Server.MirEnvir;

if (args.Length > 1) throw new ArgumentException("Run from the repository root with an optional external Jev directory.");
var jev = Path.GetFullPath(args.Length == 0 ? "Jev" : args[0]);
if (args.Length == 0) Seed.Verify(jev);
var root = Directory.GetCurrentDirectory();
var fixes = Path.Combine(root, "Bichon");
var temp = Directory.CreateTempSubdirectory("crystal-bichon-");
int checks = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
    checks++;
}

try
{
    Directory.SetCurrentDirectory(temp.FullName);
    File.Copy(Path.Combine(jev, "Server.MirDB"), "Server.MirDB");
    Directory.CreateDirectory("Maps");
    File.Copy(Path.Combine(jev, "Maps", "0.map"), "Maps/0.map");
    Settings.Load();

    var world = Envir.Edit;
    Check(world.LoadDB(), "Read original Jev");
    var town = world.MapInfoList.Single(m => m.FileName == "0");
    // The supported Windows runtime resolves map names case-insensitively.
    var maps = Directory.EnumerateFiles(Path.Combine(jev, "Maps"))
        .Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var missing = world.MapInfoList.Select(m => m.FileName + ".map").Where(name => !maps.Contains(name)).ToList();
    Check(missing.Count == 0, $"Missing maps in the seed: {string.Join(", ", missing)}");
    Console.WriteLine($"Resolved {world.MapInfoList.Count} database map records using Windows filename rules.");
    var border = town.SafeZones.Single(s => s.Location == new Point(288, 616));
    var townStart = town.SafeZones.Single(s => s.Location == new Point(328, 264));
    Check(world.MapInfoList.SelectMany(m => m.SafeZones).Single(s => s.StartPoint) == townStart,
        "Bichon town must be the only start");
    Check(!border.StartPoint && border.Size == 10 && townStart.Size == 10, "Keep both safe zones");
    var james = world.NPCInfoList.Single(n => n.Index == 54);
    Check(james.Location == new Point(339, 186), "James must stand on the new tile");
    world.SaveDB();
    Check(Envir.Main.LoadDB(), "Read saved world");
    Check(Envir.Main.MapInfoList.SelectMany(m => m.SafeZones).Single(s => s.StartPoint).Location == townStart.Location,
        "Spawn survived database upgrade");
    Check(Envir.Main.NPCInfoList.Single(n => n.Index == 54).Location == james.Location, "James survived reload");

    // Simulate an existing world prepared by the Python tool and upgraded by Crystal.
    border.StartPoint = true;
    townStart.StartPoint = false;
    world.SaveDB();
    Check(Envir.Main.LoadDB(), "Read earlier installation");
    Check(Envir.Main.MapInfoList.SelectMany(m => m.SafeZones).Single(s => s.StartPoint).Location == townStart.Location,
        "Move stock start even when James has already moved");
    Check(Envir.Main.NPCInfoList.Single(n => n.Index == 54).Location == james.Location, "Keep prepared James");

    var other = town.SafeZones.First(s => s != border && s != townStart);
    other.StartPoint = true;
    james.Location = new Point(330, 260);
    BichonPatches.ApplyWorld(world);
    Check(other.StartPoint && !townStart.StartPoint && border.StartPoint, "Keep multiple starts");
    border.StartPoint = false;
    BichonPatches.ApplyWorld(world);
    Check(other.StartPoint && !townStart.StartPoint && !border.StartPoint, "Keep custom starts");
    Check(james.Location == new Point(330, 260), "Keep custom James");
    other.StartPoint = false;
    border.StartPoint = true;
    File.WriteAllText("Maps/0.map", "unrecognised map");
    BichonPatches.ApplyWorld(world);
    Check(border.StartPoint && !townStart.StartPoint, "Skip a different map");

    void CheckScript(string name, string replacement)
    {
        var path = Path.Combine("Envir", "NPCs", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var source = Path.Combine(jev, path);
        File.Copy(source, path, true);
        var expected = replacement == null ? source : Path.Combine(fixes, "NPCs", replacement);
        Check(BichonPatches.ReadNpc(path).SequenceEqual(File.ReadAllLines(expected)), $"Incorrect NPC {name}");
        Check(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(source)), $"Source changed {name}");
        if (replacement == null) return;
        File.Copy(expected, path, true);
        Check(BichonPatches.ReadNpc(path).SequenceEqual(File.ReadAllLines(expected)), $"Prepared {name}");
        File.WriteAllText(path, "Custom script");
        Check(BichonPatches.ReadNpc(path).SequenceEqual(new[] { "Custom script" }), $"Custom {name}");
    }

    using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "scripts.json")));
    var entries = manifest.RootElement.EnumerateObject().ToArray();
    Check(entries.Length == 46 && entries.Count(e => e.Value.TryGetProperty("updated", out _)) == 44,
        "Expected 46 scripts with 44 Bichon dialogue replacements");
    foreach (var entry in entries)
        CheckScript(entry.Name, entry.Value.TryGetProperty("updated", out _) ? entry.Name : null);
    for (int i = 0; i < 10; i++)
        CheckScript($"GuildTerritory/GA{i}/GTTeleporter-GA{i}.txt", "GTTeleporter.txt");

    Console.WriteLine($"Bichon checks passed ({checks})");
}
finally
{
    Directory.SetCurrentDirectory(root);
    temp.Delete(true);
}
