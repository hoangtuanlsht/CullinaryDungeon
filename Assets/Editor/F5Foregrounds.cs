using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// [Tầng 5] Parallax lớp TRƯỚC (đè lên tileset): dải bóng đen treo từ trần (Top) và mọc từ sàn (Bottom) theo từng khu.
///  - Root riêng "______Foreground_F5_____", mỗi phòng một "FG_F5_Rxx". Không đụng phòng, RoomGlow, camera, nền cũ.
///  - Dải đặt ở z âm (gần camera) nên trượt nhanh hơn tile. Vị trí tính theo vùng camera (CamBounds của vcam phòng):
///    dải trên chạm mép trên khung hình khi camera lên cao nhất, dải dưới chạm mép dưới khi camera xuống thấp nhất.
///    Vì nằm gọn trong vùng nhìn của chính phòng đó nên không cần bật/tắt theo phòng.
///  - Material Sprites-Default (không nhận đèn) để bóng luôn tối. F5 Ánh sáng - Bật Lit không đụng root này.
/// Chạy: Tools > Culinaria > F5 Foreground Parallax. Chạy lại được. Tắt tạm: bỏ tick root. Gỡ: xóa root.
public static class F5Foregrounds
{
    const string SceneName = "FifthFloorScene";
    const string ScenePath = "Assets/Scenes/FifthFloorScene.unity";
    const string RootName = "______Foreground_F5_____";
    const string SrcDir = "Assets/Resouces/F5_Foregrounds/";
    const float PPU = 24f;            // ảnh rộng 500 px → 20,8 ô
    const float D = 18.7f;            // khoảng cách camera
    const float HalfW = 8.9f, HalfH = 5f;   // nửa khung hình ở z = 0

    // ===== Chỉnh ở đây =====
    const float Z = -4f;              // độ sâu (âm = gần camera). Càng âm càng trượt nhanh
    const float TopSize = 1.0f;       // hệ số kích thước hiển thị dải trên (1 = rộng ~20,8 ô trên màn hình)
    const float BottomSize = 0.8f;    // dải dưới nhỏ hơn để ít che nhân vật
    const float BottomSink = 0.3f;    // dải dưới hạ thấp hơn mép khung hình (ô hiển thị), giấu vạch đất
    const float Brightness = 0.85f;   // tô tối thêm
    const int Order = 500;

    /// Phòng → khu. Khu phụ (area) theo khoảng x: dải có tâm nằm trong khoảng thì dùng khu phụ.
    static readonly (string room, string zone, (float x0, float x1, string zone)[] sub)[] Rooms =
    {
        ("F5_R01", "OrcCamp", null), ("F5_R07", "OrcCamp", null),
        ("F5_R10", "UpperStreet", null),
        ("F5_R15", "Market", null),
        ("F5_R16", "LowerStreet", new[] { (216f, 270f, "Cathedral") }),   // thánh đường R20 nằm trong phòng gộp R16
        ("F5_R22", "MazeSewer", null), ("F5_R23", "MazeSewer", null), ("F5_R26", "MazeSewer", null), ("F5_R30", "MazeSewer", null),
        ("F5_R32", "MazeSewer", null), ("F5_R35", "MazeSewer", null), ("F5_R36", "MazeSewer", null), ("F5_R39", "MazeSewer", null), ("F5_R40", "MazeSewer", null),
        ("F5_R24", "Catacomb", null), ("F5_R25", "Catacomb", null), ("F5_R27", "Catacomb", null), ("F5_R28", "Catacomb", null), ("F5_R29", "Catacomb", null),
        ("F5_R31", "Catacomb", null), ("F5_R33", "Catacomb", null), ("F5_R34", "Catacomb", null), ("F5_R37", "Catacomb", null), ("F5_R38", "Catacomb", null),
        ("F5_R41", "Catacomb", null), ("F5_R42", "Catacomb", null),
        ("F5_R43", "Throne", null),
    };

