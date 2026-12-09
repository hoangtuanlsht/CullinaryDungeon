using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 6] Parallax lớp TRƯỚC (đè lên tileset), làm theo cách của tầng 3 (F3Foreground):
///  - Mỗi phòng một gốc "FG_F6_Rxx" có ForegroundScreenLock → KHÓA THEO CHIỀU DỌC màn hình: dải trên luôn ở mép trên,
///    khối dưới luôn ở mép dưới, dù camera lên xuống (hết cảnh dải biến mất khi camera xuống thấp, hết lệch bậc giữa các khung).
///    Chiều ngang giữ vị trí thế giới nên vẫn trôi nhanh hơn tile khi camera đi ngang.
///  - Gốc là con của nhóm nền phòng (Room.background) → bật/tắt cùng nền, phòng bên không lấn sang.
///  - Kiểu Strip: dải trên LIÊN TỤC suốt bề ngang phòng (ảnh kế tiếp lật ngang, mép khớp) + khối góc dưới CHỈ ở hai đầu phòng
///    (mép ngoài nằm ngoài màn hình khi camera ở đầu phòng), không còn các cụm rời rạc giữa phòng.
///    Kiểu Side: khối hai vách (ảnh nguyên khung cắt đôi). Vách có cửa thì bỏ khối ở vách đó.
///  - Material Sprites-Default (không nhận đèn) để bóng luôn tối.
/// Chạy: Tools > Culinaria > F6 Foreground Parallax. Chạy lại được (xóa root cũ ______Foreground_F6_____ nếu còn).
public static class F6Foregrounds
{
    const string SceneName = "SixthFloorScene";
    const string ScenePath = "Assets/Scenes/SixthFloorScene.unity";
    const string OldRootName = "______Foreground_F6_____";
    const string Prefix = "FG_";
    const string SrcDir = "Assets/Resouces/F6_Foregrounds/";
    const float PPU = 94.1f;          // ảnh gốc cao 941 px = đúng 10 ô = một khung hình
    const float D = 18.7f;            // khoảng cách camera
    const float HalfW = 8.9f, HalfH = 5f;   // nửa khung hình ở z = 0

    // ===== Chỉnh ở đây =====
    const float Z = -4f;              // độ sâu (âm = gần camera). Càng âm càng trượt nhanh
    const float TopSize = 1.0f;       // 1 = một bản rộng đúng một khung hình
    const float BottomSize = 0.75f;   // khối góc dưới ở hai đầu phòng
    const float BottomSink = 0.3f;    // khối dưới hạ thấp hơn mép khung hình
    const float TopLift = 0.1f;       // dải trên nâng nhẹ để không hở mép
    const float Over = 1.04f;         // dư ra ngoài mép trái/phải khung hình
    const float Brightness = 0.9f;    // tô tối thêm
    const int Order = 500;

