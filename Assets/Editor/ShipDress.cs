using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// The Amberwake ships come as a few merged meshes in one colour, so everything on them (anchors, lanterns,
    /// windows, rope coils, the pennant) read as the same brown wood. This sorts each mesh's separate pieces by shape
    /// into iron, lit glass, window glass, rope, cloth and barrel wood, writes a mesh with one submesh per kind and
    /// gives each its own material. The lanterns and the stern windows get a warm light of their own.
    /// Run it after <c>Rig Harbour Ships</c>, which puts the plain meshes back.
    /// </summary>
    public static class ShipDress
    {
        const string MeshFolder = "Assets/Environment/Meshes/";
        const string MaterialFolder = "Assets/Environment/Materials/";
        const string ShipName = "Ship Blacktide_Ivory";

        enum Kind { Base, Iron, Lamp, Window, Rope, Cloth, Barrel }

        static readonly string[] KindMaterial = { null, "Ship_Iron", "Ship_LampGlass", "Ship_Window", "Ship_Rope", "Ship_Pennant", "Ship_Barrel" };

        struct Piece
        {
            public Bounds box; // ship root space
            public List<int> triangles;
            public int Count => triangles.Count / 3;
            public float Small { get { Vector3 s = box.size; return Mathf.Min(s.x, Mathf.Min(s.y, s.z)); } }
            public float Large { get { Vector3 s = box.size; return Mathf.Max(s.x, Mathf.Max(s.y, s.z)); } }
        }

        [MenuItem("AbyssalTide/Dress Ship Materials")]
        public static void DressInScene()
        {
            GameObject ship = GameObject.Find(ShipName);
            if (ship == null) { Debug.LogError("ShipDress: no " + ShipName + " in the open scene"); return; }
            Materials();
            Dress(ship.transform);
            // Every ship's hold (the others sail as pirates): lighter wood inside and brighter lanterns.
            foreach (ShipHold hold in Object.FindObjectsByType<ShipHold>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Ship owner = hold.GetComponentInParent<Ship>(true);
                WarmHold(owner != null ? owner.transform : hold.transform);
            }
            EditorSceneManager.MarkSceneDirty(ship.scene);
        }

        public static void Dress(Transform ship)
        {
            var lamps = new List<Vector3>();
            var windows = new List<Bounds>();
            foreach (MeshFilter filter in ship.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name != "Hull" && filter.name != "Fittings" && filter.name != "Rigging" && filter.name != "Yards") continue;
                if (filter.transform.parent == null || filter.GetComponentInParent<ShipHold>() != null) continue;
                DressPart(ship, filter, lamps, windows);
            }
            Lights(ship, lamps, windows);
        }

        // ---------------------------------------------------------------- sorting the pieces

        static void DressPart(Transform ship, MeshFilter filter, List<Vector3> lamps, List<Bounds> windows)
        {
            Mesh source = Original(filter);
            List<Piece> pieces = PiecesOf(source, filter.transform, ship);
            var kinds = new Kind[pieces.Count];
            // The ship model is drawn 1.4 times its size to give room on deck, which made the loose things on it
            // (barrels, crates, coils, lanterns) far too big beside a person. Those alone are brought back down.
            var shrink = filter.name == "Fittings" ? Shrink(pieces) : new Vector4[pieces.Count];

            // Lantern glass: a small six-sided box, taller than wide. Everything right round it is its iron cage.
            var glass = new List<Vector3>();
            for (int i = 0; i < pieces.Count; i++)
            {
                Vector3 s = pieces[i].box.size;
                if (pieces[i].Count == 20 && s.y > 0.3f && s.y < 0.5f && s.x > 0.2f && s.x < 0.45f && s.z > 0.2f && s.z < 0.45f)
                {
                    kinds[i] = Kind.Lamp;
                    glass.Add(pieces[i].box.center);
                }
            }
            lamps.AddRange(glass);

            // Anchors: the big ring at the top of the shank, with its chain links all round.
            var anchors = new List<Vector3>();
            if (filter.name == "Fittings")
                foreach (Piece p in pieces)
                    if (p.Count == 524 && p.Small < 0.3f && p.Large > 0.8f && p.Large < 1.3f) anchors.Add(p.box.center);

            for (int i = 0; i < pieces.Count; i++)
            {
                if (kinds[i] != Kind.Base) continue;
                Piece p = pieces[i];
                Vector3 c = p.box.center;
                Kind kind = Kind.Base;
                foreach (Vector3 g in glass)
                    if (Vector3.Distance(g, c) < 0.55f) kind = Kind.Iron;
                foreach (Vector3 a in anchors)
                    if (new Vector2(a.x - c.x, a.z - c.z).magnitude < 1.4f && c.y < a.y + 1.2f && c.y > a.y - 3.5f) kind = Kind.Iron;
                if (kind == Kind.Base)
                {
                    if (p.Large < 0.17f) kind = Kind.Iron;                                   // bolts, hinges, chain plates
                    else if (p.Count == 248 && p.Large < 0.4f) kind = Kind.Iron;             // chain links
                    else if (p.Count == 76 && p.Small < 0.06f) kind = Kind.Iron;             // the lead lattice of the stern windows
                    else if (p.Count == 584 && p.box.size.y < 0.15f) kind = Kind.Rope;      // rope coiled on deck
                    else if (filter.name == "Yards") kind = Kind.Cloth;                       // the model's "yards" are its pennants
                    else if (p.Count == 208 && p.box.size.y > 0.8f) kind = Kind.Barrel;      // barrel staves
                }
                kinds[i] = kind;
                if (p.Count == 76 && p.Small < 0.06f) windows.Add(p.box);
            }

            // The flat glass behind each window's lattice goes with its panes.
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece p = pieces[i];
                if (kinds[i] != Kind.Base || p.Small > 0.06f || p.Large < 0.8f || p.Large > 1.1f) continue;
                foreach (Bounds w in windows)
                    if (Vector3.Distance(w.center, p.box.center) < 0.6f) { kinds[i] = Kind.Window; break; }
            }

            // Barrel lids go with their barrels.
            for (int i = 0; i < pieces.Count; i++)
            {
                if (kinds[i] != Kind.Base || pieces[i].Count != 52) continue;
                for (int k = 0; k < pieces.Count; k++)
                    if (kinds[k] == Kind.Barrel && pieces[k].box.Intersects(pieces[i].box)) { kinds[i] = Kind.Barrel; break; }
            }

            // The model hangs its own iron anchor at the bow, right where the working one (plain boxes) hangs.
            // The model's one becomes the working one: lifted out of the fittings and carried by the anchor.
            var lifted = new bool[pieces.Count];
            if (filter.name == "Fittings") LiftAnchor(ship, filter, source, pieces, anchors, lifted);

            Write(ship, filter, source, pieces, kinds, lifted, shrink);
        }

        const float LooseScale = 0.78f;

        /// <summary>
        /// Groups pieces that touch into things; a thing small enough to pick up or roll is shrunk towards the middle
        /// of its foot. Each piece gets the pivot (xyz) and scale (w) to apply, or w 0 for none. The boxes are moved too.
        /// </summary>
        static Vector4[] Shrink(List<Piece> pieces)
        {
            int n = pieces.Count;
            var group = new int[n];
            for (int i = 0; i < n; i++) group[i] = i;
            System.Func<int, int> find = null;
            find = i => group[i] == i ? i : (group[i] = find(group[i]));
            for (int i = 0; i < n; i++)
            {
                Bounds a = pieces[i].box;
                a.Expand(0.04f);
                for (int k = i + 1; k < n; k++)
                    if (a.Intersects(pieces[k].box)) group[find(i)] = find(k);
            }
            var boxes = new Dictionary<int, Bounds>();
            for (int i = 0; i < n; i++)
            {
                int g = find(i);
                if (boxes.TryGetValue(g, out Bounds b)) { b.Encapsulate(pieces[i].box); boxes[g] = b; }
                else boxes[g] = pieces[i].box;
            }
            var result = new Vector4[n];
            int things = 0;
            foreach (var entry in boxes)
            {
                Vector3 size = entry.Value.size;
                if (size.x > 1.8f || size.z > 1.8f || size.y > 1.6f) continue;
                things++;
                Vector3 foot = new Vector3(entry.Value.center.x, entry.Value.min.y, entry.Value.center.z);
                for (int i = 0; i < n; i++)
                {
                    if (find(i) != entry.Key) continue;
                    result[i] = new Vector4(foot.x, foot.y, foot.z, LooseScale);
                    Piece p = pieces[i];
                    p.box = new Bounds(foot + (p.box.center - foot) * LooseScale, p.box.size * LooseScale);
                    pieces[i] = p;
                }
            }
            Debug.Log("ShipDress: " + things + " loose things made smaller");
            return result;
        }

        static void LiftAnchor(Transform ship, MeshFilter filter, Mesh source, List<Piece> pieces, List<Vector3> rings, bool[] lifted)
        {
            var shipComponent = ship.GetComponent<Ship>();
            if (shipComponent == null || rings.Count == 0) return;
            var anchor = new SerializedObject(shipComponent).FindProperty("anchor").objectReferenceValue as Transform;
            if (anchor == null) return;
            Vector3 at = ship.InverseTransformPoint(anchor.position);
            Vector3 ring = rings[0];
            foreach (Vector3 r in rings)
                if (new Vector2(r.x - at.x, r.z - at.z).sqrMagnitude < new Vector2(ring.x - at.x, ring.z - at.z).sqrMagnitude) ring = r;
            if (new Vector2(ring.x - at.x, ring.z - at.z).magnitude > 2f) return;

            var triangles = new List<int>();
            for (int i = 0; i < pieces.Count; i++)
            {
                Vector3 c = pieces[i].box.center;
                if (new Vector2(ring.x - c.x, ring.z - c.z).magnitude < 1.4f && c.y < ring.y + 2f && c.y > ring.y - 3.5f)
                {
                    lifted[i] = true;
                    triangles.AddRange(pieces[i].triangles);
                }
            }

            Vector3[] v = source.vertices, n = source.normals;
            Matrix4x4 toAnchor = anchor.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var remap = new Dictionary<int, int>();
            var points = new List<Vector3>(); var normals = new List<Vector3>(); var tri = new List<int>();
            foreach (int old in triangles)
            {
                if (!remap.TryGetValue(old, out int index))
                {
                    index = points.Count;
                    remap[old] = index;
                    points.Add(toAnchor.MultiplyPoint3x4(v[old]));
                    normals.Add(toAnchor.MultiplyVector(n[old]).normalized);
                }
                tri.Add(index);
            }
            var mesh = new Mesh { name = ship.name.Replace("Ship ", "") + "_Anchor_Iron", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            string path = MeshFolder + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) AssetDatabase.CreateAsset(mesh, path);
            else { MeshOverwrite.Into(existing, mesh); EditorUtility.SetDirty(existing); mesh = existing; }

            // The boxes stay (their colliders and transforms are the anchor's) but are no longer drawn.
            foreach (Renderer r in anchor.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            Transform iron = anchor.Find("Iron Anchor");
            if (iron == null)
            {
                iron = new GameObject("Iron Anchor").transform;
                iron.SetParent(anchor, false);
            }
            iron.localPosition = Vector3.zero; iron.localRotation = Quaternion.identity; iron.localScale = Vector3.one;
            var f = iron.GetComponent<MeshFilter>();
            if (f == null) f = iron.gameObject.AddComponent<MeshFilter>();
            var mr = iron.GetComponent<MeshRenderer>();
            if (mr == null) mr = iron.gameObject.AddComponent<MeshRenderer>();
            f.sharedMesh = mesh;
            mr.enabled = true;
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Ship_Iron.mat");
        }

        /// <summary>The plain mesh this part was dressed from, so running twice starts from the same place.</summary>
        static Mesh Original(MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            string path = AssetDatabase.GetAssetPath(mesh);
            if (path.EndsWith("_Dressed.asset"))
            {
                Mesh plain = AssetDatabase.LoadAssetAtPath<Mesh>(path.Replace("_Dressed.asset", ".asset"));
                if (plain != null) return plain;
            }
            return mesh;
        }

        static List<Piece> PiecesOf(Mesh mesh, Transform part, Transform ship)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            int[] owner = ShipPieces.Pieces(v, t);
            Matrix4x4 toShip = ship.worldToLocalMatrix * part.localToWorldMatrix;
            var map = new Dictionary<int, int>();
            var list = new List<Piece>();
            for (int i = 0; i < t.Length; i += 3)
            {
                int id = owner[t[i]];
                if (!map.TryGetValue(id, out int index))
                {
                    index = list.Count;
                    map[id] = index;
                    list.Add(new Piece { box = new Bounds(toShip.MultiplyPoint3x4(v[t[i]]), Vector3.zero), triangles = new List<int>() });
                }
                Piece p = list[index];
                for (int k = 0; k < 3; k++)
                {
                    p.box.Encapsulate(toShip.MultiplyPoint3x4(v[t[i + k]]));
                    p.triangles.Add(t[i + k]);
                }
                list[index] = p;
            }
            return list;
        }

        static void Write(Transform ship, MeshFilter filter, Mesh source, List<Piece> pieces, Kind[] kinds, bool[] lifted, Vector4[] shrink)
        {
            var groups = new List<int>[KindMaterial.Length];
            for (int k = 0; k < groups.Length; k++) groups[k] = new List<int>();
            for (int i = 0; i < pieces.Count; i++) if (!lifted[i]) groups[(int)kinds[i]].AddRange(pieces[i].triangles);

            var used = new List<int>();
            for (int k = 0; k < groups.Length; k++) if (groups[k].Count > 0 || k == 0) used.Add(k);

            var mesh = new Mesh { name = source.name + "_Dressed", indexFormat = IndexFormat.UInt32 };
            Vector3[] points = source.vertices;
            Matrix4x4 toShip = ship.worldToLocalMatrix * filter.transform.localToWorldMatrix, back = toShip.inverse;
            var moved = new HashSet<int>();
            for (int i = 0; i < pieces.Count; i++)
            {
                if (shrink[i].w <= 0f) continue;
                Vector3 foot = shrink[i];
                foreach (int index in pieces[i].triangles)
                    if (moved.Add(index))
                        points[index] = back.MultiplyPoint3x4(foot + (toShip.MultiplyPoint3x4(points[index]) - foot) * shrink[i].w);
            }
            mesh.vertices = points;
            mesh.normals = source.normals;
            if (source.colors.Length > 0) mesh.colors = source.colors;
            if (source.uv.Length > 0) mesh.uv = source.uv;
            mesh.subMeshCount = used.Count;
            for (int s = 0; s < used.Count; s++) mesh.SetTriangles(groups[used[s]], s);
            mesh.RecalculateBounds();

            string sourcePath = AssetDatabase.GetAssetPath(source);
            string path = string.IsNullOrEmpty(sourcePath) || !sourcePath.EndsWith(".asset")
                ? MeshFolder + ship.name.Replace("Ship ", "") + "_" + filter.name + "_Dressed.asset"
                : sourcePath.Replace(".asset", "_Dressed.asset");
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) AssetDatabase.CreateAsset(mesh, path);
            else { MeshOverwrite.Into(existing, mesh); EditorUtility.SetDirty(existing); mesh = existing; }

            var renderer = filter.GetComponent<MeshRenderer>();
            Material plain = renderer.sharedMaterials[0];
            var materials = new Material[used.Count];
            for (int s = 0; s < used.Count; s++)
                materials[s] = used[s] == 0 ? plain : AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + KindMaterial[used[s]] + ".mat");
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = materials;
            // What one bumps into must be what one sees.
            if (filter.name == "Fittings")
                foreach (MeshCollider c in ship.GetComponentsInChildren<MeshCollider>(true))
                    if (c.name == "Fittings Collider") c.sharedMesh = mesh;

            var counts = new int[KindMaterial.Length];
            foreach (Kind k in kinds) counts[(int)k]++;
            Debug.Log("ShipDress " + filter.name + ": base " + counts[0] + ", iron " + counts[1] + ", lamp " + counts[2] + ", window " + counts[3]
                + ", rope " + counts[4] + ", cloth " + counts[5] + ", barrel " + counts[6]);
        }

        // ---------------------------------------------------------------- warm light

        static void WarmHold(Transform ship)
        {
            var wood = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Ship_HoldWood.mat");
            foreach (Renderer r in ship.GetComponentsInChildren<Renderer>(true))
                if ((r.name == "Shell" || r.name == "Backing") && r.GetComponentInParent<ShipHold>(true) != null) r.sharedMaterial = wood;
            foreach (Light light in ship.GetComponentsInChildren<Light>(true))
            {
                if (light.transform.parent == null || light.transform.parent.name != "Lantern") continue;
                light.color = new Color(1f, 0.58f, 0.28f);
                light.range = 10f;
                light.intensity = 5f;
            }
        }

        static void Lights(Transform ship, List<Vector3> lamps, List<Bounds> windows)
        {
            Transform old = ship.Find("Ship Lights");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("Ship Lights").transform;
            holder.SetParent(ship, false);

            // Lanterns hang in pairs a hand apart: one light for each pair is plenty.
            var placed = new List<Vector3>();
            foreach (Vector3 at in lamps)
            {
                bool near = false;
                foreach (Vector3 p in placed) if (Vector3.Distance(p, at) < 1.5f) near = true;
                if (near) continue;
                placed.Add(at);
                Light light = Point(holder, "Lantern Light", at, 7f, 2.2f);
                light.shadows = LightShadows.None;
            }

            // One light behind the stern windows, as if the great cabin were lit.
            if (windows.Count > 0)
            {
                Bounds all = windows[0];
                foreach (Bounds b in windows) all.Encapsulate(b);
                Vector3 inside = all.center + Vector3.forward * 1.2f;
                Point(holder, "Stern Cabin Light", inside, 6f, 2.5f);
            }
        }

        static Light Point(Transform parent, string name, Vector3 at, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.62f, 0.32f);
            light.range = range;
            light.intensity = intensity;
            light.renderMode = LightRenderMode.ForcePixel;
            return light;
        }

        // ---------------------------------------------------------------- materials

        [MenuItem("AbyssalTide/Ship Materials Only")]
        public static void Materials()
        {
            Shader surface = Shader.Find("AbyssalTide/StylizedSurface");
            Surface("Ship_Iron", surface, "_PATTERN_PLAIN", 4, new Color(0.13f, 0.12f, 0.12f), new Color(0.035f, 0.033f, 0.036f), 0.45f, 0.5f, 0.7f);
            Surface("Ship_Rope", surface, "_PATTERN_CLOTH", 1, new Color(0.6f, 0.49f, 0.33f), new Color(0.24f, 0.17f, 0.1f), 0.8f, 0.05f, 0f);
            Surface("Ship_Pennant", surface, "_PATTERN_CLOTH", 1, new Color(0.46f, 0.07f, 0.06f), new Color(0.13f, 0.02f, 0.025f), 0.7f, 0.05f, 0f);
            Surface("Ship_Barrel", surface, "_PATTERN_WOOD", 0, new Color(0.5f, 0.37f, 0.24f), new Color(0.17f, 0.11f, 0.07f), 0.8f, 0.12f, 0f, upright: true);
            var hull = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Ship_Hull.mat");
            Material hold = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Ship_HoldWood.mat");
            if (hold == null) { hold = new Material(hull) { name = "Ship_HoldWood" }; AssetDatabase.CreateAsset(hold, MaterialFolder + "Ship_HoldWood.mat"); }
            else hold.CopyPropertiesFromMaterial(hull);
            hold.SetColor("_BaseColor", new Color(0.62f, 0.44f, 0.29f));
            hold.SetColor("_ShadeColor", new Color(0.24f, 0.15f, 0.09f));
            hold.SetFloat("_WetLine", -100f);
            EditorUtility.SetDirty(hold);
            Glow("Ship_LampGlass", new Color(2.4f, 1.35f, 0.55f));
            Glow("Ship_Window", new Color(1.05f, 0.55f, 0.22f));

            // The wood itself: not one orange brown everywhere. The hull darker and tarred, the deck grey and worn,
            // the fittings a plain middle oak, the spars a little redder.
            Tint("Ship_Hull", new Color(0.36f, 0.25f, 0.17f), new Color(0.1f, 0.068f, 0.05f));
            Tint("Ship_Cabin", new Color(0.47f, 0.4f, 0.32f), new Color(0.16f, 0.13f, 0.11f));
            Tint("Ship_Fittings", new Color(0.33f, 0.23f, 0.16f), new Color(0.08f, 0.055f, 0.045f));
            Tint("Ship_Spars", new Color(0.4f, 0.29f, 0.2f), new Color(0.14f, 0.09f, 0.065f));
            AssetDatabase.SaveAssets();
        }

        static void Surface(string name, Shader shader, string pattern, int patternIndex, Color baseColor, Color shade,
            float contrast, float gloss, float metal, bool upright = false)
        {
            Material m = Load(name, shader);
            foreach (string k in new[] { "_PATTERN_WOOD", "_PATTERN_CLOTH", "_PATTERN_SAND", "_PATTERN_STONE", "_PATTERN_PLAIN" }) m.DisableKeyword(k);
            m.EnableKeyword(pattern);
            m.SetFloat("_Pattern", patternIndex);
            m.SetColor("_BaseColor", baseColor);
            m.SetColor("_ShadeColor", shade);
            m.SetFloat("_Contrast", contrast);
            m.SetFloat("_Smoothness", gloss);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_ModelSpace", 1f);
            m.EnableKeyword("_MODELSPACE_ON");
            m.SetFloat("_Upright", upright ? 1f : 0f);
            m.SetFloat("_PaintMin", 100f);
            m.SetFloat("_PaintMax", 100f);
            m.SetFloat("_WetLine", -100f);
            EditorUtility.SetDirty(m);
        }

        static void Glow(string name, Color color)
        {
            Material m = Load(name, Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(m);
        }

        static void Tint(string name, Color baseColor, Color shade)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + name + ".mat");
            if (m == null) return;
            m.SetColor("_BaseColor", baseColor);
            m.SetColor("_ShadeColor", shade);
            EditorUtility.SetDirty(m);
        }

        static Material Load(string name, Shader shader)
        {
            string path = MaterialFolder + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }
    }
}
