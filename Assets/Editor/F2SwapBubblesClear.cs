using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Đổi prefab pixelFX/bubbles sang ảnh bubbles-clear (cùng khung 104x112, 120 frame).
// Sửa thẳng clip bubbles.anim + sprite của prefab → mọi bản đặt trong scene tự đổi theo.
public static class F2SwapBubblesClear
{
    const string Png = "Assets/Resouces/FX/pixelfx/water/bubbles-clear.png";
    const string Json = "Assets/Resouces/FX/pixelfx/water/bubbles-clear.json";
    const string Clip = "Assets/Animation/PixelFX/bubbles.anim";
    const string Prefab = "Assets/Prefab/pixelFX/bubbles.prefab";

    [System.Serializable] class JRect { public int x, y, w, h; }
    [System.Serializable] class JFrame { public JRect frame; }
    [System.Serializable] class JRoot { public JFrame[] frames; }

    [MenuItem("Tools/Culinaria/Swap bubbles -> bubbles-clear")]
    static void Run()
    {
        var j = JsonUtility.FromJson<JRoot>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), Json)));
        var imp = AssetImporter.GetAtPath(Png) as TextureImporter;
        if (imp == null || j?.frames == null) { Debug.LogError("[Bubbles] thiếu ảnh/json"); return; }
        int texH = j.frames.Max(f => f.frame.y + f.frame.h);
        var pivot = new Vector2(52f / 104f, 1f - 104f / 112f);
        var metas = j.frames.Select((f, i) => new SpriteMetaData
        {
            name = "bubbles-clear_" + i,
            rect = new Rect(f.frame.x, texH - f.frame.y - f.frame.h, f.frame.w, f.frame.h),
            alignment = (int)SpriteAlignment.Custom,
            pivot = pivot
        }).ToArray();
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.filterMode = FilterMode.Point;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.spritePixelsPerUnit = 100f;
        imp.maxTextureSize = 4096;
#pragma warning disable 618
        imp.spritesheet = metas;
#pragma warning restore 618
        imp.SaveAndReimport();

        var sprites = AssetDatabase.LoadAllAssetsAtPath(Png).OfType<Sprite>()
            .OrderBy(s => int.Parse(s.name.Substring(s.name.LastIndexOf('_') + 1))).ToArray();
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Clip);
        if (clip == null || sprites.Length == 0) { Debug.LogError("[Bubbles] thiếu clip hoặc sprite"); return; }
        float fps = clip.frameRate > 0 ? clip.frameRate : 30f;
        var keys = new ObjectReferenceKeyframe[sprites.Length + 1];
        for (int i = 0; i < sprites.Length; i++) keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = sprites[i] };
        keys[sprites.Length] = new ObjectReferenceKeyframe { time = sprites.Length / fps, value = sprites[sprites.Length - 1] };
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);
        EditorUtility.SetDirty(clip);

        var root = PrefabUtility.LoadPrefabContents(Prefab);
        var sr = root.GetComponent<SpriteRenderer>();
        if (sr != null) sr.sprite = sprites[0];
        PrefabUtility.SaveAsPrefabAsset(root, Prefab);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Bubbles] Đã đổi prefab bubbles sang bubbles-clear ({sprites.Length} frame).");
    }
}
