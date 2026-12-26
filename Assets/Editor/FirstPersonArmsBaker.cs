using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>Cuts the arms out of the playable bodies for the view through their own eyes (AbyssalTide menu).</summary>
    public static class FirstPersonArmsBaker
    {
        static readonly string[] s_bodies =
        {
            "Assets/Characters/PlayerGirl/Body_PlayerGirl.prefab",
            "Assets/Characters/Gunner/Body_Gunner.prefab",
        };

        [MenuItem("AbyssalTide/Bake First Person Arms")]
        public static void BakeAll()
        {
            foreach (string path in s_bodies)
            {
                GameObject body = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    foreach (FirstPersonArms old in body.GetComponentsInChildren<FirstPersonArms>(true)) Object.DestroyImmediate(old.gameObject);
                    var whole = Arms(body);
                    Mesh arms = Save(Cut(whole), path.Replace(".prefab", "_Arms.asset"));
                    var go = new GameObject("First Person Arms") { layer = whole.gameObject.layer };
                    go.transform.SetParent(whole.transform.parent, false);
                    go.transform.localPosition = whole.transform.localPosition;
                    go.transform.localRotation = whole.transform.localRotation;
                    go.transform.localScale = whole.transform.localScale;
                    var skin = go.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh = arms;
                    skin.bones = whole.bones;
                    skin.rootBone = whole.rootBone;
                    skin.sharedMaterials = whole.sharedMaterials;
                    skin.localBounds = whole.localBounds;
                    skin.updateWhenOffscreen = true;
                    skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // The body casts them.
                    skin.enabled = false;
                    go.AddComponent<FirstPersonArms>();
                    PrefabUtility.SaveAsPrefabAsset(body, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(body); }
            }
        }

        /// <summary>The body's mesh that has the arms: the whole body, or for a body in parts the arms part.</summary>
        static SkinnedMeshRenderer Arms(GameObject body)
        {
            SkinnedMeshRenderer[] parts = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (SkinnedMeshRenderer part in parts)
                if (part.name.EndsWith("_Arms") && part.GetComponent<FirstPersonArms>() == null) return part;
            return parts[0];
        }

        /// <summary>Arm, hand and finger bones, by Mixamo names (LeftForeArm, LeftHandIndex1) or Unreal ones (lowerarm_l, index_01_l).</summary>
        static bool IsArmBone(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.Contains("arm") || n.Contains("hand")) return true;
            foreach (string finger in new[] { "thumb_", "index_", "middle_", "ring_", "pinky_" }) if (n.StartsWith(finger)) return true;
            return false;
        }

        // Share of the upper arm left out below the shoulder joint, where the seam with the body frays.
        const float ShoulderCut = 0.22f;

        /// <summary>The same mesh with only the triangles that belong to the arms, from below the shoulder joint down.</summary>
        static Mesh Cut(SkinnedMeshRenderer whole)
        {
            Transform[] bones = whole.bones;
            var isArm = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                isArm[i] = IsArmBone(bones[i].name);
            Mesh mesh = Object.Instantiate(whole.sharedMesh);
            BoneWeight[] weights = mesh.boneWeights;
            Vector3[] points = mesh.vertices;
            Matrix4x4[] binds = mesh.bindposes;
            System.Func<string, string, Vector3> joint = (name, other) =>
                binds[System.Array.FindIndex(bones, b => b.name.EndsWith(":" + name) || b.name == name || b.name == other)].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3[] shoulders = { joint("LeftArm", "upperarm_l"), joint("RightArm", "upperarm_r") };
            Vector3[] elbows = { joint("LeftForeArm", "lowerarm_l"), joint("RightForeArm", "lowerarm_r") };
            bool AtShoulder(Vector3 p)
            {
                int side = (p - elbows[0]).sqrMagnitude < (p - elbows[1]).sqrMagnitude ? 0 : 1;
                Vector3 along = elbows[side] - shoulders[side];
                return Vector3.Dot(p - shoulders[side], along) < ShoulderCut * along.sqrMagnitude;
            }
            var arm = new bool[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                BoneWeight w = weights[i];
                float share = (isArm[w.boneIndex0] ? w.weight0 : 0f) + (isArm[w.boneIndex1] ? w.weight1 : 0f)
                    + (isArm[w.boneIndex2] ? w.weight2 : 0f) + (isArm[w.boneIndex3] ? w.weight3 : 0f);
                arm[i] = share > 0.5f && !AtShoulder(points[i]);
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] t = mesh.GetTriangles(s);
                var kept = new List<int>();
                for (int i = 0; i < t.Length; i += 3)
                    if (arm[t[i]] && arm[t[i + 1]] && arm[t[i + 2]]) { kept.Add(t[i]); kept.Add(t[i + 1]); kept.Add(t[i + 2]); }
                mesh.SetTriangles(kept, s, false);
            }
            return mesh;
        }

        static Mesh Save(Mesh mesh, string path)
        {
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            MeshOverwrite.Into(existing, mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
