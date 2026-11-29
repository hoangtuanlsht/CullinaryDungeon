#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Đặt NPC orc tầng 5 (khu A, phòng gộp F5_R01). Chạy lại được.
// - Cắt lại các sheet Orc_*_Sheet (Multiple, Point, không nén, pivot ở chân).
// - Tạo clip Idle/Talk + Animator Controller cho từng NPC (Assets/Animation/OrcNPC).
// - Tạo nhóm _____NPC_____/NPC_Orc_F5, tắt (không xóa) nhóm NPC tạm tô xanh.
// - Dời ShopNpc sẵn có về chợ orc R03 và thay hình bằng orc thương nhân.
public static class F5OrcNpcPlacer
{
    const string SheetDir = "Assets/Resouces/Characters/";
    const string AnimDir = "Assets/Animation/OrcNPC";
    const float GroundY = -19f;

    class Spec
    {
        public string name, sheet; public float x, y; public bool faceLeft; public string note;
        public Spec(string name, string sheet, float x, float y, bool faceLeft, string note) { this.name = name; this.sheet = sheet; this.x = x; this.y = y; this.faceLeft = faceLeft; this.note = note; }
    }

    static readonly Spec[] Specs =
    {
        new Spec("Orc_LinhGac_R02",   "Orc_Guard",        34f,   GroundY, true,  "Trạm gác R02"),
        new Spec("Orc_GacNapHam_R03", "Orc_Guard",        63.5f, GroundY, true,  "Đứng trên nắp hầm, tránh ra khi nhận nhiệm vụ"),
        new Spec("Orc_ThoRen_R03",    "Orc_Blacksmith",   104.5f,-15f,    true,  "Sạp tầng trên giàn gỗ"),
        new Spec("Orc_SayRuou_R04",   "Orc_Drunk",        141f,  GroundY, true,  "Lối giữa các lều"),
        new Spec("Orc_TocTruong_R05", "Orc_Chief",        185f,  GroundY, true,  "Cạnh lửa trại, giao nhiệm vụ"),
        new Spec("Orc_DanNam_R05",    "Orc_Villager",     198f,  GroundY, true,  "Dân thường"),
        new Spec("Orc_GanhNuoc_R05",  "Orc_WaterCarrier", 205f,  GroundY, true,  "Dân thường"),
        new Spec("Orc_Nhoc_R05",      "Orc_Kid",          212.5f,GroundY, true,  "Trẻ con"),
        new Spec("Orc_BaBanSup_R05",  "Orc_SoupCook",     229f,  GroundY, true,  "Cạnh bếp nấu"),
        new Spec("Orc_BaLao_R05",     "Orc_Elder",        235.5f,GroundY, true,  "Canh lối cũ (sàn nứt)"),
        new Spec("Orc_ThoMo_R06",     "Orc_Miner",        251.5f,GroundY, false, "Đài canh, nhìn ra thành phố"),
    };
    const string MerchantSheet = "Orc_Merchant_v2";
    static readonly Vector3 MerchantPos = new Vector3(88f, GroundY, 0f);

    [MenuItem("Tools/Culinaria/F5 Orc NPC - Đặt NPC")]
    public static void Run()
    {
        var scene = SceneManager.GetSceneByName("FifthFloorScene");
        if (!scene.isLoaded) { Debug.LogError("[F5NPC] Hãy mở FifthFloorScene trước."); return; }

        var used = Specs.Select(s => s.sheet).Distinct().ToList(); used.Add(MerchantSheet);
        var controllers = new Dictionary<string, Sprite[]>();
        foreach (var s in used) controllers[s] = PrepareSheet(s);

        var npcRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "_____NPC_____");
        if (npcRoot == null) { npcRoot = new GameObject("_____NPC_____"); SceneManager.MoveGameObjectToScene(npcRoot, scene); }
        var old = npcRoot.transform.Find("NPC_Orc_F5");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var group = new GameObject("NPC_Orc_F5");
        Undo.RegisterCreatedObjectUndo(group, "F5 Orc NPC");
        group.transform.SetParent(npcRoot.transform, false);

        var mat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        int i = 0;
        foreach (var s in Specs)
        {
            var go = new GameObject(s.name);
            go.transform.SetParent(group.transform, false);
            go.transform.position = new Vector3(s.x, s.y, 0f);
            Setup(go, s.name, controllers[s.sheet], s.faceLeft, mat, 0.13f * i++);
        }

