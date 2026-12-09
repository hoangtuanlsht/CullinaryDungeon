using UnityEngine;

// Vật tiền cảnh mờ đi khi nhân vật đi ra sau nó (nhìn trên màn hình), để không che người chơi.
// group (tùy chọn): các SpriteRenderer khác mờ cùng lúc với vật này (ví dụ cửa, cửa sổ, mái của một tòa nhà).
// Khi có group, vùng kiểm tra là khung bao của cả vật này lẫn group. Để trống thì hoạt động như cũ.
[RequireComponent(typeof(SpriteRenderer))]
public class ForegroundFade : MonoBehaviour
{
    [SerializeField] float fadedAlpha = 0.3f;
    [SerializeField] float speed = 5f;
    [SerializeField] float margin = 0.03f;   // nới vùng kiểm tra (theo tỉ lệ màn hình)
    [SerializeField] SpriteRenderer[] group;

    static Transform player;
    SpriteRenderer sr;
    Camera cam;
    float baseAlpha;
    float[] groupBase;
    float t = 1f;                            // 1 = rõ hẳn, 0 = mờ hẳn

    void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        baseAlpha = sr.color.a;
        if (group != null)
        {
            groupBase = new float[group.Length];
            for (int i = 0; i < group.Length; i++) groupBase[i] = group[i] != null ? group[i].color.a : 1f;
        }
    }

    void LateUpdate()
    {
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p == null) return;
            player = p.transform;
        }
        if (cam == null) { cam = Camera.main; if (cam == null) return; }

        var b = sr.bounds;
        if (group != null)
            foreach (var g in group)
                if (g != null && g.enabled && g.gameObject.activeInHierarchy) b.Encapsulate(g.bounds);

        Vector3 lo = cam.WorldToViewportPoint(b.min), hi = cam.WorldToViewportPoint(b.max);
        Vector3 pv = cam.WorldToViewportPoint(player.position + Vector3.up * 0.8f);
        bool behind = pv.x > lo.x - margin && pv.x < hi.x + margin && pv.y > lo.y - margin && pv.y < hi.y + margin;

        float range = Mathf.Max(0.01f, baseAlpha - fadedAlpha);   // giữ tốc độ đổi alpha như bản cũ
        t = Mathf.MoveTowards(t, behind ? 0f : 1f, speed * Time.deltaTime / range);
        Apply(sr, baseAlpha);
        if (group != null)
            for (int i = 0; i < group.Length; i++)
                if (group[i] != null) Apply(group[i], groupBase[i]);
    }

    void Apply(SpriteRenderer r, float a0)
    {
        var c = r.color;
        c.a = Mathf.Lerp(Mathf.Min(fadedAlpha, a0), a0, t);
        r.color = c;
    }
}
