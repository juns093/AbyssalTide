using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Sounds and puffs for fighting at sea: cannon smoke, splashes, splinters. Sounds come from Resources/Sfx and are
    /// played from a small pool; puffs are short particle bursts made on the spot.
    /// </summary>
    public static class SeaFx
    {
        static readonly Dictionary<string, AudioClip[]> s_clips = new Dictionary<string, AudioClip[]>();
        static readonly List<AudioSource> s_pool = new List<AudioSource>();
        static Transform s_root;
        static Material s_particle;
        static int s_next;

        static Transform Root
        {
            get
            {
                if (s_root == null)
                {
                    s_root = new GameObject("Sea Fx").transform;
                    s_pool.Clear();
                }
                return s_root;
            }
        }

        static AudioClip[] Clips(string group)
        {
            if (s_clips.TryGetValue(group, out AudioClip[] clips) && clips.Length > 0 && clips[0] != null) return clips;
            var found = new List<AudioClip>();
            for (int i = 1; i < 10; i++)
            {
                var clip = Resources.Load<AudioClip>("Sfx/" + group + "_" + i);
                if (clip == null) break;
                found.Add(clip);
            }
            s_clips[group] = found.ToArray();
            return s_clips[group];
        }

        /// <summary>One of the group's sounds at a place in the world, heard up to <paramref name="range"/> metres away.</summary>
        public static void Sound(string group, Vector3 at, float volume = 1f, float range = 160f, float pitchSpread = 0.08f)
        {
            AudioClip[] clips = Clips(group);
            if (clips.Length == 0) return;
            Transform root = Root;
            if (s_pool.Count < 16)
            {
                var go = new GameObject("Sound");
                go.transform.SetParent(root, false);
                var made = go.AddComponent<AudioSource>();
                made.playOnAwake = false;
                made.spatialBlend = 1f;
                made.rolloffMode = AudioRolloffMode.Linear;
                made.dopplerLevel = 0f;
                s_pool.Add(made);
            }
            AudioSource source = s_pool[s_next++ % s_pool.Count];
            source.transform.position = at;
            source.clip = clips[Random.Range(0, clips.Length)];
            source.volume = volume;
            source.minDistance = range * 0.12f;
            source.maxDistance = range;
            source.pitch = 1f + Random.Range(-pitchSpread, pitchSpread);
            SoundStart.Play(source);
        }

        static Material ParticleMaterial
        {
            get
            {
                if (s_particle != null) return s_particle;
                s_particle = Resources.Load<Material>("Fx/SoftParticle");
                if (s_particle == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                    s_particle = new Material(shader);
                }
                return s_particle;
            }
        }

        /// <summary>A short burst of round puffs.</summary>
        static void Burst(Vector3 at, Vector3 direction, Color color, int count, float speed, float size, float life, float spread, float gravity, float lifeSpread = 0.4f)
        {
            var go = new GameObject("Puff");
            go.transform.SetParent(Root, false);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(direction.sqrMagnitude > 1e-4f ? direction : Vector3.up));
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * (1f - lifeSpread), life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = spread;
            shape.radius = 0.15f;
            ParticleSystem.SizeOverLifetimeModule grow = system.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            ParticleSystem.VelocityOverLifetimeModule drag = system.velocityOverLifetime;
            ParticleSystem.LimitVelocityOverLifetimeModule slow = system.limitVelocityOverLifetime;
            slow.enabled = true;
            slow.dampen = 0.12f;
            slow.limit = 0.5f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ParticleMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.Play();
            Object.Destroy(go, life + 0.5f);
        }

        public static void CannonFire(Vector3 muzzle, Vector3 outward)
        {
            Sound("CannonFire", muzzle, 1f, 320f);
            Burst(muzzle, outward, new Color(0.82f, 0.8f, 0.76f, 0.85f), 18, 9f, 2.2f, 2.6f, 14f, -0.03f);
            Burst(muzzle, outward, new Color(1f, 0.55f, 0.2f, 1f), 6, 14f, 0.9f, 0.18f, 8f, 0f);
        }

        public static void Splash(Vector3 at)
        {
            Sound("CannonSplash", at, 0.9f, 140f);
            Burst(at, Vector3.up, new Color(0.88f, 0.94f, 0.96f, 0.9f), 26, 11f, 0.8f, 1.3f, 16f, 1.6f);
            Burst(at, Vector3.up, new Color(0.9f, 0.95f, 1f, 0.5f), 8, 2.5f, 2.6f, 1.6f, 60f, 0f);
        }

        public static void HullHit(Vector3 at, Vector3 normal)
        {
            Sound("HullHit", at, 1f, 180f);
            Burst(at, normal, new Color(0.42f, 0.28f, 0.16f, 1f), 16, 9f, 0.35f, 1.1f, 40f, 1.4f, 0.2f);
            Burst(at, normal, new Color(0.55f, 0.52f, 0.5f, 0.7f), 8, 3f, 1.8f, 1.6f, 30f, -0.02f);
        }

        public static void Hammer(Vector3 at)
        {
            Sound("Hammer", at, 0.7f, 40f, 0.12f);
            Burst(at, Vector3.up, new Color(0.6f, 0.45f, 0.3f, 1f), 4, 2.5f, 0.12f, 0.5f, 50f, 1.2f);
        }

        /// <summary>Water spurting in through a hole, for as long as the object lives.</summary>
        public static ParticleSystem Leak(Transform parent)
        {
            var go = new GameObject("Leak");
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(-70f, 0f, 0f);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.startLifetime = 0.7f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startColor = new Color(0.75f, 0.88f, 0.92f, 0.8f);
            main.gravityModifier = 1.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 40f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.1f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ParticleMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.Play();
            return system;
        }
    }
}
