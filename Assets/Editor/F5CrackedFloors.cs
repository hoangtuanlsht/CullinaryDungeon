using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// [Tầng 5] Thay hình khối xám (F5_Block) của các sàn Ground Pound (BreakableFloor) bằng tile giống hệt tile đất kế bên, có vết nứt.
///  - Mỗi ô của sàn lấy tile + màu của ô đất F5_Ground gần nhất cùng hàng (trái/phải), nên khớp cả vùng gạch nâu lẫn đá và độ tối đất sâu.
///  - Bản nứt sinh tự động từ sprite gốc (đường nứt tối + viền sáng mảnh, vài vết mẻ), lưu ở Assets/Resouces/F5_Cracked/.
///  - Hình mới là con "CrackTiles" của sàn nên bị phá cùng sàn (BreakableFloor.Destroy). SpriteRenderer cũ chỉ bị tắt.
/// Menu: F5 Sàn nứt - Áp dụng / F5 Sàn nứt - Về khối xám. Chạy lại được.
public static class F5CrackedFloors
{
    const string SceneName = "FifthFloorScene";
    const string OutDir = "Assets/Resouces/F5_Cracked";
    const string ChildName = "CrackTiles";

    [MenuItem("Tools/Culinaria/F5 Sàn nứt - Áp dụng")]
    public static void Apply() => Run(true);
    [MenuItem("Tools/Culinaria/F5 Sàn nứt - Về khối xám")]
    public static void Revert() => Run(false);

