#if UNITY_6000_0 && UNITY_EDITOR_WIN
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;
using UnityEngine.TextCore.Text;

// UUM-119358: on 6000.0.58f2, UI Toolkit can request an ellipsis in parallel
// before the editor fallback fonts have initialized their character tables.
internal static class ParkEditorFontWarmup
{
    [DidReloadScripts]
    static void PrimeFallbacks()
    {
        if (Application.unityVersion != "6000.0.58f2") return;
        // TextEditorResourceManager 可能稍后才注册字体回调。
        if (!GuardEditorAtlases())
            EditorApplication.delayCall += () => GuardEditorAtlases();

        const string root = "UIPackageResources/FontAssets/DynamicOSFontAssets/";
        Warm(root + "Localization/English - Win.asset");
        Warm(root + "Localization/ChineseSimplified - Win.asset");
        Warm(root + "GlobalFallback/GlobalFallback - Win.asset");
    }

    // UUM-85059: 6000.0.58f2 会把编辑器内置字体的新图集页交给
    // AssetDatabase.AddObjectToAsset。图集仍需生成和渲染，但临时页不能写入资源。
    // 只代理已核对的 TextCore 编辑器回调，保留其他订阅及项目字体的正常保存。
    static bool GuardEditorAtlases()
    {
        var field = typeof(FontAsset).GetField("OnFontAssetTextureChanged",
            BindingFlags.Static | BindingFlags.NonPublic);
        if (field?.GetValue(null) is not Action<Texture, FontAsset> callbacks)
            return false;

        foreach (Action<Texture, FontAsset> handler in callbacks.GetInvocationList())
        {
            if (handler.Method.DeclaringType?.FullName != "UnityEditor.TextCore.Text.TextEditorResourceManager"
                || handler.Method.Name != "AddTextureToAsset") continue;

            callbacks -= handler;
            callbacks += (texture, font) =>
            {
                if (texture && font
                    && (texture.hideFlags & HideFlags.DontSaveInEditor) != 0
                    && (font.hideFlags & HideFlags.DontSaveInEditor) != 0
                    && AssetDatabase.GetAssetPath(font) == "Library/unity editor resources")
                    return;

                handler(texture, font);
            };
            field.SetValue(null, callbacks);
            return true;
        }
        return false;
    }

    static void Warm(string path)
    {
        // Only initialize missing tables. Never rebuild a live dictionary.
        if (EditorGUIUtility.Load(path) is FontAsset font)
            _ = font.characterLookupTable;
    }
}
#endif