    enum Mode { Strip, Side, None }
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
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[F6FG] Hãy thoát Play Mode trước."); return; }
        var scene = SceneManager.GetSceneByName(SceneName);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }

        var log = new List<string>();
        var oldRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == OldRootName);
        if (oldRoot != null) { Object.DestroyImmediate(oldRoot); log.Add("Đã xóa root cũ " + OldRootName); }

        var unlit = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        var fore = SortingLayer.layers.Where(l => l.name.ToLower().Contains("fore")).Select(l => l.name).FirstOrDefault();
        string sortLayer = fore ?? "Default";
        var ground = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F6_Ground");
        if (ground == null) log.Add("Không thấy tilemap F6_Ground: không kiểm tra được cửa ở vách");

        var rooms = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Room>(true)).ToList();
        float k = (D + Z) / D, vw = HalfW * k, vh = HalfH * k;
        int n = 0;

        foreach (var (roomName, zone, mode) in Rooms)
        {
            var room = rooms.FirstOrDefault(r => r.name == roomName);
            if (room == null) { log.Add("Không thấy " + roomName); continue; }
            var so = new SerializedObject(room);
            var group = so.FindProperty("background").objectReferenceValue as GameObject;
            var vcam = so.FindProperty("vcam").objectReferenceValue as Cinemachine.CinemachineVirtualCamera;
            var shape = vcam != null && vcam.GetComponent<Cinemachine.CinemachineConfiner2D>() is Cinemachine.CinemachineConfiner2D cf ? cf.m_BoundingShape2D : null;
            if (group == null || shape == null) { log.Add(roomName + ": thiếu nhóm nền hoặc CamBounds"); continue; }
            foreach (Transform t in group.transform.Cast<Transform>().ToList()) if (t.name.StartsWith(Prefix)) Object.DestroyImmediate(t.gameObject);
            if (mode == Mode.None) continue;

            var b = shape.bounds;
            float cx0 = b.min.x + HalfW, cx1 = b.max.x - HalfW, cy0 = b.min.y + HalfH, cy1 = b.max.y - HalfH;
            if (cx1 < cx0) cx0 = cx1 = b.center.x;
            if (cy1 < cy0) cy0 = cy1 = b.center.y;
            float refY = cy0;   // xếp mảnh theo camera thấp nhất; lúc chạy ForegroundScreenLock bám theo độ cao camera

            var rootGo = new GameObject(Prefix + roomName);
            rootGo.transform.SetParent(group.transform, false);
            rootGo.transform.position = Vector3.zero;
            var gs = group.transform.lossyScale;
            rootGo.transform.localScale = new Vector3(1f / gs.x, 1f / gs.y, 1f);
            rootGo.AddComponent<ForegroundScreenLock>().SetReference(refY);
            var root = rootGo.transform;

            void Make(string name, Sprite sp, float x, float y, float scale, bool flip, int order)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.position = new Vector3(x, y, Z);
                go.transform.localScale = new Vector3(scale, scale, 1);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sp; sr.flipX = flip;
                if (unlit != null) sr.sharedMaterial = unlit;
                sr.color = new Color(Brightness, Brightness, Brightness, 1);
                sr.sortingLayerName = sortLayer; sr.sortingOrder = order;
                n++;
            }
            bool doorL = HasDoor(ground, b.min.x + 0.6f, b.min.y, b.max.y), doorR = HasDoor(ground, b.max.x - 0.6f, b.min.y, b.max.y);

            if (mode == Mode.Side)
            {
                float s = k * Over;
                foreach (var (file, c0, c1, anchor) in SidePieces[zone])
                {
                    var sp = Load(file, log); if (sp == null) continue;
                    if ((anchor == 'L' && doorL) || (anchor == 'R' && doorR)) { log.Add($"{roomName} vách {anchor}: có cửa → bỏ"); continue; }
                    float camX = anchor == 'L' ? cx0 : anchor == 'R' ? cx1 : (cx0 + cx1) / 2f;
                    float x = camX + ((c0 + c1) / 2f - 836f) / PPU * s;
                    Make($"Side{anchor}_{zone}", sp, x, refY, s, false, Order + 2);
                }
                continue;
            }

            // Dải trên liên tục
            var top = Load($"{zone}_Top", log);
            if (top != null)
            {
                float s = TopSize * k, w = top.bounds.size.x * s, h = top.bounds.size.y * s;
                float x0 = cx0 - vw * Over, x1 = cx1 + vw * Over;
                int cnt = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / w - 0.01f));
                float start = (x0 + x1) / 2f - cnt * w / 2f, y = refY + vh + TopLift * k - h / 2f;
                for (int i = 0; i < cnt; i++) Make($"Top_{zone}_{i}", top, start + w * (i + 0.5f), y, s, i % 2 == 1, Order + 1);
            }
            // Khối góc dưới: chỉ ở hai đầu phòng
            foreach (var (piece, left) in new[] { ("BottomL", true), ("BottomR", false) })
            {
                if ((left && doorL) || (!left && doorR)) { log.Add($"{roomName} góc dưới {(left ? "trái" : "phải")}: vách có cửa → bỏ"); continue; }
                var sp = Load($"{zone}_{piece}", log); if (sp == null) continue;
                float s = BottomSize * k, w = sp.bounds.size.x * s, h = sp.bounds.size.y * s;
                float x = left ? cx0 - vw * Over + w / 2f : cx1 + vw * Over - w / 2f;
                float y = refY - vh - BottomSink * k + h / 2f;
                Make($"{piece}_{zone}", sp, x, y, s, false, Order);
            }
        }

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
