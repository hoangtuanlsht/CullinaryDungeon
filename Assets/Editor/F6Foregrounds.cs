using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 6] Parallax lớp TRƯỚC (đè lên tileset). Chép cách làm của F5Foregrounds, thêm kiểu "Side" (khối ở hai vách).
///  - Root riêng "______Foreground_F6_____", mỗi phòng một "FG_F6_Rxx". Không chạy lại builder tầng 6
///    (tránh xoá phần khu ẩn đã đục vào tilemap), không đụng phòng, RoomGlow, camera, nền.
///  - Lớp đặt ở z âm (gần camera) nên trượt nhanh hơn tile. Vị trí tính theo vùng camera (CamBounds của vcam phòng):
///      Strip: dải trên chạm mép trên khung hình khi camera lên cao nhất, dải dưới chạm mép dưới khi camera xuống thấp nhất.
///      Side : khối trái chạm mép trái khung hình khi camera sang trái hết cỡ, khối phải tương tự. Chỉ dùng ở phòng cao 1 hàng
///             (camera không lên xuống) và chỉ ở vách KHÔNG có cửa, để khối không che đường hầm/vệt sáng.
///    Gốc mọi khối luôn nằm ngoài khung hình nên không bao giờ thấy chỗ cắt.
///  - Material Sprites-Default (không nhận đèn) để bóng luôn tối.
/// Chạy: Tools > Culinaria > F6 Foreground Parallax. Chạy lại được. Tắt tạm: bỏ tick root. Gỡ: xóa root.
public static class F6Foregrounds
{
    const string SceneName = "SixthFloorScene";
    const string ScenePath = "Assets/Scenes/SixthFloorScene.unity";
    const string RootName = "______Foreground_F6_____";
    const string SrcDir = "Assets/Resouces/F6_Foregrounds/";
    const float PPU = 94.1f;          // ảnh gốc cao 941 px = đúng 10 ô = một khung hình
    const float D = 18.7f;            // khoảng cách camera
    const float HalfW = 8.9f, HalfH = 5f;   // nửa khung hình ở z = 0
    const int SrcCenterX = 836;       // cột giữa của ảnh gốc 1672 px

    // ===== Chỉnh ở đây =====
    const float Z = -4f;              // độ sâu (âm = gần camera). Càng âm càng trượt nhanh
    const float TopSize = 1.0f;       // 1 = một bản rộng đúng một khung hình
    const float BottomSize = 0.6f;    // dải dưới nhỏ hơn để ít che nhân vật và hố dung nham
    const float BottomSink = 0.3f;    // dải dưới hạ thấp hơn mép khung hình
    const float TopLift = 0.1f;       // dải trên nâng nhẹ để không hở mép
    const float SideOver = 1.04f;     // khối hai vách phóng nhỉnh hơn khung hình để không hở mép
    const float Brightness = 0.9f;    // tô tối thêm
    const int Order = 500;

    enum Mode { Strip, Side }
    /// Phòng camera (sau khi gộp) → khu ảnh + kiểu. F6_R28 (hang rồng, trận trùm cuối) cố ý bỏ trống để không che trận đánh.
    static readonly (string room, string zone, Mode mode)[] Rooms =
    {
        ("F6_R01", "Cave", Mode.Strip), ("F6_R05", "Cave", Mode.Strip), ("F6_R06", "Cave", Mode.Strip),
        ("F6_R10", "Cave", Mode.Strip), ("F6_R11", "Cave", Mode.Side),
        ("F6_R13", "Castle", Mode.Strip), ("F6_R15", "Castle", Mode.Strip), ("F6_R18", "Castle", Mode.Strip),
        ("F6_R20", "Castle", Mode.Strip), ("F6_R22", "Castle", Mode.Side), ("F6_R23", "Castle", Mode.Side),
        ("F6_R25", "Castle", Mode.Strip),
        ("F6_R26", "Cave", Mode.Strip), ("F6_R29", "Dragon", Mode.Side),
    };
    /// Khối hai vách: tên ảnh + cột trái/phải của nó trong ảnh gốc 1672 px + neo (L = vách trái, R = vách phải, M = giữa phòng).
    static readonly Dictionary<string, (string file, int c0, int c1, char anchor)[]> SidePieces = new Dictionary<string, (string, int, int, char)[]>
    {
        { "Cave",   new[] { ("Cave_SideL", 0, 836, 'L'), ("Cave_SideR", 836, 1672, 'R') } },
        { "Castle", new[] { ("Castle_SideL", 0, 836, 'L'), ("Castle_SideR", 836, 1672, 'R') } },
        { "Dragon", new[] { ("Dragon_SideL", 0, 563, 'L'), ("Dragon_SideM", 563, 976, 'M'), ("Dragon_SideR", 976, 1672, 'R') } },
    };

