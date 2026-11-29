using System.Collections.Generic;
using System.Linq;
using Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Tiền cảnh (đè lên tile, gần camera hơn) cho ThirdFloorScene, kiểu Hollow Knight.
/// Ảnh tiền cảnh đã cắt sẵn: dải trên (Top), khối góc dưới trái/phải (BL/BR), hai cột dọc (L/R) cho giếng hẹp.
///  - Phòng thường: các mảnh nằm dưới một gốc có ForegroundScreenLock → KHÓA THEO CHIỀU DỌC màn hình
///    (dải trên luôn ở mép trên, khối đá luôn ở mép dưới, gốc không bao giờ lộ, luôn nhìn thấy),
///    chiều ngang giữ vị trí thế giới nên trôi nhanh hơn tile khi camera đi ngang.
///      · Dải trên: lặp liên tục theo bề ngang từng khung gốc của phòng.
///      · Khối góc: ở hai đầu phòng (mép ngoài ra ngoài màn hình khi camera ở đầu phòng) + các ụ giữa phòng
///        (ghép BR+BL thành ụ hai sườn tự nhiên, nhỏ hơn) cách nhau khoảng MoundGap.
///  - Giếng hẹp: hai cột dọc sát hai mép màn hình, lặp dọc, KHÔNG khóa (trôi dọc theo parallax).
/// Đặt làm con nhóm nền của phòng (Room.background) → bật/tắt theo phòng. Sorting order trên Player/quái.
/// Chạy lại được. Chạy: Tools > Culinaria > F3 Foreground.
public static class F3Foreground
{
    const string SceneName = "ThirdFloorScene";
    const string Dir = "Assets/BackGround/ThirdFloor/";
    const string Prefix = "FG_";
    const float Z = -5f;            // trước tile 5 đơn vị
    const float ScreenFrac = 0.8f;  // ảnh gốc (đủ khung) cao bằng 80% khung hình ở mặt phẳng tiền cảnh
    const float TopFrac = 0.9f;     // dải trên
    const float MoundFrac = 0.6f;   // ụ giữa phòng nhỏ hơn khối góc
    const bool BottomMasses = false; // tắt khối đá dưới: chỉ giữ dải trần
    const float MoundGap = 30f;     // khoảng cách giữa các ụ (đơn vị thế giới)
    const float Edge = 0.4f;        // dư ra ngoài mép trái/phải khung hình (khối góc, cột giếng)
    const float EdgeV = 0.05f;      // dư theo chiều dọc: đã khóa theo màn hình nên chỉ cần nhỏ
    const float Aspect = 16f / 9f;

    static readonly Dictionary<string, (int h, int w)> Src = new Dictionary<string, (int, int)>
    {
        { "cave", (724, 2172) }, { "lava", (724, 2172) }, { "supply", (724, 2172) }, { "corridor", (724, 2172) },
        { "corridorweb", (724, 2172) }, { "crypt", (941, 1672) }, { "shaft", (1672, 941) },
    };

    // id khung gốc → vùng tiền cảnh. Khung không có trong bảng (phòng boss R18) thì bỏ qua.
    static readonly Dictionary<string, string> Zone = new Dictionary<string, string>
    {
        { "F3_R01", "supply" }, { "F3_R02", "supply" },
        { "F3_R03", "cave" }, { "F3_R04", "cave" }, { "F3_R05", "lava" }, { "F3_R06", "cave" }, { "F3_R07", "cave" },
        { "F3_R08", "cave" }, { "F3_R09", "cave" }, { "F3_R10", "lava" }, { "F3_R11", "cave" }, { "F3_R12", "cave" },
        { "F3_R13", "corridorweb" }, { "F3_R14", "corridorweb" }, { "F3_R15", "corridorweb" },
        { "F3_R16", "shaft" }, { "F3_R17", "corridor" }, { "F3_R19", "crypt" }, { "F3_R20", "shaft" },
        { "F3_R21", "corridor" }, { "F3_R22", "corridor" }, { "F3_R23", "corridor" }, { "F3_R24", "corridor" }, { "F3_R25", "corridor" },
    };

    [MenuItem("Tools/Culinaria/F3 Foreground")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("F3 FG", "Hãy thoát Play Mode trước.", "OK"); return; }
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { EditorUtility.DisplayDialog("F3 FG", "Hãy mở ThirdFloorScene trước.", "OK"); return; }

        foreach (var z in Src.Keys)
            foreach (var k in new[] { "Top", "BL", "BR", "L", "R" }) Import(Dir + $"F3_FG_{z}_{k}.png");

