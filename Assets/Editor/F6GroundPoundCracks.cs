using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 6] Sàn nứt Ground Pound: thay khối màu (greybox) bằng đúng tile đất bên cạnh, vẽ thêm vết nứt để người chơi nhận ra.
///  - Tìm mọi BreakableFloor trong SixthFloorScene. Với từng ô của khối, lấy tile + màu của ô F6_Ground gần nhất cùng hàng
///    (trái hoặc phải), ghép thành một ảnh, vẽ vết nứt (đường gãy khúc tối + viền sáng + mảnh vụn), lưu PNG riêng cho khối đó.
///  - Ảnh gắn vào con "CrackVisual" của khối (dùng cùng material, sorting layer với tilemap để nhận đèn như đất thật).
///    SpriteRenderer màu cũ của khối chỉ bị TẮT, không xóa. Collider, BreakableFloor, floorId giữ nguyên;
///    khi bị phá, Destroy(gameObject) xóa luôn ảnh nứt.
///  - Chạy lại được: dựng lại CrackVisual và ảnh mỗi lần. Gỡ: xóa con CrackVisual, bật lại SpriteRenderer của khối.
/// Chạy: Tools > Culinaria > F6 San nut Ground Pound.
public static class F6GroundPoundCracks
{
    const string SceneName = "SixthFloorScene";
    const string ScenePath = "Assets/Scenes/SixthFloorScene.unity";
    const string OutDir = "Assets/BackGround/SixthFloor/F6_Art/GP";
    const int SearchRange = 8;        // tìm tile mẫu trong phạm vi 8 ô hai bên

    [MenuItem("Tools/Culinaria/F6 San nut Ground Pound")]
    public static void Run()
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        var log = new List<string>();

        var roots = scene.GetRootGameObjects();
        var ground = roots.SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F6_Ground");
        if (ground == null) { Debug.LogError("[F6GP] Không thấy tilemap F6_Ground"); return; }
        var groundR = ground.GetComponent<TilemapRenderer>();
        var floors = roots.SelectMany(g => g.GetComponentsInChildren<BreakableFloor>(true)).ToList();
        if (floors.Count == 0) { Debug.Log("[F6GP] Không có BreakableFloor nào trong tầng 6."); return; }
        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/BackGround/SixthFloor/F6_Art", "GP");

        var texCache = new Dictionary<string, Texture2D>();
        foreach (var bf in floors)
        {
            var col = bf.GetComponent<Collider2D>();
            var b = col.bounds;
            int x0 = Mathf.RoundToInt(b.min.x), x1 = Mathf.RoundToInt(b.max.x), y0 = Mathf.RoundToInt(b.min.y), y1 = Mathf.RoundToInt(b.max.y);
            int cols = x1 - x0, rows = y1 - y0;
            if (cols <= 0 || rows <= 0) { log.Add($"{bf.name}: kích thước lạ {cols}×{rows}"); continue; }

            // Mẫu cho từng ô: tile + màu của ô đất gần nhất cùng hàng
            var cells = new (Sprite sp, Color c)[cols, rows];
            int px = 0;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int y = y0 + j, x = x0 + i;
                    (Sprite, Color) pick = (null, Color.white);
                    bool TryAt(int sx)
                    {
                        if (sx >= x0 && sx < x1) return false;
                        var p = new Vector3Int(sx, y, 0);
                        if (ground.GetTile(p) is Tile t && t.sprite != null && !t.name.Contains("DeepRock")) { pick = (t.sprite, ground.GetColor(p)); return true; }
                        return false;
                    }
                    // Ưu tiên ô cách đúng bội số 3 (gạch mặt trên lâu đài lặp theo chu kỳ 3 ô) để hoa văn nối liền, phía gần ô này trước
                    bool leftFirst = i < cols / 2f;
                    for (int k = 1; k <= SearchRange && pick.Item1 == null; k++)
                    {
                        int l = x - 3 * k, r = x + 3 * k;
                        if (leftFirst ? (TryAt(l) || TryAt(r)) : (TryAt(r) || TryAt(l))) break;
                    }
                    for (int d = 1; d <= SearchRange && pick.Item1 == null; d++)
                        if (leftFirst ? (TryAt(x0 - d) || TryAt(x1 - 1 + d)) : (TryAt(x1 - 1 + d) || TryAt(x0 - d))) break;
                    if (pick.Item1 == null) { log.Add($"{bf.name}: ô ({x},{y}) không tìm được tile mẫu"); continue; }
                    cells[i, j] = pick;
                    px = Mathf.Max(px, Mathf.RoundToInt(pick.Item1.rect.width));
                }
            if (px == 0) continue;

