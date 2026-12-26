using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>One island out at sea, with or without a village on it.</summary>
    public sealed class IslandPlan
    {
        public string name, label;
        public Vector2 centre;
        public float radius, hill;
        public int seed;
        /// <summary>Which way the village looks out to its dock, in degrees from north towards east.</summary>
        public float dockAngle;
        public int houses;
        public bool tower;
        /// <summary>What grows there: "pine", "mixed", "dead", "leafy".</summary>
        public string trees = "mixed";
        /// <summary>How many ordinary caves open on it, and whether one of the five great dungeons does.</summary>
        public int caves;
        public bool raid;

        public bool HasVillage => houses > 0;
    }

    /// <summary>The ground of one island: a wobbly coast, a beach, a hill on the far side, a flat square for the village and a path down to the dock.</summary>
    public sealed class IslandShape
    {
        public const float Sea = -1f;
        public const float Plaza = 1.8f;
        const float DockTop = 0.05f;
        /// <summary>Metres the village docks reach out to sea.</summary>
        public const float DockLength = 30f;

        public readonly IslandPlan plan;
        public readonly Vector2 centre, dockWay, hillCentre, village, dockStart;
        public readonly float villageRadius, hillRadius;
        readonly float _p1, _p2, _p3, _noiseX, _noiseZ;

        public IslandShape(IslandPlan plan)
        {
            this.plan = plan;
            centre = plan.centre;
            var random = new System.Random(plan.seed);
            _p1 = (float)random.NextDouble() * 6.28f;
            _p2 = (float)random.NextDouble() * 6.28f;
            _p3 = (float)random.NextDouble() * 6.28f;
            _noiseX = (float)random.NextDouble() * 500f;
            _noiseZ = (float)random.NextDouble() * 500f;
            float a = plan.dockAngle * Mathf.Deg2Rad;
            dockWay = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            hillCentre = centre - dockWay * plan.radius * 0.38f + Perp(dockWay) * plan.radius * ((float)random.NextDouble() - 0.5f) * 0.4f;
            hillRadius = plan.radius * (plan.HasVillage ? 0.55f : 0.75f);
            villageRadius = plan.houses > 8 ? 40f : 30f;
            village = centre + dockWay * plan.radius * 0.3f;
            if (!plan.HasVillage) { dockStart = village; return; }
            // The dock starts where the ground on the way out from the village comes down to the water.
            Vector2 at = village;
            for (int i = 0; i < 2000 && Base(at) > DockTop; i++) at += dockWay * 0.5f;
            dockStart = at - dockWay * 1.5f;
        }

        static Vector2 Perp(Vector2 v) => new Vector2(-v.y, v.x);

        public float CoastRadius(float angle) =>
            plan.radius * (1f + 0.14f * Mathf.Sin(2f * angle + _p1) + 0.08f * Mathf.Sin(3f * angle + _p2) + 0.05f * Mathf.Sin(5f * angle + _p3));

        /// <summary>How far in from the coast a place is: 0 at the middle, 1 on the waterline.</summary>
        public float Inland(Vector2 p)
        {
            Vector2 v = p - centre;
            return v.magnitude / CoastRadius(Mathf.Atan2(v.y, v.x));
        }

        /// <summary>The lie of the land before the village is cut into it.</summary>
        public float Base(Vector2 p)
        {
            Vector2 v = p - centre;
            float d = v.magnitude, r = CoastRadius(Mathf.Atan2(v.y, v.x)), t = d / r;
            float inland = 1.9f + (Mathf.PerlinNoise(p.x * 0.025f + _noiseX, p.y * 0.025f + _noiseZ) - 0.5f) * 2.2f;
            float h;
            if (t < 0.78f) h = inland;
            else if (t < 1f)
            {
                float k = (t - 0.78f) / 0.22f;
                h = Mathf.Lerp(inland, Sea - 0.2f, k * k * (3f - 2f * k));
            }
            else h = Sea - 0.2f - (d - r) * 0.32f;
            float hd = (p - hillCentre).magnitude / hillRadius;
            if (hd < 1f && plan.hill > 0f)
            {
                float k = 1f - hd;
                float rough = 0.8f + 0.4f * Mathf.PerlinNoise(p.x * 0.05f + _noiseZ, p.y * 0.05f + _noiseX);
                h += plan.hill * k * k * (3f - 2f * k) * Mathf.Clamp01((1f - t) / 0.3f) * rough;
            }
            return Mathf.Max(h, -18f);
        }

        public float Height(Vector2 p)
        {
            float h = Base(p);
            if (!plan.HasVillage) return h;
            float along;
            float off = ToPath(p, out along);
            float path = Mathf.Lerp(Plaza, DockTop, Mathf.SmoothStep(0f, 1f, along));
            h = Mathf.Lerp(h, path, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 6f, off)));
            float fromSquare = (p - village).magnitude;
            h = Mathf.Lerp(h, Plaza, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(villageRadius, villageRadius + 12f, fromSquare)));
            // Dredged deep along both sides of the dock, so even the big ship can lie alongside it.
            Vector2 rel = p - dockStart;
            float out1 = Vector2.Dot(rel, dockWay), side = Mathf.Abs(Vector2.Dot(rel, Perp(dockWay)));
            if (out1 > 4f && side < 22f)
            {
                float deep = Mathf.Max(-9f, Sea - 0.2f - (out1 - 4f) * 0.9f);
                float keep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, 22f, side));
                h = Mathf.Min(h, Mathf.Lerp(deep, h, keep));
            }
            return h;
        }

        /// <summary>Distance from the path between the village square and the dock, and how far along it (0 to 1) that is.</summary>
        public float ToPath(Vector2 p, out float along)
        {
            Vector2 a = village, b = dockStart, ab = b - a;
            along = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-3f, ab.sqrMagnitude));
            return (p - (a + ab * along)).magnitude;
        }

        public float Slope(Vector2 p)
        {
            const float e = 1f;
            float dx = Height(p + Vector2.right * e) - Height(p - Vector2.right * e);
            float dz = Height(p + Vector2.up * e) - Height(p - Vector2.up * e);
            return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * e)) * Mathf.Rad2Deg;
        }

        /// <summary>Half the side of a square round the centre that holds all of the island and its shallows.</summary>
        public float Reach => plan.radius * 1.27f + 22f;
    }

    /// <summary>
    /// The open world: islands out at sea in every direction from the harbour, six of them with a village and a dock,
    /// the rest bare rock and trees. Ground, houses, trees, lamps and docks are all made here from the harbour
    /// village's own pieces, and what the paper map needs to draw them is written out beside the project.
    /// </summary>
    public static class WorldBuilder
    {
        public static readonly IslandPlan[] Islands =
        {
            new IslandPlan { name = "Saltrock", caves = 1, label = "소금바위 마을", centre = new Vector2(930f, 180f), radius = 95f, hill = 14f, seed = 11, dockAngle = 270f, houses = 8, tower = true, trees = "pine" },
            new IslandPlan { name = "Crowport", caves = 1, label = "까마귀 항구", centre = new Vector2(570f, 1140f), radius = 120f, hill = 26f, seed = 23, dockAngle = 225f, houses = 10, tower = true, trees = "mixed" },
            new IslandPlan { name = "Mistvale", caves = 1, label = "안개 마을", centre = new Vector2(-840f, 960f), radius = 105f, hill = 20f, seed = 37, dockAngle = 115f, houses = 7, trees = "dead" },
            new IslandPlan { name = "Coral", caves = 1, label = "산호 마을", centre = new Vector2(-1170f, -90f), radius = 85f, hill = 8f, seed = 41, dockAngle = 90f, houses = 7, trees = "leafy" },
            new IslandPlan { name = "Wreck", caves = 1, label = "난파선 마을", centre = new Vector2(705f, -900f), radius = 100f, hill = 18f, seed = 53, dockAngle = 315f, houses = 8, tower = true, trees = "dead" },
            new IslandPlan { name = "Lighthouse", caves = 1, label = "등대 마을", centre = new Vector2(-240f, -1470f), radius = 90f, hill = 22f, seed = 67, dockAngle = 0f, houses = 7, tower = true, trees = "pine" },
            new IslandPlan { name = "Gull", caves = 1, centre = new Vector2(345f, 600f), radius = 30f, hill = 8f, seed = 71, trees = "pine" },
            new IslandPlan { name = "Twins", caves = 2, centre = new Vector2(-495f, -780f), radius = 42f, hill = 12f, seed = 73, trees = "mixed" },
            new IslandPlan { name = "Peak", caves = 2, raid = true, centre = new Vector2(-345f, 1770f), radius = 60f, hill = 30f, seed = 79, trees = "pine" },
            new IslandPlan { name = "East Rock", caves = 1, centre = new Vector2(1485f, -300f), radius = 45f, hill = 10f, seed = 83, trees = "dead" },
            new IslandPlan { name = "West Rock", caves = 1, centre = new Vector2(-1620f, 630f), radius = 50f, hill = 14f, seed = 89, trees = "leafy" },
            new IslandPlan { name = "Crag", caves = 1, raid = true, centre = new Vector2(1320f, 1770f), radius = 70f, hill = 34f, seed = 97, trees = "pine" },
            new IslandPlan { name = "Seal", caves = 1, centre = new Vector2(1725f, 900f), radius = 38f, hill = 9f, seed = 101, trees = "mixed" },
            new IslandPlan { name = "South Reef", caves = 2, centre = new Vector2(-1350f, -1050f), radius = 55f, hill = 18f, seed = 103, trees = "dead" },
            new IslandPlan { name = "Ashen", caves = 1, raid = true, centre = new Vector2(2250f, 1350f), radius = 90f, hill = 34f, seed = 107, trees = "dead" },
            new IslandPlan { name = "Fang", caves = 2, centre = new Vector2(2150f, -350f), radius = 60f, hill = 22f, seed = 109, trees = "pine" },
            new IslandPlan { name = "Hollow", caves = 2, centre = new Vector2(1350f, -1700f), radius = 65f, hill = 18f, seed = 113, trees = "mixed" },
            new IslandPlan { name = "Skull", caves = 1, raid = true, centre = new Vector2(450f, -2250f), radius = 85f, hill = 30f, seed = 127, trees = "dead" },
            new IslandPlan { name = "Ember", caves = 1, centre = new Vector2(-900f, -2050f), radius = 45f, hill = 16f, seed = 131, trees = "dead" },
            new IslandPlan { name = "Drift", caves = 1, centre = new Vector2(-1900f, -1700f), radius = 40f, hill = 10f, seed = 137, trees = "leafy" },
            new IslandPlan { name = "Bone", caves = 2, centre = new Vector2(-2300f, -400f), radius = 55f, hill = 20f, seed = 139, trees = "dead" },
            new IslandPlan { name = "Thorn", caves = 1, centre = new Vector2(-2150f, 1300f), radius = 50f, hill = 18f, seed = 149, trees = "leafy" },
            new IslandPlan { name = "Gloom", caves = 1, raid = true, centre = new Vector2(-1100f, 2300f), radius = 95f, hill = 36f, seed = 151, trees = "pine" },
            new IslandPlan { name = "Storm", caves = 1, centre = new Vector2(500f, 2350f), radius = 45f, hill = 14f, seed = 157, trees = "mixed" },
        };

        const string MeshFolder = "Assets/Environment/World";
        const string VillagePrefabs = "Assets/Environment/Village/Prefabs/";
        public const string ExportFolder = "Temp/WorldMap";
        const float Cell = 2.5f;

        [MenuItem("AbyssalTide/Build Open World")]
        public static void BuildAll()
        {
            Transform world = GameObject.Find("World").transform;
            Transform old = world.Find("Islands");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("Islands").transform;
            root.SetParent(world, false);
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/Environment", "World");
            Directory.CreateDirectory(ExportFolder);

            var kit = new Kit();
            int cave = 0, raid = DungeonCatalog.CaveCount;
            foreach (IslandPlan plan in Islands)
            {
                var shape = new IslandShape(plan);
                var map = new StringBuilder();
                Transform island = new GameObject("Island " + (plan.HasVillage ? plan.label : plan.name)).transform;
                island.SetParent(root, false);
                Ground(shape, island, kit);
                if (plan.HasVillage) Village(shape, island, kit, map);
                List<CaveSpot> spots = CaveSpots(shape, ref cave, ref raid);
                Nature(shape, island, kit, map, spots);
                Caves(spots, island, kit, map);
                foreach (Transform t in island.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                Export(shape, map);
            }
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        }

        // ---------------------------------------------------------------- the pieces, borrowed from the harbour village

        sealed class Kit
        {
            public readonly Material sand, dirt, grass, cobble, stone;
            public readonly Dictionary<string, List<Transform>> pieces = new Dictionary<string, List<Transform>>();
            public readonly Transform lamp, dock;

            public Kit()
            {
                Transform village = GameObject.Find("World/Island/HarborVillage").transform;
                Transform land = village.Find("Land");
                sand = Material(land, "Sand"); dirt = Material(land, "Dirt"); grass = Material(land, "Grass");
                cobble = Material(land, "Cobble"); stone = Material(land, "Rock");
                foreach (string group in new[] { "Trees", "Rocks", "Plants", "Street" })
                    foreach (Transform t in village.Find(group))
                    {
                        if (!pieces.TryGetValue(t.name, out List<Transform> list)) pieces[t.name] = list = new List<Transform>();
                        list.Add(t);
                    }
                lamp = village.Find("Lamps").GetChild(0);
                dock = GameObject.Find("World/Island/Dock").transform;
            }

            static Material Material(Transform land, string part) => land.Find(part).GetComponent<MeshRenderer>().sharedMaterial;

            public Transform Any(string name, System.Random random)
            {
                List<Transform> list = pieces[name];
                return list[random.Next(list.Count)];
            }
        }

        /// <summary>A copy of one of the village's pieces, standing at a place on the ground, turned and sized.</summary>
        static Transform Place(Transform source, Transform parent, Vector3 at, float yaw, float scale = 1f)
        {
            Transform copy = Object.Instantiate(source, parent);
            copy.name = source.name;
            copy.position = at;
            copy.rotation = Quaternion.Euler(0f, yaw, 0f) * source.rotation;
            copy.localScale = source.lossyScale * scale;
            // Rocks are hollow underneath and between their lumps: a wrapped (convex) collider stands out from them
            // as an invisible wall, so they collide with their real shape. They never move.
            foreach (MeshCollider solid in copy.GetComponentsInChildren<MeshCollider>()) solid.convex = false;
            return copy;
        }

        static Vector3 On(IslandShape shape, Vector2 p, float sink = 0f) => new Vector3(p.x, shape.Height(p) - sink, p.y);

        static float Yaw(Vector2 way) => Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg;

        static Vector2 Turn(Vector2 v, float degrees)
        {
            float a = -degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- ground

        static void Ground(IslandShape shape, Transform island, Kit kit)
        {
            float reach = shape.Reach;
            int n = Mathf.CeilToInt(reach * 2f / Cell);
            Vector2 corner = shape.centre - Vector2.one * reach;
            var points = new Vector3[(n + 1) * (n + 1)];
            for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = corner + new Vector2(i, j) * Cell;
                // A little shake keeps the facets from lining up into a grid; the edges stay straight.
                if (i > 0 && j > 0 && i < n && j < n)
                    p += new Vector2(Hash(i, j, shape.plan.seed) - 0.5f, Hash(j, i, shape.plan.seed + 5) - 0.5f) * Cell * 0.45f;
                points[j * (n + 1) + i] = new Vector3(p.x, shape.Height(p), p.y);
            }

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var parts = new List<int>[5];
            for (int k = 0; k < 5; k++) parts[k] = new List<int>();
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                Vector3 a = points[j * (n + 1) + i], b = points[j * (n + 1) + i + 1], c = points[(j + 1) * (n + 1) + i + 1], d = points[(j + 1) * (n + 1) + i];
                if (a.y < -9f && b.y < -9f && c.y < -9f && d.y < -9f) continue;
                bool flip = ((i + j) & 1) == 0;
                if (flip) { Face(shape, a, d, c, verts, normals, parts); Face(shape, a, c, b, verts, normals, parts); }
                else { Face(shape, a, d, b, verts, normals, parts); Face(shape, b, d, c, verts, normals, parts); }
            }

            // Points in world space round the island's own middle, so the mesh sits under an object at that middle.
            Vector3 middle = new Vector3(shape.centre.x, 0f, shape.centre.y);
            for (int v = 0; v < verts.Count; v++) verts[v] -= middle;
            var mesh = new Mesh { name = shape.plan.name.Replace(" ", "") + "_Land", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.subMeshCount = 5;
            for (int k = 0; k < 5; k++) mesh.SetTriangles(parts[k], k);
            mesh.RecalculateBounds();
            string path = MeshFolder + "/" + shape.plan.name.Replace(" ", "") + "_Land.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) AssetDatabase.CreateAsset(mesh, path);
            else { EditorUtility.CopySerialized(mesh, existing); mesh = existing; }

            island.position = middle;
            var land = new GameObject("Land");
            land.transform.SetParent(island, false);
            land.AddComponent<MeshFilter>().sharedMesh = mesh;
            land.AddComponent<MeshRenderer>().sharedMaterials = new[] { kit.sand, kit.dirt, kit.grass, kit.cobble, kit.stone };
            land.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
        }

        const int SandPart = 0, DirtPart = 1, GrassPart = 2, CobblePart = 3, RockPart = 4;

        static void Face(IslandShape shape, Vector3 a, Vector3 b, Vector3 c, List<Vector3> verts, List<Vector3> normals, List<int>[] parts)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            Vector3 mid = (a + b + c) / 3f;
            var flat = new Vector2(mid.x, mid.z);
            float slope = Vector3.Angle(normal, Vector3.up);
            int part;
            if (shape.plan.HasVillage && (flat - shape.village).magnitude < 10f) part = CobblePart;
            else if (slope > 33f) part = RockPart;
            else if (mid.y < 0.4f) part = SandPart;
            else if (shape.plan.HasVillage && (shape.ToPath(flat, out float along) < 2.4f || (flat - shape.village).magnitude < shape.villageRadius - 4f && Mathf.PerlinNoise(flat.x * 0.15f, flat.y * 0.15f) > 0.62f)) part = DirtPart;
            else if (Mathf.PerlinNoise(flat.x * 0.04f + 50f, flat.y * 0.04f) > 0.7f) part = DirtPart;
            else part = GrassPart;
            int start = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            normals.Add(normal); normals.Add(normal); normals.Add(normal);
            parts[part].Add(start); parts[part].Add(start + 1); parts[part].Add(start + 2);
        }

        // ---------------------------------------------------------------- village

        static readonly string[] HouseOrder = { "House_Cottage", "House_Tall", "House_Shop", "House_Storage", "House_Cottage", "House_Blacksmith", "House_MapMerchant", "House_Tall", "House_Cottage" };

        static void Village(IslandShape shape, Transform island, Kit kit, StringBuilder map)
        {
            IslandPlan plan = shape.plan;
            var random = new System.Random(plan.seed * 7 + 1);
            var group = new GameObject("Village").transform;
            group.SetParent(island, false);
            Vector2 v = shape.village;
            map.AppendLine("plaza|" + F(v.x) + "|" + F(v.y) + "|10");
            map.AppendLine("path|" + F(v.x) + "|" + F(v.y) + "|" + F(shape.dockStart.x) + "|" + F(shape.dockStart.y));

            // Houses round the square, doors to the middle, leaving the way down to the dock open. The tavern
            // stands across the square from that way, facing whoever comes up from the boats.
            int inner = Mathf.Min(plan.houses, 8);
            for (int h = 0; h < plan.houses; h++)
            {
                bool outer = h >= inner;
                int count = outer ? plan.houses - inner : inner;
                int k = outer ? h - inner : h;
                float spread = outer ? 200f : 290f;
                int mid = (count - 1) / 2;
                int slot = outer ? k : k == 0 ? mid : k <= mid ? k - 1 : k;
                float angle = count == 1 ? 180f : 180f - spread * 0.5f + spread * slot / (count - 1);
                Vector2 out1 = Turn(shape.dockWay, angle);
                float ring = outer ? 34f : 21f;
                Vector2 at = v + out1 * ring;
                string kind = h == 0 ? "House_Tavern" : HouseOrder[(h - 1 + plan.seed) % HouseOrder.Length];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VillagePrefabs + kind + ".prefab");
                var house = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                house.transform.position = new Vector3(at.x, IslandShape.Plaza, at.y);
                house.transform.rotation = Quaternion.Euler(0f, Yaw(out1), 0f);
                map.AppendLine("house|" + kind.Replace("House_", "") + "|" + F(at.x) + "|" + F(at.y));
            }

            if (plan.tower)
            {
                Vector2 at = v + Turn(shape.dockWay, 70f) * (shape.villageRadius + 6f);
                var tower = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VillagePrefabs + "Watchtower.prefab"), group);
                tower.transform.position = On(shape, at, 0.2f);
                tower.transform.rotation = Quaternion.Euler(0f, Yaw(shape.dockWay), 0f);
                map.AppendLine("tower|" + F(at.x) + "|" + F(at.y));
            }

            // Lamps round the square and down the path; market stalls and odds and ends in the square.
            for (int i = 0; i < 6; i++)
            {
                Vector2 at = v + Turn(shape.dockWay, 30f + i * 60f) * 12.5f;
                Place(kit.lamp, group, On(shape, at), Yaw(v - at));
            }
            for (int i = 1; i <= 3; i++)
            {
                Vector2 along = Vector2.Lerp(v, shape.dockStart, i / 3.6f) + Turn(shape.dockWay, 90f) * 3.2f * (i % 2 == 0 ? 1f : -1f);
                Place(kit.lamp, group, On(shape, along), Yaw(-shape.dockWay));
            }
            string[] stuff = { "Stall_Empty", "Stall_Cart_Empty", "Barrel", "Barrel_Apples", "Crate_Wooden", "FarmCrate_Apple", "FarmCrate_Carrot", "Bench", "Table_Large", "Bag", "Barrel", "Bench" };
            for (int i = 0; i < 9; i++)
            {
                float angle = 40f + i * 35f + (float)random.NextDouble() * 10f;
                Vector2 at = v + Turn(shape.dockWay, angle) * (5.5f + (float)random.NextDouble() * 2.5f);
                Place(kit.Any(stuff[(i + plan.seed) % stuff.Length], random), group, On(shape, at), Yaw(at - v) + 180f);
            }

            // The dock: the harbour's own planks and piles, stretched to reach farther out from the beach, and a
            // berth where ships tie up alongside.
            var dock = new GameObject("Dock").transform;
            dock.SetParent(group, false);
            dock.position = new Vector3(shape.dockStart.x, 0f, shape.dockStart.y);
            dock.rotation = Quaternion.Euler(0f, Yaw(-shape.dockWay), 0f);
            float stretch = IslandShape.DockLength / 20f;
            foreach (Transform piece in kit.dock)
            {
                if (piece.GetComponent<Renderer>() == null) continue;
                Vector3 local = piece.position - new Vector3(0f, 0f, -29f);
                for (int copyIndex = 0; copyIndex < (piece.name == "Planks" ? 1 : 2); copyIndex++)
                {
                    Transform copy = Object.Instantiate(piece, dock);
                    copy.name = piece.name;
                    copy.localRotation = piece.rotation;
                    copy.localScale = piece.lossyScale;
                    if (piece.name == "Planks")
                    {
                        copy.localPosition = new Vector3(local.x, local.y, local.z * stretch);
                        copy.localScale = Vector3.Scale(piece.lossyScale, new Vector3(1f, 1f, stretch));
                    }
                    else copy.localPosition = new Vector3(local.x, local.y, local.z * stretch + copyIndex * 4f);
                }
            }
            var berth = new GameObject("Berth");
            berth.transform.SetParent(dock, false);
            berth.transform.SetPositionAndRotation(new Vector3(shape.dockStart.x, 0.05f, shape.dockStart.y), Quaternion.LookRotation(new Vector3(shape.dockWay.x, 0f, shape.dockWay.y)));
            berth.AddComponent<Berth>().Setup(IslandShape.DockLength);
            Vector2 end = shape.dockStart + shape.dockWay * IslandShape.DockLength;
            map.AppendLine("dock|" + F(shape.dockStart.x) + "|" + F(shape.dockStart.y) + "|" + F(end.x) + "|" + F(end.y));
            Place(kit.lamp, group, new Vector3(end.x, 0.05f, end.y) - new Vector3(shape.dockWay.x, 0f, shape.dockWay.y) * 0.8f + Vector3.Cross(Vector3.up, new Vector3(shape.dockWay.x, 0f, shape.dockWay.y)) * 1.6f, Yaw(-shape.dockWay));

            // The name goes under the village on the map, clear of the hill behind it.
            Vector2 name = v + new Vector2(0f, -(shape.villageRadius + 10f));
            map.AppendLine("label|" + plan.label + "|" + F(name.x) + "|" + F(name.y));
        }

        // ---------------------------------------------------------------- trees, rocks and grass

        static readonly string[] Pines = { "Pine_1", "Pine_2", "Pine_3", "Pine_4", "Pine_5" };
        static readonly string[] Leafy = { "CommonTree_1", "CommonTree_2", "CommonTree_3", "CommonTree_4", "CommonTree_5" };
        static readonly string[] Twisted = { "TwistedTree_1", "TwistedTree_2", "TwistedTree_3", "TwistedTree_4", "TwistedTree_5" };
        static readonly string[] Dead = { "DeadTree_1", "DeadTree_2", "DeadTree_3" };

        static string TreeKind(string theme, System.Random random)
        {
            double roll = random.NextDouble();
            switch (theme)
            {
                case "pine": return roll < 0.8 ? Pines[random.Next(5)] : Leafy[random.Next(5)];
                case "dead": return roll < 0.4 ? Dead[random.Next(3)] : roll < 0.75 ? Twisted[random.Next(5)] : Pines[random.Next(5)];
                case "leafy": return roll < 0.6 ? Leafy[random.Next(5)] : roll < 0.8 ? Twisted[random.Next(5)] : Pines[random.Next(5)];
                default: return roll < 0.5 ? Pines[random.Next(5)] : roll < 0.8 ? Leafy[random.Next(5)] : Twisted[random.Next(5)];
            }
        }

        static void Nature(IslandShape shape, Transform island, Kit kit, StringBuilder map, List<CaveSpot> caves)
        {
            IslandPlan plan = shape.plan;
            var random = new System.Random(plan.seed * 13 + 5);
            var trees = new GameObject("Trees").transform; trees.SetParent(island, false);
            var rocks = new GameObject("Rocks").transform; rocks.SetParent(island, false);
            var plants = new GameObject("Plants").transform; plants.SetParent(island, false);
            var taken = new List<Vector2>();
            // Nothing grows in front of a cave mouth, nor in the heap of rocks round it.
            foreach (CaveSpot spot in caves)
            {
                float size = spot.raid ? 1.7f : 1f;
                for (int k = 0; k < 4; k++) taken.Add(spot.at + spot.facing * (k * 2.5f));
                for (int k = 1; k <= 4; k++) taken.Add(spot.at - spot.facing * (k * 2f * size));
                Vector2 side = new Vector2(-spot.facing.y, spot.facing.x);
                foreach (float s in new[] { -1f, 1f })
                    for (int k = 1; k <= 3; k++) taken.Add(spot.at + side * (s * k * 2f * size) - spot.facing * (2f * size));
            }
            bool Free(Vector2 p, float gap)
            {
                foreach (Vector2 t in taken) if ((t - p).sqrMagnitude < gap * gap) return false;
                return true;
            }
            bool InVillage(Vector2 p, float margin)
            {
                if (!plan.HasVillage) return false;
                if ((p - shape.village).magnitude < shape.villageRadius + margin) return true;
                if (shape.ToPath(p, out float along) < 4f + margin * 0.3f) return true;
                Vector2 end = shape.dockStart + shape.dockWay * (IslandShape.DockLength + 2f);
                Vector2 ab = end - shape.dockStart;
                float s = Mathf.Clamp01(Vector2.Dot(p - shape.dockStart, ab) / ab.sqrMagnitude);
                return (p - (shape.dockStart + ab * s)).magnitude < 5f;
            }
            Vector2 Somewhere(float upTo)
            {
                float a = (float)random.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)random.NextDouble()) * upTo;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                return shape.centre + dir * r * shape.CoastRadius(a);
            }

            int wanted = Mathf.Clamp(Mathf.RoundToInt(plan.radius * plan.radius * 0.011f), 10, 170);
            for (int tries = 0, made = 0; made < wanted && tries < wanted * 30; tries++)
            {
                Vector2 p = Somewhere(0.86f);
                if (shape.Height(p) < 0.7f || shape.Slope(p) > 30f || InVillage(p, 7f) || !Free(p, 4.6f)) continue;
                taken.Add(p);
                string kind = TreeKind(plan.trees, random);
                Place(kit.Any(kind, random), trees, On(shape, p, 0.25f), (float)random.NextDouble() * 360f, 0.85f + (float)random.NextDouble() * 0.4f);
                map.AppendLine("tree|" + (kind.StartsWith("Pine") ? "pine" : kind.StartsWith("Dead") ? "dead" : "leafy") + "|" + F(p.x) + "|" + F(p.y));
                made++;
            }

            int stones = Mathf.Clamp(Mathf.RoundToInt(plan.radius * 0.45f), 8, 60);
            for (int tries = 0, made = 0; made < stones && tries < stones * 30; tries++)
            {
                Vector2 p = Somewhere(1.04f);
                float t = shape.Inland(p);
                bool coast = t > 0.86f;
                bool steep = shape.Slope(p) > 24f;
                if (!(coast || steep) || InVillage(p, 3f) || !Free(p, 3f)) continue;
                taken.Add(p);
                float size = 0.35f + (float)random.NextDouble() * (steep ? 0.85f : 0.55f);
                Place(kit.Any("Rock_Medium_" + (1 + random.Next(3)), random), rocks, On(shape, p, 0.35f * size), (float)random.NextDouble() * 360f, size);
                if (size > 0.75f) map.AppendLine("rock|" + F(p.x) + "|" + F(p.y) + "|" + F(size));
                made++;
            }

            string[] green = { "Bush_Common", "Grass_Wispy_Tall", "Grass_Common_Tall", "Grass_Wispy_Short", "Grass_Common_Short", "Bush_Common" };
            int clumps = Mathf.Clamp(Mathf.RoundToInt(plan.radius * 1.1f), 20, 140);
            for (int tries = 0, made = 0; made < clumps && tries < clumps * 20; tries++)
            {
                Vector2 p = Somewhere(0.9f);
                if (shape.Height(p) < 0.6f || shape.Slope(p) > 28f || InVillage(p, -4f)) continue;
                // Clear of trunks, rocks and cave heaps, and not in a heap with the last clump.
                if (!Free(p, 2.2f)) continue;
                // On the ground as it was really built (its corners are shaken), not on the smooth idea of it.
                if (!GroundAt(island, p, out float ground)) continue;
                taken.Add(p);
                Place(kit.Any(green[random.Next(green.Length)], random), plants, new Vector3(p.x, ground - 0.05f, p.y), (float)random.NextDouble() * 360f, 0.8f + (float)random.NextDouble() * 0.6f);
                made++;
            }
        }

        /// <summary>The height of this island's built ground here.</summary>
        static bool GroundAt(Transform island, Vector2 p, out float height)
        {
            height = 0f;
            Transform land = island.Find("Land");
            var solid = land != null ? land.GetComponent<MeshCollider>() : null;
            if (solid == null) return false;
            Physics.SyncTransforms();
            if (!solid.Raycast(new Ray(new Vector3(p.x, 200f, p.y), Vector3.down), out RaycastHit hit, 400f)) return false;
            height = hit.point.y;
            return hit.normal.y > 0.85f;
        }

        // ---------------------------------------------------------------- caves

        sealed class CaveSpot
        {
            public Vector2 at, facing;
            public float height;
            public int dungeon;
            public bool raid;
        }

        /// <summary>
        /// Where the island's caves open: on sloping ground above the beach, facing out to sea, well apart and away from
        /// the village. The dungeons are numbered in the order the islands come.
        /// </summary>
        static List<CaveSpot> CaveSpots(IslandShape shape, ref int cave, ref int raid)
        {
            IslandPlan plan = shape.plan;
            var spots = new List<CaveSpot>();
            int wanted = plan.caves + (plan.raid ? 1 : 0);
            var random = new System.Random(plan.seed * 31 + 7);
            for (int tries = 0; spots.Count < wanted && tries < 4000; tries++)
            {
                float loose = Mathf.Min(1f, tries / 2500f);
                float a = (float)random.NextDouble() * Mathf.PI * 2f;
                float r = Mathf.Lerp(0.45f, 0.85f, (float)random.NextDouble()) * shape.CoastRadius(a);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 p = shape.centre + dir * r;
                float h = shape.Height(p);
                if (h < 2.2f || h > 14f + loose * 10f || shape.Slope(p) > 22f + loose * 10f) continue;
                if (plan.HasVillage && ((p - shape.village).magnitude < shape.villageRadius + 18f || shape.ToPath(p, out _) < 10f)) continue;
                bool apart = true;
                foreach (CaveSpot other in spots) apart &= (other.at - p).magnitude > 28f;
                if (!apart) continue;
                // The mouth faces downhill, towards the sea.
                Vector2 down = new Vector2(shape.Height(p - Vector2.right) - shape.Height(p + Vector2.right), shape.Height(p - Vector2.up) - shape.Height(p + Vector2.up));
                Vector2 facing = down.sqrMagnitude > 1e-4f ? down.normalized : dir;
                // Solid, gentle ground in front of the mouth to stand on, not a drop into the sea.
                if (shape.Height(p + facing * 3.5f) < 1f || shape.Height(p + facing * 7f) < 0.2f) continue;
                if (Mathf.Abs(shape.Height(p + facing * 3.5f) - h) > 2.2f) continue;
                bool isRaid = plan.raid && spots.Count == 0;
                spots.Add(new CaveSpot { at = p, facing = facing, height = h, raid = isRaid, dungeon = isRaid ? raid++ : cave++ });
            }
            if (spots.Count < wanted) Debug.LogWarning($"Only {spots.Count} of {wanted} caves found room on {plan.name}.");
            return spots;
        }

        /// <summary>A dark mouth in a heap of big rocks, with the way in.</summary>
        static void Caves(List<CaveSpot> spots, Transform island, Kit kit, StringBuilder map)
        {
            if (spots.Count == 0) return;
            var root = new GameObject("Caves").transform;
            root.SetParent(island, false);
            var random = new System.Random(spots[0].dungeon * 17 + 3);
            Material dark = AssetDatabase.LoadAssetAtPath<Material>(CaveMouthMaterial);
            if (dark == null)
            {
                dark = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.02f, 0.015f, 0.02f) };
                AssetDatabase.CreateAsset(dark, CaveMouthMaterial);
            }
            foreach (CaveSpot spot in spots)
            {
                float size = spot.raid ? 1.7f : 1f;
                float yaw = Yaw(spot.facing);
                var mouth = new GameObject((spot.raid ? "Raid " : "Cave ") + spot.dungeon).transform;
                mouth.SetParent(root, false);
                mouth.position = new Vector3(spot.at.x, spot.height, spot.at.y);
                mouth.rotation = Quaternion.Euler(0f, yaw, 0f);
                // The rocks round the opening: a big one behind the mouth for the hill it goes into, two standing
                // either side on the ground, and one laid over the top resting on them and the hill.
                (Vector3 at, float scale)[] heap =
                {
                    (new Vector3(0f, -1.4f, -6.6f), 2.7f), (new Vector3(-3.9f, -0.4f, -1.5f), 0.95f), (new Vector3(3.9f, -0.4f, -1.5f), 0.95f),
                    (new Vector3(0f, 2.3f, -2.2f), 1.05f), (new Vector3(-5.6f, -0.9f, -4.6f), 1.7f), (new Vector3(5.6f, -0.9f, -4.6f), 1.7f),
                };
                foreach (var (at, scale) in heap)
                {
                    Transform rock = Place(kit.Any("Rock_Medium_" + (1 + random.Next(3)), random), mouth, mouth.TransformPoint(at * size),
                        (float)random.NextDouble() * 360f, scale * (0.9f + (float)random.NextDouble() * 0.2f) * size);
                    rock.SetParent(mouth, true);
                }
                var hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(hole.GetComponent<Collider>());
                hole.name = "Dark";
                hole.transform.SetParent(mouth, false);
                hole.transform.localPosition = new Vector3(0f, 0.7f * size, -0.9f * size);
                hole.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                hole.transform.localScale = new Vector3(3.2f * size, 0.6f, 3.8f * size);
                hole.GetComponent<MeshRenderer>().sharedMaterial = dark;
                var entrance = mouth.gameObject.AddComponent<DungeonEntrance>();
                var so = new SerializedObject(entrance);
                so.FindProperty("dungeon").intValue = spot.dungeon;
                so.FindProperty("reach").floatValue = 3f * size;
                so.ApplyModifiedPropertiesWithoutUndo();
                map.AppendLine("cave|" + F(spot.at.x) + "|" + F(spot.at.y) + "|" + (spot.raid ? "raid" : "cave"));
            }
        }

        const string CaveMouthMaterial = "Assets/Environment/World/CaveMouth.mat";

        // ---------------------------------------------------------------- for the paper map

        const string DrawingsAsset = "Assets/UI/Map/WorldIslands.asset";

        /// <summary>
        /// Takes the island drawings made from the export (world-map/islands.py in the session notes) into one texture
        /// array and tells the paper map where they go, which places it may name, how far it reaches and how far one sees.
        /// </summary>
        [MenuItem("AbyssalTide/Build World Map")]
        public static void BuildMap()
        {
            string folder = ExportFolder + "/tiles/";
            string[] rows = File.ReadAllLines(folder + "tiles.txt", Encoding.UTF8);
            var tiles = new List<Texture2D>();
            var rects = new List<Vector4>();
            foreach (string row in rows)
            {
                if (string.IsNullOrWhiteSpace(row)) continue;
                string[] f = row.Split('|');
                var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                loaded.LoadImage(File.ReadAllBytes(folder + f[0]));
                var tile = new Texture2D(loaded.width, loaded.height, TextureFormat.RGBA32, true);
                tile.SetPixels32(loaded.GetPixels32());
                tile.Apply(true);
                tile.Compress(true);
                if (tile.format != TextureFormat.DXT5) throw new System.Exception("Island drawing " + f[0] + " came out as " + tile.format);
                Object.DestroyImmediate(loaded);
                tiles.Add(tile);
                rects.Add(new Vector4(Parse(f[3]), Parse(f[4]), Parse(f[5]), 0f));
            }
            int size = tiles[0].width;
            var array = new Texture2DArray(size, size, tiles.Count, TextureFormat.DXT5, true)
            {
                name = "WorldIslands", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2,
            };
            for (int i = 0; i < tiles.Count; i++)
            {
                for (int m = 0; m < tiles[i].mipmapCount; m++) array.SetPixelData(tiles[i].GetPixelData<byte>(m), m, i);
                Object.DestroyImmediate(tiles[i]);
            }
            array.Apply(false, true);
            var old = AssetDatabase.LoadAssetAtPath<Texture2DArray>(DrawingsAsset);
            if (old != null) { EditorUtility.CopySerialized(array, old); array = old; }
            else AssetDatabase.CreateAsset(array, DrawingsAsset);
            AssetDatabase.SaveAssets();

            var map = Object.FindFirstObjectByType<MapScreen>(FindObjectsInactive.Include);
            var so = new SerializedObject(map);
            so.FindProperty("islandDrawings").objectReferenceValue = array;
            SerializedProperty rectList = so.FindProperty("islandRects");
            rectList.arraySize = rects.Count;
            for (int i = 0; i < rects.Count; i++) rectList.GetArrayElementAtIndex(i).vector4Value = rects[i];
            so.FindProperty("placeFont").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>("Assets/UI/Fonts/EastSeaDokdo-Regular.ttf");

            // Villages are named; every island becomes known as a whole as soon as one comes close to it.
            var names = new List<KeyValuePair<string, Vector2>> { new KeyValuePair<string, Vector2>("항구 마을", new Vector2(1f, 14f)) };
            SerializedProperty areas = so.FindProperty("areas");
            int keep = 0;
            while (keep < areas.arraySize && !areas.GetArrayElementAtIndex(keep).FindPropertyRelative("name").stringValue.StartsWith("섬 ")) keep++;
            areas.arraySize = keep;
            foreach (IslandPlan plan in Islands)
            {
                var shape = new IslandShape(plan);
                if (plan.HasVillage) names.Add(new KeyValuePair<string, Vector2>(plan.label, shape.village));
                areas.arraySize++;
                SerializedProperty area = areas.GetArrayElementAtIndex(areas.arraySize - 1);
                area.FindPropertyRelative("name").stringValue = "섬 " + (plan.label ?? plan.name);
                area.FindPropertyRelative("min").vector2Value = plan.centre - Vector2.one * plan.radius * 1.3f;
                area.FindPropertyRelative("max").vector2Value = plan.centre + Vector2.one * plan.radius * 1.3f;
                area.FindPropertyRelative("round").boolValue = true;
            }
            SerializedProperty places = so.FindProperty("places");
            places.arraySize = names.Count;
            for (int i = 0; i < names.Count; i++)
            {
                places.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue = names[i].Key;
                places.GetArrayElementAtIndex(i).FindPropertyRelative("position").vector2Value = names[i].Value;
            }

            // The map reaches over the whole world, and one sees a long way, farther still from the helm.
            so.FindProperty("exploredCorner").vector2Value = new Vector2(-2700f, -2700f);
            so.FindProperty("exploredSize").floatValue = 5400f;
            so.FindProperty("fogCells").intValue = 1024;
            so.FindProperty("sightRadius").floatValue = 70f;
            so.FindProperty("sightAtSea").floatValue = 180f;
            so.FindProperty("sightFade").floatValue = 16f;
            so.FindProperty("zoomRange").vector2Value = new Vector2(0.18f, 16f);
            so.FindProperty("pixelsPerMetre").floatValue = 3.5f;
            so.FindProperty("namesBelow").floatValue = 2.2f;
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        static float Parse(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>Heights every metre over the island's square, and where everything worth drawing stands.</summary>
        static void Export(IslandShape shape, StringBuilder things)
        {
            float reach = shape.Reach;
            int n = Mathf.CeilToInt(reach * 2f);
            var text = new StringBuilder();
            text.AppendLine(string.Join("|", shape.plan.name, shape.plan.label ?? "", F(shape.centre.x), F(shape.centre.y), F(reach), n.ToString()));
            text.Append(things);
            text.AppendLine("heights");
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = shape.centre - Vector2.one * reach + new Vector2(i + 0.5f, j + 0.5f) * (reach * 2f / n);
                    if (i > 0) text.Append(' ');
                    text.Append(shape.Height(p).ToString("0.0", CultureInfo.InvariantCulture));
                }
                text.AppendLine();
            }
            File.WriteAllText(Path.Combine(ExportFolder, shape.plan.name.Replace(" ", "") + ".txt"), text.ToString(), new UTF8Encoding(false));
        }
    }
}
