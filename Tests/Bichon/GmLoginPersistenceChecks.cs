// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirEnvir;
using Server.MirObjects;

internal static class GmLoginPersistenceChecks
{
    private const string Login = @"SystemScripts\00Default\Login.txt";
    private const string R001 = @"SystemScripts\00Default\Login\r001.txt";
    private const string Include = "#INCLUDE [" + R001 + "] @Main";

    internal static void Run(string jev, Action<bool, string> check)
    {
        string previous = Directory.GetCurrentDirectory();
        var fixture = Directory.CreateTempSubdirectory("crystal-gm-login-");
        try
        {
            Directory.SetCurrentDirectory(fixture.FullName);
            string source = Path.Combine(jev, "Envir");
            Directory.CreateDirectory(Settings.NPCPath);

            var systems = Path.Combine(source, "SystemScripts", "00Default");
            foreach (var file in Directory.EnumerateFiles(systems, "*.txt", SearchOption.AllDirectories))
            {
                // NPC scripts use Windows separators; preserve these exact
                // relative operands on the Linux regression host as well.
                var relative = Path.GetRelativePath(source, file).Replace('/', '\\');
                var to = Path.Combine(Settings.EnvirPath, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            var root = Path.Combine(Settings.NPCPath, "00Default.txt");
            var login = Path.Combine(Settings.EnvirPath, Login);
            var r001 = Path.Combine(Settings.EnvirPath, R001);
            byte[] rootStock = File.ReadAllBytes(Path.Combine(source, "NPCs", "00Default.txt"));
            byte[] loginStock = File.ReadAllBytes(login);
            byte[] r001Stock = File.ReadAllBytes(r001);
            File.WriteAllBytes(root, rootStock);

            var script = NPCScript.GetOrAdd(928331, "00Default", NPCScriptType.AutoPlayer);
            IEnumerable<NPCActions> LoginActions() => script.NPCPages.Single(p => p.Key == "[@_LOGIN]")
                .SegmentList.SelectMany(s => s.ActList.Concat(s.ElseActList));
            bool MovesToR001() => LoginActions().Any(a => a.Type == ActionType.Move &&
                a.Params.Count == 3 && a.Params[0].Equals("R001", StringComparison.OrdinalIgnoreCase));
            check(!MovesToR001(), "Stock automatic login no longer moves GMs to R001");
            check(LoginActions().Any(a => a.Type == ActionType.Set && a.Params.Count == 2 &&
                                             a.Params[0] == "952" && a.Params[1] == "1"),
                "Keep the stock GM R001 NPC visibility flag: " + string.Join(", ", LoginActions().Select(a => a.Type + ":" + string.Join("/", a.Params))));
            check(BichonPatches.ReadDefaultPlayerInsert(login).SequenceEqual(
                    File.ReadAllLines(login).Where(line => line != Include)),
                "Remove only the stock R001 include, preserving the remaining login rule order");
            script.LoadInfo();
            check(!MovesToR001() && File.ReadAllBytes(root).SequenceEqual(rootStock) &&
                File.ReadAllBytes(login).SequenceEqual(loginStock) && File.ReadAllBytes(r001).SequenceEqual(r001Stock),
                "Reload is idempotent and does not mutate the dispatcher or either script");

            File.AppendAllText(root, "\n; Custom dispatcher");
            script.LoadInfo();
            check(MovesToR001(), "Do not change an operator's customised default player dispatcher");
            File.WriteAllBytes(root, rootStock);

            File.AppendAllText(login, "\n; Custom login policy");
            script.LoadInfo();
            check(MovesToR001(), "Do not change an operator's customised login include");
            File.WriteAllBytes(login, loginStock);

            File.AppendAllText(r001, "\n; Custom R001 policy");
            script.LoadInfo();
            check(MovesToR001(), "Do not change an operator's customised R001 action script");
            File.WriteAllBytes(r001, r001Stock);

            script.LoadInfo();
            check(!MovesToR001() && script.NPCPages.Where(p => p.Key.StartsWith("[@_CUSTOMCOMMAND"))
                    .SelectMany(p => p.SegmentList).SelectMany(s => s.ActList)
                    .Any(a => a.Type == ActionType.Move && a.Params[0].Equals("R001", StringComparison.OrdinalIgnoreCase)),
                "Explicit stock R001 travel is still loaded");
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
            fixture.Delete(recursive: true);
        }
    }
}
