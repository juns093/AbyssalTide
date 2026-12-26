using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>Saves what a camera sees to a PNG, for checking a change without looking at the editor.</summary>
    public static class DevCapture
    {
        public static void Shot(string file, Camera camera = null, int width = 960, int height = 540)
        {
            if (camera == null) camera = Camera.main;
            var target = new RenderTexture(width, height, 24);
            RenderTexture was = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = was;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            System.IO.File.WriteAllBytes(file, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            target.Release();
            Object.DestroyImmediate(target);
        }
    }
}
