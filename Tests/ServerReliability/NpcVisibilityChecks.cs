// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class NpcVisibilityChecks
{
    private sealed class RecordingPlayer : PlayerObject
    {
        internal readonly List<Packet> Receipts = new();
        public override void Enqueue(Packet p) { if (p != null) Receipts.Add(p); }
    }

    internal static void Run(Action<bool, string> check)
    {
        var directory = Directory.GetCurrentDirectory();
        var temporary = Directory.CreateTempSubdirectory("crystal-npc-visibility-");
        Directory.SetCurrentDirectory(temporary.FullName);
        try
        {
            // The same connection packet dispatch as the live WorkLoop, on a
            // small native cell grid with an actual merchant and character 1.
            var dispatch = typeof(MirConnection).GetMethod("ProcessPacket", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var map = new Map(new MapInfo { Index = 191, FileName = "npc-visibility-fixture" })
            {
                Width = 12, Height = 12, Cells = new Cell[12,12], DoorIndex = new DoorCellIndex(12,12)
            };
            for (int x = 0; x < map.Width; x++)
            for (int y = 0; y < map.Height; y++)
                map.Cells[x,y] = new Cell { Attribute = CellAttribute.Walk };
            var npc = new NPCObject(new NPCInfo
            {
                Name = "Visibility fixture", FileName = "npc-visibility-fixture",
                Location = new Point(5, 5), FlagNeeded = 7
            }) { CurrentMap = map };
            map.AddObject(npc);

            var connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
            connection.Stage = GameStage.Game;
            connection.Observers = new();
            var player = new RecordingPlayer
            {
                Info = new CharacterInfo { Index = 1, Name = "VisibilityFixture", Level = 12, Class = MirClass.Warrior },
                CurrentMap = map, Stats = new Stats(), Connection = connection, FastRun = true
            };
            connection.Player = player;

            var failures = new List<string>();
            void Check(bool valid, string message) { if (!valid) failures.Add(message); }
            void Movement(string label, bool run, bool allowed, Point origin)
            {
                player.CurrentLocation = origin;
                player.ActionTime = 0;
                player.Receipts.Clear();
                map.AddObject(player);
                try
                {
                    Packet request = run ? new C.Run { Direction = MirDirection.Right } : new C.Walk { Direction = MirDirection.Right };
                    dispatch.Invoke(connection, new object[] { request });
                    Point expected = new(origin.X + (allowed ? (run ? 2 : 1) : 0), origin.Y);
                    Check(player.CurrentLocation == expected, label + " wrong authoritative destination");
                    Check(map.GetCell(expected).Objects.Contains(player), label + " missing player cell membership");
                    if (!allowed)
                        Check(player.Receipts.OfType<S.UserLocation>().Any(p => p.Location == origin), label + " missing refusal correction");
                }
                catch (TargetInvocationException e)
                {
                    failures.Add(label + " threw " + e.InnerException);
                }
                finally { map.RemoveObject(player); }
            }

            // Cold log, first walk and both run cells: no cache entry may be
            // manufactured to permit an eligible merchant or hide an error.
            player.Info.Flags[7] = true;
            foreach (var (run, origin, name) in new[]
            {
                (false, new Point(4,5), "walk"), (true, new Point(4,5), "run first cell"),
                (true, new Point(3,5), "run destination")
            })
            {
                npc.VisibleLog.Clear();
                Movement("eligible cold " + name, run, false, origin);
                Check(!npc.VisibleLog.ContainsKey(1), "collision should not populate notification cache");
                npc.VisibleLog[1] = false;
                Movement("eligible stale-false " + name, run, false, origin);
                npc.VisibleLog.Clear();
                player.Info.Flags[7] = false;
                Movement("ineligible cold " + name, run, true, origin);
                npc.VisibleLog[1] = true;
                Movement("ineligible stale-true " + name, run, true, origin);
                player.Info.Flags[7] = true;
                npc.Visible = false;
                npc.VisibleLog.Clear();
                Movement("globally hidden " + name, run, true, origin);
                npc.Visible = true;
            }

            // Remaining eligibility dimensions also affect collision immediately.
            npc.VisibleLog[1] = true;
            npc.Info.MinLev = 13;
            Movement("level-ineligible stale true", false, true, new Point(4,5));
            npc.Info.MinLev = 0;
            npc.Info.MaxLev = 11;
            Movement("max-level-ineligible stale true", true, true, new Point(3,5));
            npc.Info.MaxLev = 0;
            npc.Info.ClassRequired = MirClass.Wizard.ToString();
            Movement("class-ineligible stale true", false, true, new Point(4,5));
            npc.Info.ClassRequired = MirClass.Warrior.ToString();
            npc.VisibleLog[1] = false;
            Movement("class-eligible stale false", false, false, new Point(4,5));

            npc.Conq = (ConquestObject)RuntimeHelpers.GetUninitializedObject(typeof(ConquestObject));
            typeof(ConquestObject).GetField("AtWar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(npc.Conq, true);
            npc.Info.ConquestVisible = false;
            npc.VisibleLog[1] = true;
            Movement("war-hidden stale true", true, true, new Point(3,5));
            npc.Info.ConquestVisible = true;
            npc.VisibleLog[1] = false;
            Movement("war-visible stale false", false, false, new Point(4,5));
            npc.Conq = null;

            npc.Info.FlagNeeded = Globals.FlagIndexCount;
            Movement("invalid custom flag fails closed", false, true, new Point(4,5));
            npc.Info.FlagNeeded = 7;

            // Another character must not inherit a cache record or the first
            // character's eligibility when entering the same merchant cell.
            npc.VisibleLog[1] = true;
            player.Info.Index = 2;
            player.Info.Flags[7] = false;
            Movement("second character cold and ineligible", true, true, new Point(3,5));
            Check(!npc.VisibleLog.ContainsKey(2) && npc.VisibleLog[1], "collision must not share/seed NPC sight records");
            player.Info.Index = 1;
            player.Info.Flags[7] = true;

            // Visibility notification cache retains its existing suppression:
            // first sight sends info, a repeated check does not, revoking a
            // required flag sends exactly one removal and regrant sends info.
            npc.VisibleLog.Clear();
            player.CurrentLocation = new Point(4,5);
            player.Receipts.Clear();
            npc.CheckVisible(player);
            Check(player.Receipts.Count == 1 && npc.VisibleLog[1], "first eligible sight not announced");
            npc.CheckVisible(player);
            Check(player.Receipts.Count == 1, "duplicate eligible sight notification");
            player.Info.Flags[7] = false;
            npc.CheckVisible(player);
            Check(player.Receipts.Count == 2 && player.Receipts.Last() is S.ObjectRemove && !npc.VisibleLog[1], "revoked flag removal missing");
            npc.CheckVisible(player);
            Check(player.Receipts.Count == 2, "duplicate hidden notification");
            player.Info.Flags[7] = true;
            npc.CheckVisible(player);
            Check(player.Receipts.Count == 3 && npc.VisibleLog[1], "restored visibility not announced");
            map.RemoveObject(npc);
            npc.Despawn();
            if (failures.Count != 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
            check(true, "Cold and stale NPC cache native Walk/Run and visibility notification cases");
            Console.WriteLine("PASS: native NPC visibility: cold/stale Walk, both Run cells, flag/level/class/conquest/global hide, notifications.");
        }
        finally
        {
            Directory.SetCurrentDirectory(directory);
            temporary.Delete(recursive: true);
        }
    }
}