    [MenuItem("Tools/Culinaria/F5 Foreground Parallax")]
    public static void Run()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }

        var log = new List<string>();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
        bool wasActive = old == null || old.activeSelf;
        if (old != null) Object.DestroyImmediate(old);
        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);

        var unlit = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        var layers = SortingLayer.layers;
        // Layer FogOfWar dành cho sương mê cung → không dùng. Ưu tiên layer tên "Fore..." nếu có, không thì Default + order cao.
        var fore = layers.Where(l => l.name.ToLower().Contains("fore")).Select(l => l.name).FirstOrDefault();
        string sortLayer = fore ?? "Default";
        log.Add("Sorting layers: " + string.Join(",", layers.Select(l => l.name)) + " → dùng '" + sortLayer + "'");

        var rooms = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Room>(true)).ToList();
        float k = (D + Z) / D;
        int n = 0;
        foreach (var (roomName, zone, sub) in Rooms)
        {
            var room = rooms.FirstOrDefault(r => r.name == roomName);
            if (room == null) { log.Add("Không thấy " + roomName); continue; }
            var vcam = new SerializedObject(room).FindProperty("vcam").objectReferenceValue as Cinemachine.CinemachineVirtualCamera;
            var conf = vcam != null ? vcam.GetComponent<Cinemachine.CinemachineConfiner2D>() : null;
            var shape = conf != null ? conf.m_BoundingShape2D : null;
            if (shape == null) { log.Add(roomName + ": không có CamBounds"); continue; }
            var b = shape.bounds;

            var fg = new GameObject("FG_" + roomName);
            fg.transform.SetParent(root.transform, false);

            foreach (bool top in new[] { true, false })
            {
                float size = top ? TopSize : BottomSize;
                // Vùng tâm camera theo x, phủ thêm nửa khung hình (đã thu theo k)
                float camX0 = Mathf.Min(b.min.x + HalfW, b.center.x), camX1 = Mathf.Max(b.max.x - HalfW, b.center.x);
                float x0 = camX0 - HalfW * k, x1 = camX1 + HalfW * k;
                var sp0 = Load(zone, top, log); if (sp0 == null) continue;
                float w = sp0.bounds.size.x * size * k;   // bề rộng thế giới một bản
                int cnt = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / w - 0.01f));
                float start = (x0 + x1) / 2f - cnt * w / 2f;
                for (int i = 0; i < cnt; i++)
                {
                    float cx = start + w * (i + 0.5f);
                    string z2 = zone;
                    if (sub != null) foreach (var s in sub) if (cx >= s.x0 && cx < s.x1) z2 = s.zone;
                    var sp = z2 == zone ? sp0 : Load(z2, top, log); if (sp == null) continue;
                    float h = sp.bounds.size.y * size * k;
                    // Giới hạn trên/dưới của vùng camera tại cột x này
                    float camX = Mathf.Clamp(cx, camX0, camX1);
                    if (!Span(shape, camX, b, out float yLo, out float yHi)) { yLo = b.min.y; yHi = b.max.y; }
                    float y = top ? (Mathf.Max(yHi - HalfH, yLo + HalfH) + HalfH * k) - h / 2f
                                  : (Mathf.Min(yLo + HalfH, yHi - HalfH) - HalfH * k - BottomSink * k) + h / 2f;
                    var go = new GameObject($"{(top ? "Top" : "Bottom")}_{z2}_{i}");
                    go.transform.SetParent(fg.transform, false);
                    go.transform.position = new Vector3(cx, y, Z);
                    go.transform.localScale = new Vector3(size * k, size * k, 1);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = sp; sr.flipX = i % 2 == 1;   // lật xen kẽ để mép khớp
                    if (unlit != null) sr.sharedMaterial = unlit;
                    sr.color = new Color(Brightness, Brightness, Brightness, 1);
                    sr.sortingLayerName = sortLayer; sr.sortingOrder = Order + (top ? 1 : 0);
                    n++;
                }
            }
        }
        root.SetActive(wasActive);
        EditorSceneManager.MarkSceneDirty(scene);
        if (opened) { EditorSceneManager.SaveScene(scene); EditorSceneManager.CloseScene(scene, true); log.Add("Đã lưu và đóng FifthFloorScene"); }
        else log.Add("Scene đang mở: chưa lưu, kiểm tra rồi Ctrl+S");
        Debug.Log($"[F5FG] {n} dải, z={Z}, k={k:0.###}. " + string.Join(" | ", log));
    }

    /// Đoạn dọc liên tục của vùng camera tại cột x (quét từ giữa bounds; lấy đoạn dài nhất).
    static bool Span(Collider2D c, float x, Bounds b, out float lo, out float hi)
    {
        lo = hi = 0; float best = -1; bool inside = false; float s = 0;
        for (float y = b.min.y - 0.25f; y <= b.max.y + 0.5f; y += 0.25f)
        {
            bool p = c.OverlapPoint(new Vector2(x, y));
            if (p && !inside) { inside = true; s = y; }
            if (!p && inside) { inside = false; if (y - s > best) { best = y - s; lo = s; hi = y - 0.25f; } }
        }
        return best > 0;
    }

    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    static Sprite Load(string zone, bool top, List<string> log)
    {
        string path = $"{SrcDir}F5_FG_{zone}_{(top ? "Top" : "Bottom")}.png";
        if (cache.TryGetValue(path, out var c) && c != null) return c;
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) { log.Add("Không có " + path); return null; }
        var set = new TextureImporterSettings(); ti.ReadTextureSettings(set);
        if (set.textureType != TextureImporterType.Sprite || set.spritePixelsPerUnit != PPU || set.spriteMode != (int)SpriteImportMode.Single
            || set.filterMode != FilterMode.Point || ti.textureCompression != TextureImporterCompression.Uncompressed)
        {
            set.textureType = TextureImporterType.Sprite; set.spriteMode = (int)SpriteImportMode.Single;
            set.spritePixelsPerUnit = PPU; set.filterMode = FilterMode.Point; set.mipmapEnabled = false;
            set.alphaIsTransparency = true; set.spriteAlignment = (int)SpriteAlignment.Center; set.wrapMode = TextureWrapMode.Clamp;
            ti.SetTextureSettings(set); ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
        }
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        cache[path] = sp; return sp;
    }
}
