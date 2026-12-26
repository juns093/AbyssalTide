using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The idle trick: the left hand takes the hilt at the hip and eases the sword a hand's width out of its sheath,
    /// the head turns down to it, a glint runs up the bare steel and flares, and the sword is pushed home with a snap.
    /// </summary>
    public sealed partial class CharacterVisual
    {
        const float PeekGrip = 0.45f, PeekOut = 0.8f, PeekHome = 1.75f, PeekBack = 1.9f, PeekTime = 2.45f;
        // How far the sword comes out, and where along the bare steel the guard sits.
        const float PeekPull = 0.2f, PeekGuard = 0.05f;
        // The glint runs from the guard to the mouth of the sheath, flares there and dies.
        const float GlintFrom = 0.85f, GlintRun = 0.3f, GlintFlare = 0.12f, GlintFade = 0.45f, GlintSize = 0.36f;

        [Tooltip("The glint that runs along the blade when the sword is eased out of its sheath at rest.")]
        [SerializeField] Material bladeGlint;

        Transform _glint;
        MaterialPropertyBlock _glintBlock;
        static readonly int GlintAmount = Shader.PropertyToID("_Amount");

        Vector3 SheathWay => SheathAlong.normalized;
        HandPose Peeked => Blade(SheathMouth - SheathWay * PeekPull, SheathAlong, Vector3.forward);

        void TickPeek(float dt)
        {
            float t = _moveTime;
            HandPose rest = _class.LeftHandRest;
            HandPose left;
            if (t < PeekGrip) left = HandPose.Lerp(rest, Hilt, Ease(0f, PeekGrip, t));
            else if (t < PeekOut) left = HandPose.Lerp(Hilt, Peeked, Ease(PeekGrip, PeekOut, t));
            else if (t < PeekHome) left = Peeked;
            else if (t < PeekBack) left = HandPose.Lerp(Peeked, Hilt, Mathf.InverseLerp(PeekHome, PeekBack, t)); // A quick shove.
            else left = HandPose.Lerp(Hilt, rest, Ease(PeekBack, PeekTime, t));
            // Exactly where it is put while it holds the hilt, or the blade would not run true along the sheath.
            bool gripping = t >= PeekGrip && t < PeekBack;
            MoveToRest(leftHand, left, dt, gripping ? 60f : 25f);
            MoveToRest(rightHand, HandPose.Lerp(EmptyHand, EmptyHandRun, rig.RunAmount), dt);

            if (!_inLeft && t >= PeekGrip && t < PeekBack)
            {
                TakeInLeftHand();
                Show(HeldWeapon.Main);
            }
            if (_inLeft && t >= PeekBack) EndPeek();
            // The sword runs exactly along its sheath, which sways with the hips; the hand follows the hilt.
            if (_inLeft) SlideAlongSheath(PeekShare(t), dt);

            // The chest turns a little towards the hip and the head drops to look at the steel.
            float look = Ease(0.2f, 0.6f, t) * (1f - Ease(PeekHome, PeekTime, t));
            rig.Twist = -14f * look;
            rig.Nod = 22f * look;
            rig.LeftHandBusy = t >= 0.1f && t < PeekBack || _class.LeftHandWeapon != null;

            ShowGlint(t);
            if (t >= PeekTime) EndTrick();
        }

        /// <summary>How far out of the sheath the blade is, 0 home to 1 fully eased out.</summary>
        static float PeekShare(float t)
        {
            if (t < PeekGrip) return 0f;
            if (t < PeekOut) return Ease(PeekGrip, PeekOut, t);
            if (t < PeekHome) return 1f;
            return 1f - Mathf.InverseLerp(PeekHome, PeekBack, t);
        }

        /// <summary>
        /// Puts the sword where the put-away one lies, eased back out along the blade, and the left hand on its grip.
        /// </summary>
        void SlideAlongSheath(float share, float dt)
        {
            if (_scabbard == null || _mainWeapon == null) return;
            Transform home = _scabbard.MainHilt;
            Transform sword = _mainWeapon.transform;
            // Carried by the sheath itself while it is in or near it, so it sways with the hips exactly.
            if (sword.parent != home.parent)
            {
                sword.SetParent(home.parent, false);
                sword.localScale = home.localScale;
            }
            Vector3 at = home.position - home.forward * (PeekPull * share);
            sword.SetPositionAndRotation(at, home.rotation);

            // The hand that would hold the sword like that, in the space the hands are placed in.
            Quaternion hand = home.rotation * Quaternion.Inverse(_gripRotation);
            Vector3 handAt = at - hand * Vector3.Scale(rig.LeftSocket.lossyScale, _gripPosition);
            Transform space = leftHand.parent;
            Quaternion local = Quaternion.Inverse(space.rotation) * hand;
            MoveToRest(leftHand, new HandPose(space.InverseTransformPoint(handAt), local.eulerAngles), dt, 60f);
        }

        /// <summary>Back in the sheath: only the hilt shows again.</summary>
        void EndPeek()
        {
            PutSwordBack();
            if (_sheathed) Show(HeldWeapon.None);
            if (_glint != null) _glint.gameObject.SetActive(false);
        }

        void ShowGlint(float t)
        {
            if (bladeGlint == null) return;
            float s = (t - GlintFrom) / GlintRun;
            float amount = s < 0f ? 0f
                : s < 1f ? Mathf.SmoothStep(0.2f, 0.8f, s)
                : Mathf.Lerp(1.6f, 0f, Mathf.Clamp01((t - GlintFrom - GlintRun - GlintFlare) / GlintFade));
            if (s >= 1f && t < GlintFrom + GlintRun + GlintFlare) amount = Mathf.Lerp(0.8f, 1.6f, (t - GlintFrom - GlintRun) / GlintFlare);
            if (amount <= 0.001f || !_inLeft)
            {
                if (_glint != null) _glint.gameObject.SetActive(false);
                return;
            }

            if (_glint == null) MakeGlint();
            _glint.gameObject.SetActive(true);
            // From the guard up the bare steel to the mouth of the sheath, a hair off the blade towards the eye.
            Transform space = rightHand.parent;
            Vector3 mouth = space.TransformPoint(SheathMouth);
            Vector3 guard = space.TransformPoint(SheathMouth - SheathWay * (PeekPull - PeekGuard));
            if (_scabbard != null)
            {
                Transform home = _scabbard.MainHilt;
                mouth = home.position;
                guard = home.position - home.forward * (PeekPull - PeekGuard);
            }
            Vector3 at = Vector3.Lerp(guard, mouth, Mathf.Clamp01(s));
            Camera eye = Camera.main;
            Vector3 toEye = eye != null ? (eye.transform.position - at).normalized : -space.forward;
            _glint.SetPositionAndRotation(at + toEye * 0.04f, Quaternion.LookRotation(-toEye, eye != null ? eye.transform.up : Vector3.up));
            float size = GlintSize * Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(amount));
            _glint.localScale = new Vector3(size, size, size);
            _glintBlock.SetFloat(GlintAmount, amount);
            _glint.GetComponent<Renderer>().SetPropertyBlock(_glintBlock);
        }

        void MakeGlint()
        {
            var made = GameObject.CreatePrimitive(PrimitiveType.Quad);
            made.name = "Blade Glint";
            Destroy(made.GetComponent<Collider>());
            var renderer = made.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = bladeGlint;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            made.transform.SetParent(transform, false);
            _glint = made.transform;
            _glintBlock = new MaterialPropertyBlock();
        }
    }
}
