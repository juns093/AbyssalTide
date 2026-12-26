using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    public static class AimQuery
    {
        static readonly RaycastHit[] s_hits = new RaycastHit[32];

        /// <summary>Closest solid hit that is not part of <paramref name="self"/>.</summary>
        /// <param name="minDistance">Skips anything nearer, e.g. objects between camera and player.</param>
        public static bool Raycast(Ray ray, float distance, Transform self, out RaycastHit closest, float minDistance = 0f)
        {
            int count = Physics.RaycastNonAlloc(ray, s_hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            closest = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_hits[i];
                if (hit.distance < minDistance || hit.transform.IsChildOf(self)) continue;
                if (found && hit.distance >= closest.distance) continue;
                closest = hit;
                found = true;
            }
            return found;
        }

        /// <summary>First solid thing a flying ball touches, apart from <paramref name="self"/>.</summary>
        public static bool SphereCast(Ray ray, float radius, float distance, Transform self, out Vector3 point, bool ignoreCharacters = false)
        {
            int count = Physics.SphereCastNonAlloc(ray, radius, s_hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            point = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_hits[i];
                if (hit.transform.IsChildOf(self) || hit.distance >= best) continue;
                if (ignoreCharacters && hit.collider is CharacterController) continue;
                best = hit.distance;
                // Something already touching at the start reports no point of its own.
                point = hit.distance > 0f ? hit.point : ray.origin;
            }
            return best < float.PositiveInfinity;
        }

        /// <summary>Ground under a point, ignoring characters. Returns the point itself over open water.</summary>
        public static Vector3 GroundBelow(Vector3 position, float maxDrop = 30f)
        {
            var ray = new Ray(position + Vector3.up * 0.5f, Vector3.down);
            int count = Physics.RaycastNonAlloc(ray, s_hits, maxDrop, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Vector3 ground = position;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (s_hits[i].collider is CharacterController || s_hits[i].distance >= best) continue;
                best = s_hits[i].distance;
                ground = s_hits[i].point;
            }
            return ground;
        }

        /// <summary>Living opponent closest to the aim direction, within a cone and not behind a wall.</summary>
        public static Health FindInCone(Health seeker, Vector3 origin, Vector3 direction, float range, float maxAngle)
        {
            Health best = null;
            float bestAngle = maxAngle;
            foreach (Health candidate in Health.All)
            {
                if (candidate.Team == seeker.Team || candidate.IsDead) continue;

                Vector3 offset = candidate.transform.position + Vector3.up - origin;
                float angle = Vector3.Angle(direction, offset);
                if (offset.magnitude > range || angle > bestAngle || !Sees(seeker, origin, offset)) continue;

                bestAngle = angle;
                best = candidate;
            }
            return best;
        }

        /// <summary>Every living opponent within a cone and not behind a wall, nearest first.</summary>
        public static void FindAllInCone(Health seeker, Vector3 origin, Vector3 direction, float range, float maxAngle, List<Health> results)
        {
            results.Clear();
            foreach (Health candidate in Health.All)
            {
                if (candidate.Team == seeker.Team || candidate.IsDead) continue;
                Vector3 offset = candidate.transform.position + Vector3.up - origin;
                if (offset.magnitude <= range && Vector3.Angle(direction, offset) <= maxAngle && Sees(seeker, origin, offset))
                    results.Add(candidate);
            }
            results.Sort((a, b) => (a.transform.position - origin).sqrMagnitude.CompareTo((b.transform.position - origin).sqrMagnitude));
        }

        static bool Sees(Health seeker, Vector3 origin, Vector3 offset) =>
            !Raycast(new Ray(origin, offset), offset.magnitude, seeker.transform, out RaycastHit hit) || hit.collider is CharacterController;
    }
}
