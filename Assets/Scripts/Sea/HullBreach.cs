using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A hole in a ship with water coming in: a black, ragged gap in the boards with broken planks sticking up round
    /// it, the sea spurting through and a puddle spreading. Its place is also marked on the screen (see HelmHud), as
    /// holes are often below deck. Hold F with a plank in the bag to patch it.
    /// </summary>
    public sealed class HullBreach : Interactable
    {
        const float PatchTime = 1.3f;
        const float KnockEvery = 0.3f;
        static Material s_dark, s_wood, s_water;

        ShipHull _hull;
        float _progress, _nextKnock;
        Transform _puddle;
        float _age;

        public override PromptKind Prompt => PromptKind.Repair;
        public override bool IsHeld => true;
        /// <summary>How far the patch has got, 0 to 1.</summary>
        public float Patching => _progress / PatchTime;

        public void Setup(ShipHull hull)
        {
            _hull = hull;
            reach = 2.4f;
            Materials();

            // The gap itself: a ragged black shape, a hair above the boards.
            var gap = new GameObject("Gap");
            gap.transform.SetParent(transform, false);
            gap.transform.localPosition = Vector3.up * 0.015f;
            gap.AddComponent<MeshFilter>().sharedMesh = RaggedDisc(Random.Range(0.42f, 0.55f));
            Quiet(gap.AddComponent<MeshRenderer>(), s_dark);

            // Broken boards round the edge, bent up and out by the shot.
            int splinters = Random.Range(7, 10);
            for (int i = 0; i < splinters; i++)
            {
                float a = (i + Random.Range(-0.3f, 0.3f)) / splinters * 360f;
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = "Splinter";
                Destroy(piece.GetComponent<Collider>());
                piece.transform.SetParent(transform, false);
                Quaternion round = Quaternion.Euler(0f, a, 0f);
                piece.transform.localPosition = round * Vector3.forward * Random.Range(0.4f, 0.55f) + Vector3.up * 0.05f;
                piece.transform.localRotation = round * Quaternion.Euler(-Random.Range(25f, 60f), Random.Range(-15f, 15f), Random.Range(-20f, 20f));
                piece.transform.localScale = new Vector3(Random.Range(0.07f, 0.13f), 0.035f, Random.Range(0.25f, 0.5f));
                Quiet(piece.GetComponent<MeshRenderer>(), s_wood);
            }

            // Water spreading over the boards round it.
            var puddle = GameObject.CreatePrimitive(PrimitiveType.Quad);
            puddle.name = "Puddle";
            Destroy(puddle.GetComponent<Collider>());
            _puddle = puddle.transform;
            _puddle.SetParent(transform, false);
            _puddle.localPosition = Vector3.up * 0.01f;
            _puddle.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _puddle.localScale = Vector3.one * 0.5f;
            Quiet(puddle.GetComponent<MeshRenderer>(), s_water);

            SeaFx.Leak(transform);
        }

        void Update()
        {
            // The puddle grows for a while, then stays.
            _age += Time.deltaTime;
            if (_puddle != null) _puddle.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.8f, Mathf.SmoothStep(0f, 1f, _age / 12f));
        }

        static void Quiet(MeshRenderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = material != s_dark;
        }

        static void Materials()
        {
            if (s_dark != null) return;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            s_dark = new Material(unlit) { name = "Hole Gap" };
            s_dark.SetColor("_BaseColor", new Color(0.015f, 0.012f, 0.01f));
            Shader painted = Shader.Find("AbyssalTide/PaintedProp");
            s_wood = new Material(painted != null ? painted : Shader.Find("Universal Render Pipeline/Lit")) { name = "Hole Splinter" };
            s_wood.SetColor("_BaseColor", new Color(0.62f, 0.43f, 0.26f));
            Material soft = Resources.Load<Material>("Fx/SoftParticle");
            s_water = soft != null ? new Material(soft) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            s_water.name = "Hole Puddle";
            s_water.SetColor("_BaseColor", new Color(0.35f, 0.5f, 0.55f, 0.55f));
            s_water.renderQueue = 3000;
        }

        /// <summary>A flat star of uneven points, like boards broken through.</summary>
        static Mesh RaggedDisc(float radius)
        {
            const int points = 16;
            var vertices = new Vector3[points + 1];
            var triangles = new int[points * 3];
            vertices[0] = Vector3.zero;
            for (int i = 0; i < points; i++)
            {
                float a = i * Mathf.PI * 2f / points;
                float r = radius * (i % 2 == 0 ? Random.Range(0.85f, 1.25f) : Random.Range(0.5f, 0.8f));
                vertices[i + 1] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = (i + 1) % points + 1;
            }
            var mesh = new Mesh { name = "Ragged Hole", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static bool HasPlank(PlayerCharacter player)
        {
            var bag = player.GetComponent<Inventory>();
            ItemDefinition plank = ItemDatabase.Plank;
            return bag != null && plank != null && bag.Bag.Count(plank) > 0;
        }

        public override bool CanUse(PlayerCharacter player) => _hull != null && !_hull.IsSinking && HasPlank(player);

        public override void Use(PlayerCharacter player) { }

        public override bool Hold(PlayerCharacter player, float dt)
        {
            if (!CanUse(player)) return false;
            _progress += dt;
            if (Time.time >= _nextKnock)
            {
                _nextKnock = Time.time + KnockEvery;
                SeaFx.Hammer(transform.position + Vector3.up * 0.1f);
            }
            if (_progress < PatchTime) return true;
            player.GetComponent<Inventory>().Bag.Remove(ItemDatabase.Plank, 1);
            _hull.Patched(this);
            return false;
        }

        // Letting go keeps most of the work done.
        public override void Release(PlayerCharacter player) => _progress = Mathf.Max(0f, _progress - 0.2f);
    }
}
