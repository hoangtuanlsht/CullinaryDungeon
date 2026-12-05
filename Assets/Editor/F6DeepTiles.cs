using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 6] Đá sâu: chỉ giữ tile gốc ở lớp đất người chơi chạm được, phần đặc bên trong đổi sang tile đá sâu tối.
///  - Độ sâu tính theo số ô tới khoảng trống gần nhất (8 hướng). Khoảng trống = ô không có tile đặc
///    (không khí, dung nham, bậc một chiều đều tính là trống).
///      Sâu 1 (chạm được) : giữ nguyên tile và màu.
///      Sâu 2             : giữ tile, tô tối (lớp chuyển tiếp để không bị gãy cạnh).
///      Sâu ≥ 3           : tile đá sâu F6_DeepRock, tô theo khu (hang đỏ / lâu đài tím) lấy từ ô bề mặt gần nhất.
///  - Chỉ sửa tilemap F6_Ground. Ô đặc của khu ẩn (root ______KhuAn_____) và các khối che lối bí mật
///    (______Hidden_F6_____, nhóm Hidden của khu ẩn) được tính là đặc nhưng không bị sửa.
///  - Không chạy lại builder tầng 6. Chạy lại được (ô sâu 1 không bao giờ bị đổi nên kết quả giống nhau).
///  - Sao lưu scene một lần: Assets/Scenes/Backup/SixthFloorScene_truocDaSau.unity
/// Chạy: Tools > Culinaria > F6 Da Sau (tile ben trong). Hoàn tác: Ctrl+Z ngay sau khi chạy, hoặc mở bản sao lưu.
public static class F6DeepTiles
{
    const string SceneName = "SixthFloorScene";
    const string ScenePath = "Assets/Scenes/SixthFloorScene.unity";
    const string BackupPath = "Assets/Scenes/Backup/SixthFloorScene_truocDaSau.unity";
    const string DeepPng = "Assets/BackGround/SixthFloor/F6_Art/F6_DeepRock.png";
    const string DeepTile = "Assets/BackGround/SixthFloor/F6_Art/Tiles/F6_DeepRock.asset";

    // ===== Chỉnh ở đây =====
    const int KeepDepth = 1;                 // số lớp giữ nguyên tile gốc (1 = chỉ lớp chạm được)
    const float Depth2Dark = 0.55f;          // lớp chuyển tiếp: nhân màu
    static readonly Color CaveTint = new Color(1.00f, 0.92f, 0.90f);
    static readonly Color CastleTint = new Color(0.80f, 0.78f, 1.00f);

    [MenuItem("Tools/Culinaria/F6 Da Sau (tile ben trong)")]
    public static void Run()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        var log = new List<string>();

