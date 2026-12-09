using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// [Tầng 5] Đưa các tòa nhà House_* lên TRƯỚC nhân vật (order in layer cao hơn Player) để che phần bên trong; ForegroundFade làm nhà mờ khi nhân vật đi vào/ra sau.
///  - Giữ thứ tự nội bộ của nhà (ống khói < tường < mái < cửa/cửa sổ).
///  - Đồ gắn mặt ngoài nhà (đuốc, đèn, biển, dây cờ) được nâng lên trên nhà và mờ cùng nhà. Đồ nội thất giữ sau nhà (lộ ra khi nhà mờ).
///  - Order cũ lưu trong BackupPath; menu "Về order cũ" trả lại.
public static class F5HouseOrder
{
    const string SceneName = "FifthFloorScene";
    const string BackupPath = "Assets/BackGround/FifthFloor/F5_Art/F5_HouseOrder_Backup.json";
    const int Gap = 10;   // nhà bắt đầu cao hơn Player bao nhiêu

    [System.Serializable] class Item { public string path; public int order; }
    [System.Serializable] class Backup { public List<Item> items = new List<Item>(); }

    [MenuItem("Tools/Culinaria/F5 Nhà - Đưa lên trước nhân vật")]
    public static void Front()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F5HouseOrder] Mở FifthFloorScene trước"); return; }

        // Order của Player (mở tạm PersistentGameplay nếu cần)
        int playerOrder = 0; string pInfo = "";
        var pg = SceneManager.GetSceneByName("PersistentGameplay"); bool opened = false;
        if (!pg.isLoaded) { pg = EditorSceneManager.OpenScene("Assets/Scenes/PersistentGameplay.unity", OpenSceneMode.Additive); opened = true; }
        var player = pg.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.CompareTag("Player"));
        if (player != null)
        {
            var psr = player.GetComponentsInChildren<SpriteRenderer>(true);
            if (psr.Length > 0) { playerOrder = psr.Max(r => r.sortingOrder); pInfo = string.Join(",", psr.Select(r => $"{r.name}:{r.sortingLayerName}/{r.sortingOrder}")); }
        }
        if (opened) EditorSceneManager.CloseScene(pg, true);
        int baseOrder = playerOrder + Gap;

        var roots = scene.GetRootGameObjects();
        var backup = Load();
        var saved = new HashSet<string>(backup.items.Select(i => i.path));
        void Remember(SpriteRenderer r) { var p = Path(r.transform); if (saved.Add(p)) backup.items.Add(new Item { path = p, order = r.sortingOrder }); }
        int Orig(SpriteRenderer r) { var p = Path(r.transform); var it = backup.items.FirstOrDefault(i => i.path == p); return it != null ? it.order : r.sortingOrder; }

        var houses = roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("House_")).ToList();
        var houseSet = new HashSet<SpriteRenderer>(houses.SelectMany(h => h.GetComponentsInChildren<SpriteRenderer>(true)));
        // Ứng viên đồ trang trí đè lên mặt tiền: SpriteRenderer đang bật trong Art / MapFX, không thuộc nhà, không phải nền/tiền cảnh
        var decor = roots.Where(g => g.name.Contains("Art_F5") || g.name.Contains("Room"))
                         .SelectMany(g => g.GetComponentsInChildren<SpriteRenderer>(false))
                         .Where(r => !houseSet.Contains(r) && Exterior(r.name) && !r.transform.GetComponentsInParent<Transform>(true).Any(p => p.name.StartsWith("Tent_")))
                         .ToList();
        // Đồ đã nâng ở lần chạy trước mà không còn được chọn → trả order cũ (đồ nội thất phải nằm SAU nhà)
        foreach (var r in roots.SelectMany(g => g.GetComponentsInChildren<SpriteRenderer>(true)))
            if (!houseSet.Contains(r) && !Exterior(r.name)) { var p = Path(r.transform); var it = backup.items.FirstOrDefault(i => i.path == p); if (it != null) r.sortingOrder = it.order; }
        int nh = 0, nd = 0; var dlog = new List<string>();
        foreach (var h in houses)
        {
            var srs = h.GetComponentsInChildren<SpriteRenderer>(true);
            var wall = srs.FirstOrDefault(r => r.sprite != null && r.sprite.name.StartsWith("f5_wall"));
            if (wall == null) continue;
            int top = 0;
            foreach (var r in srs) { Remember(r); r.sortingOrder = baseOrder + (Orig(r) + 31); top = Mathf.Max(top, r.sortingOrder); }
            nh++;
            // Khung nhà để tìm đồ nằm trên mặt tiền
            var hb = wall.bounds; foreach (var r in srs) if (r.gameObject.activeInHierarchy) hb.Encapsulate(r.bounds);
            var on = decor.Where(r => { var c = r.bounds.center; return c.x > hb.min.x && c.x < hb.max.x && c.y > hb.min.y && c.y < hb.max.y && Orig(r) < baseOrder; }).ToList();
            foreach (var r in on) { Remember(r); r.sortingOrder = top + 1 + Mathf.Clamp(Orig(r) + 10, 0, 8); nd++; dlog.Add(r.name); }
            // group của ForegroundFade = mọi sprite của nhà + đồ trên mặt tiền
            var ff = wall.GetComponent<ForegroundFade>() ?? wall.gameObject.AddComponent<ForegroundFade>();
            var so = new SerializedObject(ff); var grp = so.FindProperty("group");
            var members = srs.Where(r => r != wall).Concat(on).Distinct().ToArray();
            grp.arraySize = members.Length;
            for (int i = 0; i < members.Length; i++) grp.GetArrayElementAtIndex(i).objectReferenceValue = members[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        Save(backup);
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[F5HouseOrder] Player order {playerOrder} ({pInfo}). Nhà: {nh}, order {baseOrder}..{baseOrder + 3}. Đồ trên mặt tiền nâng lên + mờ cùng nhà: {nd} ({string.Join(",", dlog.GroupBy(x => x).Select(g => g.Key + (g.Count() > 1 ? "x" + g.Count() : "")))}). Chưa lưu scene.");
    }

    [MenuItem("Tools/Culinaria/F5 Nhà - Về order cũ")]
    public static void Back()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F5HouseOrder] Mở FifthFloorScene trước"); return; }
        var b = Load(); var map = b.items.ToDictionary(i => i.path, i => i.order); int n = 0;
        foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpriteRenderer>(true)))
            if (map.TryGetValue(Path(r.transform), out var o)) { r.sortingOrder = o; n++; }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[F5HouseOrder] Trả order cũ cho {n} sprite. (ForegroundFade vẫn giữ, gỡ bằng menu F5 Nhà - Gỡ ForegroundFade). Chưa lưu scene.");
    }

    /// Chỉ đồ gắn ở MẶT NGOÀI nhà mới được nâng lên trước nhà (đuốc, đèn, biển hiệu, dây cờ).
    /// Đồ nội thất (lò sưởi, kệ sách, ghế, chai lọ, rương…) giữ SAU nhà: bị mặt tiền che, nhà mờ đi mới thấy.
    static bool Exterior(string n) { n = n.ToLower(); return n.StartsWith("torch") || n.StartsWith("g_torch") || n.Contains("sign") || n.Contains("lamp") || n.Contains("bunting"); }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name + "#" + t.GetSiblingIndex();
    static string Full => System.IO.Path.Combine(Application.dataPath, "..", BackupPath);
    static Backup Load() => System.IO.File.Exists(Full) ? (JsonUtility.FromJson<Backup>(System.IO.File.ReadAllText(Full)) ?? new Backup()) : new Backup();
    static void Save(Backup b) { System.IO.File.WriteAllText(Full, JsonUtility.ToJson(b, true)); AssetDatabase.ImportAsset(BackupPath); }
}
