using System.Collections;
using System.Buffers;
using System.Drawing;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>
/// Map membership in original join order, with a coarse spatial lookup for
/// busy maps. Small maps retain the inexpensive original list scan. Buckets
/// are only a broad phase: callers still apply their existing exact ranges
/// and per-viewer visibility / packet rules.
/// </summary>
public sealed class MapPlayerCollection : IReadOnlyList<PlayerObject>
{
    private const int StartIndexCount = 64;
    private const int StopIndexCount = 48;
    private const int BucketShift = 5; // 32x32 tiles; no per-tile allocations.
    private readonly List<PlayerObject> _players = new();
    private readonly object _sync = new();
    private Dictionary<Point, List<Entry>> _buckets;
    private volatile Dictionary<PlayerObject, Entry> _entries;
    private long _sequence;
    private volatile bool _indexReliable = true;

    internal sealed class Entry(PlayerObject player, long sequence, Point bucket)
    {
        internal readonly PlayerObject Player = player;
        internal readonly long Sequence = sequence;
        internal Point Bucket = bucket;
    }

    // A rented snapshot avoids creating garbage for every nearby broadcast.
    // Dispose it at the end of the dispatch; concurrent or nested dispatches
    // have separate arrays. Small/dense maps continue to scan the list.
    internal readonly struct CandidateSet : IDisposable
    {
        private readonly List<PlayerObject> _all;
        private readonly Entry[] _matches;
        public int Count { get; }
        internal CandidateSet(List<PlayerObject> all)
        {
            _all = all;
            _matches = null;
            Count = all.Count;
        }
        internal CandidateSet(Entry[] matches, int count)
        {
            _all = null;
            _matches = matches;
            Count = count;
        }
        public PlayerObject this[int i] => _all != null ? _all[i] : _matches[i].Player;
        public void Dispose()
        {
            if (_matches != null)
                ArrayPool<Entry>.Shared.Return(_matches, clearArray: true);
        }
    }

    public int Count => _players.Count;
    public PlayerObject this[int index] => _players[index];

    public IEnumerator<PlayerObject> GetEnumerator() => _players.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static Point BucketOf(Point location) => new(location.X >> BucketShift, location.Y >> BucketShift);

    /// <summary>All map memberships, including test fixtures, use this collection.</summary>
    public void Add(PlayerObject player)
    {
        lock (player.MapMembershipSync)
        lock (_sync)
        {
            // Preserve the list path even for inconsistent legacy membership.
            // Never trust an index if a player was added twice or to two maps.
            if (player.MapMembership != null)
            {
                _indexReliable = false;
                player.MapMembership._indexReliable = false;
            }
            else
                player.MapMembership = this;

            _players.Add(player);

            if (!_indexReliable)
                DropIndex();
            else if (_entries != null)
                AddEntry(player);
            else if (_players.Count >= StartIndexCount)
            {
                _entries = new(_players.Count);
                _buckets = new();
                foreach (PlayerObject member in _players)
                    AddEntry(member);
            }
        }
    }

    public bool Remove(PlayerObject player)
    {
        lock (player.MapMembershipSync)
        lock (_sync)
        {
            if (!_players.Remove(player)) return false;

            if (player.MapMembership == this && (_indexReliable || !_players.Contains(player)))
                player.MapMembership = null;

            if (_entries != null)
            {
                if (!_indexReliable || _players.Count <= StopIndexCount)
                    DropIndex();
                else
                {
                    Entry entry = _entries[player];
                    RemoveFromBucket(entry);
                    _entries.Remove(player);
                }
            }

            return true;
        }
    }

    public void Clear()
    {
        while (true)
        {
            PlayerObject player;
            lock (_sync)
            {
                if (_players.Count == 0)
                {
                    DropIndex();
                    _indexReliable = true;
                    return;
                }
                player = _players[^1];
            }
            // Keep the membership/collection lock ordering consistent.
            Remove(player);
        }
    }

    private void DropIndex()
    {
        _entries = null;
        _buckets = null;
        _sequence = 0;
    }

    private void AddEntry(PlayerObject player)
    {
        var entry = new Entry(player, _sequence++, BucketOf(player.CurrentLocation));
        _entries.Add(player, entry);
        AddToBucket(entry);
    }

    private void AddToBucket(Entry entry)
    {
        if (!_buckets.TryGetValue(entry.Bucket, out List<Entry> entries))
            _buckets.Add(entry.Bucket, entries = new());
        entries.Add(entry);
    }

