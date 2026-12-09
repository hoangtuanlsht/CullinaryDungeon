using System.Collections.Generic;
using System.Linq;
using Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// Chia khung phòng ThirdFloorScene (phòng có thể gồm nhiều khung chữ nhật sau khi gộp — xem F3RoomMerge).
///  - Ô của phòng = hợp các con "RoomRect" / "RoomRect_<id>" (BoxCollider2D tắt, chỉ là dữ liệu).
///  - Lối thông = ô viền không bị tile chặn mà ô kề bên ngoài thuộc PHÒNG KHÁC. Ranh giới giữa 2 khung cùng phòng không tính.
///  - Collider gốc của Room = viền ngoài của (ô phòng + dải lấn 3 ô vào phòng kế bên ở mỗi lối thông). "CamBounds" = cùng đa giác.
///  - Mỗi lối thông có 1 EnemyWall (trigger) đúng ranh giới → quái không đi/bay qua chỗ chuyển phòng.
///  - VCam: FramingTransposer damping 0.2, screenY 0.7, ortho 5, priority 0.
///  - Vẽ thêm tile ở chỗ camera nhìn thấy mà chưa có gì; kéo giãn ảnh nền BG_<id> nếu khung còn lỗ.
/// Chạy: Tools > Culinaria > F3 Redivide Room Frames (F3RoomMerge cũng tự gọi). Chạy lại được.
public static class F3RoomFrames
{
    const string SceneName = "ThirdFloorScene";
    const string Prefix = "F3_R";
    const string GateRoot = "______RoomGate_____";
    const string HoleGlowRoot = "______HoleGlow_____";
    const int StripDepth2 = 3;         // lỗ trần/sàn: dải nhận diện lấn sang phòng bên 1,5 ô (đơn vị nửa ô) = đúng nửa chiều cao vệt sáng (giống tầng 4)
    const int StripDepthSide2 = 2;     // cửa ngang/hầm: 1 ô, chuyển phòng ngay sau vệt sáng giữa hầm
    const int StripMargin2 = 1;        // lỗ trần/sàn: nới 0,5 ô mỗi bên = đúng bề rộng vệt sáng
    const int StripMarginSide2 = 2;    // cửa ngang/hầm: 1 ô
    const float CamHalfH = 5f;
    const float CamHalfW = 10f;
    const int RevealRows = 2;          // C.4: lối vào khu bí mật — camera nhích lên được 2 ô
    const int RevealHalfW = 10;        // bề ngang phần nhô phải ≥ khung hình (Confiner2D không vào vùng hẹp hơn khung hình)
    static readonly HashSet<string> SecretRooms = new HashSet<string> { "F3_R08", "F3_R16", "F3_R20" };   // id khung gốc

    /// Khung gốc của 25 RoomDef trong ThirdFloorBuilder (BO = 200). Nhận ra khung theo hình học → đổi tên phòng thoải mái.
    public static readonly Dictionary<RectInt, string> OriginalRects = BuildOriginalRects();
    static Dictionary<RectInt, string> BuildOriginalRects()
    {
        var d = new Dictionary<RectInt, string>();
        void R(string id, int x, int y, int w, int h) => d[new RectInt(x, y, w, h)] = id;
        R("F3_R01", 0, 0, 40, 18); R("F3_R02", 40, 0, 44, 18); R("F3_R03", 4, 18, 24, 38); R("F3_R04", -32, 18, 36, 18);
        R("F3_R05", 28, 18, 36, 18); R("F3_R06", 64, 18, 22, 38); R("F3_R07", 28, 36, 36, 20); R("F3_R08", -30, 36, 8, 32);
        R("F3_R09", 86, 18, 32, 20); R("F3_R10", 118, 18, 34, 20); R("F3_R11", 4, 56, 60, 16); R("F3_R12", 64, 56, 36, 16);
        R("F3_R13", 4, 72, 44, 16); R("F3_R14", 48, 72, 48, 16); R("F3_R15", 96, 72, 48, 16); R("F3_R16", 112, 88, 8, 30);
        R("F3_R17", 144, 72, 24, 22); R("F3_R19", -24, 72, 28, 20);
        for (int k = 0; k < 5; k++) R($"F3_R{21 + k}", 168 + k * 40, 72, 40, 18);
        R("F3_R18", 368, 72, 44, 24); R("F3_R20", 402, 96, 10, 26);
        return d;
    }


