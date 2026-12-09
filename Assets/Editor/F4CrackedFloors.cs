using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEditor.U2D.Sprites;

/// [Tầng 4] Thay khối màu tím của các sàn Ground Pound (BreakableFloor) bằng ô tile nứt cùng bộ với sàn bên cạnh.
/// Ảnh: F4_CrackedFloor_16px.png (48×48, ô 16px):
///   hàng 0 = mặt sàn hồ (CaveLake 1_0) nứt, 3 ô liền mạch;
///   hàng 1 = mặt sàn Atlantis (1_0) nứt; hàng 2 = thân Atlantis (1_1) nứt; hàng 3 = thân đá hồ (CaveLake 1_1) nứt.
/// Giữ nguyên collider + BreakableFloor trên object gốc, chỉ tắt SpriteRenderer của nó và thêm các ô con "Crack_x_y"
/// — phá sàn là Destroy object gốc nên các ô con mất theo. Chạy lại được.
/// Chạy: Tools > Culinaria > F4 Cracked Floors (sàn Ground Pound).
public static class F4CrackedFloors
{
    const string ScenePath = "Assets/Scenes/FourthFloorScene.unity";
    const string SheetName = "F4_CrackedFloor_16px";

    [MenuItem("Tools/Culinaria/F4 Cracked Floors (sàn Ground Pound)")]
    static void Run()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = false;
        if (!scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        Apply(scene);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (opened) EditorSceneManager.CloseScene(scene, true);
    }

    public static void Apply(Scene scene)
    {
        var guid = AssetDatabase.FindAssets(SheetName + " t:Texture2D").FirstOrDefault();
        if (guid == null) { Debug.LogWarning("[F4Crack] Chưa có " + SheetName + ".png trong project — bỏ qua"); return; }
        string path = AssetDatabase.GUIDToAssetPath(guid);
        var sprites = Slice(path);

        var roots = scene.GetRootGameObjects();
        var groundMap = roots.SelectMany(r => r.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F4_Ground");
        var groundR = groundMap != null ? groundMap.GetComponent<TilemapRenderer>() : null;
        ConvertVerticalFakeWalls(roots);
        int n = 0; var report = new System.Collections.Generic.List<string>();
        foreach (var bf in roots.SelectMany(r => r.GetComponentsInChildren<BreakableFloor>(true)))
        {
            var col = bf.GetComponent<Collider2D>(); var sr = bf.GetComponent<SpriteRenderer>();
            var b = col.bounds;
            int x0 = Mathf.RoundToInt(b.min.x), y0 = Mathf.RoundToInt(b.min.y);
            int w = Mathf.Max(1, Mathf.RoundToInt(b.size.x)), h = Mathf.Max(1, Mathf.RoundToInt(b.size.y));
            bool lake = IsLake(groundMap, x0, y0, w, h);                  // theo bộ tile của ô đất ngay cạnh
            foreach (Transform old in bf.transform.Cast<Transform>().Where(t => t.name.StartsWith("Crack_")).ToList())
                Object.DestroyImmediate(old.gameObject);
            if (sr != null) sr.enabled = false;
            var inv = bf.transform.lossyScale;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sc = w == 1 ? 1 : x == 0 ? 0 : x == w - 1 ? 2 : 1;      // trái / giữa / phải
                    int top = h - 1 - y;                                       // 0 = hàng mặt sàn
                    int sr0 = lake ? (top == 0 ? 0 : 3) : (top == 0 ? 1 : 2);   // hàng 3 = thân đá hồ nứt
                    if (sr0 >= sprites.GetLength(1)) sr0 = lake ? 0 : 1;
                    var sp = sprites[sc, sr0];
                    var go = new GameObject($"Crack_{x}_{y}");
                    go.transform.SetParent(bf.transform, false);
                    go.transform.position = new Vector3(x0 + x + 0.5f, y0 + y + 0.5f, bf.transform.position.z);
                    go.transform.localScale = new Vector3(1f / inv.x, 1f / inv.y, 1f);
                    var r = go.AddComponent<SpriteRenderer>();
                    r.sprite = sp;
                    if (groundR != null) { r.sharedMaterial = groundR.sharedMaterial; r.sortingLayerID = groundR.sortingLayerID; r.sortingOrder = groundR.sortingOrder; }
                    else if (sr != null) { r.sharedMaterial = sr.sharedMaterial; r.sortingLayerID = sr.sortingLayerID; r.sortingOrder = sr.sortingOrder; }
                    n++;
                }
            report.Add($"{bf.name} {w}×{h} ({(lake ? "hồ" : "Atlantis")})");
        }
        Debug.Log($"[F4Crack] {n} ô nứt: " + string.Join(" | ", report));
    }

