using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// [Tầng 5] Thay đồ trang trí vẽ góc nhìn từ trên xuống (Props_Decor: thùng gỗ, thùng tròn, xe đẩy, ván) bằng bộ vẽ góc ngang F5_Prop_*.
///  - Tìm mọi SpriteRenderer trong FifthFloorScene dùng sprite cũ. Object cũ chỉ bị TẮT; bản mới là object anh em tên "<tên cũ>_side".
///  - Bản mới giữ đáy-giữa và chiều lật của bản cũ, dùng đúng mật độ pixel của tile (PPU 16, scale 1), cùng material/sorting với bản cũ.
/// Menu: F5 Đồ góc ngang - Dùng bộ mới / F5 Đồ góc ngang - Về bộ cũ. Chạy lại được.
public static class F5SideProps
{
    const string SceneName = "FifthFloorScene";
    const string Dir = "Assets/Resouces/F5_Props/";
    const float PPU = 16f;
    const string Suffix = "_side";

    static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "f5_crate", "F5_Prop_Crate" }, { "f5_crateStack", "F5_Prop_CrateStack" },
        { "f5_barrel", "F5_Prop_Barrel" }, { "f5_barrel2", "F5_Prop_BarrelStack" },
        { "f5_cart", "F5_Prop_Cart" }, { "f5_plank", "F5_Prop_Planks" },
    };
    const string Broken = "F5_Prop_CrateBroken";   // cứ 3 thùng đơn thì 1 thùng vỡ cho đỡ lặp

    [MenuItem("Tools/Culinaria/F5 Đồ góc ngang - Dùng bộ mới")]
    public static void UseNew() => Run(true);
    [MenuItem("Tools/Culinaria/F5 Đồ góc ngang - Về bộ cũ")]
    public static void UseOld() => Run(false);

    static void Run(bool useNew)
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F5Props] Mở FifthFloorScene trước"); return; }
        var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpriteRenderer>(true)).ToList();

        // Xóa bản mới cũ (chạy lại được)
        foreach (var r in all.Where(r => r != null && r.name.EndsWith(Suffix) && r.sprite != null && r.sprite.name.StartsWith("F5_Prop_")).ToList())
            Object.DestroyImmediate(r.gameObject);

        var olds = all.Where(r => r != null && r.sprite != null && Map.ContainsKey(r.sprite.name))
                      .OrderBy(r => r.transform.position.y).ThenBy(r => r.transform.position.x).ToList();
        var sprites = Map.Values.Append(Broken).Distinct().ToDictionary(n => n, Load);
        if (useNew && sprites.Values.Any(s => s == null)) { Debug.LogError("[F5Props] Thiếu ảnh trong " + Dir); return; }

        var count = new Dictionary<string, int>(); int nCrate = 0;
        foreach (var o in olds)
        {
            o.gameObject.SetActive(true);                 // tắt thì bounds = 0
            var b = o.bounds;
            o.gameObject.SetActive(!useNew);
            if (!useNew) continue;

            string n = Map[o.sprite.name];
            if (n == "F5_Prop_Crate" && nCrate++ % 3 == 2) n = Broken;
            var sp = sprites[n];
            bool flip = o.flipX ^ (o.transform.lossyScale.x < 0);

            var go = new GameObject(o.name + Suffix);
            go.transform.SetParent(o.transform.parent, false);
            go.transform.SetSiblingIndex(o.transform.GetSiblingIndex() + 1);
            var ls = o.transform.parent != null ? o.transform.parent.lossyScale : Vector3.one;
            go.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1);
            go.transform.position = new Vector3(b.center.x, b.min.y, o.transform.position.z);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp; sr.flipX = flip; sr.sharedMaterial = o.sharedMaterial; sr.color = Color.white;
            sr.sortingLayerID = o.sortingLayerID; sr.sortingOrder = o.sortingOrder;
            count[n] = count.TryGetValue(n, out var c) ? c + 1 : 1;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[F5Props] {(useNew ? "Dùng bộ góc ngang" : "Về bộ cũ")}: {olds.Count} món. " +
                  string.Join(", ", olds.GroupBy(r => r.sprite.name).Select(g => g.Key + "=" + g.Count())) +
                  (useNew ? " → " + string.Join(", ", count.Select(kv => kv.Key + "=" + kv.Value)) : "") + ". Chưa lưu scene.");
    }

    static Sprite Load(string n)
    {
        string path = Dir + n + ".png";
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return null;
        var set = new TextureImporterSettings(); ti.ReadTextureSettings(set);
        if (set.textureType != TextureImporterType.Sprite || set.spritePixelsPerUnit != PPU || set.filterMode != FilterMode.Point || set.spriteAlignment != (int)SpriteAlignment.BottomCenter)
        {
            set.textureType = TextureImporterType.Sprite; set.spriteMode = (int)SpriteImportMode.Single; set.spritePixelsPerUnit = PPU;
            set.filterMode = FilterMode.Point; set.mipmapEnabled = false; set.alphaIsTransparency = true; set.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            ti.SetTextureSettings(set); ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
