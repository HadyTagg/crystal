using System.Drawing;
using S = ServerPackets;

namespace Server.MirObjects
{
    // This wider band is for world actor and ground-drop presentation only.
    // Globals.DataRange continues to govern gameplay and other world objects.
    internal static class ActorSight
    {
        internal const int Range = 24;

        internal static bool Includes(ObjectType race)
        {
            return race == ObjectType.Player || race == ObjectType.Monster || race == ObjectType.Merchant
                   || race == ObjectType.Item;
        }

        internal static bool IsWidened(MapObject actor)
        {
            return Includes(actor.Race) && !actor.Hidden && !actor.Observer;
        }

        internal static int RangeFor(MapObject actor)
        {
            return IsWidened(actor) ? Range : Globals.DataRange;
        }

        internal static bool IsOuter(Point source, Point viewer)
        {
            return Functions.InRange(source, viewer, Range) &&
                   !Functions.InRange(source, viewer, Globals.DataRange);
        }

        internal static bool IsPresentationPacket(ObjectType race, Packet packet)
        {
            // Gold and physical drops share ItemObject. Neither packet conveys
            // ownership, and no other ground packet belongs in the outer band.
            if (race == ObjectType.Item)
                return packet is S.ObjectItem or S.ObjectGold or S.ObjectRemove;

            if (!Includes(race)) return false;

            return packet is S.ObjectPlayer or S.ObjectMonster or S.ObjectNPC or S.ObjectRemove
                or S.ObjectTurn or S.ObjectWalk or S.ObjectRun or S.ObjectPushed
                or S.ObjectDash or S.ObjectDashFail or S.ObjectDashAttack or S.ObjectBackStep
                or S.ObjectAttack or S.ObjectRangeAttack or S.ObjectStruck
                or S.ObjectDied or S.ObjectRevived or S.ObjectHarvest or S.ObjectHarvested
                or S.ObjectTeleportIn or S.ObjectTeleportOut or S.ObjectHidden
                or S.ObjectName or S.ObjectColourChanged or S.ObjectGuildNameChanged
                or S.ObjectSneaking or S.ObjectLevelEffects or S.NPCImageUpdate
                or S.PlayerUpdate or S.MountUpdate or S.TransformUpdate or S.FishingUpdate;
        }
    }
}