    [MenuItem("Tools/Culinaria/F6 Foreground Parallax")]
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
        var fore = SortingLayer.layers.Where(l => l.name.ToLower().Contains("fore")).Select(l => l.name).FirstOrDefault();
        string sortLayer = fore ?? "Default";
        var ground = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F6_Ground");
        if (ground == null) log.Add("Không thấy tilemap F6_Ground: không kiểm tra được cửa ở vách");

        var rooms = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Room>(true)).ToList();
        float k = (D + Z) / D;
        int n = 0;

        SpriteRenderer Make(Transform parent, string name, Sprite sp, Vector3 pos, float scale, bool flip, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(scale, scale, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp; sr.flipX = flip;
            if (unlit != null) sr.sharedMaterial = unlit;
            sr.color = new Color(Brightness, Brightness, Brightness, 1);
            sr.sortingLayerName = sortLayer; sr.sortingOrder = order;
            n++;
            return sr;
        }

        foreach (var (roomName, zone, mode) in Rooms)
        {
            var room = rooms.FirstOrDefault(r => r.name == roomName);
            if (room == null) { log.Add("Không thấy " + roomName); continue; }
            var vcam = new SerializedObject(room).FindProperty("vcam").objectReferenceValue as Cinemachine.CinemachineVirtualCamera;
            var conf = vcam != null ? vcam.GetComponent<Cinemachine.CinemachineConfiner2D>() : null;
            var shape = conf != null ? conf.m_BoundingShape2D : null;
            if (shape == null) { log.Add(roomName + ": không có CamBounds"); continue; }
            var b = shape.bounds;
            float camX0 = Mathf.Min(b.min.x + HalfW, b.center.x), camX1 = Mathf.Max(b.max.x - HalfW, b.center.x);

            var fg = new GameObject("FG_" + roomName);
            fg.transform.SetParent(root.transform, false);

            if (mode == Mode.Side)
            {
                float s = k * SideOver;
                foreach (var (file, c0, c1, anchor) in SidePieces[zone])
                {
                    var sp = Load(file, log); if (sp == null) continue;
                    float camX = anchor == 'L' ? camX0 : anchor == 'R' ? camX1 : (camX0 + camX1) / 2f;
                    // Đo chiều cao vùng camera ở sát vách (tránh dải lấn ở lỗ trần/sàn giữa phòng làm sai số đo)
                    float wallX = anchor == 'R' ? b.max.x - 0.6f : b.min.x + 0.6f;
                    if (!Span(shape, wallX, b, out float yLo, out float yHi)) { log.Add($"{roomName} {anchor}: không đo được vùng camera"); continue; }
                    if (yHi - yLo > 10.6f) { log.Add($"{roomName} {anchor}: phòng cao hơn 1 hàng → bỏ"); continue; }
                    if (anchor != 'M' && HasDoor(ground, anchor == 'L' ? b.min.x + 0.5f : b.max.x - 0.5f, yLo, yHi)) { log.Add($"{roomName} vách {anchor}: có cửa → bỏ"); continue; }
                    float camY = (yLo + yHi) / 2f;
                    float x = camX + ((c0 + c1) / 2f - SrcCenterX) / PPU * s;
                    Make(fg.transform, $"Side{anchor}_{zone}", sp, new Vector3(x, camY, Z), s, false, Order + 2);
                }
                continue;
            }

            foreach (bool top in new[] { true, false })
            {
                float size = top ? TopSize : BottomSize;
                float x0 = camX0 - HalfW * k, x1 = camX1 + HalfW * k;
                var sp = Load($"{zone}_{(top ? "Top" : "Bottom")}", log); if (sp == null) continue;
                float w = sp.bounds.size.x * size * k;
                int cnt = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / w - 0.01f));
                float start = (x0 + x1) / 2f - cnt * w / 2f;
                for (int i = 0; i < cnt; i++)
                {
                    float cx = start + w * (i + 0.5f);
                    float h = sp.bounds.size.y * size * k;
                    float camX = Mathf.Clamp(cx, camX0, camX1);
                    if (!Span(shape, camX, b, out float yLo, out float yHi)) { yLo = b.min.y; yHi = b.max.y; }
                    float y = top ? (Mathf.Max(yHi - HalfH, yLo + HalfH) + HalfH * k + TopLift * k) - h / 2f
                                  : (Mathf.Min(yLo + HalfH, yHi - HalfH) - HalfH * k - BottomSink * k) + h / 2f;
                    Make(fg.transform, $"{(top ? "Top" : "Bottom")}_{zone}_{i}", sp, new Vector3(cx, y, Z), size * k, i % 2 == 1, Order + (top ? 1 : 0));
                }
            }
        }
        root.SetActive(wasActive);
        EditorSceneManager.MarkSceneDirty(scene);
        if (opened) { EditorSceneManager.SaveScene(scene); EditorSceneManager.CloseScene(scene, true); log.Add("Đã lưu và đóng SixthFloorScene"); }
        else log.Add("Scene đang mở: chưa lưu, kiểm tra rồi Ctrl+S");
        Debug.Log($"[F6FG] {n} khối, z={Z}, k={k:0.###}, sorting '{sortLayer}'. " + string.Join(" | ", log));
    }

    /// Vách ở cột x có lỗ cửa (ô trống) trong khoảng cao [yLo, yHi) không.
    static bool HasDoor(Tilemap ground, float x, float yLo, float yHi)
    {
        if (ground == null) return false;
        int cx = Mathf.FloorToInt(x);
        for (int y = Mathf.CeilToInt(yLo + 0.5f); y < Mathf.FloorToInt(yHi - 0.5f); y++)
            if (!ground.HasTile(new Vector3Int(cx, y, 0))) return true;
        return false;
    }

    /// Đoạn dọc liên tục của vùng camera tại cột x (lấy đoạn dài nhất). Giống F5Foregrounds.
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
    static Sprite Load(string name, List<string> log)
    {
        string path = $"{SrcDir}F6_FG_{name}.png";
        if (cache.TryGetValue(path, out var c) && c != null) return c;
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) { log.Add("Không có " + path); return null; }
        var set = new TextureImporterSettings(); ti.ReadTextureSettings(set);
        if (set.textureType != TextureImporterType.Sprite || !Mathf.Approximately(set.spritePixelsPerUnit, PPU) || set.spriteMode != (int)SpriteImportMode.Single
            || set.filterMode != FilterMode.Point || ti.textureCompression != TextureImporterCompression.Uncompressed || ti.maxTextureSize < 2048)
        {
            set.textureType = TextureImporterType.Sprite; set.spriteMode = (int)SpriteImportMode.Single;
            set.spritePixelsPerUnit = PPU; set.filterMode = FilterMode.Point; set.mipmapEnabled = false;
            set.alphaIsTransparency = true; set.spriteAlignment = (int)SpriteAlignment.Center; set.wrapMode = TextureWrapMode.Clamp;
            ti.SetTextureSettings(set); ti.textureCompression = TextureImporterCompression.Uncompressed; ti.maxTextureSize = 2048; ti.SaveAndReimport();
        }
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        cache[path] = sp; return sp;
    }
}