    static void Run(bool apply)
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F5Crack] Mở FifthFloorScene trước"); return; }
        var roots = scene.GetRootGameObjects();
        var ground = roots.SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F5_Ground");
        var gr = ground != null ? ground.GetComponent<TilemapRenderer>() : null;
        var floors = roots.SelectMany(g => g.GetComponentsInChildren<BreakableFloor>(true)).ToList();
        var log = new List<string>();
        if (!Directory.Exists(OutDir)) Directory.CreateDirectory(OutDir);
        var made = new Dictionary<string, Sprite>();

        foreach (var f in floors)
        {
            var old = f.transform.Find(ChildName); if (old != null) Object.DestroyImmediate(old.gameObject);
            var sr = f.GetComponent<SpriteRenderer>();
            if (!apply) { if (sr) sr.enabled = true; continue; }
            if (ground == null) { log.Add("Không thấy F5_Ground"); break; }

            var col = f.GetComponent<Collider2D>();
            Bounds b = col != null ? col.bounds : sr.bounds;
            if (col != null && !col.enabled) { col.enabled = true; b = col.bounds; col.enabled = false; }
            int x0 = Mathf.FloorToInt(b.min.x + 0.05f), x1 = Mathf.CeilToInt(b.max.x - 0.05f);
            int y0 = Mathf.FloorToInt(b.min.y + 0.05f), y1 = Mathf.CeilToInt(b.max.y - 0.05f);

            var holder = new GameObject(ChildName).transform;
            holder.SetParent(f.transform, false);
            holder.localScale = new Vector3(1f / f.transform.lossyScale.x, 1f / f.transform.lossyScale.y, 1);
            holder.position = new Vector3(0, 0, f.transform.position.z);
            int cells = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    if (!Neighbor(ground, x, y, x0, x1, out var src, out var color)) continue;
                    int v = Mathf.Abs(x * 7 + y * 13) % 3;
                    bool topRow = y == y1 - 1;
                    string key = $"{src.name}_crack{v}{(topRow ? "t" : "")}";
                    if (!made.TryGetValue(key, out var cs)) { cs = MakeCracked(src, key, v, topRow); made[key] = cs; }
                    if (cs == null) continue;
                    var go = new GameObject($"Crack_{x}_{y}");
                    go.transform.SetParent(holder, false);
                    go.transform.position = new Vector3(x + 0.5f, y + 0.5f, f.transform.position.z);
                    var r = go.AddComponent<SpriteRenderer>();
                    r.sprite = cs; r.color = color;
                    if (gr != null) { r.sharedMaterial = gr.sharedMaterial; r.sortingLayerID = gr.sortingLayerID; r.sortingOrder = gr.sortingOrder + 1; }
                    cells++;
                }
            if (sr) sr.enabled = cells == 0;
            log.Add($"{f.name}: {x1 - x0}x{y1 - y0} ô, vẽ {cells}");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"[F5Crack] {(apply ? "Áp dụng" : "Về khối xám")} cho {floors.Count} sàn. " + string.Join(" | ", log) + $" | Sprite nứt mới: {made.Count}. Chưa lưu scene.");
    }

    /// Ô đất gần nhất cùng hàng, ngoài phạm vi sàn (trái trước rồi phải, tối đa 4 ô); không có thì thử hàng trên/dưới.
    static bool Neighbor(Tilemap g, int x, int y, int x0, int x1, out Sprite s, out Color c)
    {
        for (int dy = 0; dy <= 2; dy++)
            foreach (int yy in dy == 0 ? new[] { y } : new[] { y - dy, y + dy })
                for (int d = 1; d <= 4; d++)
                    foreach (int xx in new[] { x0 - d, x1 - 1 + d })
                    {
                        var p = new Vector3Int(xx, yy, 0);
                        if (g.GetTile(p) is Tile t && t.sprite != null) { s = t.sprite; c = g.GetColor(p); return true; }
                    }
        s = null; c = Color.white; return false;
    }

    static readonly Dictionary<string, Texture2D> sheets = new Dictionary<string, Texture2D>();

    static Sprite MakeCracked(Sprite src, string key, int v, bool topRow)
    {
        string path = $"{OutDir}/{key}.png";
        string texPath = AssetDatabase.GetAssetPath(src.texture);
        if (!sheets.TryGetValue(texPath, out var sheet))
        {
            sheet = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            sheet.LoadImage(File.ReadAllBytes(texPath));     // đọc thẳng file, khỏi bật Read/Write
            sheets[texPath] = sheet;
        }
        var rc = src.rect; int w = (int)rc.width, h = (int)rc.height;
        var px = sheet.GetPixels((int)rc.x, (int)rc.y, w, h);
        var rnd = new System.Random(key.GetHashCode());

        Color Dark(Color c) => new Color(c.r * 0.22f, c.g * 0.2f, c.b * 0.2f, c.a);
        Color Lite(Color c) => new Color(Mathf.Min(1, c.r * 1.35f + 0.04f), Mathf.Min(1, c.g * 1.35f + 0.04f), Mathf.Min(1, c.b * 1.35f + 0.04f), c.a);
        void Crack(int cx, int cy, int dirY, int len)
        {
            for (int i = 0; i < len; i++)
            {
                if (cx < 1 || cx >= w - 1 || cy < 0 || cy >= h) break;
                int k = cy * w + cx;
                if (px[k].a > 0.5f)
                {
                    px[k] = Dark(px[k]);
                    if (px[k + 1].a > 0.5f && i % 2 == 0) px[k + 1] = Lite(px[k + 1]);   // mép sáng một bên
                }
                cy += dirY;
                int r = rnd.Next(5); if (r == 0) cx--; else if (r == 1) cx++;
            }
        }
        // Đường nứt chính từ mép trên xuống, lệch theo biến thể; nhánh ngắn; vài vết mẻ
        int sx = w / 4 + (v * w / 4) + rnd.Next(-1, 2);
        Crack(sx, h - 1, -1, h);
        int by = h / 2 + rnd.Next(-3, 3);
        Crack(Mathf.Clamp(sx + (v == 1 ? -1 : 1), 1, w - 2), by, -1, 4 + rnd.Next(3));
        for (int i = 0; i < 2; i++)
        {
            int ex = rnd.Next(2, w - 2), ey = rnd.Next(1, h - 4);
            int k = ey * w + ex; if (px[k].a > 0.5f) px[k] = Dark(px[k]);
        }
        if (topRow)   // mẻ nhỏ trên mặt sàn
        {
            int ex = Mathf.Clamp(sx + 2, 1, w - 2);
            for (int dx = 0; dx < 2; dx++) { int k = (h - 1) * w + ex + dx; if (px[k].a > 0.5f) px[k] = Dark(px[k]); }
        }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = src.pixelsPerUnit * (w / src.rect.width); ti.filterMode = FilterMode.Point;
        ti.mipmapEnabled = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.alphaIsTransparency = true;
        var set = new TextureImporterSettings(); ti.ReadTextureSettings(set); set.spriteAlignment = (int)SpriteAlignment.Center; ti.SetTextureSettings(set);
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
