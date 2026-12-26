using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>What to build below a ship's deck. Everything is in the ship root's space: x across, y up, z to the bow.</summary>
    public sealed class HoldPlan
    {
        public string name;
        /// <summary>Height of the hold's floor.</summary>
        public float floor;
        /// <summary>Roughly where the main deck is, to pick it out from cabin roofs and the like.</summary>
        public float deckGuess;
        public float deckThickness = 0.2f;
        /// <summary>The bulkheads closing the hold towards the stern and the bow.</summary>
        public float aft, fore;
        /// <summary>Half the width of the hatch, and where its aft edge is: the stairs start there and go down towards the bow.</summary>
        public float hatchHalfWidth = 0.7f, hatchAft;
        public float stairAngle = 40f;
        /// <summary>How far forward of the hatch's aft edge the side rails begin, where a mast leaves little room to get in.</summary>
        public float railGap;
        /// <summary>Masts standing through the hold, on the centreline, and how thick they are.</summary>
        public float[] masts = new float[0];
        public float mastRadius = 0.24f;
        public int seed = 1;
        /// <summary>
        /// The mast stands right before the hatch: going below, one arrives beside the head of the stairs looking aft,
        /// instead of at their foot looking forward, and comes out on deck looking to the bow, so the camera has room behind.
        /// </summary>
        public bool arriveAft;
        /// <summary>How far to the side one arrives below, where a lantern or mast stands straight ahead.</summary>
        public float arriveSide;
    }

    /// <summary>
    /// Builds a ship's hold inside an Amberwake hull: the planking lined on the inside, a floor, the deck's underside
    /// with its beams, bulkheads at both ends, a hatch cut in the deck with stairs and a rail, the masts going down
    /// through it, cargo, hammocks and lanterns. The model's own deck (and any deck collider) is cut open at the hatch.
    /// Board meshes are written in the model's own space (z up, keel along y) so the plank shading matches the hull.
    /// </summary>
    public static class ShipHoldBuilder
    {
        const int Rows = 10;
        const float Step = 0.5f, Lining = 0.05f;
        const string MeshFolder = "Assets/Environment/Meshes/";
        const string PropFolder = "Assets/Environment/Village/Models/Props/";

        static Transform s_root, s_model;
        static HoldPlan s_plan;
        static float[] s_z, s_deck;
        static float[,] s_width; // [row, station]
        static System.Random s_random;

        public static float HatchFore(HoldPlan plan, float deckTop) =>
            plan.hatchAft + (deckTop - plan.floor) / Mathf.Tan(plan.stairAngle * Mathf.Deg2Rad);

        /// <summary>
        /// root: the ship (y up, z to the bow). model: the node whose space the FBX meshes are in. survey: hull and deck
        /// measured from root. cut: renderers and colliders whose meshes lose the deck where the hatch is.
        /// </summary>
        public static GameObject Build(Transform root, Transform model, HoldPlan plan, ShipSurvey survey, IList<Component> cut)
        {
            s_root = root; s_model = model; s_plan = plan;
            s_random = new System.Random(plan.seed);
            Measure(survey);

            Transform old = root.Find("Hold");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var hold = new GameObject("Hold").transform;
            hold.SetParent(root, false);

            float hatchTop = DeckAt(plan.hatchAft);
            float hatchFore = HatchFore(plan, hatchTop);

            // The boards: one mesh to draw, another to walk on.
            var boards = new MeshBuilder();
            var solid = new MeshBuilder();
            Line(boards, solid);
            Floor(boards, solid);
            Ceiling(boards, solid, hatchFore);
            Bulkhead(boards, solid, plan.aft, 1f);
            Bulkhead(boards, solid, plan.fore, -1f);
            foreach (float z in plan.masts)
                if (z > plan.aft && z < plan.fore) Mast(boards, solid, z);
            Stairs(boards, hold, hatchTop, hatchFore);
            Hatch(boards, hold, hatchFore);

            var shell = new GameObject("Shell").transform;
            shell.SetParent(hold, false);
            shell.SetPositionAndRotation(model.position, model.rotation);
            shell.localScale = model.lossyScale; // the root has no scale of its own
            Mesh drawn = Save(boards.ToMesh(plan.name + " Hold", ToModel), plan.name + "_Hold.asset");
            shell.gameObject.AddComponent<MeshFilter>().sharedMesh = drawn;
            // Its own warm, lighter wood: the hull outside is dark tar, but in here it is the lanterns' oak.
            shell.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>("Assets/Environment/Materials/Ship_HoldWood.mat");
            var walls = new GameObject("Walls").transform;
            walls.SetParent(hold, false);
            walls.gameObject.AddComponent<MeshCollider>().sharedMesh =
                Save(solid.ToMesh(plan.name + " Hold Collider", p => p), plan.name + "_HoldCollider.asset");

            Furnish(hold, hatchFore);

            // The sides flare, so the width is taken at the floor and a metre up; below the floor the water may stay.
            float[] low = new float[8], high = new float[8];
            for (int i = 0; i < 8; i++)
            {
                float z = Mathf.Lerp(plan.aft, plan.fore, i / 7f);
                float below = HalfWidth(plan.floor, z), above = HalfWidth(plan.floor + 1f, z), belly = 0f;
                // The side is round, not straight, between the two heights.
                for (float h = 0.1f; h < 1f; h += 0.1f) belly = Mathf.Max(belly, HalfWidth(plan.floor + h, z) - Mathf.Lerp(below, above, h));
                low[i] = below + belly + 0.04f;
                high[i] = above + belly + 0.04f;
            }
            var shape = hold.gameObject.AddComponent<ShipHold>();
            shape.Shape(plan.aft - 0.05f, plan.fore + 0.05f, plan.floor, hatchTop + 0.05f, low, high);

            foreach (Component part in cut) CutHatch(part, hatchFore);
            Door(hold, shape, hatchTop, hatchFore);
            return hold.gameObject;
        }

        // ---------------------------------------------------------------- measuring

        static void Measure(ShipSurvey survey)
        {
            int count = Mathf.FloorToInt((s_plan.fore - s_plan.aft) / Step) + 1;
            s_z = new float[count + 1];
            for (int i = 0; i < count; i++) s_z[i] = s_plan.aft + i * Step;
            s_z[count] = s_plan.fore;
            if (s_z[count] - s_z[count - 1] < 0.05f) System.Array.Resize(ref s_z, count);
            int n = s_z.Length;

            s_deck = new float[n];
            for (int i = 0; i < n; i++)
            {
                float best = s_plan.deckGuess, gap = float.MaxValue;
                foreach (float x in new[] { -1.1f, 1.1f })
                foreach (float y in survey.FloorsAt(x, s_z[i]))
                    if (Mathf.Abs(y - s_plan.deckGuess) < gap) { gap = Mathf.Abs(y - s_plan.deckGuess); best = y; }
                s_deck[i] = gap < 0.6f ? best : s_plan.deckGuess;
            }

            s_width = new float[Rows, n];
            for (int r = 0; r < Rows; r++)
            for (int i = 0; i < n; i++)
            {
                float y = RowHeight(r, i);
                float p = survey.SideAt(y, s_z[i], -1), s = survey.SideAt(y, s_z[i], 1);
                float w = Mathf.Min(p, s);
                // Gun ports and posts give no answer or a silly one; those are filled in from the neighbours below.
                s_width[r, i] = float.IsInfinity(w) || w < 0.6f ? -1f : w - Lining;
            }
            for (int r = 0; r < Rows; r++) Fill(r, n);
            // Rows above must not stick out past the ones below by much, or the lining folds; smooth along the keel too.
            for (int r = 0; r < Rows; r++)
            {
                var smooth = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float a = s_width[r, Mathf.Max(0, i - 1)], b = s_width[r, i], c = s_width[r, Mathf.Min(n - 1, i + 1)];
                    smooth[i] = Mathf.Min(b, (a + 2f * b + c) * 0.25f);
                }
                for (int i = 0; i < n; i++) s_width[r, i] = smooth[i];
            }
        }

        static void Fill(int r, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (s_width[r, i] > 0f) continue;
                int a = i - 1, b = i + 1;
                while (a >= 0 && s_width[r, a] <= 0f) a--;
                while (b < n && s_width[r, b] <= 0f) b++;
                float wa = a >= 0 ? s_width[r, a] : -1f, wb = b < n ? s_width[r, b] : -1f;
                s_width[r, i] = wa > 0f && wb > 0f ? Mathf.Lerp(wa, wb, (i - a) / (float)(b - a)) : Mathf.Max(wa, wb, 1f);
            }
        }

        static float Ceiling(int i) => s_deck[i] - s_plan.deckThickness;
        static float RowHeight(int r, int i) => Mathf.Lerp(s_plan.floor, Ceiling(i), r / (Rows - 1f));

        static float DeckAt(float z)
        {
            float t = Mathf.Clamp((z - s_plan.aft) / Step, 0f, s_z.Length - 1.001f);
            int i = (int)t;
            return Mathf.Lerp(s_deck[i], s_deck[Mathf.Min(i + 1, s_z.Length - 1)], t - i);
        }

        /// <summary>Half the width inside the lining at this height and station.</summary>
        static float HalfWidth(float y, float z)
        {
            float t = Mathf.Clamp((z - s_plan.aft) / Step, 0f, s_z.Length - 1.001f);
            int i = (int)t;
            float f = t - i;
            return Mathf.Lerp(WidthAt(y, i), WidthAt(y, Mathf.Min(i + 1, s_z.Length - 1)), f);
        }

        static float WidthAt(float y, int i)
        {
            float r = Mathf.Clamp((y - s_plan.floor) / Mathf.Max(0.1f, Ceiling(i) - s_plan.floor), 0f, 1f) * (Rows - 1);
            int a = Mathf.Min((int)r, Rows - 2);
            return Mathf.Lerp(s_width[a, i], s_width[a + 1, i], r - a);
        }

        // ---------------------------------------------------------------- boards

        // Grain: 0 across the ship, 0.5 upright, 1 along the keel (StylizedSurface's "Each Plank Its Own Colour").
        const float Across = 0f, Upright = 0.5f, Along = 1f;

        static float NextShade() => 0.35f + (float)s_random.NextDouble() * 0.4f;

        static void Line(MeshBuilder boards, MeshBuilder solid)
        {
            int n = s_z.Length;
            for (int side = -1; side <= 1; side += 2)
            for (int r = 0; r < Rows - 1; r++)
            {
                // Planks a few metres long, their butt ends staggered from row to row.
                float joint = 1.3f * r + (side > 0 ? 0.7f : 0f);
                int start = 0;
                for (int i = 1; i < n; i++)
                {
                    bool end = i == n - 1 || Mathf.Repeat(s_z[i] - s_plan.aft + joint, 3.5f) < Step - 1e-3f;
                    if (!end) continue;
                    var strip = new List<Vector3>();
                    for (int k = start; k <= i; k++)
                    {
                        strip.Add(new Vector3(side * s_width[r, k], RowHeight(r, k), s_z[k]));
                        strip.Add(new Vector3(side * s_width[r + 1, k], RowHeight(r + 1, k), s_z[k]));
                    }
                    Vector3 inward = new Vector3(-side, 0f, 0f);
                    boards.Strip(strip, inward, NextShade(), Along);
                    solid.Strip(strip, inward, 0f, 0f);
                    start = i;
                }
            }
        }

        static void Floor(MeshBuilder boards, MeshBuilder solid)
        {
            const float plank = 0.32f;
            float widest = 0f;
            for (int i = 0; i < s_z.Length; i++) widest = Mathf.Max(widest, s_width[0, i]);
            for (float x0 = -widest; x0 < widest - 1e-3f; x0 += plank)
                Planks(boards, s_plan.floor + 0.01f, x0, x0 + plank, s_plan.aft, s_plan.fore, Vector3.up, 0, 4f);
            // The floor to walk on is plain: one slab from wall to wall at each step.
            for (int i = 0; i < s_z.Length - 1; i++)
            {
                float a = s_width[0, i] + Lining, b = s_width[0, i + 1] + Lining, y = s_plan.floor;
                solid.Quad(new Vector3(-a, y, s_z[i]), new Vector3(a, y, s_z[i]), new Vector3(b, y, s_z[i + 1]), new Vector3(-b, y, s_z[i + 1]), Vector3.up, 0f, 0f);
            }
        }

        /// <summary>
        /// Lays one run of planks between x0 and x1 at a fixed height (floor) or following the deck (ceiling), cut to the
        /// hull's width and broken into lengths; skip leaves a gap (the hatch).
        /// </summary>
        static void Planks(MeshBuilder boards, float height, float x0, float x1, float from, float to, Vector3 facing, int row, float length,
            float skipFrom = 0f, float skipTo = 0f, MeshBuilder solid = null)
        {
            bool ceiling = facing.y < 0f;
            float stagger = (float)s_random.NextDouble() * length;
            int n = s_z.Length;
            List<Vector3> run = null;
            float shade = NextShade();
            float runStart = 0f;
            for (int i = 0; i < n; i++)
            {
                float z = s_z[i];
                float w = ceiling ? s_width[Rows - 1, i] : s_width[0, i];
                float a = Mathf.Max(x0, -w), b = Mathf.Min(x1, w);
                bool skip = skipTo > skipFrom && z > skipFrom + 1e-3f && z < skipTo - 1e-3f;
                bool usable = b - a > 0.02f && z >= from - 1e-3f && z <= to + 1e-3f && !skip;
                if (!usable)
                {
                    Close(boards, solid, ref run, facing, shade);
                    continue;
                }
                float y = ceiling ? Ceiling(i) : height;
                if (run == null) { run = new List<Vector3>(); runStart = z; shade = NextShade(); }
                run.Add(new Vector3(a, y, z));
                run.Add(new Vector3(b, y, z));
                if (Mathf.Repeat(z - from + stagger, length) < Step - 1e-3f && z - runStart > 1f)
                {
                    Close(boards, solid, ref run, facing, shade);
                    run = new List<Vector3> { new Vector3(a, y, z), new Vector3(b, y, z) };
                    runStart = z;
                    shade = NextShade();
                }
            }
            Close(boards, solid, ref run, facing, shade);
        }

        static void Close(MeshBuilder boards, MeshBuilder solid, ref List<Vector3> run, Vector3 facing, float shade)
        {
            if (run != null && run.Count >= 4)
            {
                boards.Strip(run, facing, shade, Along);
                solid?.Strip(run, facing, 0f, 0f);
            }
            run = null;
        }

        static void Ceiling(MeshBuilder boards, MeshBuilder solid, float hatchFore)
        {
            const float plank = 0.28f;
            float h = s_plan.hatchHalfWidth, widest = 0f;
            for (int i = 0; i < s_z.Length; i++) widest = Mathf.Max(widest, s_width[Rows - 1, i]);
            var edges = new List<float>();
            for (float x = -widest; x < widest; x += plank) edges.Add(x);
            edges.Add(widest);
            // Boards stop exactly at the hatch's sides.
            edges.RemoveAll(x => x > -h && x < h);
            edges.Add(-h); edges.Add(h);
            edges.Sort();
            for (int k = 0; k < edges.Count - 1; k++)
            {
                float x0 = edges[k], x1 = edges[k + 1];
                if (x1 - x0 < 0.02f) continue;
                bool overHatch = x0 >= -h - 1e-3f && x1 <= h + 1e-3f;
                Planks(boards, 0f, x0, x1, s_plan.aft, s_plan.fore, Vector3.down, k, 3.2f,
                    overHatch ? s_plan.hatchAft : 0f, overHatch ? hatchFore : 0f, solid);
            }

            // Beams across under the deck; the ones under the hatch stop at its sides. Carlings frame the hatch.
            for (float z = s_plan.aft + 0.6f; z < s_plan.fore - 0.3f; z += 1.25f)
            {
                float top = Ceiling(Index(z)), w = HalfWidth(top - 0.05f, z);
                bool underHatch = z > s_plan.hatchAft - 0.12f && z < hatchFore + 0.12f;
                if (underHatch)
                {
                    BoxBetween(boards, new Vector3(-w, top - 0.17f, z - 0.09f), new Vector3(-h - 0.12f, top, z + 0.09f), Across);
                    BoxBetween(boards, new Vector3(h + 0.12f, top - 0.17f, z - 0.09f), new Vector3(w, top, z + 0.09f), Across);
                }
                else BoxBetween(boards, new Vector3(-w, top - 0.17f, z - 0.09f), new Vector3(w, top, z + 0.09f), Across);
            }
            float hatchTop = DeckAt(s_plan.hatchAft) - s_plan.deckThickness;
            foreach (int side in new[] { -1, 1 })
                BoxBetween(boards, new Vector3(side * h - (side < 0 ? 0.12f : 0f), hatchTop - 0.17f, s_plan.hatchAft - 0.12f),
                    new Vector3(side * h + (side > 0 ? 0.12f : 0f), hatchTop + s_plan.deckThickness - 0.02f, hatchFore + 0.12f), Along);
            foreach (float z in new[] { s_plan.hatchAft - 0.12f, hatchFore })
                BoxBetween(boards, new Vector3(-h, hatchTop - 0.17f, z), new Vector3(h, hatchTop + s_plan.deckThickness - 0.02f, z + 0.12f), Across);
        }

        static int Index(float z) => Mathf.Clamp(Mathf.RoundToInt((z - s_plan.aft) / Step), 0, s_z.Length - 1);

        static void Bulkhead(MeshBuilder boards, MeshBuilder solid, float z, float facing)
        {
            int i = Index(z);
            Vector3 normal = new Vector3(0f, 0f, facing);
            for (int r = 0; r < Rows - 1; r++)
            {
                float y0 = RowHeight(r, i), y1 = RowHeight(r + 1, i);
                float w0 = HalfWidth(y0, z) + Lining, w1 = HalfWidth(y1, z) + Lining;
                var a = new Vector3(-w0, y0, z); var b = new Vector3(w0, y0, z);
                var c = new Vector3(w1, y1, z); var d = new Vector3(-w1, y1, z);
                boards.Quad(a, b, c, d, normal, NextShade(), Across);
                solid.Quad(a, b, c, d, normal, 0f, 0f);
            }
            // Upright posts holding it.
            float top = Ceiling(i);
            for (float x = -1.6f; x <= 1.61f; x += 1.6f)
                if (Mathf.Abs(x) < HalfWidth(s_plan.floor + 0.3f, z) - 0.3f)
                BoxBetween(boards, new Vector3(x - 0.08f, s_plan.floor, z + facing * 0.02f), new Vector3(x + 0.08f, top, z + facing * 0.14f), Upright);
        }

        static void Mast(MeshBuilder boards, MeshBuilder solid, float z)
        {
            float top = Ceiling(Index(z));
            boards.Prism(new Vector3(0f, s_plan.floor, z), top - s_plan.floor, s_plan.mastRadius, 8, NextShade(), Upright);
            solid.Prism(new Vector3(0f, s_plan.floor, z), top - s_plan.floor, s_plan.mastRadius, 8, 0f, 0f);
            // An iron band and a wooden collar at the foot.
            boards.Prism(new Vector3(0f, s_plan.floor, z), 0.35f, s_plan.mastRadius + 0.08f, 8, 0.2f, Upright);
        }

        static void Stairs(MeshBuilder boards, Transform hold, float top, float fore)
        {
            float rise = top - s_plan.floor, run = fore - s_plan.hatchAft;
            int steps = Mathf.Max(4, Mathf.RoundToInt(rise / 0.23f));
            float half = s_plan.hatchHalfWidth - 0.06f;
            for (int k = 1; k <= steps; k++)
            {
                float t = k / (float)steps;
                float y = top - rise * t, z = s_plan.hatchAft + run * t;
                BoxBetween(boards, new Vector3(-half + 0.08f, y - 0.06f, z - 0.3f), new Vector3(half - 0.08f, y, z), Across);
            }
            // Stringers along both sides, and the slope that is actually walked on.
            float length = Mathf.Sqrt(rise * rise + run * run), angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            Vector3 middle = new Vector3(0f, (top + s_plan.floor) * 0.5f, s_plan.hatchAft + run * 0.5f);
            Quaternion slope = Quaternion.Euler(angle, 0f, 0f);
            foreach (int side in new[] { -1, 1 })
                boards.Box(middle + new Vector3(side * (half - 0.04f), -0.08f, 0f), new Vector3(0.08f, 0.3f, length + 0.2f), slope, NextShade(), Along);
            var ramp = new GameObject("Stair Slope").transform;
            ramp.SetParent(hold, false);
            // Through the middle of the treads, so feet neither float above them nor sink in.
            ramp.localPosition = middle + slope * new Vector3(0f, -0.03f, 0f) + Vector3.down * (rise / steps * 0.5f);
            ramp.localRotation = slope;
            ramp.gameObject.AddComponent<BoxCollider>().size = new Vector3(half * 2f - 0.1f, 0.06f, length + 0.1f);
        }

        /// <summary>A low frame round the hatch on deck and a rail along its sides and fore end, so no one falls in by accident.</summary>
        static void Hatch(MeshBuilder boards, Transform hold, float fore)
        {
            float h = s_plan.hatchHalfWidth, aft = s_plan.hatchAft;
            float deck = DeckAt(aft), deckFore = DeckAt(fore);
            foreach (int side in new[] { -1, 1 })
                BoxBetween(boards, new Vector3(side > 0 ? h : -h - 0.12f, deck - 0.02f, aft - 0.12f), new Vector3(side > 0 ? h + 0.12f : -h, deck + 0.14f, fore + 0.12f), Along);
            BoxBetween(boards, new Vector3(-h, deckFore - 0.02f, fore), new Vector3(h, deckFore + 0.14f, fore + 0.12f), Across);
            BoxBetween(boards, new Vector3(-h, deck - 0.02f, aft - 0.12f), new Vector3(h, deck + 0.04f, aft), Across);

            const float railHeight = 0.95f;
            float from = aft + s_plan.railGap;
            var posts = new List<Vector3>
            {
                new Vector3(-h - 0.06f, deck, from - 0.06f), new Vector3(h + 0.06f, deck, from - 0.06f),
                new Vector3(-h - 0.06f, deckFore, fore + 0.06f), new Vector3(h + 0.06f, deckFore, fore + 0.06f),
            };
            float middleZ = (from + fore) * 0.5f;
            posts.Add(new Vector3(-h - 0.06f, DeckAt(middleZ), middleZ));
            posts.Add(new Vector3(h + 0.06f, DeckAt(middleZ), middleZ));
            foreach (Vector3 p in posts)
                BoxBetween(boards, p + new Vector3(-0.05f, 0f, -0.05f), p + new Vector3(0.05f, railHeight, 0.05f), Upright);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (h + 0.06f);
                BoxBetween(boards, new Vector3(x - 0.045f, deck + railHeight - 0.08f, from - 0.1f), new Vector3(x + 0.045f, deck + railHeight, fore + 0.1f), Along);
                BoxBetween(boards, new Vector3(x - 0.03f, deck + 0.45f, from - 0.06f), new Vector3(x + 0.03f, deck + 0.5f, fore + 0.06f), Along);
                Wall(hold, "Hatch Rail", new Vector3(x, deck + 0.5f, middleZ), new Vector3(0.12f, 1f, fore - from + 0.2f));
            }
            BoxBetween(boards, new Vector3(-h - 0.1f, deckFore + railHeight - 0.08f, fore + 0.02f), new Vector3(h + 0.1f, deckFore + railHeight, fore + 0.1f), Across);
            Wall(hold, "Hatch Rail", new Vector3(0f, deckFore + 0.5f, fore + 0.06f), new Vector3(h * 2f + 0.2f, 1f, 0.12f));
        }

        /// <summary>
        /// The stairs are not walked between the decks: one goes through the hatch with a key. An unseen block fills the
        /// hatch, and the places to come out on either side are looked for where there is room to stand.
        /// </summary>
        static void Door(Transform hold, ShipHold below, float top, float fore)
        {
            Wall(hold, "Hatch Block", new Vector3(0f, top + 0.95f, (s_plan.hatchAft + fore) * 0.5f),
                new Vector3(s_plan.hatchHalfWidth * 2f, 2.1f, fore - s_plan.hatchAft));
            // Stops people, but not the camera or a shot.
            hold.Find("Hatch Block").gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");

            Physics.SyncTransforms();
            Transform onDeck = Spot(hold, "On Deck", s_plan.hatchAft - 0.75f, -1f, DeckAt, !s_plan.arriveAft, 0f);
            Transform inside = s_plan.arriveAft
                ? Spot(hold, "Below Deck", s_plan.hatchAft - 0.3f, -1f, z => s_plan.floor, true, s_plan.arriveSide)
                : Spot(hold, "Below Deck", fore + 0.7f, 1f, z => s_plan.floor, false, s_plan.arriveSide);
            var foot = new GameObject("Stair Foot").transform;
            foot.SetParent(hold, false);
            foot.localPosition = new Vector3(0f, s_plan.floor, fore);
            below.SetDoor(onDeck, inside, foot);
        }

        /// <summary>The free place to stand nearest the given side, going on from z in steps.</summary>
        static Transform Spot(Transform hold, string name, float z, float step, System.Func<float, float> height, bool lookAft, float side)
        {
            foreach (float x in new[] { side, 0f, 0.45f, -0.45f, 0.75f, -0.75f, 1f, -1f })
            for (int k = 0; k < 4; k++)
            {
                float at = z + step * k * 0.2f;
                Vector3 feet = hold.TransformPoint(new Vector3(x, height(at), at));
                if (Physics.CheckCapsule(feet + Vector3.up * 0.6f, feet + Vector3.up * 1.4f, 0.42f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                var spot = new GameObject(name).transform;
                spot.SetParent(hold, false);
                spot.localPosition = new Vector3(x, height(at) + 0.1f, at);
                spot.localRotation = Quaternion.Euler(0f, lookAft ? 180f : 0f, 0f);
                return spot;
            }
            throw new System.Exception(s_plan.name + ": no room to stand for " + name);
        }

        static void Wall(Transform parent, string name, Vector3 centre, Vector3 size)
        {
            var wall = new GameObject(name).transform;
            wall.SetParent(parent, false);
            wall.localPosition = centre;
            wall.gameObject.AddComponent<BoxCollider>().size = size;
        }

        static void BoxBetween(MeshBuilder boards, Vector3 a, Vector3 b, float grain) =>
            boards.Box((a + b) * 0.5f, new Vector3(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), Mathf.Abs(b.z - a.z)), Quaternion.identity, NextShade(), grain);

        static Vector3 ToModel(Vector3 rootPoint) => s_model.InverseTransformPoint(s_root.TransformPoint(rootPoint));

        // ---------------------------------------------------------------- the hatch in the deck

        /// <summary>
        /// Dark boards behind the planking fore and aft of the hold. The models are hollow there and the planks have
        /// seams between them, so the sky and the lit water on the far side would shine through.
        /// </summary>
        public static void Backing(Transform root, Transform model, HoldPlan plan, ShipSurvey survey)
        {
            const float Low = -2f, Row = 0.35f;
            var boards = new MeshBuilder();
            Bounds hull = model.Find("Hull").GetComponent<Renderer>().bounds;
            float reach = hull.extents.z;
            foreach (int way in new[] { -1, 1 })
            {
                // Station by station away from the hold, following the deck as it climbs.
                var tops = new List<float>();
                var zs = new List<float>();
                float deck = plan.deckGuess;
                for (float z = way < 0 ? plan.aft : plan.fore; Mathf.Abs(z) < reach - 0.6f; z += way * Step)
                {
                    float found = float.NegativeInfinity;
                    foreach (float x in new[] { 0.3f, 0.5f, 0.9f })
                        foreach (float y in survey.FloorsAt(x, z, deck + 0.6f)) found = Mathf.Max(found, y);
                    if (found > deck - 0.6f) deck = found;
                    tops.Add(deck - 0.25f);
                    zs.Add(z);
                }
                int rows = Mathf.CeilToInt((plan.deckGuess + 4f - Low) / Row);
                foreach (int side in new[] { -1, 1 })
                {
                    var width = new float[rows, zs.Count];
                    for (int r = 0; r < rows; r++)
                    for (int i = 0; i < zs.Count; i++)
                    {
                        float best = float.PositiveInfinity;
                        foreach (float nudge in new[] { 0f, 0.07f, -0.07f })
                        {
                            float w = survey.SideAt(Low + r * Row + nudge, zs[i], side);
                            if (w > 0.25f) best = Mathf.Min(best, w);
                        }
                        width[r, i] = best;
                    }
                    for (int r = 0; r < rows - 1; r++)
                    for (int i = 0; i + 1 < zs.Count; i++)
                    {
                        float y0 = Low + r * Row, y1 = y0 + Row;
                        if (y0 > Mathf.Max(tops[i], tops[i + 1])) continue;
                        float a = width[r, i], b = width[r + 1, i], c = width[r + 1, i + 1], d = width[r, i + 1];
                        if (float.IsInfinity(a + b + c + d)) continue;
                        const float In = 0.05f;
                        Vector3 P(float w, float y, int k) => new Vector3(side * (w - In), Mathf.Min(y, tops[k]), zs[k]);
                        boards.Quad(P(a, y0, i), P(b, y1, i), P(c, y1, i + 1), P(d, y0, i + 1), new Vector3(side, 0f, 0f), 0.2f, Along);
                    }
                }
            }
            var go = new GameObject("Backing").transform;
            go.SetParent(root.Find("Hold"), false);
            go.SetPositionAndRotation(model.position, model.rotation);
            go.localScale = model.lossyScale;
            go.gameObject.AddComponent<MeshFilter>().sharedMesh = Save(boards.ToMesh(plan.name + "_Backing", ToModel), plan.name + "_Backing.asset");
            go.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>("Assets/Environment/Materials/Ship_HoldWood.mat");
        }

        static void CutHatch(Component part, float fore)
        {
            Mesh source = part is MeshFilter f ? f.sharedMesh : ((MeshCollider)part).sharedMesh;
            if (source == null) return;
            float top = DeckAt(s_plan.hatchAft);
            Matrix4x4 toRoot = s_root.worldToLocalMatrix * part.transform.localToWorldMatrix;
            Mesh cut = MeshCut.RemoveBox(source, toRoot, -s_plan.hatchHalfWidth, s_plan.hatchHalfWidth,
                top - 0.5f, Mathf.Max(top, DeckAt(fore)) + 0.12f, s_plan.hatchAft, fore);
            string bare = source.name.Replace(" ", "_").Replace("_Hatch", "");
            while (bare.StartsWith(s_plan.name + "_")) bare = bare.Substring(s_plan.name.Length + 1);
            string path = MeshFolder + s_plan.name + "_" + bare + "_Hatch.asset";
            cut.name = s_plan.name + "_" + bare + "_Hatch";
            cut = Save(cut, path);
            if (part is MeshFilter filter) filter.sharedMesh = cut;
            else ((MeshCollider)part).sharedMesh = cut;
            EditorUtility.SetDirty(part);
        }

        // ---------------------------------------------------------------- things in the hold

        static void Furnish(Transform hold, float hatchFore)
        {
            float aft = s_plan.aft, fore = s_plan.fore, length = fore - aft;
            float floor = s_plan.floor;
            var props = new GameObject("Things").transform;
            props.SetParent(hold, false);

            // Cargo in the after part: crates and barrels against both sides, a chest against the bulkhead.
            float cargoEnd = Mathf.Min(s_plan.hatchAft - 0.4f, aft + length * 0.45f);
            // Every ship sleeps its crew. Where the fore part is too narrow for a pair of hammocks, one is slung along
            // the starboard side of the cargo space instead, and the cargo keeps to port.
            float crewFrom = Mathf.Max(hatchFore + 0.9f, aft + length * 0.55f), pairAt = float.NaN;
            for (float z = crewFrom; z < fore - 0.9f; z += 1.6f)
                if (HalfWidth(floor + 1.3f, z) >= 1.4f) { pairAt = z; break; }
            bool lone = float.IsNaN(pairAt) && cargoEnd - aft > 2.4f;
            for (int side = -1; side <= 1; side += 2)
            {
                if (lone && side > 0) continue;
                float z = aft + 0.75f;
                int k = 0;
                while (z < cargoEnd - 0.4f)
                {
                    bool crate = (k + (side > 0 ? 1 : 0)) % 3 != 2;
                    if (crate)
                    {
                        Prop(props, "Crate_Wooden", AgainstSide(side, z, 0.5f), side * 90f + Jitter(8f), 0.85f);
                        if (s_random.NextDouble() < 0.55)
                            Prop(props, "Crate_Wooden", AgainstSide(side, z, 0.45f) + Vector3.up * 0.82f, side * 90f + Jitter(20f), 0.7f);
                        z += 1.0f;
                    }
                    else
                    {
                        Prop(props, s_random.NextDouble() < 0.5 ? "Barrel" : "Barrel_Apples", AgainstSide(side, z, 0.4f), Jitter(180f), 1f);
                        z += 0.85f;
                    }
                    k++;
                }
            }
            if (length > 7f)
            {
                // The village chest is nearly two metres wide at its own size: a sea chest is about one.
                Prop(props, "Chest_Wood", new Vector3(0f, floor, aft + 0.55f), 0f, 0.6f);
                Prop(props, "Coin_Pile", new Vector3(0.75f, floor, aft + 0.5f), Jitter(180f), 1f);
                Prop(props, "Chain_Coil", new Vector3(-0.9f, floor, aft + 0.7f), Jitter(180f), 1f);
            }
            Prop(props, "Rope_1", new Vector3(0.6f, floor, Mathf.Min(cargoEnd, s_plan.hatchAft - 0.6f)), Jitter(180f), 1f);
            // In a narrow hold it would stand in the only way past the mast.
            if (HalfWidth(floor, cargoEnd) > 2f) Prop(props, "Bag", new Vector3(-0.6f, floor, Mathf.Min(cargoEnd, s_plan.hatchAft - 0.7f)), Jitter(180f), 1f);

            // A mess table beside the stairs, to port.
            float tableZ = (s_plan.hatchAft + hatchFore) * 0.5f;
            float tableX = -(s_plan.hatchHalfWidth + 1.05f);
            if (HalfWidth(floor + 0.8f, tableZ) > -tableX + 0.75f)
            {
                GameObject table = Prop(props, "Table_Large", new Vector3(tableX, floor, tableZ), 90f, 0.8f);
                float tableTop = table != null ? props.InverseTransformPoint(Bounds(table).max).y : floor + 0.65f;
                Prop(props, "Stool", new Vector3(tableX - 0.75f, floor, tableZ - 0.4f), Jitter(40f), 1f);
                Prop(props, "Stool", new Vector3(tableX + 0.7f, floor, tableZ + 0.5f), Jitter(40f), 1f);
                Prop(props, "Mug", new Vector3(tableX + 0.1f, tableTop, tableZ - 0.2f), Jitter(180f), 1f, false);
                Prop(props, "Bottle_1", new Vector3(tableX - 0.1f, tableTop, tableZ + 0.3f), 0f, 1f, false);
                Prop(props, "Candle_1", new Vector3(tableX, tableTop, tableZ + 0.05f), 0f, 1f, false);
            }
            Prop(props, "Bucket_Wooden_1", new Vector3(s_plan.hatchHalfWidth + 0.6f, floor, hatchFore - 0.2f), Jitter(180f), 1f);

            // One pair of hammocks slung in the fore part, with a sea chest under each: enough to sleep, not a clutter.
            if (!float.IsNaN(pairAt))
                for (int side = -1; side <= 1; side += 2)
                {
                    Hammock(props, side, pairAt, HalfWidth(floor + 1.3f, pairAt));
                    Prop(props, "Chest_Wood", AgainstSide(side, pairAt, 0.35f), side * 90f + Jitter(6f), 0.75f);
                }
            else if (lone)
            {
                float z = (aft + cargoEnd) * 0.5f;
                Hammock(props, 1, z, HalfWidth(floor + 1.3f, z));
                Prop(props, "Chest_Wood", AgainstSide(1, z, 0.35f), 90f + Jitter(6f), 0.75f);
            }

            // Lanterns on brackets: on both bulkheads, and on the after side of every mast down here.
            Lantern(props, new Vector3(-0.9f, 0f, aft + 0.02f), Vector3.forward);
            Lantern(props, new Vector3(0.9f, 0f, fore - 0.02f), Vector3.back);
            foreach (float z in s_plan.masts)
                if (z > aft + 1f && z < fore - 1f && (z < s_plan.hatchAft - 0.5f || z > hatchFore + 0.5f))
                    Lantern(props, new Vector3(0f, 0f, z - s_plan.mastRadius), Vector3.back);
            if (length > 12f)
                foreach (int side in new[] { -1, 1 })
                {
                    float z = (aft + s_plan.hatchAft) * 0.5f + 0.6f;
                    Lantern(props, new Vector3(side * HalfWidth(floor + 1.5f, z), 0f, z), new Vector3(-side, 0f, 0f));
                }
        }

        static float Jitter(float range) => ((float)s_random.NextDouble() * 2f - 1f) * range;

        /// <summary>A spot on the floor against the side, depth metres in from the lining.</summary>
        static Vector3 AgainstSide(int side, float z, float depth)
        {
            float w = HalfWidth(s_plan.floor + 0.4f, z);
            return new Vector3(side * (w - depth - 0.05f), s_plan.floor, z);
        }

        static GameObject Prop(Transform parent, string model, Vector3 place, float yaw, float scale, bool solid = true)
        {
            var source = Load<GameObject>(PropFolder + model + ".fbx");
            if (source == null) { Debug.LogWarning("No prop " + model); return null; }
            var prop = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            prop.transform.localPosition = place;
            // The village models bring their own import turn and centimetre scale on the root; keep those.
            prop.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * source.transform.localRotation;
            prop.transform.localScale = source.transform.localScale * scale;
            if (solid)
            {
                Bounds bounds = new Bounds();
                bool any = false;
                foreach (MeshFilter mesh in prop.GetComponentsInChildren<MeshFilter>())
                {
                    Bounds b = mesh.sharedMesh.bounds;
                    foreach (Vector3 corner in Corners(b))
                    {
                        Vector3 p = prop.transform.InverseTransformPoint(mesh.transform.TransformPoint(corner));
                        if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                        else bounds.Encapsulate(p);
                    }
                }
                if (any)
                {
                    var box = prop.AddComponent<BoxCollider>();
                    box.center = bounds.center;
                    box.size = bounds.size;
                }
            }
            return prop;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        static void Hammock(Transform parent, int side, float z, float halfWidth)
        {
            // Slung fore and aft along the side, between two hooks under the beams.
            float top = Ceiling(Index(z)) - 0.2f;
            float x = side * Mathf.Max(0.9f, halfWidth - 0.75f);
            var hammock = new GameObject("Hammock").transform;
            hammock.SetParent(parent, false);
            hammock.localPosition = new Vector3(x, top, z);
            hammock.localRotation = Quaternion.Euler(0f, Jitter(4f), 0f);

            const int Segments = 9, Wide = 4;
            float span = 1.25f, width = 0.62f, sag = 0.55f;
            var points = new Vector3[Segments * Wide];
            var uvs = new Vector2[points.Length];
            for (int a = 0; a < Segments; a++)
            for (int c = 0; c < Wide; c++)
            {
                float t = a / (Segments - 1f), u = c / (Wide - 1f) - 0.5f;
                float gather = Mathf.Sin(t * Mathf.PI);
                float y = -0.5f - sag * gather - 0.08f * (1f - 4f * u * u) * gather;
                points[a * Wide + c] = new Vector3(u * width * Mathf.Lerp(0.25f, 1f, gather), y, (t - 0.5f) * span * 2f);
                uvs[a * Wide + c] = new Vector2(u + 0.5f, t);
            }
            var triangles = new List<int>();
            for (int a = 0; a < Segments - 1; a++)
            for (int c = 0; c < Wide - 1; c++)
            {
                int i = a * Wide + c;
                triangles.AddRange(new[] { i, i + Wide, i + 1, i + 1, i + Wide, i + Wide + 1 });
                triangles.AddRange(new[] { i, i + 1, i + Wide, i + 1, i + Wide + 1, i + Wide });
            }
            var mesh = new Mesh { name = "Hammock", vertices = points, uv = uvs, triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = Save(mesh, s_plan.name + "_Hammock.asset", true);
            var cloth = new GameObject("Cloth");
            cloth.transform.SetParent(hammock, false);
            cloth.AddComponent<MeshFilter>().sharedMesh = mesh;
            cloth.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>("Assets/Environment/Materials/Ship_Sails.mat");

            // Ropes from the ends up to the hooks.
            Material rope = Load<Material>("Assets/Environment/Materials/Ship_Fittings.mat");
            foreach (int end in new[] { -1, 1 })
            {
                Vector3 from = new Vector3(0f, -0.5f, end * span), to = new Vector3(0f, 0.15f, end * (span + 0.25f));
                var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(line.GetComponent<BoxCollider>());
                line.name = "Rope";
                line.transform.SetParent(hammock, false);
                line.transform.localPosition = (from + to) * 0.5f;
                line.transform.localRotation = Quaternion.LookRotation(to - from);
                line.transform.localScale = new Vector3(0.03f, 0.03f, (to - from).magnitude);
                line.GetComponent<MeshRenderer>().sharedMaterial = rope;
            }

            // F beside it sleeps: one wakes standing next to it, facing it.
            var wake = new GameObject("Beside").transform;
            wake.SetParent(hammock, false);
            wake.localPosition = new Vector3(-side * 0.8f, s_plan.floor - top + 0.05f, 0f);
            wake.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
            var bed = new SerializedObject(hammock.gameObject.AddComponent<Bed>());
            bed.FindProperty("wake").objectReferenceValue = wake;
            bed.FindProperty("point").objectReferenceValue = wake;
            bed.FindProperty("reach").floatValue = 1.6f;
            bed.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// A lantern on its wall bracket, the bracket's post against the surface at wall (only x and z used), facing out
        /// along outward; it hangs just under the beams there.
        /// </summary>
        static void Lantern(Transform parent, Vector3 wall, Vector3 outward)
        {
            // The village bracket has its post towards +z and the lantern hanging out towards -z.
            float yaw = Mathf.Atan2(-outward.x, -outward.z) * Mathf.Rad2Deg;
            GameObject body = Prop(parent, "Lantern_Wall", new Vector3(wall.x, s_plan.floor, wall.z), yaw, 0.8f, false);
            if (body == null) return;
            body.name = "Lantern";
            Bounds b = Bounds(body);
            Vector3 low = parent.InverseTransformPoint(b.min), high = parent.InverseTransformPoint(b.max);
            Vector3 min = Vector3.Min(low, high), max = Vector3.Max(low, high);
            float top = Ceiling(Index(wall.z)) - 0.2f;
            Vector3 shift = new Vector3(0f, top - max.y, 0f);
            // Back of the bracket flush with the wall.
            if (Mathf.Abs(outward.z) > 0.5f) shift.z = wall.z - (outward.z > 0f ? min.z : max.z);
            else shift.x = wall.x - (outward.x > 0f ? min.x : max.x);
            body.transform.localPosition += shift;
            float reach = Mathf.Abs(outward.z) > 0.5f ? max.z - min.z : max.x - min.x;

            var glow = new GameObject("Light").transform;
            glow.SetParent(body.transform, true);
            glow.localPosition = Vector3.zero;
            glow.position = parent.TransformPoint(new Vector3(wall.x, 0f, wall.z) + outward.normalized * reach * 0.8f + Vector3.up * (top - 0.45f));
            var light = glow.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.58f, 0.28f);
            light.range = 10f;
            light.intensity = 5f;
            light.shadows = LightShadows.None;
        }

        static Bounds Bounds(GameObject thing)
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (Renderer r in thing.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        // ---------------------------------------------------------------- assets

        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

        static Mesh Save(Mesh mesh, string file, bool keepIfThere = false)
        {
            string path = file.StartsWith("Assets/") ? file : MeshFolder + file;
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                if (keepIfThere) return existing;
                MeshOverwrite.Into(existing, mesh);
                existing.name = mesh.name;
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
    }

    /// <summary>Collects boards: quads, strips and boxes with each plank's shade and grain in the vertex colour.</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> _points = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<int> _triangles = new List<int>();

        int Add(Vector3 p, Vector3 n, float shade, float grain)
        {
            _points.Add(p);
            _normals.Add(n);
            _colors.Add(new Color(shade, 0f, grain, 1f));
            return _points.Count - 1;
        }

        /// <summary>Two-wide strip: pairs of points (left, right) one after another, facing roughly the given way.</summary>
        public void Strip(List<Vector3> pairs, Vector3 facing, float shade, float grain)
        {
            for (int k = 0; k + 3 < pairs.Count; k += 2)
                Quad(pairs[k], pairs[k + 1], pairs[k + 3], pairs[k + 2], facing, shade, grain);
        }

        /// <summary>A four-cornered face, turned so it looks the given way.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, float shade, float grain)
        {
            Vector3 normal = Vector3.Cross(b - a, d - a);
            if (normal.sqrMagnitude < 1e-10f) normal = Vector3.Cross(c - b, a - b);
            if (Vector3.Dot(normal, facing) < 0f) { (b, d) = (d, b); normal = -normal; }
            normal = facing.sqrMagnitude > 0f ? facing.normalized : normal.normalized;
            int i = Add(a, normal, shade, grain), j = Add(b, normal, shade, grain), k = Add(c, normal, shade, grain), l = Add(d, normal, shade, grain);
            // Unity's front faces wind clockwise as seen from the front.
            _triangles.AddRange(new[] { i, j, k, i, k, l });
        }

        public void Box(Vector3 centre, Vector3 size, Quaternion turn, float shade, float grain)
        {
            Vector3 e = size * 0.5f;
            Vector3 P(float x, float y, float z) => centre + turn * Vector3.Scale(e, new Vector3(x, y, z));
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), turn * Vector3.up, shade, grain);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), turn * Vector3.down, shade, grain);
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), turn * Vector3.right, shade, grain);
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), turn * Vector3.left, shade, grain);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), turn * Vector3.forward, shade, grain);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), turn * Vector3.back, shade, grain);
        }

        /// <summary>An upright many-sided post standing on base.</summary>
        public void Prism(Vector3 baseCentre, float height, float radius, int sides, float shade, float grain)
        {
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius, p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                Vector3 outward = (p0 + p1).normalized;
                Quad(baseCentre + p0, baseCentre + p1, baseCentre + p1 + Vector3.up * height, baseCentre + p0 + Vector3.up * height, outward, shade, grain);
            }
        }

        public Mesh ToMesh(string name, System.Func<Vector3, Vector3> place)
        {
            var points = new Vector3[_points.Count];
            var normals = new Vector3[_points.Count];
            Vector3 origin = place(Vector3.zero);
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = place(_points[i]);
                normals[i] = (place(_normals[i]) - origin).normalized;
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.colors = _colors.ToArray();
            mesh.triangles = _triangles.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Cuts a box out of a mesh, splitting the triangles that cross its sides, so a hole can be opened in a deck.</summary>
    public static class MeshCut
    {
        public static Mesh RemoveBox(Mesh source, Matrix4x4 toBox, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            var points = new List<Vector3>(source.vertices);
            var inBox = new List<Vector3>(points.Count);
            foreach (Vector3 p in points) inBox.Add(toBox.MultiplyPoint3x4(p));
            bool hasNormals = source.normals.Length == points.Count, hasColors = source.colors.Length == points.Count;
            bool hasUv = source.uv.Length == points.Count, hasUv2 = source.uv2.Length == points.Count;
            var normals = hasNormals ? new List<Vector3>(source.normals) : null;
            var colors = hasColors ? new List<Color>(source.colors) : null;
            var uv = hasUv ? new List<Vector2>(source.uv) : null;
            var uv2 = hasUv2 ? new List<Vector2>(source.uv2) : null;

            int Between(int a, int b, float t)
            {
                points.Add(Vector3.Lerp(points[a], points[b], t));
                inBox.Add(Vector3.Lerp(inBox[a], inBox[b], t));
                normals?.Add(Vector3.Lerp(normals[a], normals[b], t).normalized);
                colors?.Add(Color.Lerp(colors[a], colors[b], t));
                uv?.Add(Vector2.Lerp(uv[a], uv[b], t));
                uv2?.Add(Vector2.Lerp(uv2[a], uv2[b], t));
                return points.Count - 1;
            }

            var result = new List<int[]>();
            for (int m = 0; m < source.subMeshCount; m++)
            {
                int[] triangles = source.GetTriangles(m);
                var kept = new List<int>(triangles.Length);
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                    Vector3 pa = inBox[a], pb = inBox[b], pc = inBox[c];
                    bool within = InRange(pa.y, y0, y1) && InRange(pb.y, y0, y1) && InRange(pc.y, y0, y1);
                    bool touches = Mathf.Max(pa.x, pb.x, pc.x) > x0 && Mathf.Min(pa.x, pb.x, pc.x) < x1
                        && Mathf.Max(pa.z, pb.z, pc.z) > z0 && Mathf.Min(pa.z, pb.z, pc.z) < z1;
                    if (!within || !touches) { kept.Add(a); kept.Add(b); kept.Add(c); continue; }

                    var polygon = new List<int> { a, b, c };
                    // Peel off what lies outside each side in turn; whatever is left is inside the box and goes.
                    foreach (var (axis, edge, keepAbove) in new[] { (0, x0, false), (0, x1, true), (2, z0, false), (2, z1, true) })
                    {
                        var outside = new List<int>();
                        var inside = new List<int>();
                        for (int k = 0; k < polygon.Count; k++)
                        {
                            int i = polygon[k], j = polygon[(k + 1) % polygon.Count];
                            float di = Side(inBox[i], axis, edge, keepAbove), dj = Side(inBox[j], axis, edge, keepAbove);
                            if (di >= 0f) outside.Add(i);
                            if (di <= 0f) inside.Add(i);
                            if ((di > 0f && dj < 0f) || (di < 0f && dj > 0f))
                            {
                                int n = Between(i, j, di / (di - dj));
                                outside.Add(n);
                                inside.Add(n);
                            }
                        }
                        for (int k = 1; k + 1 < outside.Count; k++) { kept.Add(outside[0]); kept.Add(outside[k]); kept.Add(outside[k + 1]); }
                        polygon = inside;
                        if (polygon.Count < 3) break;
                    }
                }
                result.Add(kept.ToArray());
            }

            var mesh = new Mesh { name = source.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(points);
            if (normals != null) mesh.SetNormals(normals);
            if (colors != null) mesh.SetColors(colors);
            if (uv != null) mesh.SetUVs(0, uv);
            if (uv2 != null) mesh.SetUVs(1, uv2);
            mesh.subMeshCount = result.Count;
            for (int m = 0; m < result.Count; m++) mesh.SetTriangles(result[m], m);
            mesh.RecalculateBounds();
            return mesh;
        }

        static bool InRange(float v, float a, float b) => v >= a && v <= b;

        /// <summary>Positive outside the box past this side, negative inside.</summary>
        static float Side(Vector3 p, int axis, float edge, bool outsideAbove)
        {
            float v = axis == 0 ? p.x : p.z;
            return outsideAbove ? v - edge : edge - v;
        }
    }
}