    static readonly string[] BlockingMaps = { "F3_Ground", "F3_Ground_KnightDungeon", "F3_DeadZone_Lava" };
    static readonly string[] FillMaps = { "F3_Ground", "F3_Ground_KnightDungeon" };

    [MenuItem("Tools/Culinaria/F3 Redivide Room Frames")]
    public static void Run()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("F3 Room Frames", "Hãy mở ThirdFloorScene trước.", "OK");
            return;
        }
        Apply(scene);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    [MenuItem("Tools/Culinaria/F3 Update Room Colliders (không vẽ tile, không lưu scene)")]
    public static void RunCollidersOnly()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F3Frames] Hãy mở ThirdFloorScene trước."); return; }
        Apply(scene, true);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    class Info
    {
        public Room room;
        public List<(string id, RectInt r)> rects;
        public readonly HashSet<Vector2Int> own = new HashSet<Vector2Int>();     // ô của các khung gốc
        public readonly HashSet<Vector2Int> cells = new HashSet<Vector2Int>();   // + dải lấn
        public readonly HashSet<Vector2Int> camCells = new HashSet<Vector2Int>(); // = cells + phần lộ ở lối bí mật (chỉ CamBounds)
        public readonly List<string> notes = new List<string>();
        public RectInt Main => rects[0].r;
    }

    struct Opening { public char side; public int line, a, b; public Info nb; }

    public static void Apply(Scene scene, bool collidersOnly = false)
    {
        var roots = scene.GetRootGameObjects();
        var maps = roots.SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).ToList();
        var blocking = maps.Where(t => BlockingMaps.Contains(t.name)).ToList();
        var fill = maps.Where(t => FillMaps.Contains(t.name)).ToList();
        if (blocking.Count == 0) { Debug.LogError("[F3Frames] Không tìm thấy tilemap F3_Ground*"); return; }
        bool Blocked(int x, int y) { var p = new Vector3Int(x, y, 0); return blocking.Any(t => t.HasTile(p)); }

        var infos = roots.SelectMany(g => g.GetComponentsInChildren<Room>(true))
            .Where(r => r.name.StartsWith(Prefix)).OrderBy(r => r.name)
            .Select(r =>
            {
                var i = new Info { room = r, rects = RoomRects(r) };
                foreach (var (_, rc) in i.rects)
                    for (int x = rc.xMin; x < rc.xMax; x++) for (int y = rc.yMin; y < rc.yMax; y++) i.own.Add(new Vector2Int(x, y));
                return i;
            }).ToList();
        var owner = new Dictionary<Vector2Int, Info>();
        foreach (var i in infos) foreach (var c in i.own) if (!owner.ContainsKey(c)) owner[c] = i;

        // 1) Mặt nạ ô + tường chặn quái ở lối thông
        var gates = new List<(Vector2 center, Vector2 size, string name)>();
        var secretGates = new HashSet<string>();
        foreach (var i in infos)
        {
            foreach (var oc in i.own) Add2(i.cells, oc);
            foreach (var op in Openings(i, owner, Blocked))
            {
                bool sideOp = op.side == 'L' || op.side == 'R';
                int depth = sideOp ? StripDepthSide2 : StripDepth2, margin = sideOp ? StripMarginSide2 : StripMargin2;
                for (int k = 1; k <= depth; k++)
                    for (int t = 2 * op.a - margin; t <= 2 * op.b + 1 + margin; t++)
                    {
                        var h = op.side == 'L' ? new Vector2Int(2 * op.line - k, t) : op.side == 'R' ? new Vector2Int(2 * op.line + 1 + k, t)
                              : op.side == 'B' ? new Vector2Int(t, 2 * op.line - k) : new Vector2Int(t, 2 * op.line + 1 + k);
                        if (op.nb.own.Contains(new Vector2Int(Mathf.FloorToInt(h.x / 2f), Mathf.FloorToInt(h.y / 2f)))) i.cells.Add(h);
                    }
                i.notes.Add($"{op.side}[{op.a}..{op.b}]→{op.nb.room.name}");
                // mỗi lối thông chỉ tạo 1 tường (từ phía phòng bên trái / bên dưới)
                int len = op.b - op.a + 1;
                if (op.side == 'R') gates.Add((new Vector2(op.line + 1, op.a + len / 2f), new Vector2(0.4f, len), $"Gate_{i.room.name}_{op.nb.room.name}"));
                if (op.side == 'T') gates.Add((new Vector2(op.a + len / 2f, op.line + 1), new Vector2(len, 0.4f), $"Gate_{i.room.name}_{op.nb.room.name}"));
                if (op.side == 'T' && op.nb.rects.Any(rr => SecretRooms.Contains(rr.id)))
                {
                    secretGates.Add($"Gate_{i.room.name}_{op.nb.room.name}");
                    // Đoạn ô liền của hàng viền trên chứa lỗ → phần nhô không thò ra ngoài bề ngang của phòng
                    int mid = (op.a + op.b) / 2, rx0 = mid, rx1 = mid;
                    while (i.own.Contains(new Vector2Int(rx0 - 1, op.line))) rx0--;
                    while (i.own.Contains(new Vector2Int(rx1 + 1, op.line))) rx1++;
                    int w = Mathf.Min(2 * RevealHalfW + 1, rx1 - rx0 + 1);
                    int wx0 = Mathf.Clamp(mid - RevealHalfW, rx0, rx1 + 1 - w);
                    for (int x = wx0; x < wx0 + w; x++)
                        for (int y = op.line + 1; y <= op.line + RevealRows; y++) Add2(i.camCells, new Vector2Int(x, y));
                    i.notes.Add($"lộ {RevealRows} ô x[{wx0}..{wx0 + w - 1}]");
                }
            }
        }

        // 2) Collider + CamBounds + VCam
        foreach (var i in infos)
        {
            var go = i.room.gameObject;
            foreach (Transform ch in go.transform.Cast<Transform>().ToList())
                if (ch.name == "CamBounds" || ch.name.StartsWith("Buffer")) Object.DestroyImmediate(ch.gameObject);

            i.camCells.UnionWith(i.cells);
            var loop = Outline(i.cells);
            var camLoop = Outline(i.camCells);
            var poly = go.GetComponent<PolygonCollider2D>();
            poly.isTrigger = true; poly.offset = Vector2.zero; poly.pathCount = 1;
            poly.SetPath(0, ToWorld(loop, 0f).Select(p => (Vector2)go.transform.InverseTransformPoint(new Vector3(p.x, p.y, 0))).ToArray());

            var cb = new GameObject("CamBounds") { layer = go.layer };
            cb.transform.SetParent(go.transform, false);
            cb.transform.position = Vector3.zero;
            var bounds = cb.AddComponent<PolygonCollider2D>();
            bounds.isTrigger = true; bounds.pathCount = 1;
            bounds.SetPath(0, ToWorld(camLoop, 0f).Select(p => (Vector2)cb.transform.InverseTransformPoint(new Vector3(p.x, p.y, 0))).ToArray());

            var so = new SerializedObject(i.room);
            var vc = so.FindProperty("vcam").objectReferenceValue as CinemachineVirtualCamera;
            if (vc == null) { Debug.LogWarning($"[F3Frames] {go.name}: chưa có vcam"); continue; }
            vc.name = "VCam_" + go.name;
            vc.Priority = 0;
            vc.m_Lens.OrthographicSize = CamHalfH;
            var ft = vc.GetCinemachineComponent<CinemachineFramingTransposer>();
            if (ft != null)
            {
                ft.m_XDamping = 0.2f; ft.m_YDamping = 0.2f;
                ft.m_DeadZoneWidth = 0f; ft.m_DeadZoneHeight = 0f;
                ft.m_ScreenX = 0.5f; ft.m_ScreenY = 0.7f;
                EditorUtility.SetDirty(ft);
            }
            var conf = vc.GetComponent<CinemachineConfiner2D>();
            if (conf == null) conf = vc.gameObject.AddComponent<CinemachineConfiner2D>();
            conf.m_BoundingShape2D = bounds;
            conf.m_Damping = 0f;
            conf.InvalidateCache();
            var c = i.Main.center;
            vc.transform.position = new Vector3(c.x, c.y, vc.transform.position.z);
            EditorUtility.SetDirty(conf); EditorUtility.SetDirty(vc); EditorUtility.SetDirty(poly); EditorUtility.SetDirty(bounds);
        }

        if (collidersOnly)
        {
            Debug.Log($"[F3Frames] Chỉ cập nhật collider + CamBounds cho {infos.Count} phòng (không đụng tường chặn quái, vệt sáng, tile, ảnh nền): {string.Join(" | ", infos.Select(inf => inf.room.name + ": " + string.Join(", ", inf.notes)))}");
            return;
        }

        // 3) Tường chặn quái ở chỗ chuyển phòng (tạo lại mỗi lần)
        var oldGate = roots.FirstOrDefault(g => g.name == GateRoot);
        if (oldGate != null) Object.DestroyImmediate(oldGate);
        var gateRoot = new GameObject(GateRoot);
        SceneManager.MoveGameObjectToScene(gateRoot, scene);
        int barrierLayer = SetupBarrierLayer();
        foreach (var (center, size, name) in gates)
        {
            var g = new GameObject(name) { tag = "EnemyWall" };
            g.transform.SetParent(gateRoot.transform, false);
            g.transform.position = center;
            var bc = g.AddComponent<BoxCollider2D>(); bc.isTrigger = true; bc.size = size;
            g.AddComponent<RoomGate>();
            if (barrierLayer >= 0)
            {
                // Collider đặc chỉ va chạm với layer Enemy: chặn cả quái đang đuổi / bị đánh văng / dơi
                var bar = new GameObject("Barrier") { layer = barrierLayer };
                bar.transform.SetParent(g.transform, false);
                var bb = bar.AddComponent<BoxCollider2D>();
                bb.size = new Vector2(Mathf.Max(size.x, 0.6f), Mathf.Max(size.y, 0.6f));
            }
        }

        // 3b) Vệt sáng ở lỗ trần/sàn, đúng ranh giới 2 phòng (giống vệt sáng giữa hầm ngang của F3RoomMerge)
        roots = scene.GetRootGameObjects();   // GateRoot cũ vừa bị xóa → lấy lại danh sách root
        var oldGlow = roots.FirstOrDefault(g => g.name == HoleGlowRoot);
        if (oldGlow != null) Object.DestroyImmediate(oldGlow);
        var glowRoot = new GameObject(HoleGlowRoot);
        SceneManager.MoveGameObjectToScene(glowRoot, scene);
        var glow = F3RoomMerge.GlowSprite();
        foreach (var (center, size, name) in gates.Where(g => g.size.x > g.size.y))
        {
            var go = new GameObject("Glow" + name.Substring("Gate".Length));
            go.transform.SetParent(glowRoot.transform, false);
            go.transform.position = center;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = glow; sr.color = F3RoomMerge.GlowColor; sr.sortingOrder = -4;
            if (glow != null)
            {
                var s = glow.bounds.size;
                go.transform.localScale = new Vector3((size.x + 1f) / s.x, 3f / s.y, 1f);   // phủ bề ngang lỗ, cao 3 ô (lỗ dày 2 ô)
            }
            var pulse = go.AddComponent<GlowPulse>();
            if (secretGates.Contains(name)) pulse.SetRange(0.04f, 0.12f);   // lối bí mật: chỉ lờ mờ
        }

        // 4) Lấp tile ở những chỗ camera có thể nhìn thấy mà chưa có gì
        var otherRooms = roots.SelectMany(g => g.GetComponentsInChildren<Room>(true))
            .Where(r => !r.name.StartsWith(Prefix) && r.GetComponent<Collider2D>() != null)
            .Select(r => r.GetComponent<Collider2D>().bounds).ToList();
        bool Covered(int x, int y)
        {
            var p = new Vector3Int(x, y, 0);
            if (maps.Any(t => t.HasTile(p))) return true;
            if (owner.ContainsKey(new Vector2Int(x, y))) return true;
            // Phòng khác không thuộc F3_R (khu ẩn F3_KA...): không được lấp tile vào lòng phòng
            return otherRooms.Any(b => x + 0.5f > b.min.x && x + 0.5f < b.max.x && y + 0.5f > b.min.y && y + 0.5f < b.max.y);
        }
        int painted = 0;
        var paintedRooms = new HashSet<string>();
        foreach (var i in infos)
        {
            // camCells tính bằng nửa ô → đổi về ô
            int x0 = Mathf.FloorToInt(i.camCells.Min(p => p.x) / 2f), x1 = Mathf.FloorToInt(i.camCells.Max(p => p.x) / 2f), y0 = Mathf.FloorToInt(i.camCells.Min(p => p.y) / 2f), y1 = Mathf.FloorToInt(i.camCells.Max(p => p.y) / 2f);
            int ex = Mathf.CeilToInt(CamHalfW), ey = Mathf.CeilToInt(CamHalfH) + 1;
            for (int x = x0 - ex; x <= x1 + ex; x++)
                for (int y = y0 - ey; y <= y1 + ey; y++)
                {
                    if (Covered(x, y)) continue;
                    if (CopyNearest(fill, x, y)) { painted++; paintedRooms.Add(i.room.name); }
                }
        }

        FixBackgroundGaps(roots, maps, infos);

        Debug.Log($"[F3Frames] Xong {infos.Count} phòng, {gates.Count} chỗ chuyển phòng. Vẽ thêm {painted} ô tile{(painted > 0 ? " quanh " + string.Join(", ", paintedRooms) : "")}.");
        foreach (var i in infos)
            Debug.Log($"[F3Frames] {i.room.name} [{string.Join("+", i.rects.Select(r => r.id))}]: {string.Join(", ", i.notes)}");
    }

    /// Layer EnemyBarrier chỉ va chạm với Enemy (sửa ma trận va chạm Physics2D của project). -1 nếu chưa có layer.
    static int SetupBarrierLayer()
    {
        int bl = LayerMask.NameToLayer(RoomGate.BarrierLayer), el = LayerMask.NameToLayer("Enemy");
        if (bl < 0 || el < 0) { Debug.LogError($"[F3Frames] Thiếu layer {RoomGate.BarrierLayer} hoặc Enemy → quái vẫn đi qua được chỗ chuyển phòng"); return -1; }
        for (int i = 0; i < 32; i++) Physics2D.IgnoreLayerCollision(bl, i, i != el);
        AssetDatabase.SaveAssets();
        return bl;
    }

    /// Lần đầu (phòng chưa có RoomRect nào): lưu khung chữ nhật hiện tại của collider vào con "RoomRect".
    public static void EnsureRoomRect(Room r)
    {
        if (r.transform.Cast<Transform>().Any(t => t.name.StartsWith("RoomRect"))) return;
        var b = r.GetComponent<Collider2D>().bounds;
        var go = new GameObject("RoomRect") { layer = r.gameObject.layer };
        go.transform.SetParent(r.transform, false);
        go.transform.position = Vector3.zero;
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.offset = b.center; box.size = b.size;
        box.enabled = false;   // chỉ là dữ liệu, không tham gia vật lý
    }

    /// Các khung chữ nhật gốc của phòng; khung của chính phòng đứng đầu.
    public static List<(string id, RectInt r)> RoomRects(Room r)
    {
        EnsureRoomRect(r);
        var list = new List<(string id, RectInt r)>();
        string mainId = null;
        foreach (Transform t in r.transform)
        {
            if (!t.name.StartsWith("RoomRect")) continue;
            var box = t.GetComponent<BoxCollider2D>();
            if (box == null) continue;
            Vector2 min = (Vector2)t.TransformPoint(box.offset) - box.size / 2f;
            var rect = new RectInt(Mathf.RoundToInt(min.x), Mathf.RoundToInt(min.y), Mathf.RoundToInt(box.size.x), Mathf.RoundToInt(box.size.y));
            string id = OriginalRects.TryGetValue(rect, out var oid) ? oid
                      : t.name == "RoomRect" ? r.name : t.name.Substring("RoomRect_".Length);
            list.Add((id, rect));
            if (t.name == "RoomRect") mainId = id;
        }
        return list.OrderBy(p => p.id == mainId ? 0 : 1).ThenBy(p => p.id).ToList();
    }

    /// Lối thông của phòng: ô viền không bị chặn mà ô kề ngoài thuộc phòng khác; gom thành đoạn liền.
    static List<Opening> Openings(Info i, Dictionary<Vector2Int, Info> owner, System.Func<int, int, bool> blocked)
    {
        var raw = new Dictionary<(char side, int line, Info nb), List<int>>();
        var dirs = new[] { ('L', new Vector2Int(-1, 0)), ('R', new Vector2Int(1, 0)), ('B', new Vector2Int(0, -1)), ('T', new Vector2Int(0, 1)) };
        foreach (var c in i.own)
            foreach (var (s, d) in dirs)
            {
                var o = c + d;
                if (i.own.Contains(o) || blocked(c.x, c.y)) continue;
                if (!owner.TryGetValue(o, out var nb) || nb == i) continue;
                bool horiz = s == 'L' || s == 'R';
                var key = (s, horiz ? c.x : c.y, nb);
                if (!raw.TryGetValue(key, out var l)) raw[key] = l = new List<int>();
                l.Add(horiz ? c.y : c.x);
            }
        var res = new List<Opening>();
        foreach (var kv in raw)
        {
            var v = kv.Value.Distinct().OrderBy(z => z).ToList();
            int start = v[0], prev = v[0];
            for (int k = 1; k <= v.Count; k++)
            {
                if (k < v.Count && v[k] == prev + 1) { prev = v[k]; continue; }
                res.Add(new Opening { side = kv.Key.side, line = kv.Key.line, a = start, b = prev, nb = kv.Key.nb });
                if (k < v.Count) { start = prev = v[k]; }
            }
        }
        return res.OrderBy(o => o.side).ThenBy(o => o.a).ToList();
    }

    /// Thêm 1 ô (đơn vị 1) vào tập ô nửa đơn vị (4 ô con).
    static void Add2(HashSet<Vector2Int> set, Vector2Int c)
    {
        for (int dx = 0; dx < 2; dx++) for (int dy = 0; dy < 2; dy++) set.Add(new Vector2Int(2 * c.x + dx, 2 * c.y + dy));
    }

    /// Viền (đơn vị nửa ô, đi ngược chiều kim đồng hồ) → toạ độ thế giới, nới ra ngoài `pad`.
    static Vector2[] ToWorld(List<Vector2Int> loop, float pad)
    {
        var res = new Vector2[loop.Count];
        for (int k = 0; k < loop.Count; k++)
        {
            Vector2 p = loop[(k - 1 + loop.Count) % loop.Count], q = loop[k], n = loop[(k + 1) % loop.Count];
            Vector2 d1 = (q - p).normalized, d2 = (n - q).normalized;
            Vector2 o = new Vector2(d1.y, -d1.x) + new Vector2(d2.y, -d2.x);
            res[k] = q * 0.5f + o * pad;
        }
        return res;
    }

    /// Viền ngoài (ngược chiều kim đồng hồ) của tập ô, đã gộp các điểm thẳng hàng.
    static List<Vector2Int> Outline(HashSet<Vector2Int> cells)
    {
        var next = new Dictionary<Vector2Int, Vector2Int>();
        void E(Vector2Int a, Vector2Int b) => next[a] = b;
        foreach (var c in cells)
        {
            int x = c.x, y = c.y;
            if (!cells.Contains(new Vector2Int(x, y - 1))) E(new Vector2Int(x, y), new Vector2Int(x + 1, y));
            if (!cells.Contains(new Vector2Int(x + 1, y))) E(new Vector2Int(x + 1, y), new Vector2Int(x + 1, y + 1));
            if (!cells.Contains(new Vector2Int(x, y + 1))) E(new Vector2Int(x + 1, y + 1), new Vector2Int(x, y + 1));
            if (!cells.Contains(new Vector2Int(x - 1, y))) E(new Vector2Int(x, y + 1), new Vector2Int(x, y));
        }
        var start = next.Keys.OrderBy(p => p.y).ThenBy(p => p.x).First();
        var loop = new List<Vector2Int> { start };
        var cur = next[start];
        int guard = 0;
        while (cur != start && guard++ < 100000) { loop.Add(cur); cur = next[cur]; }
        if (loop.Count < next.Count) Debug.LogWarning($"[F3Frames] Viền chỉ đi qua {loop.Count}/{next.Count} cạnh — tập ô có lỗ hoặc chạm chéo");
        var outl = new List<Vector2Int>();
        for (int k = 0; k < loop.Count; k++)
        {
            var p = loop[(k - 1 + loop.Count) % loop.Count]; var q = loop[k]; var n = loop[(k + 1) % loop.Count];
            var d1 = q - p; var d2 = n - q;
            if (d1.x * d2.y - d1.y * d2.x != 0) outl.Add(q);
        }
        return outl;
    }

    /// Chép tile (kèm ma trận/màu) từ ô có tile gần nhất theo hàng hoặc cột vào ô (x,y).
    static bool CopyNearest(List<Tilemap> fill, int x, int y)
    {
        for (int d = 1; d <= 40; d++)
            foreach (var p in new[] { new Vector3Int(x + d, y, 0), new Vector3Int(x - d, y, 0), new Vector3Int(x, y + d, 0), new Vector3Int(x, y - d, 0) })
                foreach (var t in fill)
                {
                    var tile = t.GetTile(p);
                    if (tile == null) continue;
                    var q = new Vector3Int(x, y, 0);
                    t.SetTile(q, tile);
                    t.SetTileFlags(q, TileFlags.None);
                    t.SetTransformMatrix(q, t.GetTransformMatrix(p));
                    t.SetColor(q, t.GetColor(p));
                    return true;
                }
        return false;
    }

    /// Ô trong khung không có tile và không có ảnh nền nào che → kéo giãn nhóm ảnh nền BG_<id> của khung đó.
    static void FixBackgroundGaps(GameObject[] roots, List<Tilemap> maps, List<Info> infos)
    {
        var bgRoot = roots.FirstOrDefault(g => g.name == "______BackGround______");
        List<Bounds> BgBounds() => bgRoot == null ? new List<Bounds>()
            : bgRoot.GetComponentsInChildren<SpriteRenderer>(true).Where(s => s.enabled && s.sprite != null).Select(s => s.bounds).ToList();
        var bgs = BgBounds();
        bool Seen(int x, int y)
        {
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                foreach (var t in maps)
                {
                    var q = new Vector3Int(x + dx, y + dy, 0);
                    var tl = t.GetTile(q) as Tile;
                    if (tl == null) { if (dx == 0 && dy == 0 && t.HasTile(q)) return true; continue; }
                    if (tl.sprite == null) { if (dx == 0 && dy == 0) return true; continue; }
                    var m = t.GetTransformMatrix(q);
                    var sb = tl.sprite.bounds;
                    Vector3 cc = t.GetCellCenterWorld(q) + m.MultiplyPoint3x4(sb.center);
                    Vector3 ext = Vector3.Scale(sb.extents, new Vector3(Mathf.Abs(m.lossyScale.x), Mathf.Abs(m.lossyScale.y), 1));
                    if (Mathf.Abs(x + 0.5f - cc.x) <= ext.x + 0.01f && Mathf.Abs(y + 0.5f - cc.y) <= ext.y + 0.01f) return true;
                }
            var c = new Vector3(x + 0.5f, y + 0.5f, 0);
            return bgs.Any(b => c.x >= b.min.x && c.x <= b.max.x && c.y >= b.min.y && c.y <= b.max.y);
        }
        foreach (var i in infos)
            foreach (var (id, r) in i.rects)
            {
                int gaps = 0;
                for (int x = r.xMin; x < r.xMax; x++) for (int y = r.yMin; y < r.yMax; y++) if (!Seen(x, y)) gaps++;
                if (gaps == 0) continue;
                var group = bgRoot != null ? bgRoot.transform.Find("BG_" + id) : null;
                if (group == null) { Debug.LogWarning($"[F3Frames] {id}: {gaps} ô trống (không tile, không nền), không có BG_{id} để kéo giãn"); continue; }
                var srs = group.GetComponentsInChildren<SpriteRenderer>(true);
                var u = srs[0].bounds; foreach (var s in srs) u.Encapsulate(s.bounds);
                float sx = Mathf.Max(1f, r.width / u.size.x), sy = Mathf.Max(1f, r.height / u.size.y);
                float ox = Mathf.Min(u.min.x, r.xMin), oy = Mathf.Min(u.min.y, r.yMin);
                foreach (var s in srs)
                {
                    var t = s.transform; var p = t.position;
                    t.position = new Vector3(ox + (p.x - u.min.x) * sx, oy + (p.y - u.min.y) * sy, p.z);
                    t.localScale = new Vector3(t.localScale.x * sx, t.localScale.y * sy, t.localScale.z);
                    EditorUtility.SetDirty(t);
                }
                bgs = BgBounds();
                int left = 0;
                for (int x = r.xMin; x < r.xMax; x++) for (int y = r.yMin; y < r.yMax; y++) if (!Seen(x, y)) left++;
                Debug.Log($"[F3Frames] {id}: {gaps} ô trống → kéo giãn BG_{id} x{sx:F3} y{sy:F3}, còn {left} ô");
            }
    }
}
