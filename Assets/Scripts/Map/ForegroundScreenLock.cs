using Cinemachine;
using UnityEngine;

/// Tiền cảnh khóa theo chiều dọc màn hình: theo camera lên xuống (luôn ở mép trên/dưới màn hình, gốc không bao giờ lộ),
/// còn chiều ngang giữ nguyên vị trí thế giới → trôi nhanh hơn tile khi camera đi ngang (parallax tiền cảnh).
/// refCamY = độ cao camera mà lúc dựng (F3Foreground) các mảnh được xếp theo.
public class ForegroundScreenLock : MonoBehaviour
{
    [SerializeField] private float refCamY;
    private Vector3 basePos;

    public void SetReference(float camY) => refCamY = camY;

    private void Awake() => basePos = transform.position;

    private void OnEnable() => CinemachineCore.CameraUpdatedEvent.AddListener(OnCameraUpdated);
    private void OnDisable() => CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCameraUpdated);

    // Gọi sau khi Brain đã đặt camera cho frame này → không bị trễ 1 frame
    private void OnCameraUpdated(CinemachineBrain brain)
    {
        var cam = brain != null ? brain.OutputCamera : null;
        if (cam == null) return;
        transform.position = basePos + new Vector3(0f, cam.transform.position.y - refCamY, 0f);
    }
}
