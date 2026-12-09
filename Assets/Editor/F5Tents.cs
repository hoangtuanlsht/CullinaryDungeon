using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 5] Thay lều orc tạm (mái hồi nhà f5_gable tô màu da) bằng sprite lều thật F5_Tent_Small / Yurt / Chief.
///  - Tìm mọi "Tent_*" trong ______Art_F5_____/Houses. Mái hồi cũ chỉ bị TẮT (không xóa) để so sánh; lều mới là con "TentSprite".
///  - Tent_R05_32 → lều tù trưởng, các lều khác xen kẽ chữ A / lều tròn. Bề ngang bằng mái hồi cũ, chiều cao theo tỉ lệ ảnh,
///    tự thu nhỏ nếu đụng trần (dò tile F5_Ground phía trên).
///  - Material giống phần Art còn lại (Lit nếu tầng đang bật Lit).
/// Menu: F5 Lều orc - Dùng lều mới / F5 Lều orc - Về mái hồi cũ. Chạy lại được.
public static class F5Tents
{
    const string SceneName = "FifthFloorScene";
    const string ArtRoot = "______Art_F5_____";
    const string Dir = "Assets/Resouces/F5_Tents/";
    const float PPU = 16f;
    const string NewName = "TentSprite";
    const string ChiefTent = "Tent_R05_32";   // lều tù trưởng (giữa trại chính)

    [MenuItem("Tools/Culinaria/F5 Lều orc - Dùng lều mới")]
    public static void UseNew() => Run(true);
    [MenuItem("Tools/Culinaria/F5 Lều orc - Về mái hồi cũ")]
    public static void UseOld() => Run(false);

    static void Run(bool useNew)
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F5Tents] Mở FifthFloorScene trước"); return; }
        var roots = scene.GetRootGameObjects();
        var art = roots.FirstOrDefault(g => g.name == ArtRoot);
        if (art == null) { Debug.LogError("[F5Tents] Không thấy " + ArtRoot); return; }
        var tents = art.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Tent_")).ToList();
        var ground = roots.SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F5_Ground");
        var log = new List<string>();

        var sprites = new[] { "F5_Tent_Small", "F5_Tent_Yurt", "F5_Tent_Chief" }.Select(Load).ToArray();
        if (useNew && sprites.Any(s => s == null)) { Debug.LogError("[F5Tents] Thiếu ảnh lều trong " + Dir); return; }

        var info = tents.OrderBy(t => t.position.y).ThenBy(t => t.position.x).Select(t => (t, gable: t.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r => r.sprite != null && r.sprite.name == "f5_gable"))).Where(x => x.gable != null).ToList();
        int nSmall = 0;
        foreach (var (t, g) in info)
        {
            var old = t.Find(NewName); if (old != null) Object.DestroyImmediate(old.gameObject);
            g.gameObject.SetActive(true);              // renderer tắt thì bounds = 0 → bật để đọc kích thước
            var b = g.bounds;
            g.gameObject.SetActive(!useNew);
            if (!useNew) continue;
 float w = b.size.x, cx = b.center.x, y0 = b.min.y;
            int v = t.name == ChiefTent ? 2 : (nSmall++ % 2 == 0 ? 0 : 1);   // một lều tù trưởng, còn lại xen kẽ chữ A / tròn
            var sp = sprites[v];
            float s = w / sp.bounds.size.x, h = sp.bounds.size.y * s;
            // Khoảng trống phía trên tới trần
            float clear = 99f;
            if (ground != null)
                for (int x = Mathf.FloorToInt(cx - w / 2 + 0.5f); x < Mathf.CeilToInt(cx + w / 2 - 0.5f); x++)
                    for (int y = Mathf.FloorToInt(y0 + 0.5f); y < Mathf.FloorToInt(y0) + 40; y++)
                        if (ground.HasTile(new Vector3Int(x, y, 0))) { clear = Mathf.Min(clear, y - y0); break; }
            if (h > clear - 0.3f) { s *= (clear - 0.3f) / h; h = clear - 0.3f; log.Add($"{t.name}: thu nhỏ vì trần"); }

            var go = new GameObject(NewName);
            go.transform.SetParent(t, false);
            go.transform.localScale = new Vector3(s / t.lossyScale.x, s / t.lossyScale.y, 1);
            go.transform.position = new Vector3(cx - sp.bounds.center.x * s, y0 - sp.bounds.min.y * s, g.transform.position.z);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp; sr.sharedMaterial = g.sharedMaterial; sr.sortingLayerID = g.sortingLayerID; sr.sortingOrder = g.sortingOrder;
            sr.flipX = (Mathf.RoundToInt(cx) % 2) == 1 && v != 2;
            log.Add($"{t.name}: {sp.name} rộng {w:0.#} cao {h:0.#}");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[F5Tents] {(useNew ? "Dùng lều mới" : "Về mái hồi cũ")} cho {info.Count} lều. " + string.Join(" | ", log) + " | Chưa lưu scene.");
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