        var player = Object.FindObjectsOfType<Player>(true).FirstOrDefault();
        var psr = player != null ? player.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault() : null;
        int layerId = psr != null ? psr.sortingLayerID : 0;
        int maxOrder = Object.FindObjectsOfType<Character>(true).SelectMany(c => c.GetComponentsInChildren<SpriteRenderer>(true))
            .Where(s => s.sortingLayerID == layerId).Select(s => s.sortingOrder).DefaultIfEmpty(0).Max();
        int order = Mathf.Max(100, maxOrder + 10), baseOrder = order, total = 0;

        var roots = scene.GetRootGameObjects();
        var rooms = roots.SelectMany(g => g.GetComponentsInChildren<Room>(true)).ToList();
        var template = roots.First(g => g.name == "______BackGround______").GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(s => s.sprite != null);

        foreach (var room in rooms)
        {
            var rects = F3RoomFrames.RoomRects(room).Where(r => Zone.ContainsKey(r.id)).ToList();
            var so = new SerializedObject(room);
            var group = so.FindProperty("background").objectReferenceValue as GameObject;
            var vcam = so.FindProperty("vcam").objectReferenceValue as CinemachineVirtualCamera;
            if (group != null) foreach (Transform t in group.transform.Cast<Transform>().ToList()) if (t.name.StartsWith(Prefix)) Object.DestroyImmediate(t.gameObject);
            if (rects.Count == 0) continue;
            if (group == null || vcam == null) { Debug.LogWarning($"[F3FG] {room.name}: chưa có nhóm nền / vcam, bỏ qua"); continue; }

            var ft = vcam.GetCinemachineComponent<CinemachineFramingTransposer>();
            float camDist = ft != null ? ft.m_CameraDistance : 18.7f;
            float halfH = camDist * Mathf.Tan(vcam.m_Lens.FieldOfView * 0.5f * Mathf.Deg2Rad), halfW = halfH * Aspect;
            float k = (camDist + Z) / camDist;
            float vh = halfH * k, vw = halfW * k;
            var b = room.transform.Find("CamBounds").GetComponent<Collider2D>().bounds;
            float cx0 = b.min.x + halfW, cx1 = b.max.x - halfW, cy0 = b.min.y + halfH, cy1 = b.max.y - halfH;
            if (cx1 < cx0) cx0 = cx1 = b.center.x;
            if (cy1 < cy0) cy0 = cy1 = b.center.y;
            float refY = cy0;   // camera khi người chơi đứng sàn (thấp nhất) — vị trí xếp mảnh, runtime bám theo camera

            GameObject MakeRoot(string name, bool locked)
            {
                var r = new GameObject(name);
                r.transform.SetParent(group.transform, false);
                r.transform.position = Vector3.zero;
                var gs = group.transform.lossyScale;
                r.transform.localScale = new Vector3(1f / gs.x, 1f / gs.y, 1f);
                if (locked) r.AddComponent<ForegroundScreenLock>().SetReference(refY);
                return r;
            }
            GameObject lockedRoot = null, shaftRoot = null;
            int n = 0;

            GameObject Put(Transform parent, string zone, string piece, float cx, float cy, float S, bool flipX = false, bool flipY = false)
            {
                var spr = AssetDatabase.LoadAssetAtPath<Sprite>(Dir + $"F3_FG_{zone}_{piece}.png");
                if (spr == null) return null;
                var go = new GameObject($"{piece}_{zone}_{n++}");
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(cx, cy, Z);
                go.transform.localScale = new Vector3(S * spr.pixelsPerUnit, S * spr.pixelsPerUnit, 1f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = spr; sr.flipX = flipX; sr.flipY = flipY;
                if (template != null) sr.sharedMaterial = template.sharedMaterial;
                sr.sortingLayerID = layerId; sr.sortingOrder = order;
                total++;
                return go;
            }
            Vector2 Size(string zone, string piece)
            {
                var spr = AssetDatabase.LoadAssetAtPath<Sprite>(Dir + $"F3_FG_{zone}_{piece}.png");
                return spr == null ? Vector2.zero : new Vector2(spr.rect.width, spr.rect.height);
            }

            // Dải trên: liên tục theo bề ngang từng khung, mép trên ngay trên mép màn hình (khóa dọc)
            foreach (var (id, rc) in rects)
            {
                string zone = Zone[id];
                if (zone == "shaft")
                {
                    if (shaftRoot == null) shaftRoot = MakeRoot(Prefix + "Shaft_" + room.name, false);
                    float S = 2f * vw / Src[zone].w;
                    float camL = Mathf.Clamp(rc.xMin + halfW, cx0, cx1), camR = Mathf.Clamp(rc.xMax - halfW, cx0, cx1);
                    float camTop = Mathf.Clamp(rc.yMax - halfH, cy0, cy1), camBot = Mathf.Clamp(rc.yMin + halfH, cy0, cy1);
                    foreach (var (piece, sign) in new[] { ("L", -1f), ("R", 1f) })
                    {
                        var sz = Size(zone, piece) * S;
                        if (sz.y <= 0) continue;
                        float x = (camL + camR) / 2f + sign * (vw + Edge - sz.x / 2f);
                        float y0 = camBot - vh - Edge, y1 = camTop + vh + Edge;
                        int cnt = Mathf.CeilToInt((y1 - y0) / sz.y);
                        for (int i = 0; i < cnt; i++) Put(shaftRoot.transform, zone, piece, x, y0 + (i + 0.5f) * sz.y, S, false, i % 2 == 1);
                    }
                    order++;
                    continue;
                }
                if (lockedRoot == null) lockedRoot = MakeRoot(Prefix + room.name, true);
                float St = TopFrac * ScreenFrac * 2f * vh / Src[zone].h;
                var szt = Size(zone, "Top") * St;
                if (szt.x <= 0) continue;
                float top = refY + vh + EdgeV;
                int cnt2 = Mathf.Max(1, Mathf.CeilToInt((rc.xMax - rc.xMin) / szt.x));
                float w = (float)(rc.xMax - rc.xMin) / cnt2, sx = w / szt.x;
                for (int i = 0; i < cnt2; i++)
                {
                    var go = Put(lockedRoot.transform, zone, "Top", rc.xMin + (i + 0.5f) * w, top - szt.y / 2f, St, i % 2 == 1);
                    if (go != null) go.transform.localScale = new Vector3(go.transform.localScale.x * sx, go.transform.localScale.y, 1f);
                }
                order++;
            }

            // Khối đá dưới: hai đầu phòng + ụ giữa phòng (khóa dọc: luôn sát mép dưới màn hình)
            var wide = rects.Where(r => Zone[r.id] != "shaft").OrderBy(r => r.r.xMin).ToList();
            if (BottomMasses && wide.Count > 0 && lockedRoot != null)
            {
                float bottom = refY - vh - EdgeV;
                var left = wide.First(); var right = wide.Last();
                {
                    string zone = Zone[left.id]; float S = ScreenFrac * 2f * vh / Src[zone].h; var sz = Size(zone, "BL") * S;
                    float x = Mathf.Clamp(left.r.xMin + halfW, cx0, cx1) - vw - Edge + sz.x / 2f;
                    Put(lockedRoot.transform, zone, "BL", x, bottom + sz.y / 2f, S);
                }
                {
                    string zone = Zone[right.id]; float S = ScreenFrac * 2f * vh / Src[zone].h; var sz = Size(zone, "BR") * S;
                    float x = Mathf.Clamp(right.r.xMax - halfW, cx0, cx1) + vw + Edge - sz.x / 2f;
                    Put(lockedRoot.transform, zone, "BR", x, bottom + sz.y / 2f, S);
                }
                // ụ giữa: BR (sườn trái tự nhiên) + BL (sườn phải tự nhiên) ghép mép phẳng vào nhau
                float xs = wide.Min(r => r.r.xMin) + MoundGap * 0.75f, xe = wide.Max(r => r.r.xMax) - MoundGap * 0.75f;
                int mounds = xe > xs ? Mathf.FloorToInt((xe - xs) / MoundGap) + 1 : 0;
                for (int m = 0; m < mounds; m++)
                {
                    float mx = mounds == 1 ? (xs + xe) / 2f : Mathf.Lerp(xs, xe, m / (float)(mounds - 1));
                    var host = wide.FirstOrDefault(r => mx >= r.r.xMin && mx < r.r.xMax);
                    if (host.id == null) continue;
                    string zone = Zone[host.id]; float S = MoundFrac * ScreenFrac * 2f * vh / Src[zone].h;
                    var szR = Size(zone, "BR") * S; var szL = Size(zone, "BL") * S;
                    Put(lockedRoot.transform, zone, "BR", mx - szR.x / 2f, bottom + szR.y / 2f, S);
                    Put(lockedRoot.transform, zone, "BL", mx + szL.x / 2f, bottom + szL.y / 2f, S);
                }
                order++;
            }
            Debug.Log($"[F3FG] {room.name}: {n} mảnh, camera chuẩn y={refY:F1} ({string.Join(",", rects.Select(r => r.id + ":" + Zone[r.id]))})");
        }
        Debug.Log($"[F3FG] Xong: {total} mảnh tiền cảnh, order {baseOrder}..{order - 1}");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void Import(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        if (imp.textureType == TextureImporterType.Sprite && imp.filterMode == FilterMode.Point && imp.spritePixelsPerUnit == 100) return;
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 100;
        imp.filterMode = FilterMode.Point;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.maxTextureSize = 4096;
        imp.SaveAndReimport();
    }
}