        var maps = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).ToList();
        var ground = maps.FirstOrDefault(t => t.name == "F6_Ground");
        if (ground == null) { Debug.LogError("[F6Deep] Không thấy tilemap F6_Ground"); return; }
        // Tilemap đặc khác (khu ẩn...): có TilemapCollider2D không phải trigger, không phải bậc một chiều
        var otherSolid = maps.Where(t => t != ground && !t.name.Contains("Platform") && !t.name.Contains("DeadZone")
                                         && t.TryGetComponent<TilemapCollider2D>(out var c) && !c.isTrigger
                                         && !t.TryGetComponent<PlatformEffector2D>(out _)).ToList();
        log.Add("Tilemap đặc khác: " + (otherSolid.Count == 0 ? "không có" : string.Join(", ", otherSolid.Select(t => t.name))));

        var deep = LoadDeepTile(log);
        if (deep == null) { Debug.LogError("[F6Deep] Không tạo được tile đá sâu. " + string.Join(" | ", log)); return; }

        if (!System.IO.File.Exists(BackupPath))
        {
            if (scene.isDirty) EditorSceneManager.SaveScene(scene);
            if (!AssetDatabase.IsValidFolder("Assets/Scenes/Backup")) AssetDatabase.CreateFolder("Assets/Scenes", "Backup");
            AssetDatabase.CopyAsset(scene.path, BackupPath);
            log.Add("Sao lưu: " + BackupPath);
        }

        // Cổng, sàn vỡ, ấn phong… (khối che lối bí mật) tính là ĐẶC để viền sáng không vẽ ra hình lối đi phía sau
        var hiddenCells = new HashSet<Vector3Int>();
        foreach (var r in scene.GetRootGameObjects().Where(g => g.name == "______Hidden_F6_____" || g.name == "______KhuAn_____"))
            foreach (var col in r.GetComponentsInChildren<Collider2D>(true))
            {
                if (col is TilemapCollider2D || col is CompositeCollider2D) continue;
                if (r.name == "______KhuAn_____" && !col.transform.GetComponentsInParent<Transform>(true).Any(t => t.name == "Hidden")) continue;
                var bd = col.bounds;
                for (int x = Mathf.FloorToInt(bd.min.x + 0.01f); x < Mathf.CeilToInt(bd.max.x - 0.01f); x++)
                    for (int y = Mathf.FloorToInt(bd.min.y + 0.01f); y < Mathf.CeilToInt(bd.max.y - 0.01f); y++)
                        hiddenCells.Add(new Vector3Int(x, y, 0));
            }
        log.Add($"{hiddenCells.Count} ô che lối bí mật tính là đặc");

        ground.CompressBounds();
        var bb = ground.cellBounds;
        bool Solid(int x, int y)
        {
            if (x < bb.xMin || x >= bb.xMax || y < bb.yMin || y >= bb.yMax) return true;   // ngoài bản đồ: coi như đặc
            var p = new Vector3Int(x, y, 0);
            if (ground.HasTile(p) || hiddenCells.Contains(p)) return true;
            foreach (var t in otherSolid) if (t.HasTile(p)) return true;
            return false;
        }

        // BFS nhiều nguồn từ lớp bề mặt (ô đặc có ít nhất một ô trống trong 8 ô xung quanh)
        var depth = new Dictionary<Vector3Int, int>();
        var src = new Dictionary<Vector3Int, Vector3Int>();       // ô bề mặt gần nhất (để lấy khu + màu)
        var q = new Queue<Vector3Int>();
        foreach (var p in bb.allPositionsWithin)
        {
            if (!ground.HasTile(p)) continue;
            bool surf = false;
            for (int dx = -1; dx <= 1 && !surf; dx++) for (int dy = -1; dy <= 1 && !surf; dy++)
                if ((dx != 0 || dy != 0) && !Solid(p.x + dx, p.y + dy)) surf = true;
            if (surf) { depth[p] = 1; src[p] = p; q.Enqueue(p); }
        }
        while (q.Count > 0)
        {
            var p = q.Dequeue(); int d = depth[p];
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                var n = new Vector3Int(p.x + dx, p.y + dy, 0);
                if (!ground.HasTile(n) || depth.ContainsKey(n)) continue;
                depth[n] = d + 1; src[n] = src[p]; q.Enqueue(n);
            }
        }

        Undo.RegisterCompleteObjectUndo(ground, "F6 Da Sau");
        int keep = 0, dim = 0, deepN = 0, castle = 0, isolated = 0;
        var deepPos = new List<Vector3Int>(); var deepCol = new List<Color>();
        foreach (var p in bb.allPositionsWithin)
        {
            if (!ground.HasTile(p)) continue;
            if (!depth.TryGetValue(p, out int d)) { isolated++; d = 99; }   // khối kín không chạm khoảng trống nào
            if (d <= KeepDepth) { keep++; continue; }
            var s = src.TryGetValue(p, out var sp) ? sp : p;
            var srcTile = ground.GetTile(s);
            bool isCastle = srcTile != null && srcTile.name.ToLower().Contains("castle");
            var srcCol = ground.GetColor(s);
            if (d == KeepDepth + 1 && ground.GetTile(p) != deep)
            {
                // lớp chuyển tiếp: giữ tile gốc, tô tối theo màu của ô bề mặt gần nhất (không nhân dồn khi chạy lại)
                ground.SetTileFlags(p, TileFlags.None);
                ground.SetColor(p, new Color(srcCol.r * Depth2Dark, srcCol.g * Depth2Dark, srcCol.b * Depth2Dark, 1));
                dim++;
                continue;
            }
            if (d == KeepDepth + 1) { dim++; continue; }   // lần chạy trước đã đổi thành đá sâu ở lớp này: để nguyên
            deepPos.Add(p); deepCol.Add(isCastle ? CastleTint : CaveTint);
            if (isCastle) castle++;
        }
        ground.SetTiles(deepPos.ToArray(), Enumerable.Repeat((TileBase)deep, deepPos.Count).ToArray());
        for (int i = 0; i < deepPos.Count; i++) { ground.SetTileFlags(deepPos[i], TileFlags.None); ground.SetColor(deepPos[i], deepCol[i]); }
        deepN = deepPos.Count;

        EditorSceneManager.MarkSceneDirty(scene);
        if (opened) { EditorSceneManager.SaveScene(scene); EditorSceneManager.CloseScene(scene, true); log.Add("Đã lưu và đóng SixthFloorScene"); }
        else log.Add("Scene đang mở: chưa lưu, kiểm tra rồi Ctrl+S");
        Debug.Log($"[F6Deep] Giữ nguyên {keep} ô bề mặt, tô tối {dim} ô lớp 2, đổi {deepN} ô sang đá sâu ({castle} ô khu lâu đài), {isolated} ô kín hoàn toàn. " + string.Join(" | ", log));
    }

    static Tile LoadDeepTile(List<string> log)
    {
        var ti = AssetImporter.GetAtPath(DeepPng) as TextureImporter;
        if (ti == null) { log.Add("Không có " + DeepPng); return null; }
        var set = new TextureImporterSettings(); ti.ReadTextureSettings(set);
        if (set.textureType != TextureImporterType.Sprite || set.spritePixelsPerUnit != 32 || set.filterMode != FilterMode.Point
            || set.spriteMeshType != SpriteMeshType.FullRect || ti.textureCompression != TextureImporterCompression.Uncompressed)
        {
            set.textureType = TextureImporterType.Sprite; set.spriteMode = (int)SpriteImportMode.Single;
            set.spritePixelsPerUnit = 32; set.filterMode = FilterMode.Point; set.mipmapEnabled = false;
            set.spriteMeshType = SpriteMeshType.FullRect; set.wrapMode = TextureWrapMode.Clamp;
            set.spriteAlignment = (int)SpriteAlignment.Center;
            ti.SetTextureSettings(set); ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
        }
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>(DeepPng);
        var tile = AssetDatabase.LoadAssetAtPath<Tile>(DeepTile);
        if (tile == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/BackGround/SixthFloor/F6_Art/Tiles")) AssetDatabase.CreateFolder("Assets/BackGround/SixthFloor/F6_Art", "Tiles");
            tile = ScriptableObject.CreateInstance<Tile>();
            AssetDatabase.CreateAsset(tile, DeepTile);
        }
        tile.sprite = sp; tile.colliderType = Tile.ColliderType.Grid; tile.color = Color.white;
        EditorUtility.SetDirty(tile); AssetDatabase.SaveAssets();
        return tile;
    }
}
