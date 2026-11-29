using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class TraditionalChineseFontBuilder
{
    private const string AssetPath = "Assets/Resources/Fonts/TraditionalChineseFallback.asset";

    [MenuItem("Tools/INSPECTOR/Build Traditional Chinese Font")]
    public static void Build()
    {
        Directory.CreateDirectory("Assets/Resources/Fonts");
        AssetDatabase.Refresh();
        var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NotoSansTC/NotoSansCJKtc-Regular.otf");
        if (source == null) throw new InvalidOperationException("Traditional Chinese source font is missing.");
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath);
        bool created = font == null;
        if (created)
        {
            font = TMP_FontAsset.CreateFontAsset(source, 64, 6, GlyphRenderMode.SDFAA,
                2048, 2048, AtlasPopulationMode.Dynamic, true);
            font.name = "TraditionalChineseFallback";
            AssetDatabase.CreateAsset(font, AssetPath);
            AssetDatabase.AddObjectToAsset(font.material, font);
        }
        string characters = new string((string.Concat(LocalizationTable.Ko2Zh.Values) +
            string.Concat(LocalizationTable.Ko2En.Values) + "繁體中文")
            .Where(c => !char.IsControl(c)).Distinct().OrderBy(c => c).ToArray());
        font.ReadFontAssetDefinition();
        string needed = new string(characters.Where(c => !font.HasCharacter(c)).ToArray());
        // 새 글자만 추가한다. 기존 글자만 요청하면 TMP가 false를 반환한다.
        if (needed.Length > 0)
        {
            font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            if (!font.TryAddCharacters(needed, out string missing))
                throw new InvalidOperationException("Traditional Chinese font is missing: " + missing);
        }
        // 완성된 글자를 저장해 첫 표시 때 글꼴을 다시 생성하지 않는다.
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        foreach (var texture in font.atlasTextures)
            if (texture != null && !AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, font);
        EditorUtility.SetDirty(font);
        EditorUtility.SetDirty(font.material);
        foreach (var texture in font.atlasTextures) EditorUtility.SetDirty(texture);
        AssetDatabase.SaveAssets();
        Debug.Log($"[TraditionalChineseFont] {characters.Length} characters, {font.atlasTextures.Length} atlases");
    }
}
