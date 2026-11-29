using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

// Lớp tiền cảnh cho SecondFloorScene_v2, chia 2 loại để không bao giờ "lơ lửng":
//  1) Đồ gắn vào địa hình (viền cỏ trên mặt sàn, dây leo dưới trần, bụi/nấm/cây đứng trên sàn): Z = 0, cùng mặt phẳng tile
//     → không trôi so với tile, chỉ vẽ đè lên nhân vật. Vật đứng lẻ có ForegroundFade (mờ khi nhân vật đi sau).
//  2) Khối parallax thật (Z âm): bóng cỏ dày ở mép DƯỚI và bóng lá/dây leo ở mép TRÊN phòng.
//     Gốc của chúng nằm ngoài mép phòng, tính sao cho dù camera đi tới đâu (Confiner giữ camera trong phòng)
//     cũng không bao giờ thấy gốc, và phần ngọn không bao giờ lấn lên mặt sàn thấp nhất / xuống mép trần cao nhất.
//     → nhìn như cây cỏ rất gần ống kính, trôi nhanh hơn địa hình, không che chỗ đứng hay chỗ nhảy.
// Chạy lại được: xóa "Foreground" cũ của từng phòng rồi đặt lại.
public static class F2Foreground
{
    const string ScenePath = "Assets/Scenes/SecondFloorScene_v2.unity";
    const string Dir = "Assets/BackGround/SecondFloor/Foreground/";
    const float PPU = 80f;
    const int Order = 100;
    const float D = 18.7f, HalfH = 5f;          // khoảng cách camera, nửa chiều cao khung hình ở mặt phẳng tile
    const float ParZ = -3.5f;                    // độ sâu khối parallax
    const float Chunk = 8f;                      // bề rộng mỗi mảnh khối parallax

    static readonly Dictionary<string, (RectInt[] rects, string strips, string[] props)> Spec = new Dictionary<string, (RectInt[], string, string[])>
    {
        { "F2_R01", (new[] { new RectInt(0, -100, 144, 20) }, "GV", new[] { "DeadTree", "Bush", "Mushrooms" }) },
        { "F2_R04", (new[] { new RectInt(108, -80, 24, 40) }, "V", new[] { "Pillar" }) },
        { "F2_R05", (new[] { new RectInt(144, -110, 54, 40) }, "G", new[] { "DeadTree", "Fern" }) },
        { "F2_R06", (new[] { new RectInt(162, -70, 36, 20) }, "V", new[] { "Pillar" }) },
        { "F2_R07", (new[] { new RectInt(198, -100, 54, 20) }, "GV", new[] { "Log", "Mushrooms" }) },
        { "F2_R08", (new[] { new RectInt(216, -80, 24, 40) }, "V", new[] { "RootArch" }) },
        { "F2_R09", (new[] { new RectInt(54, -120, 90, 20) }, "GV", new[] { "Thorns", "Bush" }) },
        { "F2_R10", (new[] { new RectInt(252, -100, 36, 20) }, "V", new[] { "Pillar" }) },
        { "F2_R11", (new[] { new RectInt(288, -110, 54, 40) }, "G", new[] { "DeadTree" }) },
        { "F2_R13", (new[] { new RectInt(144, -130, 54, 20), new RectInt(198, -130, 54, 30) }, "GV", new[] { "Log", "Mushrooms", "Fern" }) },
        { "F2_R14", (new[] { new RectInt(36, -80, 72, 20) }, "V", new[] { "Fern" }) },
        { "F2_R15", (new[] { new RectInt(240, -80, 48, 20) }, "G", new[] { "Mushrooms", "Bush" }) },
        { "F2_R16", (new[] { new RectInt(342, -110, 24, 40) }, "V", new[] { "Thorns" }) },
    };

    static readonly Dictionary<string, float> PropScale = new Dictionary<string, float>
    {
        { "DeadTree", 0.4f }, { "RootArch", 0.5f }, { "Pillar", 0.45f },
        { "Bush", 0.5f }, { "Fern", 0.5f }, { "Mushrooms", 0.45f }, { "Log", 0.5f }, { "Thorns", 0.5f },
    };
    const float FringeScale = 0.5f, VineScale = 0.4f;
    const int MinRun = 6;
    const bool UseAttached = false;   // viền cỏ sát mặt sàn: tắt
    const bool UseVines = true;       // dây leo gắn dưới trần
    const bool UseProps = true;       // vật đứng lẻ có ForegroundFade

    static Tilemap ground, swamp;
    static readonly List<(float x0, float x1, float y)> holes = new List<(float, float, float)>();
    static readonly List<(float x, float y)> doors = new List<(float, float)>();
    static readonly List<Vector3> marks = new List<Vector3>();
    static System.Type fadeType;

