using UnityEngine;

// Vật tiền cảnh mờ đi khi nhân vật đi ra sau nó (nhìn trên màn hình), để không che người chơi.
[RequireComponent(typeof(SpriteRenderer))]
public class ForegroundFade : MonoBehaviour
{
    [SerializeField] float fadedAlpha = 0.3f;
    [SerializeField] float speed = 5f;
    [SerializeField] float margin = 0.03f;   // nới vùng kiểm tra (theo tỉ lệ màn hình)

    static Transform player;
    SpriteRenderer sr;
    Camera cam;
    float baseAlpha;

    void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        baseAlpha = sr.color.a;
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
        Vector3 lo = cam.WorldToViewportPoint(b.min), hi = cam.WorldToViewportPoint(b.max);
        Vector3 pv = cam.WorldToViewportPoint(player.position + Vector3.up * 0.8f);
        bool behind = pv.x > lo.x - margin && pv.x < hi.x + margin && pv.y > lo.y - margin && pv.y < hi.y + margin;

        var c = sr.color;
        c.a = Mathf.MoveTowards(c.a, behind ? fadedAlpha : baseAlpha, speed * Time.deltaTime);
        sr.color = c;
    }
}
