using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalTide
{
    /// <summary>How much of the own body is drawn while the camera sits in its eyes.</summary>
    public enum OwnBody { Whole, Arms, Nothing }

    /// <summary>
    /// Draws a character's own body the way its eyes see it. Several views may ask at once (the map, the wheel, a hold);
    /// the one that shows least wins, and the body comes back when the last lets go. Arms: the body itself is not drawn,
    /// only the arms made for this (<see cref="FirstPersonArms"/>) and what the hands hold, so there is no head to
    /// hide and no neck to look down into. A body that is not drawn still casts its whole shadow.
    /// </summary>
    public static class FirstPersonBody
    {
        static readonly Dictionary<object, OwnBody> s_asked = new Dictionary<object, OwnBody>();
        static readonly Dictionary<Renderer, ShadowCastingMode> s_hidden = new Dictionary<Renderer, ShadowCastingMode>();
        static OwnBody s_shown;
        static BodyRig s_rig;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            s_asked.Clear();
            s_hidden.Clear();
            s_shown = OwnBody.Whole;
            s_rig = null;
        }

        /// <summary>Cheap to call every frame with the same answer.</summary>
        public static void Ask(object asker, GameObject character, OwnBody wanted)
        {
            s_asked[asker] = wanted;
            OwnBody least = OwnBody.Whole;
            foreach (OwnBody asked in s_asked.Values)
                if (asked > least) least = asked;
            // Changing class puts in another body, which has to be hidden again.
            if (least == s_shown && (least == OwnBody.Whole || s_rig != null)) return;
            Restore();
            Apply(character, least);
        }

        static void Restore()
        {
            foreach (KeyValuePair<Renderer, ShadowCastingMode> entry in s_hidden)
                if (entry.Key != null) entry.Key.shadowCastingMode = entry.Value;
            s_hidden.Clear();
        }

        static void Apply(GameObject character, OwnBody shown)
        {
            s_shown = shown;
            s_rig = character.GetComponentInChildren<BodyRig>();
            FirstPersonArms arms = s_rig != null ? s_rig.GetComponentInChildren<FirstPersonArms>(true) : null;
            if (arms != null) arms.Show(shown == OwnBody.Arms);
            if (shown == OwnBody.Whole) return;
            foreach (Renderer part in character.GetComponentsInChildren<Renderer>(true))
            {
                if (part.GetComponent<FirstPersonArms>() != null) continue;
                if (shown == OwnBody.Arms && s_rig != null
                    && (part.transform.IsChildOf(s_rig.LeftSocket) || part.transform.IsChildOf(s_rig.RightSocket))) continue;
                s_hidden[part] = part.shadowCastingMode;
                part.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }
    }
}
