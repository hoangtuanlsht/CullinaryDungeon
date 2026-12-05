using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 5] Đổi tile đất "bên trong khối đặc" (người chơi không chạm tới) sang loại tile tối dần theo độ sâu, kiểu Hollow Knight.
///  - Độ sâu = khoảng cách (8 hướng) tới ô trống gần nhất. Ô trống = không có tile F5_Ground (sàn một chiều cũng tính là trống).
///    Cổng / tường giả / sàn vỡ trong ______Hidden_F5_____ và vùng ngoài tilemap tính là ĐẶC, để không lộ lối bí mật.
///  - Độ sâu 1 (mặt người chơi chạm): GIỮ NGUYÊN.
///  - Trại orc (y ≥ -30, gạch nâu): sâu 2–3 → gạch nâu phẳng không viền sáng (castleB_8..13_30), tối dần; sâu ≥ 4 → đá đen (castleB_24_2…) ánh nâu.
///  - Phần còn lại (gạch đá xanh, vốn đã là ô tối): giữ tile, chỉ tối dần theo độ sâu.
///  - Va chạm không đổi (tile mới cũng là Grid collider, CompositeCollider2D giữ nguyên đường viền).
///  - Lần chạy đầu lưu bản gốc từng ô vào BackupPath; menu "Khôi phục" trả lại đúng tile + màu cũ. Chạy lại được (kết quả như nhau).
public static class F5GroundDepth
{
    const string SceneName = "FifthFloorScene";
    const string ScenePath = "Assets/Scenes/FifthFloorScene.unity";
    const string GroundName = "F5_Ground";
    const string HiddenRoot = "______Hidden_F5_____";
    const string SheetPath = "Assets/Resouces/Tilesets/main_lev_buildB.png";
    const string TileDir = "Assets/BackGround/FifthFloor/F5_Art/Tiles";
    const string BackupPath = "Assets/BackGround/FifthFloor/F5_Art/F5_GroundDepth_Backup.json";

    static readonly string[] OrcMid = { "castleB_8_30", "castleB_9_30", "castleB_10_30", "castleB_11_30", "castleB_12_30", "castleB_13_30" };
    static readonly string[] Deep = { "castleB_24_2", "castleB_24_2", "castleB_23_2", "castleB_25_2", "castleB_18_3" };
    static readonly float[] Shade = { 1f, 1f, 0.8f, 0.6f, 0.45f, 0.35f };   // hệ số sáng theo độ sâu 0..5+ (≥5 dùng phần tử cuối)
    static readonly Color OrcDeepTint = new Color(1f, 0.8f, 0.72f);

    [System.Serializable] class Cell { public int x, y; public string tile; public Color color; }
    [System.Serializable] class Backup { public List<Cell> cells = new List<Cell>(); }

    [MenuItem("Tools/Culinaria/F5 Đất sâu - Áp dụng")]
    public static void Apply() => Run(false);

    [MenuItem("Tools/Culinaria/F5 Đất sâu - Khôi phục như cũ")]
    public static void Revert() => Run(true);

