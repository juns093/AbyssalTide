using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Makes the inside of a cave from its seed: rooms on a loose grid joined by tunnels, one rough rock mesh for floor,
    /// walls and roof, a fire in every room, lanterns along the walls of rooms and tunnels, rocks and a few crates and
    /// barrels against the walls, and where the skeletons stand. The first room has
    /// the way out; the farthest is the last, where a great dungeon keeps its master.
    /// </summary>
    public static class DungeonBuilder
    {
        const float Tile = 2f;

        public sealed class Result
        {
            public GameObject Root;
            public Vector3 Start;
            public Quaternion Facing;
            public Vector3 Exit;
            public readonly List<(Vector3 at, bool boss)> Enemies = new List<(Vector3, bool)>();
            /// <summary>For the map: which grid cells are floor and which room each is in (-1 for halls). Null if not built on a grid.</summary>
            public Dictionary<Vector2Int, int> Cells;
            /// <summary>World position of cell (0, 0)'s middle, and how wide a cell is.</summary>
            public Vector3 GridOrigin;
            public float CellSize;
            public int BossRoom = -1;
        }

        struct Room
        {
            public Vector2Int Cell;
            public Vector2 Centre;
            public Vector2 Half;
            public int Depth;
        }

        /// <summary>The models a cave is dressed with.</summary>
        public sealed class Kit
        {
            public Material Floor, Rock;
            /// <summary>Rocks to strew along the walls.</summary>
            public Transform[] Rocks;
            /// <summary>A lantern on a wall bracket: post towards +z, lantern hanging out towards -z.</summary>
            public GameObject Lantern;
            /// <summary>Crates, barrels and such, left standing against the walls.</summary>
            public GameObject[] Clutter;
        }

        public static Result Build(DungeonInfo info, Vector3 origin, Kit kit)
        {
            var random = new System.Random(info.Seed);
            // Rooms large enough to fight in with the camera over the shoulder, tunnels two or three abreast.
            float spacing = info.IsRaid ? 48f : 34f;
            float corridor = info.IsRaid ? 8f : 6f;
            float height = info.IsRaid ? 14f : 9f;

            // Rooms: a random walk over grid cells, each new one beside an old one.
            var rooms = new List<Room>();
            var links = new List<(int a, int b)>();
            var byCell = new Dictionary<Vector2Int, int>();
            Vector2Int[] ways = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            rooms.Add(MakeRoom(Vector2Int.zero, 0, info, spacing, random));
            byCell[Vector2Int.zero] = 0;
            for (int tries = 0; rooms.Count < info.Rooms && tries < 500; tries++)
            {
                int from = random.Next(rooms.Count);
                // Leans away from the start, so the cave goes somewhere instead of curling up.
                if (random.NextDouble() < 0.5) from = rooms.Count - 1;
                Vector2Int cell = rooms[from].Cell + ways[random.Next(4)];
                if (byCell.ContainsKey(cell)) continue;
                byCell[cell] = rooms.Count;
                rooms.Add(MakeRoom(cell, rooms[from].Depth + 1, info, spacing, random));
                links.Add((from, rooms.Count - 1));
            }
            // A few extra tunnels make loops.
            foreach (var pair in byCell)
                foreach (Vector2Int way in new[] { Vector2Int.right, Vector2Int.up })
                    if (byCell.TryGetValue(pair.Key + way, out int other) && random.NextDouble() < 0.18 && !Linked(links, pair.Value, other))
                        links.Add((pair.Value, other));

            // Floor tiles on a grid.
            var open = new HashSet<Vector2Int>();
            foreach (Room room in rooms) Fill(open, room.Centre - room.Half, room.Centre + room.Half);
            foreach (var (a, b) in links)
            {
                Vector2 p = rooms[a].Centre, q = rooms[b].Centre;
                Vector2 half = new Vector2(Mathf.Abs(p.x - q.x) > 0.1f ? 0f : corridor * 0.5f, Mathf.Abs(p.y - q.y) > 0.1f ? 0f : corridor * 0.5f);
                Fill(open, Vector2.Min(p, q) - half, Vector2.Max(p, q) + half);
            }

            var result = new Result { Root = new GameObject("Dungeon " + info.Name) };
            result.Root.transform.position = origin;
            BuildMesh(result.Root.transform, open, height, info.Seed, kit.Floor, kit.Rock);
            // The walls are measured with rays from here on.
            Physics.SyncTransforms();
            Color flame = info.IsRaid ? new Color(1f, 0.5f, 0.3f) : new Color(1f, 0.66f, 0.38f);
            for (int i = 0; i < rooms.Count; i++) RoomLanterns(result.Root.transform, origin, rooms[i], open, kit.Lantern, flame, info.IsRaid);
            foreach (var (a, b) in links) TunnelLanterns(result.Root.transform, origin, rooms[a], rooms[b], kit.Lantern, flame, info.IsRaid);

            // The farthest room is the last.
            int last = 0;
            for (int i = 1; i < rooms.Count; i++)
                if (rooms[i].Depth > rooms[last].Depth) last = i;

            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                Vector3 middle = origin + new Vector3(room.Centre.x, 0f, room.Centre.y);
                Fire(result.Root.transform, middle + new Vector3(room.Half.x * 0.35f, 0f, room.Half.y * 0.3f), i == 0 ? 0.6f : 1f, info.IsRaid);
                if (i > 0) Scatter(result.Root.transform, origin, room, kit.Rocks, random, open);
                Clutter(result.Root.transform, origin, room, kit.Clutter, random, open);
                if (i == 0) continue;
                int count = info.IsRaid ? 1 + random.Next(3) : 1 + random.Next(Mathf.Min(3, info.Level + 1));
                if (i == last && info.IsRaid) result.Enemies.Add((middle, true));
                for (int k = 0; k < count; k++)
                {
                    Vector2 spot = room.Centre + new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * room.Half * 1.2f;
                    result.Enemies.Add((origin + new Vector3(spot.x, 0.2f, spot.y), false));
                }
            }

            // Comes in at the far side of the first room, with the way out behind.
            Room first = rooms[0];
            Vector2 back = first.Centre - new Vector2(0f, first.Half.y - 2.5f);
            result.Start = origin + new Vector3(back.x, 0.2f, back.y);
            result.Facing = Quaternion.identity;
            result.Exit = origin + new Vector3(back.x, 0f, back.y - 1.6f);
            // Daylight falling in where the way out is.
            var day = new GameObject("Daylight").AddComponent<Light>();
            day.transform.SetParent(result.Root.transform, false);
            day.transform.position = result.Exit + Vector3.up * 3.5f;
            day.type = LightType.Point;
            day.color = new Color(0.65f, 0.75f, 0.95f);
            day.range = 18f;
            day.intensity = 14f;
            day.shadows = LightShadows.None;
            return result;
        }

        static bool Linked(List<(int a, int b)> links, int a, int b)
        {
            foreach (var link in links)
                if ((link.a == a && link.b == b) || (link.a == b && link.b == a)) return true;
            return false;
        }

        static Room MakeRoom(Vector2Int cell, int depth, DungeonInfo info, float spacing, System.Random random)
        {
            // Half sizes.
            float low = info.IsRaid ? 12f : 8.5f, high = info.IsRaid ? 18f : 13f;
            Vector2 jitter = new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * spacing * 0.12f;
            return new Room
            {
                Cell = cell,
                Centre = new Vector2(cell.x, cell.y) * spacing + jitter,
                Half = new Vector2(Mathf.Lerp(low, high, (float)random.NextDouble()), Mathf.Lerp(low, high, (float)random.NextDouble())),
                Depth = depth,
            };
        }

        static void Fill(HashSet<Vector2Int> open, Vector2 min, Vector2 max)
        {
            for (int x = Mathf.FloorToInt(min.x / Tile); x <= Mathf.FloorToInt(max.x / Tile); x++)
            for (int z = Mathf.FloorToInt(min.y / Tile); z <= Mathf.FloorToInt(max.y / Tile); z++)
                open.Add(new Vector2Int(x, z));
        }

        static float Noise(float x, float z, int seed) => Mathf.PerlinNoise(x * 0.23f + seed % 97, z * 0.23f + seed % 89);

        /// <summary>Floor, walls and roof as one faceted mesh; the walls bulge and the roof sags like rock.</summary>
        static void BuildMesh(Transform root, HashSet<Vector2Int> open, float height, int seed, Material floor, Material rock)
        {
            var verts = new List<Vector3>();
            var floorTris = new List<int>();
            var rockTris = new List<int>();
            float FloorY(float wx, float wz) => (Noise(wx, wz, seed) - 0.5f) * 0.18f;
            float RoofY(float wx, float wz) => height + (Noise(wx, wz + 40f, seed) - 0.5f) * 2.4f;
            // A point of the rock at a share of the way from floor to roof; walls bulge most halfway up and meet the
            // floor and roof exactly.
            Vector3 Corner(int x, int z, float share, bool wall)
            {
                float wx = x * Tile, wz = z * Tile;
                float y = Mathf.Lerp(FloorY(wx, wz), RoofY(wx, wz), share);
                if (!wall) return new Vector3(wx, y, wz);
                float bulge = Mathf.Sin(share * Mathf.PI) * 1.3f;
                return new Vector3(wx + (Noise(wz, y * 0.7f, seed + 3) - 0.5f) * bulge, y, wz + (Noise(wx, y * 0.7f, seed + 7) - 0.5f) * bulge);
            }
            void Quad(List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                // Its own corners, so every face is flat-shaded.
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            foreach (Vector2Int t in open)
            {
                int x = t.x, z = t.y;
                Quad(floorTris, Corner(x, z, 0f, false), Corner(x, z + 1, 0f, false), Corner(x + 1, z + 1, 0f, false), Corner(x + 1, z, 0f, false));
                Quad(rockTris, Corner(x, z, 1f, false), Corner(x + 1, z, 1f, false), Corner(x + 1, z + 1, 1f, false), Corner(x, z + 1, 1f, false));
                // Walls where the floor ends, in three bands so they bulge.
                float[] bands = { 0f, 0.35f, 0.7f, 1f };
                void Wall(int ax, int az, int bx, int bz)
                {
                    for (int k = 0; k < 3; k++)
                        Quad(rockTris, Corner(ax, az, bands[k], true), Corner(bx, bz, bands[k], true), Corner(bx, bz, bands[k + 1], true), Corner(ax, az, bands[k + 1], true));
                }
                if (!open.Contains(new Vector2Int(x - 1, z))) Wall(x, z + 1, x, z);
                if (!open.Contains(new Vector2Int(x + 1, z))) Wall(x + 1, z, x + 1, z + 1);
                if (!open.Contains(new Vector2Int(x, z - 1))) Wall(x, z, x + 1, z);
                if (!open.Contains(new Vector2Int(x, z + 1))) Wall(x + 1, z + 1, x, z + 1);
            }
            var mesh = new Mesh { name = "Cave", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(floorTris, 0);
            mesh.SetTriangles(rockTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("Rock");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { floor, rock };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static void Fire(Transform root, Vector3 at, float strength, bool raid)
        {
            var fire = new GameObject("Fire").transform;
            fire.SetParent(root, false);
            fire.position = at;
            var pit = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(pit.GetComponent<Collider>());
            pit.transform.SetParent(fire, false);
            pit.transform.localScale = new Vector3(1.1f, 0.15f, 1.1f);
            pit.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            pit.GetComponent<Renderer>().material.color = new Color(0.12f, 0.1f, 0.09f);
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(fire, false);
            light.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            light.type = LightType.Point;
            light.color = raid ? new Color(1f, 0.42f, 0.25f) : new Color(1f, 0.62f, 0.32f);
            light.range = raid ? 36f : 28f;
            light.intensity = 24f * strength;
            light.shadows = LightShadows.None;
            fire.gameObject.AddComponent<Flicker>().Setup(light);
            var flames = new GameObject("Flames");
            flames.transform.SetParent(fire, false);
            flames.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            flames.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var system = flames.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.2f, 0.9f), new Color(1f, 0.3f, 0.1f, 0.8f));
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 22f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.3f;
            ParticleSystem.SizeOverLifetimeModule shrink = system.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            var renderer = flames.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("Fx/SoftParticle");
            system.Play();
        }

        // Metres between lanterns on a wall, and how high they hang.
        const float LanternGap = 9f, LanternHeight = 3.2f;

        /// <summary>Lanterns along each wall of a room, where there is wall and not a tunnel mouth.</summary>
        static void RoomLanterns(Transform root, Vector3 origin, Room room, HashSet<Vector2Int> open, GameObject model, Color color, bool raid)
        {
            if (model == null) return;
            Vector2[] normals = { Vector2.left, Vector2.right, Vector2.down, Vector2.up };
            foreach (Vector2 n in normals)
            {
                Vector2 along = new Vector2(n.y, n.x);
                float half = Mathf.Abs(n.x) > 0f ? room.Half.y : room.Half.x;
                float reach = Mathf.Abs(n.x) > 0f ? room.Half.x : room.Half.y;
                int count = Mathf.Max(1, Mathf.FloorToInt((half * 2f - 4f) / LanternGap));
                for (int k = 0; k < count; k++)
                {
                    float t = count == 1 ? 0f : Mathf.Lerp(-half + 3f, half - 3f, k / (count - 1f));
                    Vector2 edge = room.Centre + n * reach + along * t;
                    // A tunnel goes on here.
                    if (open.Contains(TileOf(edge + n * 1.5f))) continue;
                    Vector2 from = edge - n * 3f;
                    WallLantern(root, origin + new Vector3(from.x, LanternHeight, from.y), new Vector3(n.x, 0f, n.y), model, color, raid);
                }
            }
        }

        /// <summary>Lanterns down a tunnel, on alternate sides, where it runs between the rooms.</summary>
        static void TunnelLanterns(Transform root, Vector3 origin, Room a, Room b, GameObject model, Color color, bool raid)
        {
            if (model == null) return;
            Vector2 p = a.Centre, q = b.Centre;
            Vector2 way = (q - p).normalized;
            Vector2 side = new Vector2(way.y, -way.x);
            float length = Vector2.Distance(p, q);
            int k = 0;
            for (float s = 0f; s < length; s += LanternGap * 0.9f)
            {
                Vector2 at = p + way * s;
                if (Inside(a, at, 2.5f) || Inside(b, at, 2.5f)) continue;
                Vector2 n = (k++ % 2 == 0) ? side : -side;
                WallLantern(root, origin + new Vector3(at.x, LanternHeight, at.y), new Vector3(n.x, 0f, n.y), model, color, raid);
            }
        }

        static bool Inside(Room room, Vector2 at, float margin) =>
            Mathf.Abs(at.x - room.Centre.x) < room.Half.x + margin && Mathf.Abs(at.y - room.Centre.y) < room.Half.y + margin;

        static Vector2Int TileOf(Vector2 at) => new Vector2Int(Mathf.FloorToInt(at.x / Tile), Mathf.FloorToInt(at.y / Tile));

        /// <summary>Hangs a lantern where a ray from inside meets the rock, its bracket flat to the wall.</summary>
        static void WallLantern(Transform root, Vector3 from, Vector3 toWall, GameObject model, Color color, bool raid)
        {
            if (!Physics.Raycast(from, toWall, out RaycastHit hit, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            if (!hit.collider.transform.IsChildOf(root)) return;
            Vector3 n = -toWall.normalized; // Out of the wall, into the cave.
            GameObject body = Object.Instantiate(model, root);
            body.name = "Lantern";
            body.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg, 0f) * model.transform.localRotation;
            body.transform.localScale = model.transform.localScale * (raid ? 1.5f : 1.25f);
            body.transform.position = hit.point;
            // The bracket's back against the rock, its top at the height of the hit.
            Bounds b = BoundsOf(body);
            float back = Vector3.Dot(b.center - hit.point, n) - Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.z))));
            body.transform.position += -n * back + Vector3.up * (hit.point.y - b.max.y + 0.3f);
            b = BoundsOf(body);
            float out_ = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.z))));

            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(body.transform, true);
            light.transform.position = new Vector3(b.center.x, b.max.y - 0.6f, b.center.z) + n * (out_ * 0.35f + 0.25f);
            light.type = LightType.Point;
            light.color = color;
            light.range = raid ? 17f : 14f;
            light.intensity = raid ? 16f : 14f;
            light.shadows = LightShadows.None;
            body.AddComponent<Flicker>().Setup(light);
            // The flame behind the glass, so the lantern itself is seen to burn.
            Material burning = FlameMaterial(color);
            if (burning == null) return;
            var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(flame.GetComponent<Collider>());
            flame.name = "Flame";
            flame.transform.SetParent(body.transform, true);
            flame.transform.position = light.transform.position + Vector3.down * 0.1f;
            flame.transform.rotation = Quaternion.identity;
            flame.transform.localScale = Vector3.one;
            flame.transform.localScale = new Vector3(0.16f, 0.24f, 0.16f) * (raid ? 1.2f : 1f) / body.transform.lossyScale.x;
            flame.GetComponent<Renderer>().sharedMaterial = burning;
            flame.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A few crates, barrels, chests and the like against the walls, solid, never in a tunnel mouth.</summary>
        static void Clutter(Transform root, Vector3 origin, Room room, GameObject[] models, System.Random random, HashSet<Vector2Int> open)
        {
            if (models == null || models.Length == 0) return;
            int count = 2 + random.Next(4);
            Vector2[] normals = { Vector2.left, Vector2.right, Vector2.down, Vector2.up };
            for (int i = 0; i < count; i++)
            {
                Vector2 n = normals[random.Next(4)];
                Vector2 along = new Vector2(n.y, n.x);
                float half = Mathf.Abs(n.x) > 0f ? room.Half.y : room.Half.x;
                float reach = Mathf.Abs(n.x) > 0f ? room.Half.x : room.Half.y;
                Vector2 edge = room.Centre + n * reach + along * (((float)random.NextDouble() - 0.5f) * (half * 2f - 5f));
                if (open.Contains(TileOf(edge + n * 1.5f))) continue;
                Vector3 from = origin + new Vector3(edge.x - n.x * 4f, 1f, edge.y - n.y * 4f);
                Vector3 toWall = new Vector3(n.x, 0f, n.y);
                if (!Physics.Raycast(from, toWall, out RaycastHit wall, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (!wall.collider.transform.IsChildOf(root)) continue;

                GameObject model = models[random.Next(models.Length)];
                if (model == null) continue;
                GameObject thing = Object.Instantiate(model, root);
                thing.name = model.name;
                thing.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(-n.x, -n.y) * Mathf.Rad2Deg + (float)random.NextDouble() * 40f - 20f, 0f)
                    * model.transform.localRotation;
                thing.transform.localScale = model.transform.localScale * (1.1f + (float)random.NextDouble() * 0.3f);
                thing.transform.position = wall.point - toWall * 0.2f;
                Bounds b = BoundsOf(thing);
                float depth = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.y))));
                thing.transform.position -= toWall * (depth + 0.15f) + Vector3.up * (b.min.y - origin.y);
                // Rests on the floor where it is.
                Vector3 top = thing.transform.position + Vector3.up * 2f;
                if (Physics.Raycast(top, Vector3.down, out RaycastHit ground, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    thing.transform.position += Vector3.up * (ground.point.y - BoundsOf(thing).min.y);
                b = BoundsOf(thing);
                var box = thing.AddComponent<BoxCollider>();
                box.center = thing.transform.InverseTransformPoint(b.center);
                Vector3 size = thing.transform.InverseTransformVector(b.size);
                box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            }
        }

        static readonly Dictionary<Color, Material> s_flames = new Dictionary<Color, Material>();

        static Material FlameMaterial(Color color)
        {
            if (s_flames.TryGetValue(color, out Material made) && made != null) return made;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) return null; // Left out of a build: the lantern still gives its light.
            made = new Material(unlit) { name = "Lantern Flame" };
            made.SetColor("_BaseColor", Color.Lerp(color, Color.white, 0.35f) * 1.6f);
            s_flames[color] = made;
            return made;
        }

        static Bounds BoundsOf(GameObject thing)
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (Renderer r in thing.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any) bounds = new Bounds(thing.transform.position, Vector3.zero);
            return bounds;
        }

        static void Scatter(Transform root, Vector3 origin, Room room, Transform[] rocks, System.Random random, HashSet<Vector2Int> open)
        {
            if (rocks == null || rocks.Length == 0) return;
            int count = 4 + random.Next(5);
            for (int i = 0; i < count; i++)
            {
                // Along the walls, never in a tunnel mouth.
                float side = random.Next(4);
                Vector2 p = room.Centre + new Vector2(
                    side < 2 ? (side == 0 ? -1f : 1f) * room.Half.x * 0.92f : ((float)random.NextDouble() - 0.5f) * room.Half.x * 1.8f,
                    side >= 2 ? (side == 2 ? -1f : 1f) * room.Half.y * 0.92f : ((float)random.NextDouble() - 0.5f) * room.Half.y * 1.8f);
                Vector2Int tile = new Vector2Int(Mathf.FloorToInt(p.x / Tile), Mathf.FloorToInt(p.y / Tile));
                int around = 0;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (open.Contains(tile + new Vector2Int(dx, dz))) around++;
                if (around == 9) continue;
                Transform source = rocks[random.Next(rocks.Length)];
                Transform copy = Object.Instantiate(source, root);
                copy.position = origin + new Vector3(p.x, -0.3f, p.y);
                copy.rotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f) * source.rotation;
                copy.localScale = source.lossyScale * (0.18f + (float)random.NextDouble() * 0.28f);
                copy.gameObject.SetActive(true);
                // Their real shape, not a wrapped hull that stands out from the lumps as an invisible wall.
                foreach (MeshCollider solid in copy.GetComponentsInChildren<MeshCollider>()) solid.convex = false;
            }
        }
    }

    /// <summary>Firelight that wavers.</summary>
    public sealed class Flicker : MonoBehaviour
    {
        Light _light;
        float _base, _seed;

        public void Setup(Light light)
        {
            _light = light;
            _base = light.intensity;
            _seed = Random.value * 100f;
        }

        void Update()
        {
            if (_light == null) return;
            float t = Time.time * 7f + _seed;
            _light.intensity = _base * (0.85f + 0.15f * Mathf.PerlinNoise(t, _seed));
        }
    }
}
