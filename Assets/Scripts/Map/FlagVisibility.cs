using UnityEngine;

/// Bật/tắt một nhóm object theo một cờ trong WorldProgress.
/// - HideWhenSet: hiệu ứng rương (key-glint, loot-beam) tắt khi rương đã mở (flagId = chestId).
/// - ShowWhenSet: spawn-portal hiện khi boss đã hạ (flagId = FlagId của DefeatFlag trên boss).
/// Đặt component trên object LUÔN BẬT (con MapFX của phòng), không đặt trên chính hiệu ứng:
/// object đang tắt không nhận được event, nên portal đang tắt sẽ không bao giờ tự bật lại.
/// Gán tự động bằng menu Tools/Culinaria/Map FX/Gan co cho hieu ung (scene dang mo).
public class FlagVisibility : MonoBehaviour
{
    public enum Mode { HideWhenSet, ShowWhenSet }

    [Tooltip("ID cờ trong WorldProgress: chestId của rương, FlagId của boss...")]
    [SerializeField] private string flagId;
    [SerializeField] private Mode mode = Mode.HideWhenSet;
    [SerializeField] private GameObject[] targets;

    private bool started;

    public string FlagId => flagId;

    private void OnEnable()
    {
        WorldProgress.OnFlagSet += HandleFlagSet;
        if (started) Apply();      // bật lại giữa chừng: đồng bộ theo cờ hiện tại
    }

    private void OnDisable()
    {
        WorldProgress.OnFlagSet -= HandleFlagSet;
    }

    // Áp lần đầu ở Start, không ở OnEnable: đổi trạng thái object con ngay lúc cha đang được bật sẽ báo lỗi.
    private void Start()
    {
        started = true;
        if (string.IsNullOrEmpty(flagId)) Debug.LogWarning($"{name}: FlagVisibility chưa đặt Flag Id", this);
        Apply();
    }

    private void HandleFlagSet(string id)
    {
        if (id == flagId) Apply();
    }

    private void Apply()
    {
        bool set = WorldProgress.HasFlag(flagId);
        bool visible = mode == Mode.ShowWhenSet ? set : !set;
        if (targets == null) return;
        foreach (GameObject t in targets)
            if (t != null && t.activeSelf != visible) t.SetActive(visible);
    }
}