    static void Run(bool revert)
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        var roots = scene.GetRootGameObjects();
        var tm = roots.SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == GroundName);
        if (tm == null) { Debug.LogError("[F5Depth] Không thấy tilemap " + GroundName); return; }

        var backup = LoadBackup();
        var byPos = backup.cells.ToDictionary(c => new Vector2Int(c.x, c.y));
        int changed = 0;

        if (revert)
        {
            foreach (var c in backup.cells)
            {
                var t = AssetDatabase.LoadAssetAtPath<TileBase>(c.tile);
                if (t == null) continue;
                var p = new Vector3Int(c.x, c.y, 0);
                tm.SetTile(p, t); tm.SetColor(p, c.color); changed++;
            }
            Finish(scene, opened, tm, $"[F5Depth] Khôi phục {changed} ô về tile + màu gốc.");
            return;
        }

        // Ô đặc: tile đất + vùng cổng/tường giả/sàn vỡ + ngoài biên tilemap
        tm.CompressBounds();
        var B = tm.cellBounds;
        var extra = new HashSet<Vector2Int>();
        var hidden = roots.FirstOrDefault(g => g.name == HiddenRoot);
        if (hidden != null)
            foreach (var r in hidden.GetComponentsInChildren<Renderer>(true))
            {
                var b = r.bounds;
                for (int x = Mathf.FloorToInt(b.min.x + 0.05f); x < Mathf.CeilToInt(b.max.x - 0.05f); x++)
                    for (int y = Mathf.FloorToInt(b.min.y + 0.05f); y < Mathf.CeilToInt(b.max.y - 0.05f); y++) extra.Add(new Vector2Int(x, y));
            }
        bool Solid(int x, int y) => x < B.xMin || x >= B.xMax || y < B.yMin || y >= B.yMax || tm.HasTile(new Vector3Int(x, y, 0)) || extra.Contains(new Vector2Int(x, y));

        // BFS khoảng cách 8 hướng từ các ô trống
        int W = B.size.x, H = B.size.y;
        var dist = new int[W, H];
        var q = new Queue<Vector2Int>();
        for (int i = 0; i < W; i++) for (int j = 0; j < H; j++)
        {
            int x = i + B.xMin, y = j + B.yMin;
            if (Solid(x, y)) dist[i, j] = int.MaxValue; else { dist[i, j] = 0; q.Enqueue(new Vector2Int(i, j)); }
        }
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
            {
                int ni = c.x + dx, nj = c.y + dy;
                if (ni < 0 || nj < 0 || ni >= W || nj >= H) continue;
                if (dist[ni, nj] > dist[c.x, c.y] + 1) { dist[ni, nj] = dist[c.x, c.y] + 1; q.Enqueue(new Vector2Int(ni, nj)); }
            }
        }

        var sheet = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
        var tileCache = new Dictionary<string, Tile>();
        Tile T(string n)
        {
            if (tileCache.TryGetValue(n, out var t)) return t;
            string p = TileDir + "/T_" + n + ".asset";
            t = AssetDatabase.LoadAssetAtPath<Tile>(p);
            if (t == null)
            {
                if (!sheet.TryGetValue(n, out var s)) { Debug.LogError("[F5Depth] Thiếu sprite " + n); return null; }
                t = ScriptableObject.CreateInstance<Tile>(); t.sprite = s; t.colliderType = Tile.ColliderType.Grid; t.flags = TileFlags.None;
                AssetDatabase.CreateAsset(t, p);
            }
            tileCache[n] = t; return t;
        }

        int nOrc = 0, nShade = 0, keep = 0;
        for (int i = 0; i < W; i++) for (int j = 0; j < H; j++)
        {
            int x = i + B.xMin, y = j + B.yMin;
            var p = new Vector3Int(x, y, 0);
            var cur = tm.GetTile(p);
            if (cur == null) continue;
            int d = dist[i, j] == int.MaxValue ? 99 : dist[i, j];
            if (d <= 1) { keep++; continue; }

            // Bản gốc (lấy từ backup nếu đã chạy trước đó)
            var key = new Vector2Int(x, y);
            if (!byPos.TryGetValue(key, out var orig))
            {
                orig = new Cell { x = x, y = y, tile = AssetDatabase.GetAssetPath(cur), color = tm.GetColor(p) };
                byPos[key] = orig; backup.cells.Add(orig);
            }
            float k = Shade[Mathf.Min(d, Shade.Length - 1)];
            int h = Hash(x, y);
            if (y >= -30)   // trại orc, gạch nâu
            {
                var t = d <= 3 ? T(OrcMid[h % OrcMid.Length]) : T(Deep[h % Deep.Length]);
                if (t == null) continue;
                Color baseC = d <= 3 ? Color.white : OrcDeepTint;
                tm.SetTile(p, t); tm.SetColor(p, Mul(baseC, k)); nOrc++;
            }
            else
            {
                var t0 = AssetDatabase.LoadAssetAtPath<TileBase>(orig.tile);
                if (t0 != null && cur != t0) tm.SetTile(p, t0);
                tm.SetColor(p, Mul(orig.color, k)); nShade++;
            }
            changed++;
        }

        SaveBackup(backup);
        Finish(scene, opened, tm, $"[F5Depth] Giữ {keep} ô mặt tiếp xúc. Đổi {changed} ô bên trong: trại orc {nOrc} (gạch phẳng/đá đen), khu đá {nShade} (tối dần). Ô đặc thêm từ Hidden: {extra.Count}. Bản gốc: {BackupPath} ({backup.cells.Count} ô).");
    }

    static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    static int Hash(int x, int y) { unchecked { int h = x * 73856093 ^ y * 19349663; return h < 0 ? -h : h; } }

    static Backup LoadBackup()
    {
        var full = System.IO.Path.Combine(Application.dataPath, "..", BackupPath);
        if (!System.IO.File.Exists(full)) return new Backup();
        return JsonUtility.FromJson<Backup>(System.IO.File.ReadAllText(full)) ?? new Backup();
    }
    static void SaveBackup(Backup b)
    {
        var full = System.IO.Path.Combine(Application.dataPath, "..", BackupPath);
        System.IO.File.WriteAllText(full, JsonUtility.ToJson(b));
        AssetDatabase.ImportAsset(BackupPath);
    }

    static void Finish(Scene scene, bool opened, Tilemap tm, string msg)
    {
        var comp = tm.GetComponent<CompositeCollider2D>(); if (comp != null) comp.GenerateGeometry();
        EditorSceneManager.MarkSceneDirty(scene);
        if (opened) { EditorSceneManager.SaveScene(scene); EditorSceneManager.CloseScene(scene, true); msg += " Đã lưu và đóng scene."; }
        else msg += " Chưa lưu scene: kiểm tra rồi Ctrl+S.";
        AssetDatabase.SaveAssets();
        Debug.Log(msg);
    }
}
