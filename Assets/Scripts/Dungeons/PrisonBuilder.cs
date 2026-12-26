using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>The pieces of a red brick prison, all on an eight metre grid (the Red Prison kit).</summary>
    [System.Serializable]
    public sealed class PrisonKit
    {
        [Tooltip("Plain floor tiles, 8 by 8 m, one picked per cell.")]
        public GameObject[] Floors;
        [Tooltip("A floor tile with a glowing grate in it, now and then in a room.")]
        public GameObject Lava;
        [Tooltip("A straight wall, 2 m thick, 6 m high, 8 m long along z.")]
        public GameObject Wall;
        [Tooltip("The same wall with a cell door in it, the door on its -x side.")]
        public GameObject CellDoor;
        [Tooltip("Pillars that stand where walls turn a corner and along long walls.")]
        public GameObject[] Pillars;
        [Tooltip("A lantern on a post against a wall, hanging out towards -x.")]
        public GameObject Lantern;
        [Tooltip("A tall fire basket that stands in a room.")]
        public GameObject Brazier;
        [Tooltip("Things that stand on the floor against the walls: barrels, bowls, cages.")]
        public GameObject[] Props;
        [Tooltip("A cage hung on a chain from the roof.")]
        public GameObject HangingCage;
        [Tooltip("Shackles on a wall.")]
        public GameObject Shackles;
        [Tooltip("Stands at the far end of the last room of a great dungeon.")]
        public GameObject Centrepiece;

        public bool IsSet => Wall != null && Floors != null && Floors.Length > 0;
    }

    /// <summary>
    /// Builds a dungeon as a red brick prison from its seed: rooms on a grid of eight metre cells, joined by straight
    /// halls, floored and roofed with tiles, walled all round, pillars at every corner and along long walls, lanterns
    /// on the walls, fire baskets and glowing grates in the rooms, cages, shackles and cell doors. The first room has
    /// the way out; the farthest is the last, where a great dungeon keeps its master.
    /// </summary>
    public static class PrisonBuilder
    {
        const float Cell = 8f;
        const float WallThickness = 2f, StoreyHeight = 6f;
        const float RoofDrop = 0.04f, PillarHeight = 6.06f;
        // How far behind a cell door its back wall stands.
        const float CellDepth = 3.5f;
        static readonly Color FireLight = new Color(1f, 0.5f, 0.28f);

        struct Room
        {
            public Vector2Int Slot;
            public RectInt Cells;
            public int Depth;
            public Vector2Int Centre => new Vector2Int(Cells.x + Cells.width / 2, Cells.y + Cells.height / 2);
        }

        public static DungeonBuilder.Result Build(DungeonInfo info, Vector3 origin, PrisonKit kit)
        {
            var random = new System.Random(info.Seed);
            bool raid = info.IsRaid;
            int stride = raid ? 6 : 4;
            int storeys = raid ? 2 : 1;
            float height = storeys * StoreyHeight;

            // Rooms: a random walk over slots, each new one beside an old one.
            var rooms = new List<Room>();
            var links = new List<(int a, int b)>();
            var bySlot = new Dictionary<Vector2Int, int>();
            Vector2Int[] ways = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            rooms.Add(MakeRoom(Vector2Int.zero, 0, raid, stride, random));
            bySlot[Vector2Int.zero] = 0;
            for (int tries = 0; rooms.Count < info.Rooms && tries < 500; tries++)
            {
                int from = random.Next(rooms.Count);
                if (random.NextDouble() < 0.5) from = rooms.Count - 1;
                Vector2Int slot = rooms[from].Slot + ways[random.Next(4)];
                if (bySlot.ContainsKey(slot)) continue;
                bySlot[slot] = rooms.Count;
                rooms.Add(MakeRoom(slot, rooms[from].Depth + 1, raid, stride, random));
                links.Add((from, rooms.Count - 1));
            }
            foreach (var pair in bySlot)
                foreach (Vector2Int way in new[] { Vector2Int.right, Vector2Int.up })
                    if (bySlot.TryGetValue(pair.Key + way, out int other) && random.NextDouble() < 0.18 && !Linked(links, pair.Value, other))
                        links.Add((pair.Value, other));

            // The farthest room is the last; a great dungeon's master gets a bigger hall.
            int last = 0;
            for (int i = 1; i < rooms.Count; i++)
                if (rooms[i].Depth > rooms[last].Depth) last = i;
            if (raid)
            {
                Room hall = rooms[last];
                hall.Cells = new RectInt(hall.Slot.x * stride - 2, hall.Slot.y * stride - 2, 5, 5);
                rooms[last] = hall;
            }

            // Which cells are floor, and which room each belongs to (-1 for halls).
            var open = new Dictionary<Vector2Int, int>();
            for (int i = 0; i < rooms.Count; i++)
                foreach (Vector2Int c in rooms[i].Cells.allPositionsWithin) open[c] = i;
            foreach (var (a, b) in links)
            {
                Vector2Int p = rooms[a].Slot * stride, q = rooms[b].Slot * stride;
                Vector2Int step = new Vector2Int(System.Math.Sign(q.x - p.x), System.Math.Sign(q.y - p.y));
                for (Vector2Int c = p; c != q; c += step)
                    if (!open.ContainsKey(c)) open[c] = -1;
            }

            var result = new DungeonBuilder.Result { Root = new GameObject("Dungeon " + info.Name) };
            Transform root = result.Root.transform;
            root.position = origin;
            var still = new GameObject("Structure").transform;
            still.SetParent(root, false);
            var lights = new GameObject("Lights").transform;
            lights.SetParent(root, false);
            var things = new GameObject("Things").transform;
            things.SetParent(root, false);

            // Floor and roof.
            var used = new HashSet<Vector2Int>();
            for (int i = 0; i < rooms.Count; i++)
            {
                // One glowing grate in most rooms past the first, away from the walls and the way through.
                if (i == 0 || kit.Lava == null || random.NextDouble() < 0.3) continue;
                RectInt r = rooms[i].Cells;
                if (r.width < 3 || r.height < 3) continue;
                Vector2Int c = new Vector2Int(r.x + 1 + random.Next(r.width - 2), r.y + 1 + random.Next(r.height - 2));
                if (c == rooms[i].Centre) continue;
                Place(kit.Lava, still, origin, c, 0f, Turn(random));
                Glow(lights, origin + At(c) + Vector3.up * 0.6f, new Color(1f, 0.35f, 0.15f), 13f, 9f);
                used.Add(c);
            }
            foreach (var pair in open)
            {
                Vector2Int c = pair.Key;
                if (!used.Contains(c))
                {
                    // Halls take the plainer tiles.
                    int pick = pair.Value < 0 ? 0 : random.Next(kit.Floors.Length);
                    Place(kit.Floors[pick], still, origin, c, 0f, Turn(random));
                }
                // The underside of a floor tile, high overhead, is the roof: a hair below the tops of the walls, so the
                // two never lie in one plane and flicker.
                Place(kit.Floors[0], still, origin, c, height - RoofDrop, Turn(random));
                Box(still, origin + At(c) + Vector3.down * 0.25f, new Vector3(Cell, 0.5f, Cell));
                Box(still, origin + At(c) + Vector3.up * (height + 0.25f), new Vector3(Cell, 0.5f, Cell));
            }

            // Walls: wherever floor meets no floor. Now and then a cell door looks into a room.
            Vector2Int[] sides = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            int wallCount = 0;
            foreach (var pair in open)
            {
                Vector2Int c = pair.Key;
                foreach (Vector2Int side in sides)
                {
                    if (open.ContainsKey(c + side)) continue;
                    Vector3 edge = origin + At(c) + new Vector3(side.x, 0f, side.y) * (Cell * 0.5f);
                    float yaw = Facing(side);
                    bool barred = false;
                    for (int s = 0; s < storeys; s++)
                    {
                        bool door = s == 0 && pair.Value > 0 && kit.CellDoor != null && random.NextDouble() < 0.14;
                        barred |= door;
                        Spawn(door ? kit.CellDoor : kit.Wall, still, edge + Vector3.up * (s * StoreyHeight), yaw);
                        if (!door) continue;
                        // A shallow cell behind the bars, so nothing outside the prison shows through them.
                        Vector3 away = new Vector3(side.x, 0f, side.y);
                        Vector3 along = new Vector3(side.y, 0f, side.x);
                        Spawn(kit.Wall, still, edge + away * CellDepth, yaw);
                        // Floor and roof of the cell, from where the room's floor stops right up to the back wall, so
                        // no gap under the bars shows the sky: tiles squeezed to that depth (the piece's x runs outward).
                        float deep = CellDepth - WallThickness * 0.5f + 0.1f;
                        foreach (float y in new[] { 0f, StoreyHeight - RoofDrop })
                            Spawn(kit.Floors[0], still, edge + away * (deep * 0.5f) + Vector3.up * y, yaw).transform.localScale = new Vector3(deep / Cell, 1f, 1f);
                        // Its two side walls, squeezed to the same depth, close it in for a look through the bars at a slant.
                        foreach (float end in new[] { -1f, 1f })
                            Spawn(kit.Wall, still, edge + away * (deep * 0.5f + 0.5f) + along * (end * (Cell * 0.5f + WallThickness * 0.5f - 0.3f)),
                                Facing(new Vector2Int(Mathf.RoundToInt(along.x * end), Mathf.RoundToInt(along.z * end)))).transform.localScale = new Vector3(1f, 1f, (deep + 1f) / Cell);
                    }
                    Vector3 size = side.x != 0 ? new Vector3(WallThickness, height, Cell) : new Vector3(Cell, height, WallThickness);
                    Box(still, edge + Vector3.up * (height * 0.5f), size);

                    // A lantern on every third stretch of wall, and shackles on some of the others in rooms.
                    Vector3 face = edge - new Vector3(side.x, 0f, side.y) * (WallThickness * 0.5f);
                    wallCount++;
                    // Never in front of a cell door, where the post would stand in the bars.
                    if (kit.Lantern != null && wallCount % 3 == 0 && !barred)
                    {
                        GameObject lantern = Spawn(kit.Lantern, things, face, yaw);
                        Light light = lantern.GetComponentInChildren<Light>();
                        // The flame hangs out from the post; the light goes there.
                        Vector3 flame = lantern.transform.TransformPoint(new Vector3(-1.9f, 3f, 0f));
                        if (light != null) Object.Destroy(light.gameObject);
                        Glow(lights, flame, FireLight, raid ? 16f : 13f, raid ? 11f : 9f);
                    }
                    else if (kit.Shackles != null && pair.Value > 0 && random.NextDouble() < 0.12 && !barred)
                        Spawn(kit.Shackles, things, face + Vector3.up * 2.4f - new Vector3(side.x, 0f, side.y) * 0.25f, yaw);
                }
            }

            // Pillars at every corner, inside or out, and along long straight walls in rooms.
            if (kit.Pillars != null && kit.Pillars.Length > 0)
            {
                var corners = new HashSet<Vector2Int>();
                foreach (var pair in open)
                    for (int dx = 0; dx <= 1; dx++)
                    for (int dz = 0; dz <= 1; dz++)
                        corners.Add(pair.Key + new Vector2Int(dx, dz));
                foreach (Vector2Int v in corners)
                {
                    // The four cells round this point: SW, SE, NW, NE.
                    bool sw = open.ContainsKey(v + new Vector2Int(-1, -1)), se = open.ContainsKey(v + new Vector2Int(0, -1));
                    bool nw = open.ContainsKey(v + new Vector2Int(-1, 0)), ne = open.ContainsKey(v);
                    int count = (sw ? 1 : 0) + (se ? 1 : 0) + (nw ? 1 : 0) + (ne ? 1 : 0);
                    if (count == 0 || count == 4) continue;
                    bool straight = count == 2 && ((sw && se) || (nw && ne) || (sw && nw) || (se && ne));
                    if (straight)
                    {
                        // Along a wall: every other point, and only beside a room.
                        int room = Mathf.Max(sw ? open[v + new Vector2Int(-1, -1)] : -1, ne ? open[v] : -1,
                            se ? open[v + new Vector2Int(0, -1)] : -1, nw ? open[v + new Vector2Int(-1, 0)] : -1);
                        if (room < 0 || (v.x + v.y) % 2 != 0) continue;
                    }
                    Vector3 at = origin + new Vector3((v.x - 0.5f) * Cell, 0f, (v.y - 0.5f) * Cell);
                    // A pillar along a straight wall stands half out of it into the room. Sunk in the wall's middle,
                    // only its bands and ledges poked out of the bricks, like the rungs of a ladder.
                    if (straight)
                    {
                        Vector3 into = (sw && se) ? Vector3.back : (nw && ne) ? Vector3.forward : (sw && nw) ? Vector3.left : Vector3.right;
                        at += into * (WallThickness * 0.5f);
                    }
                    GameObject model = kit.Pillars[straight ? Mathf.Min(1, kit.Pillars.Length - 1) : 0];
                    // Stacked on the one below's real height, so their sides never overlap in one plane.
                    for (int s = 0; s < storeys; s++) Spawn(model, still, at + Vector3.up * (s * PillarHeight), 0f);
                    Box(still, at + Vector3.up * (height * 0.5f), new Vector3(3.2f, height, 3.2f));
                }
            }

            // Hall lights: a lantern on alternate sides every second cell is done by the walls; add a soft fill.
            foreach (var pair in open)
                if (pair.Value < 0 && (pair.Key.x + pair.Key.y) % 3 == 0)
                    Glow(lights, origin + At(pair.Key) + Vector3.up * (height - 1.5f), FireLight, 12f, 4f);

            // Each room: fire baskets, things against the walls, cages from the roof, and who waits there.
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                Vector3 middle = origin + At(room.Centre);
                Vector2 half = new Vector2(room.Cells.width, room.Cells.height) * (Cell * 0.5f);
                Vector3 centre = origin + new Vector3((room.Cells.x + room.Cells.width * 0.5f - 0.5f) * Cell, 0f, (room.Cells.y + room.Cells.height * 0.5f - 0.5f) * Cell);

                if (kit.Brazier != null)
                {
                    int baskets = i == last || room.Cells.width * room.Cells.height >= 12 ? 2 : 1;
                    for (int k = 0; k < baskets; k++)
                    {
                        Vector3 at = centre + new Vector3((k == 0 ? -1f : 1f) * half.x * 0.45f, 0f, (k == 0 ? 1f : -1f) * half.y * 0.4f);
                        GameObject basket = Spawn(kit.Brazier, things, at, (float)random.NextDouble() * 360f);
                        Light light = basket.GetComponentInChildren<Light>();
                        if (light != null) Object.Destroy(light.gameObject);
                        Glow(lights, at + Vector3.up * 3.6f, FireLight, raid ? 22f : 18f, raid ? 16f : 12f);
                        Solid(basket);
                    }
                }

                if (kit.Props != null && kit.Props.Length > 0)
                {
                    int count = 2 + random.Next(raid ? 5 : 3);
                    for (int k = 0; k < count; k++)
                    {
                        // Against one of the walls, clear of the middle of it where a hall may open.
                        int wall = random.Next(4);
                        float along = ((float)random.NextDouble() * 2f - 1f) * 0.8f;
                        if (Mathf.Abs(along) < 0.2f) along = 0.6f * Mathf.Sign(along + 0.01f);
                        Vector3 inward;
                        Vector3 at = Against(centre, half, wall, along, 2.6f, out inward);
                        if (!open.ContainsKey(CellOf(at - origin))) continue;
                        GameObject prop = kit.Props[random.Next(kit.Props.Length)];
                        GameObject thing = Spawn(prop, things, at, Quaternion.LookRotation(inward).eulerAngles.y + (float)(random.NextDouble() * 40.0 - 20.0));
                        Sit(thing, at.y);
                        Solid(thing);
                    }
                }

                if (kit.HangingCage != null && i > 0 && random.NextDouble() < (raid ? 0.7 : 0.45))
                {
                    Vector3 at = centre + new Vector3(((float)random.NextDouble() - 0.5f) * half.x, 0f, ((float)random.NextDouble() - 0.5f) * half.y);
                    GameObject cage = Spawn(kit.HangingCage, things, at, (float)random.NextDouble() * 360f);
                    Bounds b = BoundsOf(cage);
                    cage.transform.position += Vector3.up * (origin.y + height - 0.1f - b.max.y);
                }

                if (i == last && raid && kit.Centrepiece != null)
                {
                    Vector3 at = centre + new Vector3(0f, 0f, half.y - 4.5f);
                    GameObject piece = Spawn(kit.Centrepiece, things, at, 180f);
                    Sit(piece, at.y);
                    Solid(piece);
                }

                if (i == 0) continue;
                int foes = raid ? 1 + random.Next(3) : 1 + random.Next(Mathf.Min(3, info.Level + 1));
                if (i == last && raid) result.Enemies.Add((middle + Vector3.up * 0.2f, true));
                for (int k = 0; k < foes; k++)
                {
                    Vector3 spot = centre + new Vector3(((float)random.NextDouble() - 0.5f) * (half.x - 3f) * 2f, 0.2f, ((float)random.NextDouble() - 0.5f) * (half.y - 3f) * 2f);
                    result.Enemies.Add((spot, false));
                }
            }

            // Many small pieces drawn as few.
            StaticBatchingUtility.Combine(still.gameObject);

            // For the map.
            result.Cells = open;
            result.GridOrigin = origin;
            result.CellSize = Cell;
            result.BossRoom = raid ? last : -1;

            // Comes in against a wall of the first room with no hall in it, facing in, with the way out behind.
            Room first = rooms[0];
            Vector2Int back = Vector2Int.down;
            foreach (Vector2Int side in new[] { Vector2Int.down, Vector2Int.left, Vector2Int.right, Vector2Int.up })
            {
                Vector2Int mouth = first.Centre + new Vector2Int(side.x * (side.x > 0 ? first.Cells.width - first.Cells.width / 2 : first.Cells.width / 2 + 1),
                    side.y * (side.y > 0 ? first.Cells.height - first.Cells.height / 2 : first.Cells.height / 2 + 1));
                if (!open.ContainsKey(mouth)) { back = side; break; }
            }
            Vector3 firstCentre = origin + new Vector3((first.Cells.x + first.Cells.width * 0.5f - 0.5f) * Cell, 0f, (first.Cells.y + first.Cells.height * 0.5f - 0.5f) * Cell);
            float reach = (back.x != 0 ? first.Cells.width : first.Cells.height) * Cell * 0.5f;
            Vector3 outward = new Vector3(back.x, 0f, back.y);
            result.Exit = firstCentre + outward * (reach - WallThickness - 0.4f);
            result.Start = result.Exit - outward * 1.8f + Vector3.up * 0.2f;
            result.Facing = Quaternion.LookRotation(-outward);
            // Daylight falling in where the way out is.
            var day = new GameObject("Daylight").AddComponent<Light>();
            day.transform.SetParent(root, false);
            day.transform.position = result.Exit + Vector3.up * 3.5f - outward * 1f;
            day.type = LightType.Point;
            day.color = new Color(0.65f, 0.75f, 0.95f);
            day.range = 16f;
            day.intensity = 12f;
            day.shadows = LightShadows.None;
            return result;
        }

        static Room MakeRoom(Vector2Int slot, int depth, bool raid, int stride, System.Random random)
        {
            int low = raid ? 3 : 2, high = raid ? 4 : 3;
            int w = low + random.Next(high - low + 1), h = low + random.Next(high - low + 1);
            Vector2Int c = slot * stride;
            return new Room { Slot = slot, Depth = depth, Cells = new RectInt(c.x - (w - 1) / 2, c.y - (h - 1) / 2, w, h) };
        }

        static bool Linked(List<(int a, int b)> links, int a, int b)
        {
            foreach (var link in links)
                if ((link.a == a && link.b == b) || (link.a == b && link.b == a)) return true;
            return false;
        }

        static Vector3 At(Vector2Int cell) => new Vector3(cell.x * Cell, 0f, cell.y * Cell);
        static Vector2Int CellOf(Vector3 local) => new Vector2Int(Mathf.RoundToInt(local.x / Cell), Mathf.RoundToInt(local.z / Cell));
        static float Turn(System.Random random) => random.Next(4) * 90f;

        /// <summary>The turn that puts a piece's -x side towards the floor inside: a wall's room side, a lantern's reach.</summary>
        static float Facing(Vector2Int side) => side.x > 0 ? 0f : side.x < 0 ? 180f : side.y > 0 ? -90f : 90f;

        /// <summary>A point against one wall of a room, this far in; inward is the way into the room.</summary>
        static Vector3 Against(Vector3 centre, Vector2 half, int wall, float along, float inset, out Vector3 inward)
        {
            switch (wall)
            {
                case 0: inward = Vector3.left; return centre + new Vector3(half.x - inset, 0f, along * half.y);
                case 1: inward = Vector3.right; return centre + new Vector3(-half.x + inset, 0f, along * half.y);
                case 2: inward = Vector3.back; return centre + new Vector3(along * half.x, 0f, half.y - inset);
                default: inward = Vector3.forward; return centre + new Vector3(along * half.x, 0f, -half.y + inset);
            }
        }

        static void Place(GameObject model, Transform parent, Vector3 origin, Vector2Int cell, float y, float yaw) =>
            Spawn(model, parent, origin + At(cell) + Vector3.up * y, yaw);

        static GameObject Spawn(GameObject model, Transform parent, Vector3 at, float yaw)
        {
            GameObject thing = Object.Instantiate(model, at, Quaternion.Euler(0f, yaw, 0f), parent);
            foreach (Renderer renderer in thing.GetComponentsInChildren<Renderer>())
                if (!(renderer is ParticleSystemRenderer)) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return thing;
        }

        /// <summary>Stands it on the floor, whatever height its pivot is at.</summary>
        static void Sit(GameObject thing, float floor)
        {
            Bounds b = BoundsOf(thing);
            thing.transform.position += Vector3.up * (floor - b.min.y);
        }

        /// <summary>A box round it that people bump into.</summary>
        static void Solid(GameObject thing)
        {
            Bounds b = BoundsOf(thing);
            var box = thing.AddComponent<BoxCollider>();
            box.center = thing.transform.InverseTransformPoint(b.center);
            Vector3 size = thing.transform.InverseTransformVector(b.size);
            box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.85f;
        }

        static void Box(Transform parent, Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Block");
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.AddComponent<BoxCollider>().size = size;
        }

        static void Glow(Transform parent, Vector3 at, Color color, float range, float intensity)
        {
            var light = new GameObject("Fire Light").AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = at;
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.gameObject.AddComponent<Flicker>().Setup(light);
        }

        static Bounds BoundsOf(GameObject thing)
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (Renderer r in thing.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any) bounds = new Bounds(thing.transform.position, Vector3.zero);
            return bounds;
        }
    }
}
