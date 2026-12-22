// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class MeleeProtocolChecks
{
    public static void Run(Action<bool, string> check)
    {
        bool initiallyServer = Packet.IsServer;
        try
        {
            Packet.IsServer = true;
            var attack = new C.Attack { Direction = MirDirection.Right, Spell = Spell.FlamingSword };
            byte[] legacy = attack.GetPacketBytes().ToArray();
            check(attack.Index == 47 && legacy.Length == 6 &&
                  Packet.ReceivePacket(legacy, out _) is C.Attack { RequestID: 0 },
                "Keep stock C47 layout when no request ID was sent");

            attack.RequestID = 0xA1B2C3D4;
            byte[] confirmed = attack.GetPacketBytes().ToArray();
            check(confirmed.Length == 10 && confirmed[6..] is [0xD4, 0xC3, 0xB2, 0xA1] &&
                  Packet.ReceivePacket(confirmed, out var remainder) is C.Attack
                  { RequestID: 0xA1B2C3D4, Direction: MirDirection.Right, Spell: Spell.FlamingSword } &&
                  remainder.Length == 0,
                "C47 sends the matching request ID as a little-endian UInt32");
            byte[][] malformed = [confirmed[..9], confirmed.Concat(new byte[] { 0 }).ToArray(),
                confirmed[..6].Concat(new byte[4]).ToArray()];
            foreach (var frame in malformed)
            {
                frame[0] = (byte)frame.Length;
                bool refused = false;
                try { Packet.ReceivePacket(frame, out _); }
                catch (InvalidDataException) { refused = true; }
                check(refused, "Reject truncated, oversized or zero-token C47 extensions");
            }

            Packet.IsServer = false;
            foreach (bool accepted in new[] { true, false })
            {
                var result = new S.MeleeAttackResult
                {
                    RequestID = attack.RequestID, Accepted = accepted,
                    Spell = accepted ? Spell.FlamingSword : Spell.None,
                    IntervalMilliseconds = 550, RetryMilliseconds = accepted ? 550 : 273,
                };
                byte[] frame = result.GetPacketBytes().ToArray();
                check(!result.Observable && result.Index == 279 && frame.Length == 18 &&
                      frame[4..8] is [0xD4, 0xC3, 0xB2, 0xA1] &&
                      frame[8] == (accepted ? 1 : 0) && frame[9] == (byte)result.Spell &&
                      frame[10..14] is [0x26, 0x02, 0, 0] &&
                      Packet.ReceivePacket(frame, out _) is S.MeleeAttackResult read &&
                      read.RequestID == result.RequestID && read.Accepted == result.Accepted &&
                      read.Spell == result.Spell && read.IntervalMilliseconds == result.IntervalMilliseconds &&
                      read.RetryMilliseconds == result.RetryMilliseconds,
                    "Round-trip private 18-byte S279 with native signed Int32 interval and retry");
            }
            var frozen = new RecordingPlayer
            {
                Info = new CharacterInfo(), AttackSpeed = 550,
                CurrentPoison = PoisonType.Frozen, Slaying = true,
            };
            frozen.Attack(MirDirection.Right, Spell.Slaying, 71);
            check(!frozen.Slaying && frozen.Packets.Count == 3 &&
                  frozen.Packets[0] is S.SpellToggle { Spell: Spell.Slaying, CanUse: false } &&
                  frozen.Packets[1] is S.UserLocation &&
                  frozen.Packets[2] is S.MeleeAttackResult { RequestID: 71, Accepted: false },
                "A frozen request that natively consumes prime reports its clear before the explicit refusal");
            frozen.Attack(MirDirection.Right, Spell.Slaying, 72);
            check(frozen.Packets.OfType<S.SpellToggle>().Count() == 1,
                "Do not emit another Slaying clear when nothing was primed");
            frozen.Packets.Clear();
            frozen.Slaying = true;
            frozen.Attack(MirDirection.Right, Spell.Slaying);
            check(!frozen.Slaying && frozen.Packets.SequenceEqual(frozen.Packets.OfType<S.UserLocation>()),
                "Unextended native refusal still clears Slaying with only stock position reply");
        }
        finally { Packet.IsServer = initiallyServer; }
    }
    private sealed class RecordingPlayer : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet p) => Packets.Add(p);
    }
}
