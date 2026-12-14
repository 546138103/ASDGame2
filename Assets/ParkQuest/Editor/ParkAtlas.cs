using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.IO;

public static class ParkAtlas
{
    public const string ScenePath = "Assets/ThirdParty/PolygonKids/Scenes/Main.unity";
    const string MapPath = "Assets/ParkQuest/Resources/Park/Atlas.png";
    [InitializeOnLoadMethod]
    static void Prepare() => EditorApplication.delayCall += () =>
    {
        if (!File.Exists(MapPath) && !EditorApplication.isPlayingOrWillChangePlaymode &&
            SceneManager.GetActiveScene().path == ScenePath) Bake();
    };

    [MenuItem("Park Quest/重新拍摄俯视图")]
    public static void Bake()
    {
        if (SceneManager.GetActiveScene().path != ScenePath || Application.isPlaying) return;
        var go = EditorUtility.CreateGameObjectWithHideFlags("Park Atlas", HideFlags.HideAndDontSave, typeof(Camera));
        var cam = go.GetComponent<Camera>();
        cam.enabled = false;
        cam.transform.SetPositionAndRotation(new Vector3(-6.25f,60,11.25f),Quaternion.Euler(90,0,0));
        cam.orthographic=true;
        cam.orthographicSize=23;
        cam.aspect=54f/46;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color32(204,226,172,255);
        var tex=RenderTexture.GetTemporary(1512,1288,24);
        var prev=RenderTexture.active;
        var photo=new Texture2D(tex.width,tex.height,TextureFormat.RGB24,false);
        var actors = new[]{GameObject.Find("player"),GameObject.Find("Character_44"),GameObject.Find("Character_92")};
        try
        {
            foreach(var a in actors) if(a) a.SetActive(false);
            cam.targetTexture=tex;
            cam.Render();
            RenderTexture.active=tex;
            photo.ReadPixels(new Rect(0,0,tex.width,tex.height),0,0);
            photo.Apply();
            File.WriteAllBytes(MapPath,photo.EncodeToPNG());
        }
        finally
        {
            foreach(var a in actors) if(a) a.SetActive(true);
            cam.targetTexture=null;
            RenderTexture.active=prev;
            RenderTexture.ReleaseTemporary(tex);
            Object.DestroyImmediate(photo);
            Object.DestroyImmediate(go);
        }
        AssetDatabase.ImportAsset(MapPath);
        var importer=(TextureImporter)AssetImporter.GetAtPath(MapPath);
        importer.npotScale=TextureImporterNPOTScale.None;
        importer.SaveAndReimport();
        Debug.Log("[Park] Atlas captured");
    }
}
