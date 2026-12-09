using System.Collections;
using UnityEngine;

/// Phát cột sáng respawn-beam MỘT LẦN ngay chỗ Player xuất hiện sau khi chết.
/// Đặt trên Player (PersistentGameplay). Vẽ cùng sorting layer với Player, order cao hơn 1 để nằm đè lên nhân vật.
[RequireComponent(typeof(Player))]
public class RespawnFX : MonoBehaviour
{
    [SerializeField] private GameObject beamPrefab;                       // Assets/Prefab/pixelFX/respawn-beam
    [Tooltip("SpriteRenderer chính của Player, để lấy sorting layer/order.")]
    [SerializeField] private SpriteRenderer playerRenderer;
    [Tooltip("Order so với Player: 1 = vẽ đè lên nhân vật, -1 = vẽ sau lưng.")]
    [SerializeField] private int orderOffset = 1;
    [Tooltip("Lệch so với vị trí Player (checkpoint ở cao hơn chân cột sáng 1,5 ô).")]
    [SerializeField] private Vector2 offset = new Vector2(0f, -1.5f);

    private Player player;
    private GameObject beam;
    private SpriteRenderer beamRenderer;
    private Animator beamAnimator;
    private float clipLength = 1f;
    private Coroutine playRoutine;

    private void Awake()
    {
        player = GetComponent<Player>();
        if (playerRenderer == null) playerRenderer = GetComponentInChildren<SpriteRenderer>();
        if (beamPrefab == null) { Debug.LogError($"{name}: RespawnFX chưa gán Beam Prefab", this); return; }

        // Tạo một lần, để trong scene PersistentGameplay: reload map khi hồi sinh không xoá mất nó.
        beam = Instantiate(beamPrefab);
        beam.name = "RespawnFX_Beam";
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(beam, gameObject.scene);
        beamRenderer = beam.GetComponent<SpriteRenderer>();
        beamAnimator = beam.GetComponent<Animator>();

        // Prefab dùng Sprite-Lit-Default: tầng không có Light2D sẽ vẽ thành hình đen. Ánh sáng tự phát thì dùng Unlit.
        Shader unlit = Shader.Find("Sprites/Default");
        if (beamRenderer != null && unlit != null) beamRenderer.material = new Material(unlit);

        if (beamAnimator != null)
        {
            beamAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (beamAnimator.runtimeAnimatorController != null && beamAnimator.runtimeAnimatorController.animationClips.Length > 0)
                clipLength = beamAnimator.runtimeAnimatorController.animationClips[0].length;
        }
        beam.SetActive(false);
    }

    private void OnEnable() => player.OnRespawned += Play;
    private void OnDisable() => player.OnRespawned -= Play;

    private void OnDestroy()
    {
        if (beam != null) Destroy(beam);
    }

    private void Play()
    {
        if (beam == null) return;
        if (playRoutine != null) StopCoroutine(playRoutine);
        playRoutine = StartCoroutine(PlayOnce());
    }

    private IEnumerator PlayOnce()
    {
        beam.transform.position = transform.position + (Vector3)offset;
        if (beamRenderer != null && playerRenderer != null)
        {
            beamRenderer.sortingLayerID = playerRenderer.sortingLayerID;
            beamRenderer.sortingOrder = playerRenderer.sortingOrder + orderOffset;
        }
        beam.SetActive(true);
        if (beamAnimator != null) beamAnimator.Play(0, -1, 0f);          // luôn chạy từ khung đầu
        yield return new WaitForSeconds(clipLength);
        beam.SetActive(false);
        playRoutine = null;
    }
}