    private void RemoveFromBucket(Entry entry)
    {
        List<Entry> entries = _buckets[entry.Bucket];
        entries.Remove(entry);
        if (entries.Count == 0)
            _buckets.Remove(entry.Bucket);
    }

    // Central position assignment covers walk, run, push, dash, teleport and
    // scripts, including movement between map detach and attach.
    internal static void SetLocation(PlayerObject player, Point location)
    {
        lock (player.MapMembershipSync)
        {
            MapPlayerCollection members = player.MapMembership;
            if (members == null)
            {
                player.Info.CurrentLocation = location;
                return;
            }

            lock (members._sync)
            {
                if (members._indexReliable && members._entries != null && members._entries.TryGetValue(player, out Entry entry))
                {
                    Point next = BucketOf(location);
                    if (entry.Bucket != next)
                    {
                        members.RemoveFromBucket(entry);
                        entry.Bucket = next;
                        members.AddToBucket(entry);
                    }
                }
                player.Info.CurrentLocation = location;
            }
        }
    }

    private static Point BucketLimit(Point center, int range, bool lower)
    {
        long dx = lower ? -(long)range : range;
        return new Point((int)Math.Clamp((long)center.X + dx, int.MinValue, int.MaxValue) >> BucketShift,
                         (int)Math.Clamp((long)center.Y + dx, int.MinValue, int.MaxValue) >> BucketShift);
    }

    // A broad-phase query uses the list path for large ranges or dense maps
    // where collecting and sorting candidates would cost more than scanning.
    // Returned indexed candidates are a snapshot in original map join order.
    internal CandidateSet GetNearbyCandidates(Point center, int range)
    {
        // A small map never needs to acquire the spatial-index lock.
        if (_entries == null) return new CandidateSet(_players);
        lock (_sync)
        {
            if (!_indexReliable || _entries == null || range < 0)
                return new CandidateSet(_players);

            Point min = BucketLimit(center, range, true), max = BucketLimit(center, range, false);
            long bucketCount = (long)(max.X - min.X + 1) * (max.Y - min.Y + 1);
            if (bucketCount >= _players.Count)
                return new CandidateSet(_players);

            int count = 0;
            for (int y = min.Y; y <= max.Y; y++)
                for (int x = min.X; x <= max.X; x++)
                    if (_buckets.TryGetValue(new Point(x, y), out List<Entry> bucket))
                    {
                        count += bucket.Count;
                        if (count >= _players.Count / 3)
                            return new CandidateSet(_players);
                    }

            if (count == 0) return default;
            Entry[] matches = ArrayPool<Entry>.Shared.Rent(count);
            try
            {
                int offset = 0;
                for (int y = min.Y; y <= max.Y; y++)
                    for (int x = min.X; x <= max.X; x++)
                        if (_buckets.TryGetValue(new Point(x, y), out List<Entry> bucket))
                        {
                            bucket.CopyTo(matches, offset);
                            offset += bucket.Count;
                        }

                matches.AsSpan(0, count).Sort(static (a, b) => a.Sequence.CompareTo(b.Sequence));
                return new CandidateSet(matches, count);
            }
            catch
            {
                ArrayPool<Entry>.Shared.Return(matches, clearArray: true);
                throw;
            }
        }
    }

    internal bool AnyInRange(Point center, int range)
    {
        if (_entries == null || _players.Count < 128)
            return ScanInRange(center, range);
        lock (_sync)
        {
            if (_indexReliable && _entries != null && range >= 0)
            {
                Point min = BucketLimit(center, range, true), max = BucketLimit(center, range, false);
                long bucketCount = (long)(max.X - min.X + 1) * (max.Y - min.Y + 1);
                if (bucketCount < _players.Count)
                {
                    for (int y = min.Y; y <= max.Y; y++)
                        for (int x = min.X; x <= max.X; x++)
                        {
                            if (!_buckets.TryGetValue(new Point(x, y), out List<Entry> bucket))
                                continue;
                            foreach (Entry entry in bucket)
                                if (Functions.InRange(center, entry.Player.CurrentLocation, range))
                                    return true;
                        }
                    return false;
                }
            }

            return ScanInRange(center, range);
        }
    }

    private bool ScanInRange(Point center, int range)
    {
        for (int i = 0; i < _players.Count; i++)
            if (Functions.InRange(center, _players[i].CurrentLocation, range))
                return true;
        return false;
    }
}
