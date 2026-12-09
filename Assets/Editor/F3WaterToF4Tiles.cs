using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

// Đổi hình các khối nước DeadZone tầng 3 (khu ẩn, khối SpriteRenderer + BoxCollider trigger) sang tile nước hồ tầng 4.
// Vẽ một tilemap chỉ để nhìn "KhuAn_Water_F4Tiles" phủ đúng ô của các khối: ô mặt nước (phía trên không có nước) = F4Cave_0_5,
// ô nước sâu = F4Cave_4_5. Khối cũ giữ nguyên collider + tag DeadZone, chỉ tắt SpriteRenderer. Chạy lại được.
public static class F3WaterToF4Tiles
{
    const string Surface = "Assets/BackGround/FourthFloor/F4_Tileset_Background/Tiles/F4Cave_0_5.asset";
    const string Deep = "Assets/BackGround/FourthFloor/F4_Tileset_Background/Tiles/F4Cave_4_5.asset";
    const string MapName = "KhuAn_Water_F4Tiles";

    [MenuItem("Tools/Culinaria/F3 Water -> F4 Water tiles")]
    static void Run()
    {
        var scene = SceneManager.GetSceneByName("ThirdFloorScene");
        if (!scene.isLoaded) { Debug.LogError("[F3Water] Hãy mở ThirdFloorScene"); return; }
        var surf = AssetDatabase.LoadAssetAtPath<TileBase>(Surface);
        var deep = AssetDatabase.LoadAssetAtPath<TileBase>(Deep);
        if (surf == null || deep == null) { Debug.LogError("[F3Water] Không thấy tile nước tầng 4"); return; }

        // Mọi khối nước DeadZone dạng SpriteRenderer + BoxCollider2D trong scene (không tính tilemap lava)
        var blocks = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BoxCollider2D>(true))
            .Where(b => (b.CompareTag("DeadZone") || b.CompareTag("Water")) && b.GetComponent<SpriteRenderer>() != null && b.name.ToLower().Contains("water")).ToList();
        if (blocks.Count == 0) { Debug.LogError("[F3Water] Không thấy khối nước DeadZone"); return; }

        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "______KhuAn_____");
        Transform parent = root != null ? root.transform : null;
        var old = parent != null ? parent.Find(MapName) : null;
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var go = new GameObject(MapName, typeof(Tilemap), typeof(TilemapRenderer));
        if (parent != null) go.transform.SetParent(parent, false); else SceneManager.MoveGameObjectToScene(go, scene);
        var tm = go.GetComponent<Tilemap>();
        var tr = go.GetComponent<TilemapRenderer>();
        var srTemplate = blocks[0].GetComponent<SpriteRenderer>();
        tr.sortingLayerID = srTemplate.sortingLayerID; tr.sortingOrder = srTemplate.sortingOrder;
        tr.sharedMaterial = srTemplate.sharedMaterial;

        var cells = new HashSet<Vector3Int>();
        foreach (var b in blocks)
        {
            var bd = b.bounds;
            for (int x = Mathf.RoundToInt(bd.min.x); x < Mathf.RoundToInt(bd.max.x); x++)
                for (int y = Mathf.RoundToInt(bd.min.y); y < Mathf.RoundToInt(bd.max.y); y++) cells.Add(new Vector3Int(x, y, 0));
        }
        int ns = 0, nd = 0;
        foreach (var p in cells)
        {
            bool top = !cells.Contains(p + Vector3Int.up);
            tm.SetTile(p, top ? surf : deep);
            if (top) ns++; else nd++;
        }
        foreach (var b in blocks) { b.GetComponent<SpriteRenderer>().enabled = false; EditorUtility.SetDirty(b.gameObject); }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[F3Water] {blocks.Count} khối nước → {cells.Count} ô tile ({ns} mặt nước, {nd} nước sâu): {string.Join(", ", blocks.Select(b => b.name))}");
    }
}
