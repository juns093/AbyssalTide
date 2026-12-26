using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>The player's options, kept between runs in PlayerPrefs. Whoever cares reads them, or listens for a change.</summary>
    public static class GameSettings
    {
        // How far the camera sees and how thick the fog is at the normal view distance.
        public const float BaseFarClip = 900f, BaseFog = 0.0042f;

        public static float Volume { get; set; } = 0.8f;
        /// <summary>Multiplies the mouse look speed.</summary>
        public static float Sensitivity { get; set; } = 1f;
        public static bool InvertY { get; set; }
        public static float FieldOfView { get; set; } = 60f;
        /// <summary>Share of the normal view distance: further means more to draw.</summary>
        public static float ViewDistance { get; set; } = 1f;
        public static int Quality { get; set; } = -1;
        public static bool Fullscreen { get; set; } = true;
        public static bool VSync { get; set; } = true;

        public static event Action Changed;

        static bool s_loaded;

        public static void Load()
        {
            s_loaded = true;
            Volume = PlayerPrefs.GetFloat("set.volume", 0.8f);
            Sensitivity = PlayerPrefs.GetFloat("set.sensitivity", 1f);
            InvertY = PlayerPrefs.GetInt("set.invertY", 0) == 1;
            FieldOfView = PlayerPrefs.GetFloat("set.fov", 60f);
            ViewDistance = PlayerPrefs.GetFloat("set.view", 1f);
            Quality = PlayerPrefs.GetInt("set.quality", QualitySettings.GetQualityLevel());
            Fullscreen = PlayerPrefs.GetInt("set.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            VSync = PlayerPrefs.GetInt("set.vsync", 1) == 1;
        }

        public static void EnsureLoaded()
        {
            if (!s_loaded) Load();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("set.volume", Volume);
            PlayerPrefs.SetFloat("set.sensitivity", Sensitivity);
            PlayerPrefs.SetInt("set.invertY", InvertY ? 1 : 0);
            PlayerPrefs.SetFloat("set.fov", FieldOfView);
            PlayerPrefs.SetFloat("set.view", ViewDistance);
            PlayerPrefs.SetInt("set.quality", Quality);
            PlayerPrefs.SetInt("set.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("set.vsync", VSync ? 1 : 0);
            PlayerPrefs.Save();
            Apply();
        }

        /// <summary>Puts every option into effect.</summary>
        public static void Apply()
        {
            EnsureLoaded();
            AudioListener.volume = Volume;
            if (Quality >= 0 && Quality < QualitySettings.names.Length && Quality != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(Quality, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (!Application.isEditor && Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
            Camera view = Camera.main;
            if (view != null) view.farClipPlane = BaseFarClip * ViewDistance;
            if (RenderSettings.fog) RenderSettings.fogDensity = BaseFog / ViewDistance;
            Changed?.Invoke();
        }
    }
}
