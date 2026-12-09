using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using System.Linq;

// Đổi hình các ô nước DeadZone tầng 2 (F2_Swamp) sang tile nước hồ của tầng 4:
// ô mặt nước (phía trên không có nước) = F4Cave_0_5, ô nước sâu = F4Cave_4_5.
// Chỉ đổi hình tile — giữ nguyên tilemap, collider, tag DeadZone.
public static class F2SwampToF4Water
{
    const string Surface = "Assets/BackGround/FourthFloor/F4_Tileset_Background/Tiles/F4Cave_0_5.asset";
    const string Deep = "Assets/BackGround/FourthFloor/F4_Tileset_Background/Tiles/F4Cave_4_5.asset";

    [MenuItem("Tools/Culinaria/F2 Swamp -> F4 Water tiles")]
    static void Run()
    {
        var scene = SceneManager.GetSceneByName("SecondFloorScene_v2");
        if (!scene.isLoaded) { Debug.LogError("[F2Water] Hãy mở SecondFloorScene_v2"); return; }
        var surf = AssetDatabase.LoadAssetAtPath<TileBase>(Surface);
        var deep = AssetDatabase.LoadAssetAtPath<TileBase>(Deep);
        if (surf == null || deep == null) { Debug.LogError("[F2Water] Không thấy tile nước tầng 4"); return; }
        var tm = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Tilemap>(true)).FirstOrDefault(t => t.name == "F2_Swamp");
        if (tm == null) { Debug.LogError("[F2Water] Không thấy F2_Swamp"); return; }
        Undo.RegisterCompleteObjectUndo(tm, "F2 water tiles");
        var cells = new System.Collections.Generic.List<Vector3Int>();
        foreach (var p in tm.cellBounds.allPositionsWithin) if (tm.HasTile(p)) cells.Add(p);
        int ns = 0, nd = 0;
        foreach (var p in cells)
        {
            bool top = !tm.HasTile(p + Vector3Int.up);
            tm.SetTile(p, top ? surf : deep);
            tm.SetTileFlags(p, TileFlags.None);
            tm.SetTransformMatrix(p, Matrix4x4.identity);
            tm.SetColor(p, Color.white);
            if (top) ns++; else nd++;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[F2Water] Đổi {cells.Count} ô: {ns} ô mặt nước, {nd} ô nước sâu");
    }
}