    /// Tường giả chặn đường ẩn theo chiều dọc (khối nằm ngang 3×2 ở trần/sàn) → sàn Ground Pound.
    /// Tường giả chặn lối ngang (2×3) giữ nguyên để người dùng tự code.
    static void ConvertVerticalFakeWalls(GameObject[] roots)
    {
        var hid = roots.FirstOrDefault(r => r.name == "______Hidden_____");
        if (hid == null) return;
        foreach (Transform t in hid.transform.Cast<Transform>().ToList())
        {
            if (!t.name.StartsWith("FakeWall_") || t.GetComponent<BreakableFloor>() != null) continue;
            var col = t.GetComponent<Collider2D>(); if (col == null) continue;
            var b = col.bounds;
            if (b.size.x <= b.size.y) continue;                                  // khối đứng = chặn lối ngang → bỏ qua
            string id = "F4_" + t.name.Split(' ')[0];                            // vd F4_FakeWall_H1_F4_R01
            var so = new SerializedObject(t.gameObject.AddComponent<BreakableFloor>());
            so.FindProperty("floorId").stringValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            t.name = t.name.Split(' ')[0] + "_BreakableFloor (Ground Pound, từ tường giả)";
            Debug.Log($"[F4Crack] Tường giả dọc → sàn Ground Pound: {t.name} floorId={id}");
        }
    }

    static bool IsLake(Tilemap map, int x0, int y0, int w, int h)
    {
        if (map == null) return false;
        for (int y = y0 - 1; y <= y0 + h; y++)
            foreach (int x in new[] { x0 - 1, x0 + w, x0 - 2, x0 + w + 1 })
            {
                var s = map.GetSprite(new Vector3Int(x, y, 0));
                if (s != null) return s.name.Contains("CaveLake");
            }
        return false;
    }

    /// Cắt ảnh thành lưới ô 16px, PPU 16, Point, qua ISpriteEditorDataProvider để mỗi sprite có ID riêng
    /// (API spritesheet cũ sinh trùng FileId 0). sprites[cột, hàng] với hàng 0 ở trên.
    static Sprite[,] Slice(string path)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.GetSourceTextureWidthAndHeight(out int W, out int H);
        int cols = W / 16, rows = H / 16;
        string nm = System.IO.Path.GetFileNameWithoutExtension(path);
        var factory = new SpriteDataProviderFactories(); factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(ti); dp.InitSpriteEditorDataProvider();
        var cur = dp.GetSpriteRects();
        var want = new System.Collections.Generic.List<string>();
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) want.Add($"{nm}_{c}_{r}");
        bool idsOk = cur.Length == want.Count && cur.Select(x => x.name).SequenceEqual(want)
                     && cur.Select(x => x.spriteID).Distinct().Count() == cur.Length && cur.All(x => !x.spriteID.Empty());
        bool ok = idsOk && ti.spriteImportMode == SpriteImportMode.Multiple && Mathf.Approximately(ti.spritePixelsPerUnit, 16f) && ti.filterMode == FilterMode.Point;
        if (!ok)
        {
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Multiple;
            ti.spritePixelsPerUnit = 16f; ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false; ti.alphaIsTransparency = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapMode = TextureWrapMode.Clamp;
            dp = factory.GetSpriteEditorDataProviderFromObject(ti); dp.InitSpriteEditorDataProvider();
            var oldIds = dp.GetSpriteRects().GroupBy(x => x.name).ToDictionary(g => g.Key, g => g.First().spriteID);
            var used = new System.Collections.Generic.HashSet<GUID>();
            var rects = new System.Collections.Generic.List<SpriteRect>();
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    string n = $"{nm}_{c}_{r}";
                    var id = oldIds.TryGetValue(n, out var g0) && !g0.Empty() && used.Add(g0) ? g0 : GUID.Generate();
                    used.Add(id);
                    rects.Add(new SpriteRect { name = n, rect = new Rect(c * 16, H - (r + 1) * 16, 16, 16), alignment = SpriteAlignment.Center, pivot = new Vector2(0.5f, 0.5f), spriteID = id });
                }
            dp.SetSpriteRects(rects.ToArray());
            var names = dp.GetDataProvider<ISpriteNameFileIdDataProvider>();
            if (names != null) names.SetNameFileIdPairs(rects.Select(x => new SpriteNameFileIdPair(x.name, x.spriteID)));
            dp.Apply();
            ti.SaveAndReimport();
            Debug.Log("[F4Crack] Cắt " + nm + " thành " + rects.Count + " ô (ID riêng từng ô)");
        }
        var all = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(s => s.name);
        var res = new Sprite[cols, rows];
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) all.TryGetValue($"{nm}_{c}_{r}", out res[c, r]);
        return res;
    }
}