    [MenuItem("Tools/Culinaria/F2 Foreground Parallax")]
    static void Run()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = false;
        if (!scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        var sprites = PrepareSprites();
        fadeType = System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("ForegroundFade")).FirstOrDefault(t => t != null);
        var roots = scene.GetRootGameObjects();
        ground = swamp = null;
        foreach (var tm in roots.SelectMany(r => r.GetComponentsInChildren<Tilemap>(true)))
        {
            if (tm.name == "F2_Ground") ground = tm;
            if (tm.name == "F2_Swamp") swamp = tm;
        }
        holes.Clear(); doors.Clear();
        var gateRoot = roots.FirstOrDefault(g => g.name == "______RoomGate_____");
        if (gateRoot != null)
            foreach (Transform t in gateRoot.transform)
            {
                if (!t.name.StartsWith("Gate_")) continue;
                var bc = t.GetComponent<BoxCollider2D>(); if (bc == null) continue;
                Vector2 p = t.position;
                if (bc.size.x > bc.size.y) holes.Add((p.x - bc.size.x / 2f, p.x + bc.size.x / 2f, p.y));
                else doors.Add((p.x, p.y));
            }

        int topLayer = SortingLayer.layers.Last().id;
        var rooms = roots.SelectMany(r => r.GetComponentsInChildren<Room>(true)).ToDictionary(r => r.name, r => r);
        var log = new List<string>();
        foreach (var kv in Spec)
        {
            if (!rooms.TryGetValue(kv.Key, out var room)) { log.Add(kv.Key + ": không thấy phòng"); continue; }
            var bg = new SerializedObject(room).FindProperty("background")?.objectReferenceValue as GameObject;
            Transform parent = bg != null ? bg.transform : room.transform;
            foreach (var old in parent.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Foreground").ToList())
                Undo.DestroyObjectImmediate(old.gameObject);
            var fg = new GameObject("Foreground");
            Undo.RegisterCreatedObjectUndo(fg, "Foreground");
            SceneManager.MoveGameObjectToScene(fg, scene);
            fg.transform.SetParent(parent, false);
            fg.transform.position = Vector3.zero;
            var ls = parent.lossyScale; fg.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f);

            var (rects, strips, props) = kv.Value;
            int nAttach = 0, nPar = 0;
            var flats = new List<(int x0, int x1, int y, RectInt r)>();
            foreach (var r in rects)
            {
                var fl = Runs(r, true);
                flats.AddRange(fl.Select(f => (f.x0, f.x1, f.e, r)));
                if (strips.Contains('G'))
                {
                    if (UseAttached) nAttach += Attached(fg.transform, sprites["GrassTop"], fl, true, topLayer);
                    nPar += ParallaxMass(fg.transform, sprites["GrassStrip"], r, true, topLayer);
                }
                if (strips.Contains('V'))
                {
                    if (UseVines) nAttach += Attached(fg.transform, sprites["VineStrip"], Runs(r, false), false, topLayer);
                    nPar += ParallaxMass(fg.transform, sprites["VineStrip"], r, false, topLayer);
                }
            }
            marks.Clear();
            foreach (var t in roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
                if (System.Text.RegularExpressions.Regex.IsMatch(t.name, "Door|Chest|Checkpoint|TowerItem|Sign|Merchant|NPC|Save", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    marks.Add(t.position);
            if (UseProps) nAttach += PlaceProps(fg.transform, sprites, flats, props, topLayer);
            log.Add($"{kv.Key}: gắn {nAttach}, parallax {nPar}");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[F2FG] " + string.Join(" | ", log));
        if (opened) EditorSceneManager.CloseScene(scene, true);
    }

    static Dictionary<string, Sprite> PrepareSprites()
    {
        var res = new Dictionary<string, Sprite>();
        foreach (var name in PropScale.Keys.Concat(new[] { "GrassStrip", "GrassTop", "VineStrip" }))
        {
            string path = Dir + "F2FG_" + name + ".png";
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { Debug.LogError("[F2FG] thiếu " + path); continue; }
            var pivot = name == "VineStrip" ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
            var st = new TextureImporterSettings();
            imp.ReadTextureSettings(st);
            st.textureType = TextureImporterType.Sprite;
            st.spriteMode = (int)SpriteImportMode.Single;
            st.spriteAlignment = (int)SpriteAlignment.Custom;
            st.spritePivot = pivot;
            st.spritePixelsPerUnit = PPU;
            st.filterMode = FilterMode.Point;
            st.mipmapEnabled = false;
            st.alphaIsTransparency = true;
            st.spriteMeshType = SpriteMeshType.FullRect;
            st.wrapMode = TextureWrapMode.Repeat;
            imp.SetTextureSettings(st);
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.maxTextureSize = 4096;
            imp.SaveAndReimport();
            res[name] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        return res;
    }

    static bool Solid(int x, int y) => ground.HasTile(new Vector3Int(x, y, 0));
    static bool Wet(int x, int y) => swamp != null && swamp.HasTile(new Vector3Int(x, y, 0));

    // sàn thấp nhất hoặc mặt dưới trần cao nhất của cột x (trong hình chữ nhật phòng)
    static bool Edge(int x, RectInt r, bool floor, out int e)
    {
        bool Air(int y) => !Solid(x, y) && !Wet(x, y);
        if (floor)
        {
            for (int y = r.yMin + 1; y < r.yMax - 3; y++)
                if (!Air(y - 1) && Air(y) && Air(y + 1) && Air(y + 2)) { e = y; return true; }
        }
        else
        {
            for (int y = r.yMax - 2; y > r.yMin + 3; y--)
                if (!Air(y + 1) && Air(y) && Air(y - 1) && Air(y - 2)) { e = y + 1; return true; }
        }
        e = 0; return false;
    }

    static List<(int x0, int x1, int e)> Runs(RectInt r, bool floor)
    {
        var col = new Dictionary<int, int>();
        for (int x = r.xMin; x < r.xMax; x++)
            if (Edge(x, r, floor, out var e) && !holes.Any(h => x >= h.x0 - 1.5f && x < h.x1 + 1.5f && Mathf.Abs(h.y - e) < 3f)) col[x] = e;
        var runs = new List<(int x0, int x1, int e)>();
        int? s = null; int se = 0, last = 0;
        for (int x = r.xMin; x <= r.xMax; x++)
        {
            bool has = col.TryGetValue(x, out var e);
            if (s != null && (!has || e != se)) { if (last - s.Value + 1 >= MinRun) runs.Add((s.Value, last, se)); s = null; }
            if (has && s == null) { s = x; se = e; }
            if (has) last = x;
        }
        return runs;
    }

    static SpriteRenderer Put(Transform p, Sprite s, Vector3 pos, float scale, bool flip, int layer, int order, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(p, false);
        go.transform.position = pos;
        go.transform.localScale = new Vector3(scale, scale, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.flipX = flip;
        sr.sortingLayerID = layer; sr.sortingOrder = order;
        return sr;
    }

    // (1) viền cỏ/dây leo gắn đúng mặt sàn/trần, Z = 0
    static int Attached(Transform p, Sprite s, List<(int x0, int x1, int e)> runs, bool grass, int layer)
    {
        if (s == null) return 0;
        float scale = grass ? FringeScale : VineScale;
        float h = s.bounds.size.y * scale;
        int placed = 0;
        foreach (var run in runs)
        {
            float len = run.x1 - run.x0 + 1 - 1f;
            float cx = run.x0 + (run.x1 - run.x0 + 1) / 2f;
            bool wet = grass && Enumerable.Range(run.x0, run.x1 - run.x0 + 1).Any(xx => Enumerable.Range(run.e - 3, 3).Any(yy => Wet(xx, yy)));
            if (wet) continue;
            float y = grass ? run.e + 0.15f - h : run.e;
            var sr = Put(p, s, new Vector3(cx, y, 0f), scale, placed % 2 == 1, layer, Order, (grass ? "Fringe_" : "Vines_") + placed);
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.tileMode = SpriteTileMode.Continuous;
            sr.size = new Vector2(len / scale, s.bounds.size.y);
            placed++;
        }
        return placed;
    }

    // (2) khối parallax ở mép dưới / mép trên phòng, gốc luôn nằm ngoài khung hình
    static int ParallaxMass(Transform p, Sprite s, RectInt r, bool bottom, int layer)
    {
        if (s == null) return 0;
        float depth = D + ParZ, k = D / depth;                 // vật ở Z âm trông to hơn k lần, trôi nhanh hơn k lần
        float camLo = r.yMin + HalfH, camHi = r.yMax - HalfH;  // camera bị Confiner giữ trong phòng
        if (camHi < camLo) camHi = camLo;
        float sh = s.bounds.size.y;
        int placed = 0;
        int n = Mathf.Max(1, Mathf.CeilToInt((r.width + 8f) / Chunk));
        float step = (r.width + 8f) / n;
        for (int i = 0; i < n; i++)
        {
            float x0 = r.xMin - 4f + i * step, x1 = x0 + step;
            // mặt sàn thấp nhất (hoặc trần cao nhất) trong đoạn; cột không có sàn = hố/lỗ → không đặt
            int best = bottom ? int.MaxValue : int.MinValue; bool any = false, gap = false;
            for (int x = Mathf.FloorToInt(Mathf.Max(x0, r.xMin)); x < Mathf.Min(x1, r.xMax); x++)
            {
                if (Edge(x, r, bottom, out var e)) { any = true; best = bottom ? Mathf.Min(best, e) : Mathf.Max(best, e); }
                else gap = true;
            }
            if (!any || gap) continue;
            float edge, anchor, h;
            if (bottom)
            {
                // camera thấp nhất: ngọn (chiếu về mặt phẳng tile) phải thấp hơn mặt sàn 0,3 ô
                edge = camLo + (best - 0.3f - camLo) / k;
                anchor = camLo - HalfH / k - 0.8f;            // dưới mép dưới khung hình → không thấy gốc
                h = edge - anchor;
            }
            else
            {
                // camera cao nhất: chân dây leo phải cao hơn mặt dưới trần 0,3 ô
                edge = camHi + (best + 0.3f - camHi) / k;
                anchor = camHi + HalfH / k + 0.8f;
                h = anchor - edge;
            }
            if (h < 1.5f) continue;
            float scale = Mathf.Clamp(h / sh, 0.3f, 1.2f);
            float y = bottom ? edge - sh * scale : anchor;      // cỏ: pivot đáy; dây leo: pivot đỉnh
            var sr = Put(p, s, new Vector3((x0 + x1) / 2f, y, ParZ), scale, i % 2 == 1, layer, Order + 2, (bottom ? "FarGrass_" : "FarVines_") + placed);
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.tileMode = SpriteTileMode.Continuous;
            sr.size = new Vector2((step + 0.6f) / scale, sh);   // các mảnh cạnh nhau cùng độ sâu nên nối liền trên màn hình
            placed++;
        }
        return placed;
    }

    // vật đứng lẻ: Z = 0 trên đoạn sàn phẳng, xa cửa/hầm/lỗ, mờ khi nhân vật đi sau
    static int PlaceProps(Transform p, Dictionary<string, Sprite> sprites, List<(int x0, int x1, int y, RectInt r)> flats, string[] props, int layer)
    {
        var cands = new List<(float x, float floor)>();
        foreach (var f in flats)
            foreach (int x in Enumerable.Range(f.x0 + 1, 4).Concat(Enumerable.Range(f.x1 - 4, 4)).Where(xx => xx >= f.x0 + 1 && xx <= f.x1 - 1).Distinct())
            {
                if (Enumerable.Range(f.y - 3, 3).Any(yy => Wet(x, yy))) continue;
                if (doors.Any(d => Mathf.Abs(d.x - x) < 10f && d.y > f.r.yMin - 1 && d.y < f.r.yMax + 1)) continue;
                if (marks.Any(m => Mathf.Abs(m.x - x) < 5f && m.y > f.y - 2f && m.y < f.y + 6f)) continue;   // cửa, rương, checkpoint...
                bool leftEnd = x < (f.x0 + f.x1) / 2f;   // chỉ đứng ở góc đoạn sàn, sát chân vách/bậc cao
                if (!(leftEnd ? Solid(f.x0 - 1, f.y) && Solid(f.x0 - 1, f.y + 1) : Solid(f.x1 + 1, f.y) && Solid(f.x1 + 1, f.y + 1))) continue;
                if (holes.Any(h => x > h.x0 - 8f && x < h.x1 + 8f && h.y >= f.r.yMin - 1 && h.y <= f.r.yMax + 1)) continue;
                cands.Add((x + 0.5f, f.y));
            }
        if (cands.Count == 0) return 0;
        float xmin = flats.Min(f => f.r.xMin), xmax = flats.Max(f => f.r.xMax);
        int placed = 0;
        var used = new List<float>();
        foreach (var name in props)
        {
            if (!sprites.TryGetValue(name, out var s) || s == null) continue;
            var best = cands[0]; float bestD = -1f;
            foreach (var c in cands)
            {
                float d = used.Count == 0 ? Mathf.Min(c.x - xmin, xmax - c.x) : used.Min(u => Mathf.Abs(u - c.x));
                if (d > bestD) { bestD = d; best = c; }
            }
            if (used.Count > 0 && bestD < 8f) continue;
            float scale = PropScale[name];
            var sr = Put(p, s, new Vector3(best.x, best.floor - 0.25f, 0f), scale, (placed % 2) == 1, layer, Order + 1, name + "_" + placed);
            if (fadeType != null) sr.gameObject.AddComponent(fadeType);
            used.Add(best.x);
            placed++;
        }
        return placed;
    }
}
