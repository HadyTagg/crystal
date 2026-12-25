// SPDX-License-Identifier: GPL-3.0-only
using System.Collections;
using System.Drawing;

namespace Server.MirEnvir
{
    // The source list is the map's stable walkable-tile cache. Each slice
    // describes a contiguous range in that list and its first logical index.
    // A random logical index is resolved by binary search; enumeration is linear.
    internal sealed class SpawnCandidateList : IReadOnlyList<Point>
    {
        internal readonly record struct Slice(int SourceStart, int FirstCandidate);

        private readonly List<Point> _source;
        private readonly Slice[] _slices;

        public int Count { get; }

        internal SpawnCandidateList(List<Point> source, Slice[] slices, int count)
        {
            _source = source;
            _slices = slices;
            Count = count;
        }

        // Exposed internally for diagnostics/benchmarking, never gameplay.
        internal int SliceCount => _slices.Length;

        public Point this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count)
                    throw new ArgumentOutOfRangeException(nameof(index));

                int first = 0, last = _slices.Length - 1;
                while (first < last)
                {
                    int mid = first + (last - first + 1) / 2;
                    if (_slices[mid].FirstCandidate <= index) first = mid;
                    else last = mid - 1;
                }

                Slice slice = _slices[first];
                return _source[slice.SourceStart + (index - slice.FirstCandidate)];
            }
        }

        public IEnumerator<Point> GetEnumerator()
        {
            for (int i = 0; i < _slices.Length; i++)
            {
                Slice slice = _slices[i];
                int next = i + 1 == _slices.Length ? Count : _slices[i + 1].FirstCandidate;
                int length = next - slice.FirstCandidate;
                for (int offset = 0; offset < length; offset++)
                    yield return _source[slice.SourceStart + offset];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
