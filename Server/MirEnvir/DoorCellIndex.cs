// SPDX-License-Identifier: GPL-3.0-only
namespace Server.MirEnvir
{
    /// <summary>
    /// Stores only populated door cells. All members of a native door group
    /// still reference the exact same Door instance registered by Map.AddDoor.
    /// </summary>
    public sealed class DoorCellIndex
    {
        private readonly int _width, _height;
        private Dictionary<long, Door> _doors;
        // A cheap rejection path for ordinary movement. Columns are marked on
        // first use; a removed door may leave its harmless marker behind.
        private bool[] _doorColumns;

        public DoorCellIndex(int width, int height)
        {
            if (width < 0 || height < 0) throw new OverflowException();
            _width = width;
            _height = height;
        }

        // Diagnostic count of actual indexed door cells, not door groups.
        public int Count => _doors?.Count ?? 0;

        public Door this[int x, int y]
        {
            get
            {
                CheckBounds(x, y);
                if (_doorColumns == null || !_doorColumns[x]) return null;
                return _doors.TryGetValue(Key(x, y), out var door) ? door : null;
            }
            set
            {
                CheckBounds(x, y);
                if (value == null)
                {
                    _doors?.Remove(Key(x, y));
                    return;
                }
                _doors ??= new Dictionary<long, Door>();
                _doorColumns ??= new bool[_width];
                _doors[Key(x, y)] = value;
                _doorColumns[x] = true;
            }
        }

        private long Key(int x, int y) => (long)x * _height + y;

        private void CheckBounds(int x, int y)
        {
            // Preserve the dense array's invalid-index behavior, including
            // negative coordinates and zero-sized maps.
            if ((uint)x >= (uint)_width || (uint)y >= (uint)_height)
                throw new IndexOutOfRangeException();
        }
    }
}
