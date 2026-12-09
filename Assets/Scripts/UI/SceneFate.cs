using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class ScreenFader : MonoBehaviour
{
    [Tooltip("TẠM để dò lỗi màn đen không hiện khi đổi tầng. Xong thì tắt.")]
    [SerializeField] private bool debugLog = true;

    private CanvasGroup group;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
    }

    public IEnumerator FadeTo(float target, float duration)
    {
        if (debugLog) Log($"bắt đầu → {target} trong {duration}s");
        group.blocksRaycasts = true;                 // chặn click UI khi đang chuyển
        float start = group.alpha, t = 0f;
        int frames = 0;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;             // vẫn chạy nếu game đang pause (timeScale = 0)
            group.alpha = Mathf.Lerp(start, target, t / duration);
            frames++;
            yield return null;
        }
        group.alpha = target;
        group.blocksRaycasts = target > 0.5f;
        if (debugLog) Log($"xong → {target} sau {frames} frame");
    }

    private void Log(string msg)
    {
        var c = GetComponentInParent<Canvas>();
        Debug.Log($"[ScreenFader] {msg} | obj={name} scene={gameObject.scene.name} active={gameObject.activeInHierarchy} alpha={group.alpha:0.00} " +
                  $"canvas={(c ? $"{c.name} en={c.enabled} mode={c.renderMode} order={c.sortingOrder}" : "none")} frame={Time.frameCount}", this);
    }
}
