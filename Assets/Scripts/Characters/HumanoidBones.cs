using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Finds the bones of a character by their Mixamo names, whatever a Humanoid model calls them.</summary>
    public static class HumanoidBones
    {
        const string MixamoPrefix = "mixamorig:";

        public static Transform Find(Animator animator, string boneName)
        {
            Transform bone = animator.isHuman ? animator.GetBoneTransform(Translate(boneName)) : FindByName(animator, boneName);
            return bone != null ? bone : throw new MissingReferenceException($"{animator.name} has no bone '{boneName}'.");
        }

        static Transform FindByName(Animator animator, string boneName)
        {
            foreach (Transform bone in animator.GetComponentsInChildren<Transform>(true))
                if (bone.name == MixamoPrefix + boneName) return bone;
            return null;
        }

        static HumanBodyBones Translate(string boneName)
        {
            switch (boneName)
            {
                case "Spine1": return HumanBodyBones.Chest;
                case "Spine2": return HumanBodyBones.UpperChest;
            }
            string side = boneName.StartsWith("Left") ? "Left" : boneName.StartsWith("Right") ? "Right" : "";
            string part = boneName.Substring(side.Length);
            if (part.StartsWith("Hand") && part.Length > 4) part = Finger(part.Substring(4));
            else switch (part)
            {
                case "Arm": part = "UpperArm"; break;
                case "ForeArm": part = "LowerArm"; break;
                case "UpLeg": part = "UpperLeg"; break;
                case "Leg": part = "LowerLeg"; break;
                case "ToeBase": part = "Toes"; break;
            }
            return (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + part);
        }

        /// <summary>"Index1" to "IndexProximal", and so on.</summary>
        static string Finger(string finger)
        {
            string joint = finger.EndsWith("1") ? "Proximal" : finger.EndsWith("2") ? "Intermediate" : "Distal";
            return finger.Substring(0, finger.Length - 1).Replace("Pinky", "Little") + joint;
        }
    }
}