        // ShopNpc sẵn có → orc thương nhân ở chợ R03
        var shop = npcRoot.transform.Find("ShopNpc");
        if (shop != null)
        {
            Undo.RecordObject(shop, "F5 Orc NPC");
            if (!EditorPrefs.HasKey("F5NPC_ShopOldPos")) EditorPrefs.SetString("F5NPC_ShopOldPos", shop.position.ToString());
            shop.position = MerchantPos;
            Setup(shop.gameObject, "Orc_ThuongNhan_R03", controllers[MerchantSheet], true, mat, 0.37f);
            var box = shop.GetComponent<BoxCollider2D>();
            var sr = shop.GetComponent<SpriteRenderer>();
            if (box != null && sr.sprite != null)
            {
                Undo.RecordObject(box, "F5 Orc NPC");
                var b = sr.sprite.bounds; box.offset = new Vector2(0f, b.center.y); box.size = new Vector2(Mathf.Max(box.size.x, 1.2f), b.size.y * 0.8f);
            }
        }
        else Debug.LogWarning("[F5NPC] Không thấy _____NPC_____/ShopNpc");

        // Tắt (không xóa) NPC tạm tô xanh
        foreach (var r in scene.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("NPC_Orc_TamThoi") && t.gameObject.activeSelf) { Undo.RecordObject(t.gameObject, "F5 Orc NPC"); t.gameObject.SetActive(false); }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[F5NPC] Đã đặt " + Specs.Length + " NPC + thương nhân (ShopNpc) và lưu FifthFloorScene.");
    }

    static void Setup(GameObject go, string label, Sprite[] frames, bool faceLeft, Material mat, float cycleOffset)
    {
        var sr = go.GetComponent<SpriteRenderer>(); if (sr == null) sr = Undo.AddComponent<SpriteRenderer>(go);
        Undo.RecordObject(sr, "F5 Orc NPC");
        sr.sprite = frames[0]; sr.flipX = faceLeft; sr.sharedMaterial = mat; sr.color = Color.white;
        sr.sortingLayerName = "Default"; sr.sortingOrder = 2;
        var an = go.GetComponent<Animator>(); if (an == null) an = Undo.AddComponent<Animator>(go);
        Undo.RecordObject(an, "F5 Orc NPC");
        an.runtimeAnimatorController = BuildController(label, frames, cycleOffset);
        an.cullingMode = AnimatorCullingMode.CullCompletely;
    }

    static Sprite[] PrepareSheet(string sheetName)
    {
        string path = SheetDir + sheetName + "_Sheet.png";
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        int cell = tex.height; int count = tex.width / cell;
        float ppu = sheetName == MerchantSheet ? 42f : 48f;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Multiple;
        ti.spritePixelsPerUnit = ppu;
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        var metas = new List<SpriteMetaData>();
        for (int k = 0; k < count; k++)
            metas.Add(new SpriteMetaData
            {
                name = sheetName + "_" + k,
                rect = new Rect(k * cell, 0, cell, cell),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, 1f / cell) // khung có 1 px trống ở đáy
            });
#pragma warning disable 0618
        ti.spritesheet = metas.ToArray();
#pragma warning restore 0618
        ti.SaveAndReimport();
        return AssetDatabase.LoadAllAssetRepresentationsAtPath(path).OfType<Sprite>()
            .OrderBy(s => int.Parse(s.name.Substring(s.name.LastIndexOf('_') + 1))).ToArray();
    }

    static RuntimeAnimatorController BuildController(string label, Sprite[] f, float cycleOffset)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Animation")) AssetDatabase.CreateFolder("Assets", "Animation");
        if (!AssetDatabase.IsValidFolder(AnimDir)) AssetDatabase.CreateFolder("Assets/Animation", "OrcNPC");
        var idle = MakeClip(AnimDir + "/" + label + "_Idle.anim", new[] { f[0], f[1], f[2], f[3], f[2], f[1] }, 5f);
        var talk = MakeClip(AnimDir + "/" + label + "_Talk.anim", new[] { f[4], f[5] }, 6f);
        string cpath = AnimDir + "/" + label + ".controller";
        AssetDatabase.DeleteAsset(cpath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(cpath);
        ctrl.AddParameter("Talking", AnimatorControllerParameterType.Bool);
        var sm = ctrl.layers[0].stateMachine;
        var sIdle = sm.AddState("Idle"); sIdle.motion = idle; sIdle.cycleOffset = cycleOffset % 1f;
        var sTalk = sm.AddState("Talk"); sTalk.motion = talk;
        sm.defaultState = sIdle;
        var t1 = sIdle.AddTransition(sTalk); t1.hasExitTime = false; t1.duration = 0; t1.AddCondition(AnimatorConditionMode.If, 0, "Talking");
        var t2 = sTalk.AddTransition(sIdle); t2.hasExitTime = false; t2.duration = 0; t2.AddCondition(AnimatorConditionMode.IfNot, 0, "Talking");
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    static AnimationClip MakeClip(string path, Sprite[] frames, float fps)
    {
        var clip = new AnimationClip { frameRate = fps };
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        var keys = new ObjectReferenceKeyframe[frames.Length + 1];
        for (int k = 0; k < frames.Length; k++) keys[k] = new ObjectReferenceKeyframe { time = k / fps, value = frames[k] };
        keys[frames.Length] = new ObjectReferenceKeyframe { time = frames.Length / fps, value = frames[0] };
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }
}
#endif
