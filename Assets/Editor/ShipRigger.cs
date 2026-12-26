using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>A slope to walk up between two decks, in the ship root's space.</summary>
    public struct ShipRamp
    {
        public Vector3 from, to;
        public float width;
        public ShipRamp(Vector3 from, Vector3 to, float width) { this.from = from; this.to = to; this.width = width; }
    }

    /// <summary>How to turn one Amberwake model into a ship that sails. Points are in the ship root's space after sinking.</summary>
    public sealed class RigPlan
    {
        public string name;
        public Vector3 position;
        public float yaw, sink, scale = 1.4f;
        public float topSpeed = 9f, acceleration = 0.9f, turnRate = 22f, heel = 2f;
        /// <summary>Near the hub of the model's own wheel; its pieces are lifted out so it can turn.</summary>
        public Vector3 wheelNear;
        /// <summary>How big the wheel ends up, as a share of the model's, and how high its hub sits above the deck.</summary>
        public float wheelShrink = 0.6f, hubAboveDeck = 0.92f;
        /// <summary>Metres the wheel is moved towards the bow from where the model has it, to bring it out from behind a mast.</summary>
        public float wheelForward;
        /// <summary>How far forward the anchor hangs, on the starboard bow.</summary>
        public float anchorZ;
        public float anchorScale = 1f;
        public float mastRadius = 0.32f;
        public ShipRamp[] ramps = new ShipRamp[0];
        /// <summary>The gap made in the rail for the gangway: middle of the rail at deck height (root space), and where the plank lands on the dock (world).</summary>
        public Vector3 gangwayDeck, gangwayDock;
        /// <summary>How far the plank's end lies above the deck, to clear the hull's edge; a step inside makes up for it.</summary>
        public float gangwaySill = 0.4f;
        public string[] sailMaterials = { "Ship_Sails" };
    }

    /// <summary>
    /// Builds a sailable ship from an Amberwake model, the way Cinderwake was put together by hand: planks coloured
    /// one by one, the model's wheel lifted out, made smaller and given handles, its own sails folding up under their
    /// yards, colliders from the hull itself, slopes over the steep stairs, an anchor, a gangway and the Ship component.
    /// </summary>
    public static class ShipRigger
    {
        const string MeshFolder = "Assets/Environment/Meshes/";
        const string MaterialFolder = "Assets/Environment/Materials/";
        const string ModelFolder = "Assets/Assets/Amberwake_Unity_FBX_15/Assets/Amberwake/Ships/Coastal/";

        /// <summary>The small and the large ship at their berths west of the dock; Cinderwake, the middle one, was built by hand.</summary>
        public static readonly RigPlan[] Harbour =
        {
            new RigPlan
            {
                name = "Daybreak", position = new Vector3(-5.6f, 0f, -38.5f), yaw = 180f, sink = 0.4f,
                topSpeed = 9f, acceleration = 0.8f, turnRate = 32f, heel = 3f,
                wheelNear = new Vector3(0f, 4.5f, -5.91f), anchorZ = 6f, anchorScale = 0.7f, mastRadius = 0.24f,
                ramps = new[] { new ShipRamp(new Vector3(0f, 1.27f, -2.2f), new Vector3(0f, 3.26f, -4.1f), 1.1f) },
                gangwayDeck = new Vector3(-2.85f, 1.27f, -1.3f), gangwayDock = new Vector3(-0.5f, 0.05f, -37.2f), gangwaySill = 0.3f,
            },
            new RigPlan
            {
                name = "Blacktide_Ivory", position = new Vector3(-21f, 0f, -57f), yaw = 180f, sink = 1f,
                topSpeed = 7f, acceleration = 0.45f, turnRate = 15f, heel = 1.5f,
                wheelNear = new Vector3(0f, 7.56f, -14.9f), wheelForward = 3.07f, wheelShrink = 0.49f, anchorZ = 14f, anchorScale = 1.3f, mastRadius = 0.45f,
                ramps = new[] { new ShipRamp(new Vector3(0f, 2.3f, -6.3f), new Vector3(0f, 6.35f, -10.6f), 1.9f) },
                gangwayDeck = new Vector3(-5.85f, 2.3f, -2.6f), gangwayDock = new Vector3(-11f, 0.05f, -54.4f), gangwaySill = 0.6f,
            },
        };

        [MenuItem("AbyssalTide/Rig Harbour Ships")]
        public static void RigHarbour()
        {
            foreach (RigPlan plan in Harbour) Build(plan);
        }

        public static Ship Build(RigPlan plan)
        {
            Transform world = GameObject.Find("World").transform;
            Transform old = world.Find("Ship " + plan.name);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var root = new GameObject("Ship " + plan.name).transform;
            root.SetParent(world, false);
            root.SetPositionAndRotation(plan.position, Quaternion.Euler(0f, plan.yaw, 0f));
            var body = root.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            var pivot = new GameObject(plan.name).transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, -plan.sink, 0f);
            pivot.localScale = Vector3.one * plan.scale;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + plan.name + ".fbx");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, pivot);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Transform model = instance.transform;

            MeshFilter hull = Part(model, "Hull"), deck = Part(model, "Deck"), fittings = Part(model, "Fittings"), rigging = Part(model, "Rigging"), sails = Part(model, "Sails");
            hull.sharedMesh = ShipPlankBaker.Bake(hull.sharedMesh, MeshFolder + plan.name + "_Hull_Planks.asset", true);
            rigging.sharedMesh = ShipPlankBaker.Bake(rigging.sharedMesh, MeshFolder + plan.name + "_Rigging_Planks.asset", false);
            Paint(hull, "Ship_Hull"); Paint(rigging, "Ship_Spars"); Paint(deck, "Ship_Cabin"); Paint(fittings, "Ship_Fittings");

            float entryDeck = OpenRail(plan, root, hull, fittings);

            var collision = new GameObject("Collision").transform;
            collision.SetParent(root, false);
            Collider(model, "Hull Collider", hull.sharedMesh);
            Collider(model, "Deck Collider", deck.sharedMesh);

            Physics.SyncTransforms();
            Transform wheel, stand, left, right;
            float[] masts;
            Vector3 hangAt, hawseAt, postAt;
            using (var survey = new ShipSurvey(root, new[] { hull, deck }))
            {
                Wheel(plan, root, pivot, model, fittings, survey, out wheel, out stand, out left, out right);
                masts = Masts(root, rigging, survey, plan);
                float deckY = DeckBelow(survey, 0.8f, plan.anchorZ, 40f);
                float side = float.PositiveInfinity;
                // A single ray can slip out between two planks, so a few heights are tried.
                for (float down = 0.5f; down < 1.6f && float.IsInfinity(side); down += 0.17f) side = survey.SideAt(deckY - down, plan.anchorZ, 1);
                if (float.IsInfinity(side)) throw new System.Exception(plan.name + ": no bow side at z " + plan.anchorZ);
                side += 0.18f;
                hawseAt = new Vector3(side - 0.15f, deckY + 0.1f, plan.anchorZ);
                hangAt = new Vector3(side + 0.15f, deckY - 0.6f * plan.anchorScale, plan.anchorZ);
                postAt = new Vector3(Mathf.Max(0.5f, side - 1.3f), DeckBelow(survey, Mathf.Max(0.5f, side - 1.3f), plan.anchorZ - 1.2f, 40f), plan.anchorZ - 1.2f);
            }
            // Rails, bulwarks, cannons and crates: without this one walks through them and off the side.
            // Made after the wheel has been taken out of the fittings, so the helm stays free.
            Collider(model, "Fittings Collider", fittings.sharedMesh);
            foreach (float z in masts)
            {
                var mast = new GameObject("Mast").transform;
                mast.SetParent(collision, false);
                mast.localPosition = new Vector3(0f, 7f, z);
                var capsule = mast.gameObject.AddComponent<CapsuleCollider>();
                capsule.radius = plan.mastRadius;
                capsule.height = 14f;
            }
            foreach (ShipRamp ramp in plan.ramps) Ramp(collision, ramp);

            List<Sail> sailList = Sails(plan, root, model, sails);

            // The anchor, its chain and the spot it is worked from, copied from Cinderwake's.
            Transform cinder = world.Find("Ship");
            Transform anchor = Object.Instantiate(cinder.Find("Cinderwake/Anchor"), pivot);
            anchor.name = "Anchor";
            anchor.position = root.TransformPoint(hangAt);
            anchor.localScale = Vector3.one * plan.anchorScale;
            Transform hawse = Point(pivot, "Hawse", root.TransformPoint(hawseAt));
            Transform post = Point(pivot, "Anchor Post", root.TransformPoint(postAt));
            Transform chain = Object.Instantiate(cinder.Find("Anchor Chain"), root);
            chain.name = "Anchor Chain";
            // Short and at the hawse until the ship wakes and stretches it.
            chain.position = hawse.position;
            chain.localScale = new Vector3(chain.localScale.x, chain.localScale.y, 0.05f);

            GameObject gangway = Gangway(root, plan, cinder, entryDeck);

            Bounds b = hull.GetComponent<Renderer>().bounds;
            Vector3 low = root.InverseTransformPoint(b.min), high = root.InverseTransformPoint(b.max);
            Vector3 min = Vector3.Min(low, high), max = Vector3.Max(low, high);

            var ship = root.gameObject.AddComponent<Ship>();
            var so = new SerializedObject(ship);
            var list = so.FindProperty("sails");
            list.arraySize = sailList.Count;
            for (int i = 0; i < sailList.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = sailList[i];
            so.FindProperty("helmStand").objectReferenceValue = stand;
            so.FindProperty("wheel").objectReferenceValue = wheel;
            so.FindProperty("leftGrip").objectReferenceValue = left;
            so.FindProperty("rightGrip").objectReferenceValue = right;
            so.FindProperty("anchorPost").objectReferenceValue = post;
            so.FindProperty("anchor").objectReferenceValue = anchor;
            so.FindProperty("hawse").objectReferenceValue = hawse;
            so.FindProperty("chain").objectReferenceValue = chain;
            so.FindProperty("gangway").objectReferenceValue = gangway;
            so.FindProperty("halfLength").floatValue = Mathf.Min(-min.z, max.z) * 0.85f;
            so.FindProperty("halfBeam").floatValue = Mathf.Max(-min.x, max.x) * 0.9f;
            so.FindProperty("draft").floatValue = -min.y;
            so.FindProperty("topSpeed").floatValue = plan.topSpeed;
            so.FindProperty("acceleration").floatValue = plan.acceleration;
            so.FindProperty("turnRate").floatValue = plan.turnRate;
            so.FindProperty("heel").floatValue = plan.heel;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return ship;
        }

        static MeshFilter Part(Transform model, string name) => model.Find(name).GetComponent<MeshFilter>();

        static void Paint(MeshFilter part, string material) =>
            part.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + material + ".mat");

        static void Collider(Transform model, string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(model, false);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static Transform Point(Transform parent, string name, Vector3 world)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = world;
            return t;
        }

        static void Ramp(Transform parent, ShipRamp ramp)
        {
            var go = new GameObject("Steps").transform;
            go.SetParent(parent, false);
            Vector3 span = ramp.to - ramp.from;
            go.localRotation = Quaternion.LookRotation(span);
            go.localPosition = (ramp.from + ramp.to) * 0.5f + go.localRotation * new Vector3(0f, -0.05f, 0f);
            go.gameObject.AddComponent<BoxCollider>().size = new Vector3(ramp.width, 0.1f, span.magnitude + 0.2f);
        }

        // ---------------------------------------------------------------- pieces of a mesh

        struct Piece
        {
            public int id;
            public Bounds box; // root space
            public List<int> triangles;
        }

        static List<Piece> PiecesOf(MeshFilter filter, Transform root)
        {
            Mesh mesh = filter.sharedMesh;
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            int[] owner = ShipPieces.Pieces(v, t);
            Matrix4x4 toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var map = new Dictionary<int, Piece>();
            for (int i = 0; i < t.Length; i += 3)
            {
                int id = owner[t[i]];
                if (!map.TryGetValue(id, out Piece piece))
                {
                    piece = new Piece { id = id, box = new Bounds(toRoot.MultiplyPoint3x4(v[t[i]]), Vector3.zero), triangles = new List<int>() };
                }
                for (int k = 0; k < 3; k++)
                {
                    piece.box.Encapsulate(toRoot.MultiplyPoint3x4(v[t[i + k]]));
                    piece.triangles.Add(t[i + k]);
                }
                map[id] = piece;
            }
            return new List<Piece>(map.Values);
        }

        /// <summary>A mesh of just these pieces, moved so that origin (mesh space) is its zero; unused vertices dropped.</summary>
        static Mesh MeshOf(Mesh source, IEnumerable<Piece> pieces, Vector3 origin, string name)
        {
            Vector3[] v = source.vertices, n = source.normals;
            Color[] c = source.colors;
            Vector2[] uv = source.uv;
            var remap = new Dictionary<int, int>();
            var points = new List<Vector3>(); var normals = new List<Vector3>(); var colors = new List<Color>(); var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (Piece piece in pieces)
            foreach (int old in piece.triangles)
            {
                if (!remap.TryGetValue(old, out int index))
                {
                    index = points.Count;
                    remap[old] = index;
                    points.Add(v[old] - origin);
                    if (n.Length > 0) normals.Add(n[old]);
                    if (c.Length > 0) colors.Add(c[old]);
                    if (uv.Length > 0) uvs.Add(uv[old]);
                }
                triangles.Add(index);
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(points);
            if (normals.Count > 0) mesh.SetNormals(normals);
            if (colors.Count > 0) mesh.SetColors(colors);
            if (uvs.Count > 0) mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Save(Mesh mesh, string file)
        {
            string path = MeshFolder + file;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            MeshOverwrite.Into(existing, mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ---------------------------------------------------------------- the wheel

        static void Wheel(RigPlan plan, Transform root, Transform pivot, Transform model, MeshFilter fittings, ShipSurvey survey,
            out Transform wheel, out Transform stand, out Transform left, out Transform right)
        {
            List<Piece> all = PiecesOf(fittings, root);
            var rim = new List<Piece>();
            var post = new List<Piece>();
            var rest = new List<Piece>();
            foreach (Piece piece in all)
            {
                Vector3 c = piece.box.center, s = piece.box.size;
                bool near = Mathf.Abs(c.x - plan.wheelNear.x) < 1.3f && Mathf.Abs(c.z - plan.wheelNear.z) < 0.6f;
                if (near && Mathf.Abs(c.y - plan.wheelNear.y) < 0.45f && s.y > 0.25f) rim.Add(piece);
                else if (near && c.y < plan.wheelNear.y - 0.2f && c.y > plan.wheelNear.y - 1.6f && s.x < 0.6f && s.y > 0.4f) post.Add(piece);
                else rest.Add(piece);
            }
            if (rim.Count == 0) throw new System.Exception(plan.name + ": no wheel near " + plan.wheelNear);

            Bounds hub = rim[0].box;
            foreach (Piece p in rim) hub.Encapsulate(p.box);
            Matrix4x4 rootToMesh = fittings.transform.worldToLocalMatrix * root.localToWorldMatrix;
            Vector3 hubMesh = rootToMesh.MultiplyPoint3x4(hub.center);
            Mesh source = fittings.sharedMesh;
            fittings.sharedMesh = Save(MeshOf(source, rest, Vector3.zero, plan.name + "_Fittings_NoWheel"), plan.name + "_Fittings_NoWheel.asset");
            Mesh rimMesh = Save(MeshOf(source, rim, hubMesh, plan.name + "_Wheel"), plan.name + "_Wheel.asset");

            // The deck where the helmsman stands, a little aft of the wheel.
            float wheelZ = hub.center.z + plan.wheelForward, standZ = wheelZ - 0.38f;
            float deckY = DeckBelow(survey, hub.center.x, standZ, hub.center.y);
            float radius = Mathf.Max(hub.size.x, hub.size.y) * 0.5f;

            wheel = new GameObject("Wheel").transform;
            wheel.SetParent(pivot, false);
            wheel.position = root.TransformPoint(new Vector3(hub.center.x, deckY + plan.hubAboveDeck, wheelZ));
            wheel.localRotation = Quaternion.identity;
            wheel.localScale = Vector3.one * plan.wheelShrink;
            var rimGo = new GameObject("Wheel Mesh");
            rimGo.transform.SetParent(wheel, false);
            rimGo.transform.localRotation = model.localRotation;
            rimGo.AddComponent<MeshFilter>().sharedMesh = rimMesh;
            rimGo.AddComponent<MeshRenderer>().sharedMaterial = fittings.GetComponent<MeshRenderer>().sharedMaterial;

            // Handles at either side of the top, on the rim.
            float rimLocal = radius / plan.scale * 0.92f;
            left = new GameObject("Left Grip").transform;
            left.SetParent(wheel, false);
            left.localPosition = new Vector3(-Mathf.Sin(35f * Mathf.Deg2Rad) * rimLocal, Mathf.Cos(35f * Mathf.Deg2Rad) * rimLocal, -0.05f);
            right = new GameObject("Right Grip").transform;
            right.SetParent(wheel, false);
            right.localPosition = new Vector3(Mathf.Sin(35f * Mathf.Deg2Rad) * rimLocal, Mathf.Cos(35f * Mathf.Deg2Rad) * rimLocal, -0.05f);

            if (post.Count > 0)
            {
                Bounds pb = post[0].box;
                foreach (Piece p in post) pb.Encapsulate(p.box);
                Vector3 baseRoot = new Vector3(pb.center.x, pb.min.y, pb.center.z);
                var postMesh = Save(MeshOf(source, post, rootToMesh.MultiplyPoint3x4(baseRoot), plan.name + "_WheelPost"), plan.name + "_WheelPost.asset");
                var postGo = new GameObject("Wheel Post").transform;
                postGo.SetParent(pivot, false);
                postGo.position = root.TransformPoint(new Vector3(baseRoot.x, deckY, baseRoot.z + plan.wheelForward));
                float tall = pb.size.y;
                float wanted = root.InverseTransformPoint(wheel.position).y - deckY;
                postGo.localScale = new Vector3(1f, Mathf.Max(0.2f, wanted / Mathf.Max(0.1f, tall)), 1f);
                var meshGo = new GameObject("Post Mesh");
                meshGo.transform.SetParent(postGo, false);
                meshGo.transform.localRotation = model.localRotation;
                meshGo.AddComponent<MeshFilter>().sharedMesh = postMesh;
                meshGo.AddComponent<MeshRenderer>().sharedMaterial = fittings.GetComponent<MeshRenderer>().sharedMaterial;
            }

            stand = Point(pivot, "Helm Stand", root.TransformPoint(new Vector3(hub.center.x, deckY, standZ)));
        }

        static readonly float[] s_aside = { 0.22f, 0.3f, 0.37f };

        static float DeckBelow(ShipSurvey survey, float x, float z, float from)
        {
            // A ray meets each collider once, so look from just under the starting height; and it can fall through the
            // seam between two planks, so the highest of a few neighbours counts.
            float best = float.NegativeInfinity;
            foreach (float aside in s_aside)
            foreach (float y in survey.FloorsAt(x + aside, z, from - 0.2f))
                best = Mathf.Max(best, y);
            return float.IsNegativeInfinity(best) ? from - 1f : best;
        }

        // ---------------------------------------------------------------- masts

        /// <summary>Masts: tall, slim pieces of the rigging standing on the centreline.</summary>
        static float[] Masts(Transform root, MeshFilter rigging, ShipSurvey survey, RigPlan plan)
        {
            var found = new List<float>();
            foreach (Piece piece in PiecesOf(rigging, root))
            {
                Vector3 c = piece.box.center, s = piece.box.size;
                if (Mathf.Abs(c.x) < 0.3f && s.y > 5f && s.x < 2f && s.z < 2.5f) found.Add(c.z);
            }
            found.Sort();
            return found.ToArray();
        }

        // ---------------------------------------------------------------- sails

        static bool Holds(Bounds cloth, Bounds piece)
        {
            cloth.Expand(0.8f);
            return cloth.Contains(piece.min) && cloth.Contains(piece.max);
        }

        /// <summary>The long straight upper edge of a sail set fore and aft: the stay or gaff it hangs from.</summary>
        static void Stay(Vector3[] cloth, float x, out Vector3 middle, out Vector3 hangs, out Vector3 edge)
        {
            // Upper outline of the cloth seen from the side, from aft to fore.
            var sorted = new List<Vector3>(cloth);
            sorted.Sort((a, b) => a.z.CompareTo(b.z));
            var hull = new List<Vector3>();
            foreach (Vector3 p in sorted)
            {
                while (hull.Count > 1)
                {
                    Vector3 a = hull[hull.Count - 2], b = hull[hull.Count - 1];
                    if ((b.z - a.z) * (p.y - a.y) - (b.y - a.y) * (p.z - a.z) < 0f) break;
                    hull.RemoveAt(hull.Count - 1);
                }
                hull.Add(p);
            }
            Vector3 from = hull[0], to = hull[hull.Count - 1];
            float longest = 0f;
            for (int i = 0; i < hull.Count; i++)
            for (int j = i + 1; j < hull.Count; j++)
            {
                float length = hull[j].z - hull[i].z; // Not the height, or the free edge at the back could win.
                if (length <= longest) continue;
                bool straight = true;
                for (int k = i + 1; k < j && straight; k++)
                {
                    float at = Mathf.InverseLerp(hull[i].z, hull[j].z, hull[k].z);
                    straight = Mathf.Abs(hull[k].y - Mathf.Lerp(hull[i].y, hull[j].y, at)) < 0.25f;
                }
                if (straight) { longest = length; from = hull[i]; to = hull[j]; }
            }
            from.x = to.x = x;
            middle = (from + to) * 0.5f;
            edge = (to - from).normalized;
            hangs = new Vector3(0f, -edge.z, edge.y);
        }

        /// <summary>
        /// The model's sails, each with everything sewn to it (seams, stitches, edge ropes, patches), become their own
        /// objects hinged where they hang so they can fold up; flags and anything else stay put in one mesh.
        /// A square sail gathers up to its yard, a sail between mast and bow rolls up along its stay.
        /// </summary>
        static List<Sail> Sails(RigPlan plan, Transform root, Transform model, MeshFilter sails)
        {
            List<Piece> pieces = PiecesOf(sails, root);
            Mesh source = sails.sharedMesh;
            Vector3[] points = source.vertices;
            Matrix4x4 toRoot = root.worldToLocalMatrix * sails.transform.localToWorldMatrix;
            pieces.Sort((a, b) => b.box.size.sqrMagnitude.CompareTo(a.box.size.sqrMagnitude));

            // The cloths themselves: large pieces that do not lie within another one.
            var heads = new List<Piece>();
            foreach (Piece p in pieces)
            {
                Vector3 s = p.box.size;
                if (s.y < 1.2f || Mathf.Sqrt(s.x * s.x + s.z * s.z) < 1.6f) continue;
                if (!heads.Exists(h => Holds(h.box, p.box))) heads.Add(p);
            }
            var cloths = new List<Vector3[]>();
            var groups = new List<List<Piece>>();
            foreach (Piece h in heads)
            {
                var corners = new List<int>(new HashSet<int>(h.triangles));
                cloths.Add(corners.ConvertAll(i => toRoot.MultiplyPoint3x4(points[i])).ToArray());
                groups.Add(new List<Piece> { h });
            }
            var still = new List<Piece>();
            foreach (Piece p in pieces)
            {
                if (heads.Exists(h => h.id == p.id)) continue;
                // Where two sails overlap, it belongs to the cloth it lies on.
                int best = -1;
                float nearest = float.MaxValue;
                for (int i = 0; i < heads.Count; i++)
                {
                    if (!Holds(heads[i].box, p.box)) continue;
                    foreach (Vector3 c in cloths[i])
                    {
                        float away = (c - p.box.center).sqrMagnitude;
                        if (away < nearest) { nearest = away; best = i; }
                    }
                }
                if (best >= 0) groups[best].Add(p);
                else still.Add(p);
            }

            Matrix4x4 rootToMesh = sails.transform.worldToLocalMatrix * root.localToWorldMatrix;
            var result = new List<Sail>();
            for (int i = 0; i < groups.Count; i++)
            {
                Bounds box = heads[i].box;
                Vector3 hinge = new Vector3(box.center.x, box.max.y, box.center.z), hangs = Vector3.down, edge = Vector3.forward;
                if (box.size.x < 1.5f) Stay(cloths[i], box.center.x, out hinge, out hangs, out edge);
                Vector3 hingeMesh = rootToMesh.MultiplyPoint3x4(hinge);
                // The mesh is turned so that the sail hangs along its own -z.
                Quaternion turn = Quaternion.LookRotation(-rootToMesh.MultiplyVector(hangs), rootToMesh.MultiplyVector(edge));
                Quaternion back = Quaternion.Inverse(turn);
                Mesh mesh = MeshOf(source, groups[i], hingeMesh, plan.name + "_Sail" + i);
                mesh.vertices = System.Array.ConvertAll(mesh.vertices, v => back * v);
                if (mesh.normals.Length > 0) mesh.normals = System.Array.ConvertAll(mesh.normals, n => back * n);
                mesh.RecalculateBounds();
                mesh = Save(mesh, plan.name + "_Sail" + i + ".asset");
                var go = new GameObject("Sail " + (i + 1));
                go.transform.SetParent(model, false);
                go.transform.localPosition = hingeMesh;
                go.transform.localRotation = turn;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                string material = plan.sailMaterials[i % plan.sailMaterials.Length];
                go.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + material + ".mat");
                var sail = go.AddComponent<FoldingSail>();
                sail.Setup(new Vector3(0f, 0f, -1f), i * 1.7f);
                result.Add(sail);
            }
            sails.sharedMesh = ShipPlankBaker.Bake(MeshOf(source, still, Vector3.zero, plan.name + "_Yards"), MeshFolder + plan.name + "_Yards.asset", false);
            sails.name = "Yards";
            Paint(sails, "Ship_Spars");
            return result;
        }

        // ---------------------------------------------------------------- gangway

        const float EntryHalfWidth = 0.75f;

        /// <summary>Takes the rail and its posts away where the gangway comes aboard. Returns the deck's height there.</summary>
        static float OpenRail(RigPlan plan, Transform root, MeshFilter hull, MeshFilter fittings)
        {
            Vector3 at = plan.gangwayDeck;
            float deck;
            using (var survey = new ShipSurvey(root, new[] { hull })) deck = DeckBelow(survey, at.x * 0.8f, at.z, at.y + 0.8f);
            foreach (MeshFilter part in new[] { hull, fittings })
            {
                var kept = new List<Piece>();
                int gone = 0;
                foreach (Piece p in PiecesOf(part, root))
                {
                    Vector3 c = p.box.center, s = p.box.size;
                    bool post = Mathf.Abs(c.x - at.x) < 0.6f && Mathf.Abs(c.z - at.z) < EntryHalfWidth + 0.05f
                        && c.y > deck + 0.15f && c.y < deck + 1.6f && s.y < 1.7f && s.z < 0.9f && s.x < 0.9f;
                    if (post) gone++;
                    else kept.Add(p);
                }
                Mesh open = gone > 0 ? MeshOf(part.sharedMesh, kept, Vector3.zero, "open") : part.sharedMesh;
                Matrix4x4 toRoot = root.worldToLocalMatrix * part.transform.localToWorldMatrix;
                open = MeshCut.RemoveBox(open, toRoot, at.x - 0.6f, at.x + 0.6f, deck + 0.3f, deck + 1.7f, at.z - EntryHalfWidth, at.z + EntryHalfWidth);
                string name = plan.name + "_" + part.name + "_Entry";
                open.name = name;
                part.sharedMesh = Save(open, name + ".asset");
            }
            return deck;
        }

        static void Timber(Transform parent, string name, Vector3 at, Vector3 size, bool solid)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = at;
            cube.transform.localScale = size;
            cube.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Ship_Fittings.mat");
            if (!solid) Object.DestroyImmediate(cube.GetComponent<Collider>());
        }

        static GameObject Gangway(Transform root, RigPlan plan, Transform cinder, float deck)
        {
            Vector3 entry = plan.gangwayDeck;
            float inward = -Mathf.Sign(entry.x);
            var frame = new GameObject("Entry").transform;
            frame.SetParent(root, false);
            for (int side = -1; side <= 1; side += 2)
                Timber(frame, "Entry Post", new Vector3(entry.x, deck + 0.6f, entry.z + side * (EntryHalfWidth + 0.03f)), new Vector3(0.17f, 1.3f, 0.17f), true);
            // One or two steps down from the sill to the deck.
            int steps = plan.gangwaySill > 0.45f ? 2 : 1;
            for (int i = 0; i < steps; i++)
            {
                float high = plan.gangwaySill * (steps - i) / (steps + 1f);
                Timber(frame, "Entry Step", new Vector3(entry.x + inward * (0.5f + i * 0.36f), deck + high * 0.5f, entry.z), new Vector3(0.36f, high, EntryHalfWidth * 1.8f), true);
            }

            Vector3 a = root.TransformPoint(new Vector3(entry.x + inward * 0.2f, deck + plan.gangwaySill - 0.05f, entry.z)), b = plan.gangwayDock;
            var plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plank.name = "Gangway";
            plank.transform.SetParent(root, true);
            plank.transform.position = (a + b) * 0.5f;
            plank.transform.rotation = Quaternion.LookRotation(b - a, Vector3.up);
            plank.transform.localScale = new Vector3(1.3f, 0.1f, (b - a).magnitude + 0.4f);
            Transform model = cinder.Find("Boarding/Up");
            Renderer look = model != null ? model.GetComponent<Renderer>() : null;
            plank.GetComponent<Renderer>().sharedMaterial = look != null ? look.sharedMaterial
                : AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Ship_Fittings.mat");
            return plank;
        }
    }
}