            // Ghép ảnh (màu tilemap được nhân sẵn vào điểm ảnh)
            int W = cols * px, H = rows * px;
            var pix = new Color[W * H];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    var (sp, c) = cells[i, j];
                    if (sp == null) continue;
                    var src = Readable(sp.texture, texCache);
                    var r = sp.rect;
                    for (int v = 0; v < px; v++)
                        for (int u = 0; u < px; u++)
                        {
                            int su = Mathf.Min((int)r.x + u * (int)r.width / px, src.width - 1);
                            int sv = Mathf.Min((int)r.y + v * (int)r.height / px, src.height - 1);
                            var s = src.GetPixel(su, sv);
                            pix[(j * px + v) * W + i * px + u] = new Color(s.r * c.r, s.g * c.g, s.b * c.b, s.a * c.a);
                        }
                }

            DrawCracks(pix, W, H, px, bf.name.GetHashCode());

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.SetPixels(pix); tex.Apply();
            string file = $"{OutDir}/{San(bf.name)}_Cracked.png";
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(file);
            var ti = (TextureImporter)AssetImporter.GetAtPath(file);
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = px; ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.alphaIsTransparency = true;
            var set = new TextureImporterSettings(); ti.ReadTextureSettings(set);
            set.spriteMeshType = SpriteMeshType.FullRect; set.spriteAlignment = (int)SpriteAlignment.Center; set.wrapMode = TextureWrapMode.Clamp;
            ti.SetTextureSettings(set); ti.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(file);

            // Gắn ảnh vào khối
            foreach (Transform ch in bf.transform.Cast<Transform>().ToList()) if (ch.name == "CrackVisual") Object.DestroyImmediate(ch.gameObject);
            var vis = new GameObject("CrackVisual");
            vis.transform.SetParent(bf.transform, false);
            vis.transform.position = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, bf.transform.position.z);
            var ls = bf.transform.lossyScale;
            vis.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f);
            var sr = vis.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (groundR != null) { sr.sharedMaterial = groundR.sharedMaterial; sr.sortingLayerID = groundR.sortingLayerID; sr.sortingOrder = groundR.sortingOrder + 1; }
            var oldSr = bf.GetComponent<SpriteRenderer>();
            if (oldSr != null) oldSr.enabled = false;
            log.Add($"{bf.name}: {cols}×{rows} ô, ảnh {file}");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (opened) { EditorSceneManager.SaveScene(scene); EditorSceneManager.CloseScene(scene, true); log.Add("Đã lưu và đóng SixthFloorScene"); }
        else log.Add("Scene đang mở: chưa lưu, kiểm tra rồi Ctrl+S");
        Debug.Log($"[F6GP] {floors.Count} sàn nứt. " + string.Join(" | ", log));
    }

    /// Vết nứt: một đường gãy khúc chạy ngang gần mặt trên (chỗ người chơi đứng) + 2–3 nhánh xuống dưới + vài mảnh vụn.
    static void DrawCracks(Color[] pix, int W, int H, int px, int seed)
    {
        var rnd = new System.Random(seed);
        var dark = new Color(0.06f, 0.04f, 0.05f, 1f);
        var crack = new HashSet<Vector2Int>();

        void Walk(int x, int y, int dxDir, int dyDir, int len, float wander)
        {
            for (int k = 0; k < len; k++)
            {
                if (x < 0 || x >= W || y < 0 || y >= H) return;
                crack.Add(new Vector2Int(x, y));
                if (dxDir != 0) { x += dxDir; if (rnd.NextDouble() < wander) y += rnd.Next(2) == 0 ? -1 : 1; }
                else { y += dyDir; if (rnd.NextDouble() < wander) x += rnd.Next(2) == 0 ? -1 : 1; }
            }
        }

        // Đường chính: ngang, cách mặt trên khoảng 1/3 ô
        int yMain = H - Mathf.Max(3, px / 3);
        Walk(0, yMain, 1, 0, W, 0.45f);
        // Làm dày đường chính (2 điểm ảnh ở phần lớn chiều dài) để nhìn từ khoảng cách camera vẫn thấy
        foreach (var c in crack.ToList()) if (rnd.NextDouble() < 0.7 && c.y + 1 < H) crack.Add(new Vector2Int(c.x, c.y + 1));
        // Nhánh đi xuống từ đường chính
        int branches = 2 + rnd.Next(2);
        for (int n = 0; n < branches; n++)
        {
            int bx = (int)((n + 0.5f + (float)(rnd.NextDouble() - 0.5) * 0.6f) * W / branches);
            int by = crack.Where(c => c.x == bx).Select(c => c.y).DefaultIfEmpty(yMain).Min();
            Walk(bx, by - 1, 0, -1, H / 2 + rnd.Next(H / 3), 0.5f);
        }
        // Nhánh ngắn lên tới mặt trên (để nhìn từ trên thấy rõ chỗ nứt)
        for (int n = 0; n < 2; n++)
        {
            int bx = rnd.Next(px / 2, W - px / 2);
            int by = crack.Where(c => c.x == bx).Select(c => c.y).DefaultIfEmpty(yMain).Max();
            Walk(bx, by + 1, 0, 1, H - by, 0.4f);
        }

        // Vẽ: nét tối, viền sáng phía dưới-phải để tạo độ sâu, giữ alpha của tile
        foreach (var c in crack)
        {
            int i = c.y * W + c.x;
            if (pix[i].a < 0.1f) continue;
            pix[i] = new Color(dark.r, dark.g, dark.b, pix[i].a);
        }
        foreach (var c in crack)
        {
            var h = new Vector2Int(c.x + 1, c.y - 1);
            if (h.x >= W || h.y < 0 || crack.Contains(h)) continue;
            int i = h.y * W + h.x;
            var p = pix[i];
            pix[i] = new Color(Mathf.Min(1, p.r * 1.5f + 0.07f), Mathf.Min(1, p.g * 1.5f + 0.06f), Mathf.Min(1, p.b * 1.5f + 0.06f), p.a);
        }
        // Mảnh vụn rải quanh vết nứt
        var list = crack.ToList();
        for (int n = 0; n < W * H / 60; n++)
        {
            var c = list[rnd.Next(list.Count)];
            int x = c.x + rnd.Next(-2, 3), y = c.y + rnd.Next(-2, 3);
            if (x < 0 || x >= W || y < 0 || y >= H) continue;
            int i = y * W + x;
            if (pix[i].a < 0.1f) continue;
            pix[i] = Color.Lerp(pix[i], dark, 0.6f);
        }
    }

    static Texture2D Readable(Texture2D t, Dictionary<string, Texture2D> cache)
    {
        string path = AssetDatabase.GetAssetPath(t);
        if (cache.TryGetValue(path, out var c)) return c;
        var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        copy.LoadImage(File.ReadAllBytes(path));
        if (copy.width != t.width || copy.height != t.height) Debug.LogWarning($"[F6GP] {path}: ảnh gốc {copy.width}×{copy.height} khác bản import {t.width}×{t.height}");
        cache[path] = copy;
        return copy;
    }

    static string San(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());
}
