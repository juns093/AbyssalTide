using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// Puts the enemies together from the downloaded CC0 kits (AbyssalTide menu): the pirates and their captain from the
    /// Quaternius base characters and fantasy outfits, moved by the Universal Animation Library, and the cave skeleton from
    /// KevDev's Skeleton Outlaw. Each enemy prefab keeps everything it had and only gets a new "Model".
    /// </summary>
    public static class CharacterBuilder
    {
        const string Kit = "Assets/Characters/Quaternius/";
        const string Built = Kit + "Built/";
        const string Textures = Kit + "Textures/";
        const string Enemies = "Assets/Prefabs/Enemies/";
        const string Ual = Kit + "Anim/UAL1_Legacy.fbx";
        const string Skeleton = "Assets/Characters/SkeletonOutlaw/";
        const float WeaponScale = 0.72f;

        /// <summary>How one pirate looks: which outfit and colours, which head and hair, what it holds.</summary>
        sealed class Look
        {
            public string Enemy, Outfit, Weapon, WeaponFrom;
            public bool Female, Hood;
            public int Colours; // 1 to 3: the outfit's own colour sets.
            public string[] Hair;
            public Color Cloth = Color.white, HairColour = new Color(0.16f, 0.11f, 0.08f);
        }

        static readonly Look[] s_looks =
        {
            // The captain at the end of a raid: no hood, long hair and beard, in the darkest colours.
            new Look { Enemy = "Pirate_Captain", Outfit = "Legacy/Male_Ranger", Colours = 2, Hair = new[] { "Hair_Long", "Hair_Beard", "Eyebrows_Regular" },
                       Cloth = new Color(0.72f, 0.55f, 0.52f), HairColour = new Color(0.32f, 0.1f, 0.05f), Weapon = "Weapon_Cutlass", WeaponFrom = "Pirate_Captain" },
            new Look { Enemy = "Pirate_Mako", Outfit = "Legacy/Male_Peasant", Colours = 1, Hair = new[] { "Hair_Buzzed", "Hair_Beard", "Eyebrows_Regular" },
                       Cloth = new Color(0.78f, 0.72f, 0.66f), HairColour = new Color(0.08f, 0.06f, 0.05f), Weapon = "Weapon_Sword", WeaponFrom = "Pirate_Mako" },
            new Look { Enemy = "Pirate_Sharky", Outfit = "Legacy/Male_Ranger", Colours = 3, Hood = true, Hair = new[] { "Hair_Beard", "Eyebrows_Regular" },
                       Cloth = new Color(0.7f, 0.68f, 0.66f), HairColour = new Color(0.12f, 0.09f, 0.07f), Weapon = "Weapon_Sword_2", WeaponFrom = "Pirate_Sharky" },
            // Henry fights with his fists.
            new Look { Enemy = "Pirate_Henry", Outfit = "Legacy/Male_Peasant", Colours = 3, Hair = new[] { "Hair_SimpleParted", "Eyebrows_Regular" },
                       Cloth = new Color(0.75f, 0.7f, 0.64f), HairColour = new Color(0.24f, 0.15f, 0.08f) },
            new Look { Enemy = "Pirate_Anne", Outfit = "Female_Ranger", Female = true, Colours = 2, Hair = new[] { "Hair_Long", "Eyebrows_Female" },
                       Cloth = new Color(0.74f, 0.6f, 0.58f), HairColour = new Color(0.36f, 0.2f, 0.09f), Weapon = "Weapon_DoubleAxe", WeaponFrom = "Pirate_Anne" },
        };

        /// <summary>The clips the enemy code plays, by its names, from the animation library.</summary>
        static readonly (string name, string from, bool loop)[] s_clips =
        {
            ("Idle", "Armature|Sword_Idle", true), ("Run", "Armature|Jog_Fwd_Loop", true), ("Walk", "Armature|Walk_Loop", true),
            ("Sword", "Armature|Sword_Attack", false), ("Punch", "Armature|Punch_Cross", false), ("HitReact", "Armature|Hit_Chest", false),
            ("Death", "Armature|Death01", false), ("PickUp", "Armature|PickUp_Table", false),
        };

        [MenuItem("AbyssalTide/Characters/Rebuild Enemy Models")]
        public static void BuildEnemies()
        {
            Directory.CreateDirectory(Built);
            Directory.CreateDirectory(Built + "Clips");
            Dictionary<string, AnimationClip> clips = Clips();
            foreach (Look look in s_looks)
            {
                GameObject model = Pirate(look, clips);
                Replace(look.Enemy, model, 180f); // The Quaternius characters face -Z.
            }
            Replace("Skeleton_A", SkeletonModel(), 0f);
            AssetDatabase.SaveAssets();
            Debug.Log("Enemy models rebuilt from the Quaternius and Skeleton Outlaw kits.");
        }

        // ---------------------------------------------------------------- pirates

        static GameObject Pirate(Look look, Dictionary<string, AnimationClip> clips)
        {
            GameObject go = Assemble(look, out Dictionary<string, Transform> bones);
            go.name = look.Enemy + "_Model";
            if (!string.IsNullOrEmpty(look.Weapon)) Arm(bones, look);
            Animate(go, clips);
            return Save(go, Built + look.Enemy + "_Model.prefab");
        }

        /// <summary>An outfit with a head and hair, all on the outfit's own bones.</summary>
        static GameObject Assemble(Look look, out Dictionary<string, Transform> bones)
        {
            var outfit = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "Outfits/" + look.Outfit + ".fbx");
            var go = (GameObject)Object.Instantiate(outfit);
            bones = Bones(go.transform);

            // The outfit brings the body, arms and hands; the base character only its head.
            foreach (SkinnedMeshRenderer part in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (part.name.Contains("Hood") && !look.Hood) { Object.DestroyImmediate(part.gameObject); continue; }
                Dress(part, look);
            }
            string baseName = look.Female ? "Superhero_Female_FullBody" : "Superhero_Male_FullBody";
            var body = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "Base/" + baseName + ".fbx");
            foreach (SkinnedMeshRenderer part in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (part.name.StartsWith("Eyebrows")) continue; // From the hair kit, coloured with the hair.
                Mesh mesh = part.name.StartsWith("SuperHero") ? HeadOnly(part, baseName) : part.sharedMesh;
                Dress(Attach(go.transform, part, mesh, bones), look);
            }
            foreach (string hair in look.Hair)
            {
                if (look.Hood && hair.StartsWith("Hair_") && hair != "Hair_Beard") continue;
                var kit = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "Hair/" + hair + ".fbx");
                foreach (SkinnedMeshRenderer part in kit.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    Dress(Attach(go.transform, part, part.sharedMesh, bones), look);
            }
            return go;
        }

        // ---------------------------------------------------------------- gunner

        const string GunnerBody = "Assets/Characters/Gunner/Body_Gunner.prefab";

        /// <summary>The gunner: a hooded, bearded ranger in the outfit's first colours, on the Gunner animator.</summary>
        static readonly Look s_gunner = new Look
        {
            Enemy = "Gunner", Outfit = "Male_Ranger", Colours = 2, Hood = true, Hair = new[] { "Hair_Beard", "Eyebrows_Regular" },
            Cloth = new Color(0.8f, 0.74f, 0.7f), HairColour = new Color(0.14f, 0.1f, 0.07f),
        };

        /// <summary>
        /// Unity's guess takes the kit's "root" for the hips and leaves out the fingertips and toes; this puts them right.
        /// </summary>
        static bool MapBones(ModelImporter importer)
        {
            HumanDescription description = importer.humanDescription;
            var bones = new List<HumanBone>(description.human);
            var want = new Dictionary<string, string> { { "Hips", "pelvis" }, { "LeftToes", "ball_l" }, { "RightToes", "ball_r" } };
            foreach (string side in new[] { "Left", "Right" })
                foreach (var (finger, bone) in new[] { ("Index", "index"), ("Middle", "middle"), ("Ring", "ring"), ("Little", "pinky") })
                    want[side + " " + finger + " Distal"] = bone + "_03_" + side.Substring(0, 1).ToLowerInvariant();
            bool changed = false;
            foreach (KeyValuePair<string, string> pair in want)
            {
                int at = bones.FindIndex(b => b.humanName == pair.Key);
                if (at >= 0 && bones[at].boneName == pair.Value) continue;
                var bone = new HumanBone { humanName = pair.Key, boneName = pair.Value, limit = new HumanLimit { useDefaultValues = true } };
                if (at >= 0) bones[at] = bone; else bones.Add(bone);
                changed = true;
            }
            if (!changed) return false;
            description.human = bones.ToArray();
            importer.humanDescription = description;
            return true;
        }

        [MenuItem("AbyssalTide/Characters/Rebuild Gunner Body")]
        public static void BuildGunner()
        {
            Directory.CreateDirectory(Built);
            string fbx = Kit + "Outfits/" + s_gunner.Outfit + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.SaveAndReimport();
            }
            if (MapBones(importer)) importer.SaveAndReimport();
            Avatar avatar = null;
            foreach (Object o in AssetDatabase.LoadAllAssetRepresentationsAtPath(fbx)) if (o is Avatar a) avatar = a;
            if (avatar == null || !avatar.isHuman) { Debug.LogError("No humanoid avatar in " + fbx); return; }

            GameObject root = PrefabUtility.LoadPrefabContents(GunnerBody);
            try
            {
                var rig = root.GetComponent<CharacterRig>();
                var rigData = new SerializedObject(rig);
                Transform old = root.transform.Find("Gunner_Body");
                var oldAnimator = old.GetComponent<Animator>();
                var oldWaist = (Transform)rigData.FindProperty("waist").objectReferenceValue;
                // Where the put-away guns hang, from the body's own point of view (it faced +Z).
                Vector3 waistAt = root.transform.InverseTransformPoint(oldWaist.position);
                Quaternion waistTurn = Quaternion.Inverse(root.transform.rotation) * oldWaist.rotation;

                GameObject model = Assemble(s_gunner, out Dictionary<string, Transform> bones);
                model.name = "Gunner_Body";
                model.transform.SetParent(root.transform, false);
                model.transform.SetSiblingIndex(old.GetSiblingIndex());
                var animator = model.GetComponent<Animator>(); // a humanoid model comes with one
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = oldAnimator.runtimeAnimatorController;
                animator.applyRootMotion = oldAnimator.applyRootMotion;
                animator.cullingMode = oldAnimator.cullingMode;
                animator.updateMode = oldAnimator.updateMode;

                // The kit stands facing -Z until the animator turns it round, so the waist is placed mirrored.
                Quaternion half = Quaternion.Euler(0f, 180f, 0f);
                var waist = new GameObject("Waist").transform;
                waist.SetPositionAndRotation(root.transform.TransformPoint(half * waistAt), root.transform.rotation * half * waistTurn);
                waist.SetParent(bones["pelvis"], true);

                Object.DestroyImmediate(old.gameObject);
                rigData.FindProperty("animator").objectReferenceValue = animator;
                rigData.FindProperty("waist").objectReferenceValue = waist;
                rigData.FindProperty("handScale").floatValue = 1f; // the kit's hands are in proportion already
                rigData.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, GunnerBody);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            FirstPersonArmsBaker.BakeAll();
            Debug.Log("Gunner body rebuilt from the Quaternius kit.");
        }

        /// <summary>A copy of a part from another file of the kit, skinned to this character's bones by name.</summary>
        static SkinnedMeshRenderer Attach(Transform root, SkinnedMeshRenderer part, Mesh mesh, Dictionary<string, Transform> bones)
        {
            var go = new GameObject(part.name);
            go.transform.SetParent(root, false);
            var skin = go.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            var mapped = new Transform[part.bones.Length];
            for (int i = 0; i < mapped.Length; i++) mapped[i] = part.bones[i] != null && bones.TryGetValue(part.bones[i].name, out Transform b) ? b : null;
            skin.bones = mapped;
            skin.rootBone = part.rootBone != null && bones.TryGetValue(part.rootBone.name, out Transform r) ? r : null;
            skin.sharedMaterials = part.sharedMaterials;
            skin.localBounds = part.localBounds;
            return skin;
        }

        /// <summary>Only the head and neck of a full body, so it does not poke through the clothes.</summary>
        static Mesh HeadOnly(SkinnedMeshRenderer whole, string baseName)
        {
            string path = Built + baseName + "_Head.asset";
            var keep = new bool[whole.bones.Length];
            for (int i = 0; i < keep.Length; i++) keep[i] = whole.bones[i].name == "Head" || whole.bones[i].name == "neck_01";
            Mesh mesh = Object.Instantiate(whole.sharedMesh);
            BoneWeight[] weights = mesh.boneWeights;
            float Share(int v)
            {
                BoneWeight w = weights[v];
                return (keep[w.boneIndex0] ? w.weight0 : 0f) + (keep[w.boneIndex1] ? w.weight1 : 0f) +
                       (keep[w.boneIndex2] ? w.weight2 : 0f) + (keep[w.boneIndex3] ? w.weight3 : 0f);
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] tris = mesh.GetTriangles(s);
                var kept = new List<int>(tris.Length);
                for (int t = 0; t < tris.Length; t += 3)
                    if (Share(tris[t]) > 0.5f && Share(tris[t + 1]) > 0.5f && Share(tris[t + 2]) > 0.5f)
                        kept.AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
                mesh.SetTriangles(kept, s);
            }
            mesh.name = baseName + "_Head";
            return SaveAsset(mesh, path);
        }

        /// <summary>
        /// The weapon of the old pirate model, in the right fist: hilt in the palm, blade out past the thumb, edge forward.
        /// </summary>
        static void Arm(Dictionary<string, Transform> bones, Look look)
        {
            var old = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Pirates/" + look.WeaponFrom + ".fbx");
            MeshFilter source = null;
            foreach (MeshFilter f in old.GetComponentsInChildren<MeshFilter>(true)) if (f.name == look.Weapon) source = f;
            if (source == null) { Debug.LogWarning("No " + look.Weapon + " in " + look.WeaponFrom); return; }
            Transform hand = bones["hand_r"], middle = bones["middle_01_r"], thumb = bones["thumb_01_r"];

            Vector3 fingers = (middle.position - hand.position).normalized;
            Vector3 blade = Vector3.ProjectOnPlane(thumb.position - hand.position, fingers).normalized;
            Vector3 grip = hand.position + (middle.position - hand.position) * 0.75f + blade * 0.01f;

            // Along the weapon: the long side, hilt at the end nearer its pivot; the edge is the next longest side.
            Mesh mesh = source.sharedMesh;
            Bounds b = mesh.bounds;
            int along = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
            int edge = -1;
            for (int a = 0; a < 3; a++) if (a != along && (edge < 0 || b.size[a] > b.size[edge])) edge = a;
            Vector3 axis = Vector3.zero, side = Vector3.zero;
            axis[along] = 1f; side[edge] = 1f;
            float hiltEnd = Mathf.Abs(b.max[along]) < Mathf.Abs(b.min[along]) ? b.max[along] : b.min[along];
            if (hiltEnd == b.max[along]) axis = -axis; // axis points from the hilt to the tip
            Vector3 hilt = Vector3.zero;
            hilt[along] = hiltEnd * 0.5f; // between the pivot and the pommel

            // The old models' weapons sit in bones scaled up a hundred times; they were sized for short, big-handed
            // figures, so they come down a little in the hands of a grown man.
            float scale = source.transform.lossyScale.x * WeaponScale;
            var weapon = new GameObject(look.Weapon);
            weapon.transform.SetParent(hand, false);
            Quaternion turn = Quaternion.LookRotation(blade, fingers) * Quaternion.Inverse(Quaternion.LookRotation(axis, side));
            weapon.transform.rotation = turn;
            weapon.transform.localScale = Vector3.one * scale / hand.lossyScale.x;
            weapon.transform.position = grip - turn * (hilt * scale);
            weapon.AddComponent<MeshFilter>().sharedMesh = mesh;
            weapon.AddComponent<MeshRenderer>().sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
        }

        // ---------------------------------------------------------------- skeleton

        static GameObject SkeletonModel()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Skeleton + "SkeletonOutlaw.fbx");
            var go = (GameObject)Object.Instantiate(model);
            go.name = "Skeleton_Model";
            Material bone = Painted("Skeleton_Outlaw", Skeleton + "SkeletonOutlaw00.png", null, new Color(0.86f, 0.82f, 0.76f));
            Material axe = Painted("Skeleton_Axe", Skeleton + "Axe00.png", null, Color.white);
            foreach (SkinnedMeshRenderer part in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                part.sharedMaterial = part.name.StartsWith("Axe") ? axe : bone;

            var clips = new Dictionary<string, AnimationClip>();
            foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { Skeleton + "Animations" }))
                foreach (Object o in AssetDatabase.LoadAllAssetRepresentationsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                    if (o is AnimationClip clip && clip.legacy && !clip.name.StartsWith("__")) clips[clip.name] = clip;
            Animate(go, clips);
            return Save(go, Built + "Skeleton_Model.prefab");
        }

        // ---------------------------------------------------------------- shared

        static Dictionary<string, AnimationClip> Clips()
        {
            var source = new Dictionary<string, AnimationClip>();
            foreach (Object o in AssetDatabase.LoadAllAssetRepresentationsAtPath(Ual))
                if (o is AnimationClip clip) source[clip.name] = clip;
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var (name, from, loop) in s_clips)
            {
                if (!source.TryGetValue(from, out AnimationClip clip)) { Debug.LogWarning("No clip " + from); continue; }
                AnimationClip copy = Object.Instantiate(clip);
                copy.name = name;
                copy.legacy = true;
                copy.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
                clips[name] = SaveAsset(copy, Built + "Clips/" + name + ".anim");
            }
            return clips;
        }

        static void Animate(GameObject go, Dictionary<string, AnimationClip> clips)
        {
            var animation = go.GetComponent<Animation>();
            if (animation == null) animation = go.AddComponent<Animation>(); // not ??: a missing component is only "null" to Unity
            foreach (KeyValuePair<string, AnimationClip> clip in clips) animation.AddClip(clip.Value, clip.Key);
            if (clips.TryGetValue("Idle", out AnimationClip idle)) animation.clip = idle;
            animation.playAutomatically = true;
            animation.cullingType = AnimationCullingType.BasedOnRenderers;
        }

        /// <summary>Swaps the "Model" of an enemy prefab for a new one and points the enemy at its animation.</summary>
        static void Replace(string enemy, GameObject modelPrefab, float turn)
        {
            string path = Enemies + enemy + ".prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform old = root.transform.Find("Model");
                int index = old != null ? old.GetSiblingIndex() : 0;
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
                model.name = "Model";
                model.transform.SetSiblingIndex(index);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
                var melee = root.GetComponent<MeleeEnemy>();
                if (melee != null)
                {
                    var so = new SerializedObject(melee);
                    so.FindProperty("animator").objectReferenceValue = model.GetComponent<Animation>();
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Gives each material slot of a kit part its painted material, by the kit's own slot names.</summary>
        static void Dress(SkinnedMeshRenderer part, Look look)
        {
            Material[] slots = part.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                string slot = slots[i] != null ? slots[i].name : "";
                string suffix = look.Colours > 1 ? "_" + look.Colours : "";
                if (slot.Contains("Ranger"))
                    slots[i] = Painted("Ranger" + suffix + "_" + look.Enemy, Textures + "T_Ranger" + suffix + "_BaseColor.png", Textures + "T_Ranger_Normal.png", look.Cloth);
                else if (slot.Contains("Peasant"))
                    slots[i] = Painted("Peasant" + suffix + "_" + look.Enemy, Textures + "T_Peasant" + suffix + "_BaseColor.png", Textures + "T_Peasant_Normal.png", look.Cloth);
                else if (slot.Contains("Regular_Female"))
                    slots[i] = Painted("Skin_Regular_Female", Textures + "T_Regular_Female_Dark_BaseColor.png", Textures + "T_Regular_Female_Normal.png", Color.white);
                else if (slot.Contains("Regular_Male"))
                    slots[i] = Painted("Skin_Regular_Male", Textures + "T_Regular_Male_Dark_BaseColor.png", Textures + "T_Regular_Male_Normal.png", Color.white);
                else if (slot.Contains("Superhero_Female"))
                    slots[i] = Painted("Skin_Superhero_Female", Textures + "T_Superhero_Female_Dark_BaseColor.png", Textures + "T_Superhero_Female_Normal.png", Color.white);
                else if (slot.Contains("Superhero_Male"))
                    slots[i] = Painted("Skin_Superhero_Male", Textures + "T_Superhero_Male_Dark.png", Textures + "T_Superhero_Male_Normal.png", Color.white);
                else if (slot.Contains("Eye"))
                    slots[i] = Painted("Eyes", Textures + "T_Eye_Brown.png", null, Color.white);
                else if (slot.Contains("Hair_2"))
                    slots[i] = Painted("Hair_2_" + look.Enemy, Textures + "T_Hair_2_BaseColor.png", Textures + "T_Hair_2_Normal.png", look.HairColour);
                else if (slot.Contains("Hair"))
                    slots[i] = Painted("Hair_1_" + look.Enemy, Textures + "T_Hair_1_BaseColor.png", Textures + "T_Hair_1_Normal.png", look.HairColour);
                else
                    Debug.LogWarning(look.Enemy + ": no painted material for slot " + slot + " on " + part.name);
            }
            part.sharedMaterials = slots;
        }

        /// <summary>A material in the game's painted character look, made once and then kept up to date.</summary>
        static Material Painted(string name, string baseMap, string normal, Color tint)
        {
            string path = Built + "Materials/" + name + ".mat";
            Directory.CreateDirectory(Built + "Materials");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("AbyssalTide/PaintedCharacter"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseMap));
            if (normal != null)
            {
                Normal(normal);
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
            }
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Gloss", 0.2f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void Normal(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter t && t.textureType != TextureImporterType.NormalMap)
            {
                t.textureType = TextureImporterType.NormalMap;
                t.SaveAndReimport();
            }
        }

        static Dictionary<string, Transform> Bones(Transform root)
        {
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            return bones;
        }

        static GameObject Save(GameObject go, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static T SaveAsset<T>(T asset, string path) where T : Object
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (old != null)
            {
                EditorUtility.CopySerialized(asset, old);
                return old;
            }
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
