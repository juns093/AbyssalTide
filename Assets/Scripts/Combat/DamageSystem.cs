using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    public struct DamageInfo
    {
        public Health Attacker;
        public float Amount;
        public Vector3 Knockback;
        /// <summary>Which way a blade went through the target, so it and the view are jerked along. Zero for other hits.</summary>
        public Vector3 Cut;
        /// <summary>Height the target is thrown to. Zero leaves it on the ground.</summary>
        public float LaunchHeight;
        public float Stun;
        /// <summary>Hurts without interrupting what the target is doing.</summary>
        public bool Light;
        public float HitStop;
        /// <summary>Camera shake for the attacker, 0 to 1. Hit stop already adds some, so this is for hits that freeze little.</summary>
        public float Shake;
        /// <summary>Spawned on the target. May be null.</summary>
        public GameObject HitEffect;
    }

    /// <summary>
    /// The only place damage is decided. Crits, defence and weapon options belong here, and
    /// this is the call a server would own in multiplayer.
    /// </summary>
    public static class DamageSystem
    {
        static readonly Collider[] s_overlaps = new Collider[64];
        static readonly HashSet<Health> s_struck = new HashSet<Health>();

        public static bool Deal(Health target, in DamageInfo info)
        {
            if (target == null || target.IsDead) return false;
            if (info.Attacker != null && info.Attacker.Team == target.Team) return false;
            if (target.Invulnerable)
            {
                target.ReportEvaded();
                return false;
            }

            Freeze(target, info.HitStop);
            Freeze(info.Attacker, info.HitStop);
            DamageInfo dealt = info;
            if (info.Attacker != null) dealt.Amount *= info.Attacker.OutgoingScale;
            target.ApplyDamage(dealt.Amount, dealt);
            if (info.Attacker != null) info.Attacker.ReportDealt(dealt);
            return true;
        }

        /// <summary>
        /// Hits everyone inside a capsule once, pushing them away from <paramref name="pushOrigin"/>.
        /// Pass the same point twice for a sphere. Returns how many were hit.
        /// </summary>
        /// <param name="struck">Skips everyone in here and adds whoever is reached, for attacks that last several frames.</param>
        public static int DealInCapsule(Vector3 from, Vector3 to, float radius, Vector3 pushOrigin, float knockback, DamageInfo info, HashSet<Health> struck = null)
        {
            int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, s_overlaps);
            int hits = 0;
            if (struck == null)
            {
                struck = s_struck;
                struck.Clear();
            }
            for (int i = 0; i < count; i++)
            {
                Health target = s_overlaps[i].GetComponentInParent<Health>();
                if (target == null || target == info.Attacker || !struck.Add(target)) continue;

                Vector3 away = target.transform.position - pushOrigin;
                away.y = 0f;
                info.Knockback = away.normalized * knockback;
                if (Deal(target, info)) hits++;
            }
            return hits;
        }

        static void Freeze(Health character, float seconds)
        {
            if (character != null && character.TryGetComponent(out HitStop hitStop)) hitStop.Play(seconds);
        }
    }
}
