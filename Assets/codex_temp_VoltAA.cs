#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.IO;

[InitializeOnLoad]
internal static class VoltAAPreview
{
    static VoltAAPreview()
    {
        EditorApplication.delayCall += () =>
        {
            if (GameObject.Find("Volt AA Battery") != null && !File.Exists("Library/codex_temp_VoltAA.png"))
                Preview(Camera.main);
        };
    }

    static void Preview(Camera camera)
    {
        if (camera == null) return;
        var oldTarget = camera.targetTexture;
        var active = RenderTexture.active;
        var temp = RenderTexture.GetTemporary(800,600,24,RenderTextureFormat.ARGB32);
        var photo = new Texture2D(800,600,TextureFormat.RGB24,false);
        try {
            camera.targetTexture = temp;
            camera.Render();
            RenderTexture.active = temp;
            photo.ReadPixels(new Rect(0,0,800,600),0,0);
            photo.Apply();
            File.WriteAllBytes("Library/codex_temp_VoltAA.png",photo.EncodeToPNG());
        } finally {
            camera.targetTexture = oldTarget;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(temp);
            Object.DestroyImmediate(photo);
        }
    }
}
#endif