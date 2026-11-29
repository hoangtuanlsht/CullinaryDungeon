using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Sửa nền "nhảy" khi camera đi trong cùng một phòng (ThirdFloorScene).
/// Nguyên nhân: trong một nhóm nền có nhiều ảnh CHỒNG LÊN NHAU, cùng sortingOrder, cùng Z. Camera perspective sắp các
/// sprite trong suốt theo khoảng cách camera → tâm sprite, nên khi camera đi qua điểm giữa hai tâm, thứ tự vẽ đảo
/// và cả mảng nền đổi sang ảnh kia trong một frame.
/// Cách sửa:
///  1) Các ảnh cùng sprite, cùng cỡ, cùng độ cao (một "dải") được xếp lại thành MỘT dải liền, ảnh kế tiếp lật ngang
///     → hết chồng nhau, mép nối khớp tuyệt đối, không còn đường nối.
///  2) Những ảnh khác cỡ vẫn chồng nhau (giếng cao trùm lên hang thấp) được gán sortingOrder riêng, cố định
///     (ảnh cao hơn vẽ trên, cùng cao thì ảnh bên phải vẽ trên).
/// Chỉ xét ảnh đang bật trong nhóm (nền cũ đã tắt như BG_F3_R18 bị bỏ qua). Không chạy được trong Play Mode.
/// Chạy: Tools > Culinaria > F3 Fix Background Overlap.
public static class F3BgOverlapFix
{
    const string SceneName = "ThirdFloorScene";

    static bool ActiveInGroup(Transform t, Transform group)
    {
        for (var p = t; p != null && p != group; p = p.parent) if (!p.gameObject.activeSelf) return false;
        return true;
    }

    static bool Overlap(Bounds a, Bounds b) =>
        Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x) > 0.05f &&
        Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y) > 0.05f;

    [MenuItem("Tools/Culinaria/F3 Fix Background Overlap")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("F3 BG", "Hãy thoát Play Mode trước.", "OK"); return; }
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { EditorUtility.DisplayDialog("F3 BG", "Hãy mở ThirdFloorScene trước.", "OK"); return; }
        var bgRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "______BackGround______");
        if (bgRoot == null) { Debug.LogError("[F3BGFix] Không thấy ______BackGround______"); return; }

        int moved = 0, reordered = 0;
        foreach (Transform group in bgRoot.transform)
        {
            var srs = group.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(s => s.sprite != null && ActiveInGroup(s.transform, group)).ToList();
            foreach (var layer in srs.GroupBy(s => (s.sortingLayerID, s.sortingOrder, Mathf.Round(s.transform.position.z * 10f))))
            {
                var list = layer.ToList();
                if (!list.Any(a => list.Any(b => a != b && Overlap(a.bounds, b.bounds)))) continue;
                var log = new List<string>();

                // 1) Xếp lại từng dải (cùng sprite, cùng cỡ, cùng đáy) thành một dải liền, lật xen kẽ
                foreach (var row in list.GroupBy(s => (s.sprite, Mathf.Round(s.bounds.size.x * 10f), Mathf.Round(s.bounds.size.y * 10f), Mathf.Round(s.bounds.min.y * 10f))))
                {
                    var r = row.OrderBy(s => s.bounds.min.x).ToList();
                    if (r.Count < 2) continue;
                    float w = r[0].bounds.size.x, start = r[0].bounds.min.x;
                    bool flip0 = r[0].flipX;
                    for (int i = 0; i < r.Count; i++)
                    {
                        var s = r[i];
                        float shift = start + (i + 0.5f) * w - s.bounds.center.x;
                        bool f = flip0 ^ (i % 2 == 1);
                        if (Mathf.Abs(shift) > 0.01f || s.flipX != f)
                        {
                            s.transform.position += new Vector3(shift, 0f, 0f);
                            s.flipX = f;
                            EditorUtility.SetDirty(s); EditorUtility.SetDirty(s.transform); moved++;
                        }
                    }
                    log.Add($"dải {r.Count} ảnh {r[0].sprite.name} x[{start:F0}..{start + r.Count * w:F0}]");
                }

                // 2) Còn chồng nhau (khác cỡ) → order riêng, cố định
                if (list.Any(a => list.Any(b => a != b && Overlap(a.bounds, b.bounds))))
                {
                    int baseOrder = layer.Key.sortingOrder;
                    var sorted = list.OrderBy(s => Mathf.Round(s.bounds.size.y)).ThenBy(s => s.bounds.center.x).ToList();
                    for (int k = 0; k < sorted.Count; k++)
                    {
                        int o = baseOrder - (sorted.Count - 1 - k);
                        if (sorted[k].sortingOrder != o) { sorted[k].sortingOrder = o; EditorUtility.SetDirty(sorted[k]); reordered++; }
                    }
                    log.Add("khác cỡ → order " + string.Join(", ", sorted.Select(s => $"{s.name}:{s.sortingOrder}")));
                }
                Debug.Log($"[F3BGFix] {group.name} (order {layer.Key.sortingOrder}): " + string.Join(" | ", log));
            }
        }
        Debug.Log($"[F3BGFix] Xong: xếp lại {moved} ảnh, đổi order {reordered} ảnh.");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
