using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>The holds of the ships in the scene, rebuilt from their plans (AbyssalTide menu).</summary>
    public static class ShipHolds
    {
        [MenuItem("AbyssalTide/Rebuild Ship Holds")]
        public static void RebuildAll()
        {
            foreach (Ship ship in Object.FindObjectsByType<Ship>(FindObjectsSortMode.None))
            {
                HoldPlan plan = PlanFor(ship);
                if (plan == null) continue;
                Rebuild(ship.transform, plan);
            }
        }

        /// <summary>The ship's model node: the FBX instance holding Hull, Deck, Fittings.</summary>
        public static Transform ModelOf(Transform root)
        {
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.name == "Hull" && filter.transform.parent != null && filter.transform.parent.Find("Fittings") != null)
                    return filter.transform.parent;
            return null;
        }

        public static HoldPlan PlanFor(Ship ship)
        {
            Transform model = ModelOf(ship.transform);
            if (model == null) return null;
            string kind = model.name;
            switch (kind)
            {
                case "Cinderwake":
                    return new HoldPlan
                    {
                        name = "Cinderwake", floor = -1.5f, stairAngle = 47.6f, deckGuess = 1.5f, deckThickness = 0.2f, aft = -7f, fore = 8f,
                        hatchHalfWidth = 0.7f, hatchAft = 0.6f, masts = Masts(ship.transform), mastRadius = 0.3f, seed = 7, arriveSide = 1f,
                    };
                case "Daybreak":
                    return new HoldPlan
                    {
                        name = "Daybreak", floor = -1.6f, deckGuess = 1.27f, deckThickness = 0.18f, aft = -3.0f, fore = 5.0f, stairAngle = 56f,
                        hatchHalfWidth = 0.46f, hatchAft = 1.85f, railGap = 0.55f, masts = Masts(ship.transform), mastRadius = 0.22f, seed = 3, arriveAft = true,
                    };
                case "Blacktide_Ivory":
                    return new HoldPlan
                    {
                        name = "Blacktide_Ivory", floor = -1.0f, stairAngle = 49.1f, deckGuess = 2.3f, deckThickness = 0.22f, aft = -9f, fore = 12f,
                        hatchHalfWidth = 0.8f, hatchAft = -1.4f, masts = Masts(ship.transform), mastRadius = 0.36f, seed = 11,
                    };
            }
            return null;
        }

        /// <summary>Where the masts stand, from the capsule colliders named Mast under the ship.</summary>
        static float[] Masts(Transform root)
        {
            var found = new List<float>();
            foreach (CapsuleCollider capsule in root.GetComponentsInChildren<CapsuleCollider>(true))
                if (capsule.name == "Mast" && capsule.gameObject.activeInHierarchy) found.Add(root.InverseTransformPoint(capsule.transform.TransformPoint(capsule.center)).z);
            return found.ToArray();
        }

        public static void Rebuild(Transform root, HoldPlan plan)
        {
            Transform model = ModelOf(root);
            var cut = new List<Component> { model.Find("Hull").GetComponent<MeshFilter>() };
            foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
                if (collider.name == "Deck" || collider.name == "Hull Collider") cut.Add(collider);
            Transform under = root.Find(model.parent.name + "/Under Deck");
            if (under != null) cut.Add(under.GetComponent<MeshFilter>());

            using (var survey = new ShipSurvey(root, new[] { model.Find("Hull").GetComponent<MeshFilter>() }))
            {
                ShipHoldBuilder.Build(root, model, plan, survey, cut);
                ShipHoldBuilder.Backing(root, model, plan, survey);
            }
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        }
    }
}
