using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// [Tầng 6] Sửa nền "rời rạc" (mảng tối, ảnh bị cắt ngang giữa màn hình) ở các phòng gộp.
/// Nguyên nhân: bản cũ phóng cả cụm ảnh ×2 quanh TÂM phòng. Ở độ sâu 18,7 (trượt 0,5), camera đứng ở đâu thì thấy phần nền
///   nằm giữa chỗ đó và tâm phòng, không phải phần nền của chính khung đó. Phòng gộp dài hoặc hình chữ L (R01, R06, R15…)
///   vì vậy lộ ra khoảng tối của khung bao và mép các ảnh khác nhau.
/// Cách sửa: mỗi phòng một DẢI ẢNH LIỀN, tính đúng vùng camera nhìn thấy trên mặt phẳng nền:
///   - Vùng tâm camera lấy từ CamBounds của vcam phòng. Ở Z = 18,7 (cách camera 37,4) khung hình rộng 35,6 × cao 20.
///   - Dải phủ vừa đủ vùng đó: ảnh chính của phòng (ảnh chiếm nhiều diện tích nhất trong nhóm cũ) phóng sao cho cao bằng
///     vùng phủ, lặp ngang, ảnh kế tiếp lật ngang → mép nối khớp, không chồng nhau, không đổi thứ vẽ khi camera chạy.
///   - Đặt trong con "BG_Strip" của nhóm nền (Room.background), nên vẫn bật/tắt theo phòng. Ảnh cũ chỉ TẮT, không xóa.
///   - Lớp tiền cảnh (FG_*) trong nhóm nền không bị đụng.
/// Chạy: Tools > Culinaria > F6 Room Backdrops (dai nen lien). Chạy lại được.
/// Gỡ: xóa con BG_Strip của các nhóm nền, bật lại các ảnh cũ (Scene_*, Band_*, FarRed_*, CaveCols_*).
public static class F6RoomBackdrops
{
    const string SceneName = "SixthFloorScene";
    const string ScenePath = "Assets/Scenes/SixthFloorScene.unity";
    const string StripName = "BG_Strip";
    const float D = 18.7f, BgZ = 18.7f;
    const float HalfW = 8.9f, HalfH = 5f;   // nửa khung hình ở z = 0
    const float Margin = 1.04f;
    static readonly string[] OldPrefixes = { "Scene_", "Band_", "FarRed_", "CaveCols_" };

    [MenuItem("Tools/Culinaria/F6 Room Backdrops (dai nen lien)")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[F6BG] Hãy thoát Play Mode trước."); return; }
        var scene = SceneManager.GetSceneByName(SceneName);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        var log = new List<string>();
        float f = (D + BgZ) / D;                       // = 2: khung hình trên mặt phẳng nền to gấp 2
        float vw = HalfW * f * Margin, vh = HalfH * f * Margin;

        foreach (var room in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Room>(true)))
        {
            var so = new SerializedObject(room);
            var group = so.FindProperty("background").objectReferenceValue as GameObject;
            var vcam = so.FindProperty("vcam").objectReferenceValue as Cinemachine.CinemachineVirtualCamera;
            var shape = vcam != null && vcam.GetComponent<Cinemachine.CinemachineConfiner2D>() is Cinemachine.CinemachineConfiner2D cf ? cf.m_BoundingShape2D : null;
            if (group == null || shape == null) { log.Add($"{room.name}: thiếu nhóm nền hoặc CamBounds, bỏ qua"); continue; }

            foreach (Transform t in group.transform.Cast<Transform>().ToList()) if (t.name == StripName) Object.DestroyImmediate(t.gameObject);

            // Ảnh chính = sprite chiếm nhiều diện tích nhất trong các ảnh cảnh cũ (kể cả đã tắt ở lần chạy trước)
            var olds = group.GetComponentsInChildren<SpriteRenderer>(true).Where(r => OldPrefixes.Any(p => r.name.StartsWith(p))).ToList();
            var scenes = olds.Where(r => r.name.StartsWith("Scene_") && r.sprite != null).ToList();
            if (scenes.Count == 0) { log.Add($"{room.name}: không có ảnh cảnh, giữ nền cũ"); continue; }
            var main = scenes.GroupBy(r => r.sprite)
                             .OrderByDescending(gp => gp.Sum(r => Mathf.Abs(r.transform.lossyScale.x * r.transform.lossyScale.y)))
                             .First().First();

            // Vùng tâm camera → vùng nền cần phủ (mặt phẳng nền)
            var b = shape.bounds;
            float cx0 = b.min.x + HalfW, cx1 = b.max.x - HalfW, cy0 = b.min.y + HalfH, cy1 = b.max.y - HalfH;
            if (cx1 < cx0) cx0 = cx1 = b.center.x;
            if (cy1 < cy0) cy0 = cy1 = b.center.y;
            float X0 = cx0 - vw, X1 = cx1 + vw, Y0 = cy0 - vh, Y1 = cy1 + vh;

            var sp = main.sprite;
            float s = (Y1 - Y0) / sp.bounds.size.y;          // cao bằng vùng phủ
            float w = sp.bounds.size.x * s;
            int cnt = Mathf.Max(1, Mathf.CeilToInt((X1 - X0) / w - 0.01f));
            float start = (X0 + X1) / 2f - cnt * w / 2f, cy = (Y0 + Y1) / 2f - sp.bounds.center.y * s;

            var strip = new GameObject(StripName).transform;
            strip.SetParent(group.transform, false);
            strip.position = new Vector3(0, 0, BgZ);
            var gs = group.transform.lossyScale;
            strip.localScale = new Vector3(1f / gs.x, 1f / gs.y, 1f);
            for (int i = 0; i < cnt; i++)
            {
                var go = new GameObject($"Strip_{i}_{sp.name}");
                go.transform.SetParent(strip, false);
                go.transform.position = new Vector3(start + w * (i + 0.5f) - sp.bounds.center.x * s, cy, BgZ);
                go.transform.localScale = new Vector3(s, s, 1);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sp; sr.flipX = i % 2 == 1;           // lật xen kẽ: mép phải bản này khớp mép phải bản kế tiếp
                sr.sharedMaterial = main.sharedMaterial; sr.color = main.color;
                sr.sortingLayerID = main.sortingLayerID; sr.sortingOrder = main.sortingOrder;
            }
            foreach (var r in olds) r.gameObject.SetActive(false);
            log.Add($"{room.name}: {sp.name} ×{cnt} (cao {Y1 - Y0:0.#}, phóng {s:0.##})");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (opened) { EditorSceneManager.SaveScene(scene); EditorSceneManager.CloseScene(scene, true); log.Add("Đã lưu và đóng SixthFloorScene"); }
        else log.Add("Scene đang mở: chưa lưu, kiểm tra rồi Ctrl+S");
        Debug.Log("[F6BG] " + string.Join(" | ", log));
    }
}
