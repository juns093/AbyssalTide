using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The map of the dungeon one is in, drawn as one goes: a room shows whole the moment one steps into it, with the
    /// mouths of the halls leading out of it, and a hall shows a cell or so ahead. It is a small picture, two pixels
    /// to the metre: red says floor that has been seen, green the walls round it, blue the way out and alpha the
    /// master's hall. The compass in the health orb paints it.
    /// </summary>
    public sealed class DungeonMap
    {
        const int PixelsPerCell = 16;
        const int WallPixels = 3;

        readonly Dictionary<Vector2Int, int> _cells;
        readonly Vector3 _origin;
        readonly float _cell;
        readonly RectInt _bounds;
        readonly HashSet<Vector2Int> _seen = new HashSet<Vector2Int>();
        readonly HashSet<int> _roomsSeen = new HashSet<int>();
        readonly Vector2Int _exitCell;
        readonly Vector2 _exitAt;
        readonly int _bossRoom;
        readonly Color32[] _pixels;
        Vector2Int _lastCell = new Vector2Int(int.MinValue, int.MinValue);
        bool _dirty;

        public Texture2D Texture { get; }
        /// <summary>World x, z of the picture's lower left corner, and metres across it in x and z.</summary>
        public Vector4 Area { get; }

        public DungeonMap(DungeonBuilder.Result built)
        {
            _cells = built.Cells;
            _origin = built.GridOrigin;
            _cell = built.CellSize;
            _bossRoom = built.BossRoom;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (Vector2Int c in _cells.Keys)
            {
                minX = Mathf.Min(minX, c.x); minY = Mathf.Min(minY, c.y);
                maxX = Mathf.Max(maxX, c.x); maxY = Mathf.Max(maxY, c.y);
            }
            // A cell of margin all round.
            _bounds = new RectInt(minX - 1, minY - 1, maxX - minX + 3, maxY - minY + 3);
            int w = _bounds.width * PixelsPerCell, h = _bounds.height * PixelsPerCell;
            Texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Dungeon Map", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _pixels = new Color32[w * h];
            Texture.SetPixels32(_pixels);
            Texture.Apply(false);
            Area = new Vector4(_origin.x + (_bounds.x - 0.5f) * _cell, _origin.z + (_bounds.y - 0.5f) * _cell, _bounds.width * _cell, _bounds.height * _cell);
            _exitCell = CellOf(built.Exit);
            _exitAt = Pixel(built.Exit);
        }

        public void Dispose()
        {
            if (Texture != null) Object.Destroy(Texture);
        }

        Vector2Int CellOf(Vector3 world) => new Vector2Int(Mathf.RoundToInt((world.x - _origin.x) / _cell), Mathf.RoundToInt((world.z - _origin.z) / _cell));

        Vector2 Pixel(Vector3 world) => new Vector2((world.x - Area.x) / _cell * PixelsPerCell, (world.z - Area.y) / _cell * PixelsPerCell);

        /// <summary>Uncovers what can be seen from here. Cheap when nothing new comes into view.</summary>
        public void Reveal(Vector3 at)
        {
            Vector2Int here = CellOf(at);
            if (here == _lastCell) return;
            _lastCell = here;
            if (!_cells.TryGetValue(here, out int room)) return;
            if (room >= 0 && _roomsSeen.Add(room))
            {
                // The whole room, and the first cell of every hall that leaves it.
                foreach (var pair in _cells)
                {
                    if (pair.Value != room) continue;
                    See(pair.Key);
                    foreach (Vector2Int side in Sides)
                        if (_cells.TryGetValue(pair.Key + side, out int next) && next < 0) See(pair.Key + side);
                }
            }
            // Round about, a cell each way and one more straight on down a hall.
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (_cells.ContainsKey(here + new Vector2Int(dx, dy))) See(here + new Vector2Int(dx, dy));
            foreach (Vector2Int side in Sides)
                if (_cells.ContainsKey(here + side) && _cells.ContainsKey(here + side * 2)) See(here + side * 2);
            if (_dirty)
            {
                Texture.SetPixels32(_pixels);
                Texture.Apply(false);
                _dirty = false;
            }
        }

        static readonly Vector2Int[] Sides = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

        void See(Vector2Int cell)
        {
            if (!_seen.Add(cell)) return;
            _dirty = true;
            int w = Texture.width;
            int px = (cell.x - _bounds.x) * PixelsPerCell, py = (cell.y - _bounds.y) * PixelsPerCell;
            bool boss = _bossRoom >= 0 && _cells[cell] == _bossRoom;
            bool right = _cells.ContainsKey(cell + Vector2Int.right), left = _cells.ContainsKey(cell + Vector2Int.left);
            bool up = _cells.ContainsKey(cell + Vector2Int.up), down = _cells.ContainsKey(cell + Vector2Int.down);
            for (int y = 0; y < PixelsPerCell; y++)
            for (int x = 0; x < PixelsPerCell; x++)
            {
                bool wall = (!left && x < WallPixels) || (!right && x >= PixelsPerCell - WallPixels)
                    || (!down && y < WallPixels) || (!up && y >= PixelsPerCell - WallPixels);
                // Inside corners where two open sides meet a solid diagonal.
                if (!wall && x < WallPixels && y < WallPixels && !_cells.ContainsKey(cell + new Vector2Int(-1, -1))) wall = true;
                if (!wall && x >= PixelsPerCell - WallPixels && y < WallPixels && !_cells.ContainsKey(cell + new Vector2Int(1, -1))) wall = true;
                if (!wall && x < WallPixels && y >= PixelsPerCell - WallPixels && !_cells.ContainsKey(cell + new Vector2Int(-1, 1))) wall = true;
                if (!wall && x >= PixelsPerCell - WallPixels && y >= PixelsPerCell - WallPixels && !_cells.ContainsKey(cell + new Vector2Int(1, 1))) wall = true;
                int i = (py + y) * w + px + x;
                Color32 c = _pixels[i];
                c.r = 255;
                c.g = wall ? (byte)255 : (byte)0;
                c.a = boss ? (byte)255 : (byte)0;
                _pixels[i] = c;
            }
            if (cell == _exitCell) Dot(_exitAt, 3.5f);
        }

        /// <summary>A round mark in the blue channel.</summary>
        void Dot(Vector2 centre, float radius)
        {
            int w = Texture.width, h = Texture.height;
            for (int y = Mathf.FloorToInt(centre.y - radius - 1); y <= Mathf.CeilToInt(centre.y + radius + 1); y++)
            for (int x = Mathf.FloorToInt(centre.x - radius - 1); x <= Mathf.CeilToInt(centre.x + radius + 1); x++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), centre);
                if (d > radius + 0.5f) continue;
                int i = y * w + x;
                Color32 c = _pixels[i];
                c.b = (byte)Mathf.Clamp(255f * (radius + 0.5f - d), 0f, 255f);
                _pixels[i] = c;
            }
        }
    }
}
