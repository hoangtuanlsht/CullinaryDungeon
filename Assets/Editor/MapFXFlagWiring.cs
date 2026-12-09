using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Gán FlagVisibility cho các PixelFX phụ thuộc trạng thái, trong mọi scene đang mở:
/// 1. key-glint / loot-beam trên rương      -> tắt khi rương mở (cờ = chestId)
/// 2. loot-beam trên TowerItem_A/B (tầng 2)  -> tắt khi nhặt (cờ = F2_TowerItem_A/B)
/// 3. spawn-portal                           -> hiện khi boss hạ (cờ = FlagId của DefeatFlag, chưa có boss thì boss_Fx)
/// 4. respawn-beam đứng sẵn ở checkpoint -> tắt (chỉ phát lúc hồi sinh, xem RespawnFX); marker Checkpoint_N chưa có CheckPoint -> gắn CheckPoint thật
/// Chạy lại được: cập nhật component có sẵn, không tạo trùng. Không lưu scene (bạn tự Ctrl+S).
public static class MapFXFlagWiring
{
    private const float MaxDx = 1.2f;
    private const float MaxDy = 2.5f;
    private static readonly string[] GlowNames = { "key-glint", "loot-beam", "respawn-beam", "spawn-portal" };

    [MenuItem("Tools/Culinaria/Map FX/Gan co cho hieu ung (scene dang mo)")]
    public static void WireOpenScenes()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.isLoaded) Wire(s);
        }
    }

    private static void Wire(Scene scene)
    {
        var log = new StringBuilder($"[MapFX Flags] {scene.name}\n");
        List<Transform> all = scene.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();
        List<Transform> fx = all.Where(t => t.parent != null && t.parent.name == "MapFX").ToList();
        int changes = 0;

        // 1. Rương
        foreach (Transform t in all)
        {
            Chest chest = t.GetComponent<Chest>();
            if (chest == null) continue;
            List<Transform> near = fx.Where(f => IsChestGlow(f.name) && Near(f.position, t.position)).ToList();
            if (near.Count == 0) continue;
            string id = new SerializedObject(chest).FindProperty("chestId").stringValue;
            if (string.IsNullOrEmpty(id)) { log.AppendLine($"  BO QUA {t.name}: chua dat chestId"); continue; }
            changes += Bind(near, id, FlagVisibility.Mode.HideWhenSet, log, t.name);
        }

        // 2. Vật phẩm trong tháp (tầng 2)
        foreach (Transform t in all.Where(t => t.name.StartsWith("TowerItem_")))
        {
            List<Transform> near = fx.Where(f => f.name.StartsWith("loot-beam") && Near(f.position, t.position)).ToList();
            if (near.Count == 0) continue;
            string id = FloorPrefix(near[0]) + "_" + t.name;
            changes += Bind(near, id, FlagVisibility.Mode.HideWhenSet, log, t.name + " (script nhat do phai SetFlag(\"" + id + "\"))");
        }

        // 3. spawn-portal
        DefeatFlag[] bosses = all.Select(t => t.GetComponent<DefeatFlag>()).Where(d => d != null).ToArray();
        foreach (Transform p in fx.Where(f => f.name.StartsWith("spawn-portal")))
        {
            string id = bosses.Length == 1 && !string.IsNullOrEmpty(bosses[0].FlagId)
                ? bosses[0].FlagId
                : "boss_" + FloorPrefix(p);
            string note = bosses.Length == 1 ? "theo DefeatFlag " + bosses[0].name : "CHUA CO BOSS: dat Flag Id cua DefeatFlag = \"" + id + "\"";
            changes += Bind(new List<Transform> { p }, id, FlagVisibility.Mode.ShowWhenSet, log, note);
        }

        // 4. respawn-beam: chỉ phát lúc hồi sinh (RespawnFX trên Player), nên cột đứng sẵn ở checkpoint phải TẮT.
        //    Marker Checkpoint_N chưa có CheckPoint (tầng 2) thì gắn CheckPoint thật.
        HashSet<string> usedIds = new HashSet<string>(all.Select(t => t.GetComponent<CheckPoint>())
            .Where(c => c != null).Select(c => c.CheckPointId).Where(s => !string.IsNullOrEmpty(s)));
        foreach (Transform beam in fx.Where(f => f.name.StartsWith("respawn-beam")))
        {
            Transform marker = all.FirstOrDefault(t => t.name.StartsWith("Checkpoint") && Near(t.position, beam.position));
            if (marker != null && marker.GetComponent<CheckPoint>() == null)
            {
                Undo.RegisterFullObjectHierarchyUndo(marker.gameObject, "Gan CheckPoint");
                BoxCollider2D box = marker.GetComponent<BoxCollider2D>();
                if (box == null) box = Undo.AddComponent<BoxCollider2D>(marker.gameObject);   // không dùng ??: Unity trả về null giả
                box.isTrigger = true;
                box.size = new Vector2(2f, 3f);
                box.offset = new Vector2(0f, 1f);
                CheckPoint cp = Undo.AddComponent<CheckPoint>(marker.gameObject);
                string prefix = FloorPrefix(beam);
                int n = 1;
                string id;
                do { id = $"{prefix}_CP{n:00}"; n++; } while (usedIds.Contains(id));
                usedIds.Add(id);
                var so = new SerializedObject(cp);
                so.FindProperty("checkpointId").stringValue = id;
                so.ApplyModifiedProperties();
                log.AppendLine($"  {marker.name}: gan CheckPoint, id = {id}");
                changes++;
            }
            if (!beam.gameObject.activeSelf) continue;
            Undo.RecordObject(beam.gameObject, "Tat respawn-beam");
            beam.gameObject.SetActive(false);
            log.AppendLine($"  tat cot dung san {Path(beam)} (chi phat luc hoi sinh)");
            changes++;
        }


        // 5. Hiệu ứng phát sáng dùng material không Lit: với Sprite-Lit-Default, tầng không có Light2D (tầng 1-4)
        // vẽ chúng thành hình đen, tầng có đèn thì tối khi ở xa đuốc. Ánh sáng tự phát thì không nên chịu đèn.
        Material unlit = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        foreach (Transform f in fx.Where(f => GlowNames.Any(n => f.name.StartsWith(n))))
        {
            SpriteRenderer sr = f.GetComponent<SpriteRenderer>();
            if (sr == null || unlit == null || sr.sharedMaterial == unlit) continue;
            Undo.RecordObject(sr, "Doi material hieu ung");
            sr.sharedMaterial = unlit;
            log.AppendLine($"  material khong Lit: {Path(f)}");
            changes++;
        }

        if (changes > 0) EditorSceneManager.MarkSceneDirty(scene);
        log.AppendLine($"  => {changes} thay doi. Nho luu scene.");
        foreach (string line in log.ToString().Split('\n'))   // mỗi dòng một log để Console hiện đủ
            if (line.Trim().Length > 0) Debug.Log("[MapFX Flags] " + line.Trim());
    }

    /// Gom hiệu ứng theo MapFX cha; mỗi MapFX một FlagVisibility cho mỗi cờ.
    private static int Bind(List<Transform> targets, string flagId, FlagVisibility.Mode mode, StringBuilder log, string note)
    {
        int count = 0;
        foreach (IGrouping<Transform, Transform> g in targets.GroupBy(t => t.parent))
        {
            GameObject host = g.Key.gameObject;
            FlagVisibility fv = host.GetComponents<FlagVisibility>().FirstOrDefault(c => c.FlagId == flagId)
                                ?? Undo.AddComponent<FlagVisibility>(host);
            var so = new SerializedObject(fv);
            so.FindProperty("flagId").stringValue = flagId;
            so.FindProperty("mode").enumValueIndex = (int)mode;
            SerializedProperty arr = so.FindProperty("targets");
            arr.arraySize = g.Count();
            int i = 0;
            foreach (Transform t in g) arr.GetArrayElementAtIndex(i++).objectReferenceValue = t.gameObject;
            so.ApplyModifiedProperties();
            log.AppendLine($"  {Path(host.transform)}: [{string.Join(", ", g.Select(t => t.name))}] {mode} '{flagId}' ({note})");
            count++;
        }
        return count;
    }

    private static bool IsChestGlow(string n) => n.StartsWith("key-glint") || n.StartsWith("loot-beam");

    private static bool Near(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) <= MaxDx && Mathf.Abs(a.y - b.y) <= MaxDy;

    /// "F2", "F5"... lấy từ tên phòng chứa MapFX (VCam_F2_R16, F5_R43).
    private static string FloorPrefix(Transform fxObj)
    {
        for (Transform t = fxObj; t != null; t = t.parent)
        {
            Match m = Regex.Match(t.name, @"F(\d)");
            if (m.Success) return "F" + m.Groups[1].Value;
        }
        return "F" + SceneManager.GetActiveScene().buildIndex;
    }

    private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
