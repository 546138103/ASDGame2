#if UNITY_6000_0 && UNITY_EDITOR_WIN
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
        const string root = "UIPackageResources/FontAssets/DynamicOSFontAssets/";
        Warm(root + "Localization/English - Win.asset");
        Warm(root + "Localization/ChineseSimplified - Win.asset");
        Warm(root + "GlobalFallback/GlobalFallback - Win.asset");
    }

    static void Warm(string path)
    {
        // Only initialize missing tables. Never rebuild a live dictionary.
        if (EditorGUIUtility.Load(path) is FontAsset font)
            _ = font.characterLookupTable;
    }
}
#endif
