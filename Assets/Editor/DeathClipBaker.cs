using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// Puts the "Death01" clip of Quaternius' Universal Animation Library (CC0) on the player bodies: copied as it is
    /// for a humanoid body, baked onto the Mixamo-named bones for one whose clips move them directly. Each animator
    /// gets a "Death" state that its "Dead" switch plays. The library's model must be in the project while this runs;
    /// it can be removed afterwards.
    /// </summary>
    static class DeathClipBaker
    {
        const string Library = "Assets/Characters/Animations/_Import/UAL1_Standard.fbx";
        const string SourceClip = "Death01";
        const float FrameRate = 30f;
        /// <summary>Where a human pose puts the middle of the body when standing, in the avatar's own units.</summary>
        const float StandingHeight = 0.95f;

        static readonly (string body, string controller, string clip)[] Targets =
        {
            ("Assets/Characters/PlayerGirl/Body_PlayerGirl.prefab", "Assets/Characters/PlayerGirl/PlayerGirl.controller", "Assets/Characters/PlayerGirl/Death.anim"),
            ("Assets/Characters/Gunner/Body_Gunner.prefab", "Assets/Characters/Gunner/Gunner.controller", "Assets/Characters/Gunner/Death.anim"),
        };

        // Unity's human bone names against the Mixamo names the bodies use.
        static readonly Dictionary<string, string> Mixamo = new Dictionary<string, string>
        {
            { "Hips", "Hips" }, { "Spine", "Spine" }, { "Chest", "Spine1" }, { "UpperChest", "Spine2" }, { "Neck", "Neck" }, { "Head", "Head" },
            { "LeftShoulder", "LeftShoulder" }, { "LeftUpperArm", "LeftArm" }, { "LeftLowerArm", "LeftForeArm" }, { "LeftHand", "LeftHand" },
            { "RightShoulder", "RightShoulder" }, { "RightUpperArm", "RightArm" }, { "RightLowerArm", "RightForeArm" }, { "RightHand", "RightHand" },
            { "LeftUpperLeg", "LeftUpLeg" }, { "LeftLowerLeg", "LeftLeg" }, { "LeftFoot", "LeftFoot" }, { "LeftToes", "LeftToeBase" },
            { "RightUpperLeg", "RightUpLeg" }, { "RightLowerLeg", "RightLeg" }, { "RightFoot", "RightFoot" }, { "RightToes", "RightToeBase" },
        };

        [MenuItem("Abyssal Tide/Bake Death Animation")]
        public static void Bake()
        {
            AnimationClip death = null;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(Library))
                if (asset is AnimationClip clip && (clip.name == SourceClip || clip.name.EndsWith("|" + SourceClip)) && !clip.name.StartsWith("__preview__")) death = clip;
            if (death == null)
            {
                Debug.LogError($"No {SourceClip} clip in {Library}.");
                return;
            }

            var source = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Library));
            try
            {
                Animator sourceAnimator = source.GetComponentInChildren<Animator>();
                var sourcePose = new HumanPoseHandler(sourceAnimator.avatar, sourceAnimator.transform);
                foreach (var target in Targets) BakeOnto(death, sourceAnimator.gameObject, sourcePose, target.body, target.controller, target.clip);
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
            AssetDatabase.SaveAssets();
        }

        const string IdleClip = "Idle_Loop";
        const string GirlBody = "Assets/Characters/PlayerGirl/Body_PlayerGirl.prefab";
        const string GirlController = "Assets/Characters/PlayerGirl/PlayerGirl.controller";
        const string GirlStand = "Assets/Characters/PlayerGirl/Stand.anim";
        const string GirlIdle = "Assets/Characters/PlayerGirl/Idle.anim";

        /// <summary>
        /// The swordsman's standing pose, a single frame close to the A-pose she was modelled in, made into the
        /// library's breathing idle: arms down and loose, the weight shifting. Bones the library does not move (fingers,
        /// hair, coat) keep what the old pose gave them.
        /// </summary>
        [MenuItem("Abyssal Tide/Bake Swordsman Idle")]
        public static void BakeIdle()
        {
            AnimationClip idle = FindClip(IdleClip);
            AnimationClip stand = AssetDatabase.LoadAssetAtPath<AnimationClip>(GirlStand);
            if (idle == null || stand == null)
            {
                Debug.LogError($"Need {IdleClip} in {Library} and {GirlStand}.");
                return;
            }

            var source = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Library));
            var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GirlBody));
            try
            {
                Animator sourceAnimator = source.GetComponentInChildren<Animator>();
                var sourcePose = new HumanPoseHandler(sourceAnimator.avatar, sourceAnimator.transform);
                AnimationClip baked = Retarget(idle, sourceAnimator.gameObject, sourcePose, body.GetComponentInChildren<Animator>().transform, "Idle");
                sourcePose.Dispose();
                if (baked == null)
                {
                    Debug.LogError("Could not build a human avatar for the swordsman.");
                    return;
                }

                var clip = new AnimationClip { name = "Idle", frameRate = FrameRate };
                var moved = new HashSet<string>();
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(baked))
                {
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationUtility.GetEditorCurve(baked, binding));
                    moved.Add(binding.path + "|" + binding.propertyName.Split('.')[0]);
                }
                // The rest of the old pose, held for the length of the idle.
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(stand))
                {
                    string property = binding.propertyName.Split('.')[0];
                    if (moved.Contains(binding.path + "|" + property)) continue;
                    float value = AnimationUtility.GetEditorCurve(stand, binding).Evaluate(0f);
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, baked.length, value));
                }
                clip.EnsureQuaternionContinuity();
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AnimationClip old = AssetDatabase.LoadAssetAtPath<AnimationClip>(GirlIdle);
                if (old != null)
                {
                    EditorUtility.CopySerialized(clip, old);
                    EditorUtility.SetDirty(old);
                    clip = old;
                }
                else AssetDatabase.CreateAsset(clip, GirlIdle);

                // Standing in the locomotion tree plays it instead of the still pose.
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(GirlController);
                foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
                    if (child.state.motion is BlendTree tree)
                    {
                        ChildMotion[] children = tree.children;
                        for (int i = 0; i < children.Length; i++)
                            if (children[i].motion == stand) children[i].motion = clip;
                        tree.children = children;
                        EditorUtility.SetDirty(tree);
                    }
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                Debug.Log($"Baked {clip.length:0.00}s of idle onto the swordsman.");
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(body);
            }
        }

        static AnimationClip FindClip(string name)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(Library))
                if (asset is AnimationClip clip && (clip.name == name || clip.name.EndsWith("|" + name)) && !clip.name.StartsWith("__preview__")) return clip;
            return null;
        }

        static void BakeOnto(AnimationClip death, GameObject source, HumanPoseHandler sourcePose, string bodyPath, string controllerPath, string clipPath)
        {
            var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(bodyPath));
            try
            {
                Animator animator = body.GetComponentInChildren<Animator>();
                Transform root = animator.transform;
                // A body with a human avatar of its own plays the library's clip as it is.
                if (animator.avatar != null && animator.avatar.isHuman)
                {
                    AnimationClip copy = Object.Instantiate(death);
                    copy.name = "Death";
                    // Root motion is off, so the fall and the turn of the body are kept in the pose itself.
                    AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(copy);
                    settings.loopTime = false;
                    settings.loopBlendOrientation = settings.keepOriginalOrientation = true;
                    settings.loopBlendPositionY = settings.keepOriginalPositionY = true;
                    settings.loopBlendPositionXZ = settings.keepOriginalPositionXZ = true;
                    // The library's figure faces back along -z; turned round, she falls the way she faces.
                    settings.orientationOffsetY = 180f;
                    AnimationUtility.SetAnimationClipSettings(copy, settings);
                    AssetDatabase.DeleteAsset(clipPath);
                    AssetDatabase.CreateAsset(copy, clipPath);
                    AddDeathState(controllerPath, copy);
                    Debug.Log($"Copied {copy.length:0.00}s of dying onto {bodyPath}, which is humanoid.");
                    return;
                }
                AnimationClip clip = Retarget(death, source, sourcePose, root, "Death");
                if (clip == null)
                {
                    Debug.LogError($"Could not build a human avatar for {bodyPath}.");
                    return;
                }

                AssetDatabase.DeleteAsset(clipPath);
                AssetDatabase.CreateAsset(clip, clipPath);
                AddDeathState(controllerPath, clip);
                Debug.Log($"Baked {clip.length:0.00}s of dying onto {bodyPath}.");
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }

        /// <summary>
        /// The library's clip moved onto the Mixamo-named bones of the body under root, as plain rotations (and the
        /// hips' place), sampled at the frame rate. Null if no human avatar could be made for the body.
        /// </summary>
        static AnimationClip Retarget(AnimationClip from, GameObject source, HumanPoseHandler sourcePose, Transform root, string name)
        {
            Avatar avatar = BuildAvatar(root, out List<Transform> bones);
            try
            {
                if (avatar == null || !avatar.isValid) return null;
                var targetPose = new HumanPoseHandler(avatar, root);

                var paths = new string[bones.Count];
                var rotations = new AnimationCurve[bones.Count, 4];
                for (int b = 0; b < bones.Count; b++)
                {
                    paths[b] = AnimationUtility.CalculateTransformPath(bones[b], root);
                    for (int c = 0; c < 4; c++) rotations[b, c] = new AnimationCurve();
                }
                var hips = new AnimationCurve[3] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                Transform hipsBone = bones[0];

                var pose = new HumanPose();
                // The library's figure faces back along -z and some of its clips stand it lower or off to one side:
                // turn it round to face forward, and keep its first frame over the body's feet at a standing height.
                from.SampleAnimation(source, 0f);
                sourcePose.GetHumanPose(ref pose);
                Vector3 start = pose.bodyPosition;
                float startYaw = Mathf.Round(pose.bodyRotation.eulerAngles.y / 90f) * 90f;
                Quaternion turn = Quaternion.Euler(0f, -startYaw, 0f);
                int frames = Mathf.CeilToInt(from.length * FrameRate);
                for (int f = 0; f <= frames; f++)
                {
                    float time = Mathf.Min(f / FrameRate, from.length);
                    from.SampleAnimation(source, time);
                    sourcePose.GetHumanPose(ref pose);
                    Vector3 moved = pose.bodyPosition - start;
                    pose.bodyPosition = turn * new Vector3(moved.x, 0f, moved.z) + Vector3.up * (StandingHeight + moved.y);
                    pose.bodyRotation = turn * pose.bodyRotation;
                    targetPose.SetHumanPose(ref pose);
                    for (int b = 0; b < bones.Count; b++)
                    {
                        Quaternion q = bones[b].localRotation;
                        rotations[b, 0].AddKey(time, q.x);
                        rotations[b, 1].AddKey(time, q.y);
                        rotations[b, 2].AddKey(time, q.z);
                        rotations[b, 3].AddKey(time, q.w);
                    }
                    Vector3 p = hipsBone.localPosition;
                    hips[0].AddKey(time, p.x);
                    hips[1].AddKey(time, p.y);
                    hips[2].AddKey(time, p.z);
                }
                targetPose.Dispose();

                var clip = new AnimationClip { name = name, frameRate = FrameRate };
                string[] axes = { "x", "y", "z", "w" };
                for (int b = 0; b < bones.Count; b++)
                    for (int c = 0; c < 4; c++)
                        clip.SetCurve(paths[b], typeof(Transform), "localRotation." + axes[c], rotations[b, c]);
                for (int c = 0; c < 3; c++) clip.SetCurve(paths[0], typeof(Transform), "localPosition." + axes[c], hips[c]);
                clip.EnsureQuaternionContinuity();
                return clip;
            }
            finally
            {
                if (avatar != null) Object.DestroyImmediate(avatar);
            }
        }

        /// <summary>A human avatar for a Mixamo-named skeleton, from the pose it stands in.</summary>
        static Avatar BuildAvatar(Transform root, out List<Transform> bones)
        {
            var named = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.StartsWith("mixamorig:") ? t.name.Substring("mixamorig:".Length) : t.name;
                if (!named.ContainsKey(n)) named[n] = t;
            }

            bones = new List<Transform>();
            var human = new List<HumanBone>();
            foreach (var pair in Mixamo)
            {
                if (!named.TryGetValue(pair.Value, out Transform bone)) continue;
                human.Add(new HumanBone { humanName = pair.Key, boneName = bone.name, limit = new HumanLimit { useDefaultValues = true } });
                bones.Add(bone);
            }

            // The avatar takes the pose it is built from for a T-pose. A body that rests with its arms down would
            // otherwise carry them that much lower in every pose, into the ground when it lies on its back.
            if (named.TryGetValue("Hips", out Transform hipsBone))
                foreach (string side in new[] { "Left", "Right" })
                {
                    if (!named.TryGetValue(side + "Arm", out Transform arm) || !named.TryGetValue(side + "ForeArm", out Transform fore)
                        || !named.TryGetValue(side + "Hand", out Transform hand)) continue;
                    Vector3 outwards = root.right * Mathf.Sign(Vector3.Dot(arm.position - hipsBone.position, root.right));
                    arm.rotation = Quaternion.FromToRotation(fore.position - arm.position, outwards) * arm.rotation;
                    fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, outwards) * fore.rotation;
                }

            var skeleton = new List<SkeletonBone>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                skeleton.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });

            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
            };
            return AvatarBuilder.BuildHumanAvatar(root.gameObject, description);
        }

        /// <summary>A "Dead" switch, and a "Death" state any state goes to while it is on and leaves when it is off.</summary>
        static readonly (string from, string to)[] SwimClips = { ("Swim_Idle_Loop", "SwimIdle"), ("Swim_Fwd_Loop", "SwimForward") };

        /// <summary>
        /// The library's treading water and swimming crawl, onto both bodies, in a state of their own that the "Swim"
        /// switch turns on: treading water still, crawling as "Run" rises.
        /// </summary>
        [MenuItem("Abyssal Tide/Bake Swim Animations")]
        public static void BakeSwim()
        {
            var source = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Library));
            try
            {
                Animator sourceAnimator = source.GetComponentInChildren<Animator>();
                var sourcePose = new HumanPoseHandler(sourceAnimator.avatar, sourceAnimator.transform);
                foreach (var target in Targets)
                {
                    string folder = System.IO.Path.GetDirectoryName(target.clip).Replace('\\', '/');
                    var made = new AnimationClip[SwimClips.Length];
                    var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(target.body));
                    try
                    {
                        Animator animator = body.GetComponentInChildren<Animator>();
                        for (int i = 0; i < SwimClips.Length; i++)
                        {
                            AnimationClip from = FindClip(SwimClips[i].from);
                            if (from == null) { Debug.LogError("No " + SwimClips[i].from + " in " + Library); return; }
                            AnimationClip clip;
                            if (animator.avatar != null && animator.avatar.isHuman)
                            {
                                clip = Object.Instantiate(from);
                                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                                settings.loopTime = true;
                                settings.loopBlendOrientation = settings.keepOriginalOrientation = true;
                                settings.loopBlendPositionY = settings.keepOriginalPositionY = true;
                                settings.loopBlendPositionXZ = settings.keepOriginalPositionXZ = true;
                                settings.orientationOffsetY = 180f;
                                AnimationUtility.SetAnimationClipSettings(clip, settings);
                            }
                            else
                            {
                                clip = Retarget(from, sourceAnimator.gameObject, sourcePose, animator.transform, SwimClips[i].to);
                                if (clip == null) { Debug.LogError("Could not retarget swimming onto " + target.body); return; }
                                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                                settings.loopTime = true;
                                AnimationUtility.SetAnimationClipSettings(clip, settings);
                            }
                            clip.name = SwimClips[i].to;
                            string path = folder + "/" + SwimClips[i].to + ".anim";
                            AnimationClip old = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                            if (old != null)
                            {
                                EditorUtility.CopySerialized(clip, old);
                                EditorUtility.SetDirty(old);
                                clip = old;
                            }
                            else AssetDatabase.CreateAsset(clip, path);
                            made[i] = clip;
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(body);
                    }
                    AddSwimState(target.controller, made[0], made[1]);
                    Debug.Log("Baked swimming onto " + target.body);
                }
                sourcePose.Dispose();
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
            AssetDatabase.SaveAssets();
        }

        static void AddSwimState(string controllerPath, AnimationClip still, AnimationClip forward)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            bool has = false;
            foreach (var parameter in controller.parameters) has |= parameter.name == "Swim";
            if (!has) controller.AddParameter("Swim", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState alive = machine.defaultState;
            foreach (var child in machine.states)
                if (child.state.name == "Swim") machine.RemoveState(child.state);
            foreach (var any in machine.anyStateTransitions)
                if (any.destinationState == null || any.destinationState.name == "Swim") machine.RemoveAnyStateTransition(any);

            AnimatorState swim = controller.CreateBlendTreeInController("Swim", out BlendTree tree, 0);
            tree.blendParameter = "Run";
            tree.useAutomaticThresholds = false;
            tree.AddChild(still, 0f);
            tree.AddChild(forward, 1f);
            AnimatorStateTransition dive = machine.AddAnyStateTransition(swim);
            dive.AddCondition(AnimatorConditionMode.If, 0f, "Swim");
            dive.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            dive.canTransitionToSelf = false;
            dive.hasExitTime = false;
            dive.duration = 0.25f;
            AnimatorStateTransition climb = swim.AddTransition(alive);
            climb.AddCondition(AnimatorConditionMode.IfNot, 0f, "Swim");
            climb.hasExitTime = false;
            climb.duration = 0.2f;
            EditorUtility.SetDirty(controller);
        }

        static void AddDeathState(string controllerPath, AnimationClip clip)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            bool hasSwitch = false;
            foreach (var parameter in controller.parameters) hasSwitch |= parameter.name == "Dead";
            if (!hasSwitch) controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState alive = machine.defaultState;
            foreach (var child in machine.states)
                if (child.state.name == "Death") machine.RemoveState(child.state);
            foreach (var any in machine.anyStateTransitions)
                if (any.destinationState == null || any.destinationState.name == "Death") machine.RemoveAnyStateTransition(any);

            AnimatorState dying = machine.AddState("Death");
            dying.motion = clip;
            AnimatorStateTransition fall = machine.AddAnyStateTransition(dying);
            fall.AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            fall.canTransitionToSelf = false;
            fall.hasExitTime = false;
            fall.duration = 0.15f;
            AnimatorStateTransition rise = dying.AddTransition(alive);
            rise.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            rise.hasExitTime = false;
            rise.duration = 0f;
            EditorUtility.SetDirty(controller);
        }
    }
}
