using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// [Tầng 5] Gắn ForegroundFade cho mọi tòa nhà House_* trong ______Art_F5_____/Houses.
///  - Gắn lên tường (sprite f5_wall*_Tiled). Cửa, cửa sổ, mái hồi, ống khói của nhà đó vào "group" để mờ cùng lúc như một khối.
///  - Không đụng lều orc (Tent_*). Chạy lại được (cập nhật group). Menu gỡ xóa component khỏi các nhà.
public static class F5HouseFade
{
    const string SceneName = "FifthFloorScene";

    [MenuItem("Tools/Culinaria/F5 Nhà - Gắn ForegroundFade")]
    public static void Add() => Run(true);
    [MenuItem("Tools/Culinaria/F5 Nhà - Gỡ ForegroundFade")]
    public static void Remove() => Run(false);

    static void Run(bool add)
    {
        var scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError("[F5HouseFade] Mở FifthFloorScene trước"); return; }
        var houses = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                          .Where(t => t.name.StartsWith("House_")).ToList();
        int n = 0, skip = 0;
        foreach (var h in houses)
        {
            var srs = h.GetComponentsInChildren<SpriteRenderer>(true);
            var wall = srs.FirstOrDefault(r => r.sprite != null && r.sprite.name.StartsWith("f5_wall"));
            if (wall == null) { skip++; continue; }
            var ff = wall.GetComponent<ForegroundFade>();
            if (!add) { if (ff != null) { Object.DestroyImmediate(ff); n++; } continue; }
            if (ff == null) ff = wall.gameObject.AddComponent<ForegroundFade>();
            var so = new SerializedObject(ff);
            var grp = so.FindProperty("group");
            var others = srs.Where(r => r != wall).ToArray();
            grp.arraySize = others.Length;
            for (int i = 0; i < others.Length; i++) grp.GetArrayElementAtIndex(i).objectReferenceValue = others[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            n++;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[F5HouseFade] {(add ? "Gắn" : "Gỡ")} ForegroundFade: {n}/{houses.Count} nhà{(skip > 0 ? $", {skip} nhà không có tường f5_wall" : "")}. Chưa lưu scene.");
    }
}
