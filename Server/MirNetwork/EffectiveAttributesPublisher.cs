using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    // The only pending work is an event from the existing RefreshStats path.
    // One marker per player, until the normal connection send pass takes it.
    // Immutable row arrays are captured only on actual final changes; no
    // per-tick scan, stat recomputation or repeated serialization.
    internal sealed class EffectiveAttributesPublisher
    {
        private readonly object _sync = new();
        private S.EffectiveAttributes _sent;
        private S.EffectiveAttributes _pending;
        private bool _queued;

        internal bool Offer(uint objectId, Stats stats)
        {
            lock (_sync)
            {
                if (Matches(_pending ?? _sent, objectId, stats)) return false;
                // Several buff refreshes can return to the last wire state
                // before any send. Cancel the queued snapshot in that case.
                if (Matches(_sent, objectId, stats))
                {
                    _pending = null;
                    return false;
                }
                // The pending snapshot belongs exclusively to this lock.
                // Reuse its fixed array across coalesced refreshes; once
                // Take transfers it, it is immutable for serialization.
                if (_pending == null || _pending.Values.Length != stats.Values.Count)
                    _pending = new S.EffectiveAttributes
                    {
                        Values = new KeyValuePair<Stat, int>[stats.Values.Count]
                    };
                _pending.ObjectID = objectId;
                stats.Values.CopyTo(_pending.Values, 0);
                if (_queued) return false;
                _queued = true;
                return true;
            }
        }

        internal S.EffectiveAttributes Take()
        {
            lock (_sync)
            {
                _queued = false;
                var packet = _pending;
                _pending = null;
                if (packet != null) _sent = packet;
                return packet;
            }
        }

        private static bool Matches(S.EffectiveAttributes snapshot, uint objectId, Stats stats)
        {
            if (snapshot == null || snapshot.ObjectID != objectId ||
                snapshot.Values.Length != stats.Values.Count)
                return false;

            // Walk the already-owned array. SortedDictionary's enumerator
            // allocates a traversal stack; lookups keep unchanged refreshes
            // allocation-free (sparse rows are nonzero).
            foreach (var row in snapshot.Values)
                if (stats[row.Key] != row.Value) return false;
            return true;
        }
    }

    // Internal ordered send-queue marker. It is not a protocol opcode and
    // cannot be observed or serialized. The normal send pass substitutes the
    // latest immutable snapshot (or nothing when the state reverted).
    internal sealed class EffectiveAttributesFlush : Packet
    {
        internal readonly PlayerObject Owner;
        internal readonly EffectiveAttributesPublisher Publisher;
        public EffectiveAttributesFlush(PlayerObject owner, EffectiveAttributesPublisher publisher)
            => (Owner, Publisher) = (owner, publisher);
        public override short Index => -1;
        public override bool Observable => false;
        protected override void ReadPacket(BinaryReader reader) => throw new NotSupportedException();
        protected override void WritePacket(BinaryWriter writer) => throw new NotSupportedException();
    }
}
