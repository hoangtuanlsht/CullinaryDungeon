using System;
using System.Collections;
using System.Collections.Generic;
using Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerInputReader))]
public class Player : Character
{
    [Header("Movement")]
    public float speedWalk = 5f;
    public float speedRun = 5f;
    public float jumpForce = 10f;
    public bool isDoubleJump = true;
    public float footStepSpeed = 0.5f;
    public LayerMask groundLayer;
    [SerializeField] private CapsuleCollider2D bodyCollider;
    private PlayerInputReader input;


    [Header("Combat")]
    public float damage = 10f;
    [SerializeField] private float attackCooldown = 2f;
    [SerializeField] private float defendCooldown = 2f;
    private AttackArea attackOnHit;
    [SerializeField] private float hitStopDuration = 0.05f;
    private Coroutine hitStopRoutine;
    [SerializeField] private float recoilForce = 3f;
    [SerializeField] private float recoilTime = 0.1f;

    [Header("State Flags")]
    private bool isGrounded = true;
    private bool isDead = false;
    private bool isHurt = false;

    [Header("References")]
    [SerializeField] public Rigidbody2D rb;
    [SerializeField] private GameObject attackArea;
    [SerializeField] public GameObject interactUI;
    [SerializeField] private InventoryManager recycleableInventoryManager;
    [SerializeField] private GameObject cooking;

    [Header("Respawn")]
    [SerializeField] private Vector3 currentRespawnPosition;
    private string currentRespawnCameraName; // Ten VCam tuong ung voi Save Point hien tai
    private Coroutine respawnRoutine;
    private Coroutine hurtRoutine;
    public string RespawnSceneName { get; private set; }
    public string RespawnCheckPointId { get; private set; }
    public event Action OnSavePointChanged;
    public event Action OnRespawned;   // bắn sau khi đã load lại map và đặt Player ở điểm hồi sinh


    [Header("Slope")]
    [SerializeField] private PhysicsMaterial2D fullFriction;
    [SerializeField] private PhysicsMaterial2D noFriction;
    [SerializeField] private float maxSlopeAngle = 45f;
    [SerializeField] private float slopeCheckDistance = 0.5f;

    [Header("Knockback")]
    [SerializeField] private float knockbackForceX = 3f;

    private PlayerMovement movement;
    private PlayerCombat combat;
    private PlayerInteraction interaction;
    private Coroutine footStepLoop;

    [Header("Abilities")]
    [SerializeField] private PlayerAbilities abilities = new PlayerAbilities();
    public PlayerAbilities Abilities => abilities;

    [Header("Wall Jump (Module 7)")]
    public LayerMask wallLayer;                                  // tường nào bám được
    public float wallSlideSpeed = 2f;                            // ô/giây khi trượt
    public Vector2 wallJumpVelocity = new Vector2(4f, 8f);       // x: bật ra khỏi tường, y: bật lên
    public float wallJumpLockTime = 0.15f;                       // bỏ qua phím ngang trong lúc này
    private bool controlLocked;

    [Header("Ground Pound (Module 7)")]
    public float poundWindup = 0.15f;        // khựng lại trên không trước khi lao xuống
    public float poundSpeed = 20f;
    public float poundLandLock = 0.2f;       // đứng khựng sau khi chạm đất
    [SerializeField] private float poundDamage = 20f;
    [SerializeField] private float poundRadius = 1.5f;
    [SerializeField] private LayerMask poundHitLayer;            // tick Ground + layer của Enemy
    private readonly Collider2D[] poundHits = new Collider2D[16];

    [Header("Hunger(Module 8)")]
    [SerializeField] private PlayerHunger playerHunger = new PlayerHunger();
    public PlayerHunger PlayerHunger => playerHunger;
    [SerializeField] private float starveDamagePerSecond = 2f;   // mất máu mỗi giây khi Starving
    [SerializeField] private float fullRegenPerSecond = 1f;      // hồi máu mỗi giây khi Full
    [SerializeField] [Range(0f,1f)] private float starveHealthFloor = 0.2f;     // sàn: 20% máu tối đa
    private float timeHungerEffect = 0f;              // đếm thời gian để áp dụng hiệu ứng đói
    [SerializeField][Range(0f, 1f)] float respawnHungerRatio = 0.5f;

    [Header("Mana(Module 12)")]
    [SerializeField] private PlayerMana playerMana = new PlayerMana();
    [SerializeField] public UnityEngine.Transform skillOrigin;

    [SerializeField] private SkillDatabase skillDatabase;
    [SerializeField] private SkillData[] startingSkills;
    [SerializeField] public GameObject menuSkill;
    private PlayerSkills skills;

    public PlayerCombat Combat => combat;
    public PlayerMana PlayerMana => playerMana;
    public PlayerSkills Skills => skills;
    [Header("Swim")]
    [SerializeField] public LayerMask waterLayer;
    [SerializeField] private float swimSpeedX = 120f;
    [SerializeField] private float swimSpeedY = 100f;
    [SerializeField] private float swimDashSpeed = 220f;
     private float normalGravityScale;
    [SerializeField] private float swimGravityScale = 0.15f;
     private float normalDrag;
    [SerializeField] private float swimDrag = 4f;

    public float SwimSpeedX => swimSpeedX;
    public float SwimSpeedY => swimSpeedY;
    public float SwimDashSpeed => swimDashSpeed;    
    public float NormalGravityScale => normalGravityScale;
    public float SwimGravityScale => swimGravityScale;
    public float NormalDrag => normalDrag;
    public float SwimDrag => swimDrag;



    [ContextMenu("Unlock all slot")]    
    private void AddSlot()
    {
        skills.AddSlot();
        skills.UnlockNewSkill("skill_fire_ball");
        skills.EquipSkill(1, "skill_fire_ball");
    }
    [ContextMenu("Unlock swordwave skill")]
    private void UnlockSwordWave()
    {
        skills.UnlockNewSkill("skill_sword_wave");
        skills.EquipSkill(0, "skill_sword_wave");
    }

    public void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        normalGravityScale = rb.gravityScale;
        normalDrag = rb.drag;
        // trong Awake(), ngay sau rb = GetComponent<Rigidbody2D>();
        input = GetComponent<PlayerInputReader>();
        attackOnHit = attackArea.GetComponent<AttackArea>();
        if (interactUI != null)
        {
            interactUI.SetActive(false);
        }
        if (recycleableInventoryManager == null) Debug.LogError("Chưa gán InventoryManager!", this);
        //Kiểm tra điều kiện skillData và skillDatabase
        if(skillDatabase == null) Debug.LogError("Chưa gán SkillDatabase!", this);

        // Gán các plainclass
        movement = new PlayerMovement(this, rb, groundLayer, fullFriction, noFriction, maxSlopeAngle, slopeCheckDistance, bodyCollider, input);
        combat = new PlayerCombat(this, attackArea, attackCooldown, defendCooldown);
        interaction = new PlayerInteraction(interactUI, recycleableInventoryManager);
        skills = new PlayerSkills(this, skillDatabase);

        if (startingSkills != null)
        {
            bool equippedFirst = false;
            foreach (SkillData s in startingSkills)
            {
                if (s == null) continue;
                skills.UnlockNewSkill(s.SkillID);
                if(!equippedFirst) equippedFirst = skills.EquipSkill(0, s.SkillID);

            }
        }
        // Gán sự kiện
        abilities.OnUnlocked += a => Debug.Log($"Mở khóa kỹ năng: {a}");
        attackOnHit.OnAttackHit += (target) => HandleAttackHit(target);
        playerMana.OnManaLevelChanged += (current, max) => Debug.Log($"Mana thay đổi: {current}/{max}");
       
    }
    void Update()
    {
        if (controlLocked) return;
        movement.ReadJumpInput();

        if (input.AttackPressed && !combat.IsDefending && !movement.IsPounding && !combat.IsCasting)
        {
            bool pounded = !combat.IsAttacking && movement.TryStartPound();
            if (!pounded) combat.BufferAttack();          // trước đây là combat.TryAttack()
        }

        bool canAttack = !combat.IsDefending && !movement.IsPounding && !isHurt && !isDead
                         && !PauseController.IsGamePause;
        combat.Tick(canAttack);
        if (input.DefendHeld && (isGrounded || movement.IsInWater) && !combat.IsAttacking && !isHurt && !isDead && !combat.IsDefending)
        {
            combat.TryDefend();
        }
        if (input.Skill1Pressed && (isGrounded || movement.IsInWater) && !combat.IsAttacking && !isHurt && !isDead && !combat.IsDefending && !PauseController.IsGamePause)
        {
            combat.TryCastSkill(0);
        }
        if (input.Skill2Pressed && (isGrounded || movement.IsInWater) && !combat.IsAttacking && !isHurt && !isDead && !combat.IsDefending && !PauseController.IsGamePause)
        {
            combat.TryCastSkill(1);
        }
        if (input.CraftPressed && isGrounded && !combat.IsAttacking && !combat.IsDefending && !isDead)
        {
            cooking.SetActive(!cooking.activeSelf);
        }
        if (input.MenuSkillPressed && menuSkill != null)
        {
            if (menuSkill.activeSelf)
            {
                menuSkill.SetActive(false);          // đang mở -> đóng
            }
            else if (!PauseController.IsGamePause && !isHurt && (isGrounded||movement.IsInWater)
                     && !combat.IsAttacking && !combat.IsDefending && !IsDead)
            {
                menuSkill.SetActive(true);           // đang đóng -> mở
            }
        }
        if (input.InteractPressed)
        {
            interaction.TryInteract();
        }
        if (PauseController.IsGamePause)
        {
            rb.velocity = Vector2.zero;
            movement.StopFootStepIfPlaying();
            return;
        }
        movement.IsRunning = input.RunHeld;
        if (!isDead)
        {
            playerHunger.UpdateHungerLevel(Time.deltaTime);
            playerMana.Regeneration(Time.deltaTime);
            ApplyHungerEffects(Time.deltaTime);
        }        
    }
    void FixedUpdate()
    {
        if (controlLocked) return;
        bool blockMovement = isDead || isHurt || combat.IsDefending;
        movement.PhysicsTick(blockMovement , combat.IsBusy);
        if(!abilities.Has(Ability.Swim) && movement.IsInWater)
        {
           DieByHazard();
        }
        float maxFallSpeed = movement.IsPounding ? poundSpeed : 15f; if (rb.velocity.y < -maxFallSpeed)
        {
            rb.velocity = new Vector2(rb.velocity.x, -maxFallSpeed);
        }
        isGrounded = movement.IsGrounded;

        if (isDead)
        {
            rb.velocity = Vector2.zero;
            return;
        }
        if (isHurt)
        {
            return;
        }
        if (combat.IsDefending)
        {
            rb.velocity = Vector2.zero;
            ChangedAnim("Defend");
            return;
        }
        if (combat.IsAttacking)
        {
            //rb.velocity = new Vector2(0, rb.velocity.y);
            return;
        }
    }
    public override void OnInit()
    {
        base.OnInit();
        isDead = false;
        if (hurtRoutine != null) { StopCoroutine(hurtRoutine); hurtRoutine = null; }
        isHurt = false;
        ChangedAnim("Idle");
        combat.ForceIdle();
        movement.ResetTransientState();
    }
    public override void OnDespawn()
    {
        base.OnDespawn();
    }
    public override void OnDeath()
    {
        base.OnDeath();
        isDead = true;
        //Invoke("OnInit",2f);
        ScheduleRespawn(2f);
    }
    private void DieByHazard()
    {
        if (isDead) return;
        ChangedAnim("Dead");
        isDead = true;
        Debug.Log("Dead");
        ScheduleRespawn(2f);
    }
    public override void OnHit(float damage, UnityEngine.Transform attacker)
    {
        if (combat.IsDefending)
        {
            Debug.Log("Da do don! Khong nhan sat thuong.");
            return;
        }
        base.OnHit(damage, attacker);
        if (!IsDead)
        {
            ChangedAnim("Hurt");
            isHurt = true;
            combat.ClearAttackBuffer();
            rb.velocity = Vector2.zero;
            float knockbackDirection = transform.position.x < attacker.position.x ? -1f : 1f;
            rb.AddForce(new Vector2(knockbackDirection * knockbackForceX, 0), ForceMode2D.Impulse);
            if (hurtRoutine != null) StopCoroutine(hurtRoutine);
            hurtRoutine = StartCoroutine(HurtRoutine());
        }
    }
    public void AnimEvent_HitboxOn() => combat.SetHitbox(true);
    public void AnimEvent_ReleaseSkill() => combat.ReleaseSkill();
    public void AnimEvent_HitboxOff() => combat.SetHitbox(false);
    /// PlayerMovement gọi khi cú dậm chạm đất. Trả về true nếu có sàn bị phá (để lao tiếp).
    internal bool OnPoundLanded()
    {
        SoundManager.Play("Attack");         // tạm dùng tiếng có sẵn
        bool broke = false;
        int count = Physics2D.OverlapCircleNonAlloc(transform.position, poundRadius, poundHits, poundHitLayer);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = poundHits[i];
            if (c.TryGetComponent(out BreakableFloor floor))
            {
                floor.Break();
                broke = true;
            }
            else if (c.CompareTag("Enemy") && c.TryGetComponent(out Character enemy))
            {
                enemy.OnHit(poundDamage, transform);
            }
        }
        return broke;
    }
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        SetHealth(health + amount);
    }
    public void Feed(float amount)
    {
        if (IsDead || amount <= 0f) return;
        PlayerHunger.EatFood(amount);
    }
    public bool TryConsumeFood(ConsumableItem item)
    {
        if(item == null || isDead) return false;
        bool canHeal = item.healthRecovery > 0f && health < MaxHealth;
        bool canFeed = item.hungerRecovery > 0f && !PlayerHunger.IsFull;
        bool canRestoreMana = item.manaRecovery > 0f && playerMana.ManaLevel < playerMana.ManaMaxLevel;
        if (!canHeal && !canFeed && !canRestoreMana) return false;
        Feed(item.hungerRecovery);
        Heal(item.healthRecovery);
        PlayerMana.AddMana(item.manaRecovery);
        return true;
    }
    private void ApplyHungerEffects(float deltaTime)
    {
        if (playerHunger.IsPaused) return;
        HungerState state = playerHunger.HungerState;
        if(state != HungerState.Full && state != HungerState.Starving)
        {
            timeHungerEffect = 0f;
            return;
        }
        timeHungerEffect += deltaTime;
        if(timeHungerEffect < 1f) return;        // áp dụng mỗi giây
        timeHungerEffect -= 1f;

        if (state == HungerState.Starving)
        {
            float floor = maxhealth * starveHealthFloor;
            if(health > floor)
            {
                float newHealth = health - starveDamagePerSecond;
                SetHealth(Mathf.Max(newHealth, floor));
            }
        }
        else if(state == HungerState.Full)
        {
            if(health < maxhealth)
            {
                SetHealth(health + fullRegenPerSecond);
            }
        }
    }
    // Cac ham noi bo duoi day duoc PlayerMovement/PlayerCombat (plain class, khong co Invoke/
    // InvokeRepeating rieng) nho Player thuc thi ho - giu dung co che timing goc.
    internal void StartFootStepLoop()
    {
        StopFootStepLoop();
        footStepLoop = StartCoroutine(FootStepRoutine());
    }
    internal void StopFootStepLoop()
    {
        if (footStepLoop != null) { StopCoroutine(footStepLoop); footStepLoop = null; }
    }
    private IEnumerator FootStepRoutine()
    {
        var wait = new WaitForSeconds(footStepSpeed);      // tạo 1 lần, không cấp phát lại mỗi vòng
        while (true)
        {
            SoundManager.Play(movement.IsRunning ? "Run" : "Step");   // sửa lỗi 3: hỏi lại mỗi nhịp
            yield return wait;
        }
    }
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Coin"))
        {
            PlayerWallet.Add(1);
            PoolManager.Despawn(collision.gameObject);
        }
        if (collision.CompareTag("DeadZone"))
        {
            DieByHazard();
        }
        interaction.HandleTriggerEnter(collision);
    }
    private void OnTriggerStay2D(Collider2D collision)
    {
        interaction.HandleTriggerEnter(collision);
    }
    private void OnTriggerExit2D(Collider2D collision)
    {
        interaction.HandleTriggerExit(collision);
    }
    private void RespawnAtSavePoint()
    {
        OnInit();
        playerHunger.AtLeastHunger(respawnHungerRatio);
        playerMana.AddMana(playerMana.ManaMaxLevel);
        transform.position = currentRespawnPosition;

        if (rb != null)
        {
            rb.velocity = Vector2.zero;
        }
        StartCoroutine(ReloadMapAndRespawn());
    }
    public void UpdateSavePoint(Vector3 newSavePosition, string cameraName, string checkPointId = null, string sceneName = null)
    {
        currentRespawnPosition = newSavePosition;

        if (!string.IsNullOrEmpty(cameraName))
        {
            currentRespawnCameraName = cameraName;
        }
        if (!string.IsNullOrEmpty(checkPointId))
        {
            RespawnCheckPointId = checkPointId;
            RespawnSceneName = sceneName;
        }
        OnSavePointChanged?.Invoke();
        Debug.Log("Da cap nhat diem hoi sinh moi tai: " + currentRespawnPosition + " | Camera: " + currentRespawnCameraName);
    }
    /// [Module 10] Nạp save: đặt điểm hồi sinh mà KHÔNG bắn OnSavePointChanged (đang nạp, không phải vừa chạm checkpoint).
    public void RestoreSavePoint(Vector3 position, string checkpointId, string sceneName)
    {
        currentRespawnPosition = position;
        currentRespawnCameraName = null;
        RespawnCheckPointId= checkpointId;
        RespawnSceneName = sceneName;
    }
    private IEnumerator ReloadMapAndRespawn()
    {
        string currentSceneName = "";
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (scene.name != "PersistentGameplay")
            {
                currentSceneName = scene.name;
                break;
            }
        }
        if (string.IsNullOrEmpty(currentSceneName))
        {
            Debug.LogWarning("Khong tim thay scene map nao de load lai!");
        }
        else
        {
            yield return SceneManager.UnloadSceneAsync(currentSceneName);
            yield return SceneManager.LoadSceneAsync(currentSceneName, LoadSceneMode.Additive);
            SceneManager.SetActiveScene(SceneManager.GetSceneByName(currentSceneName));
        }

        transform.position = currentRespawnPosition;

        RestoreVirtualCameraForSavePoint();
        OnRespawned?.Invoke();   // RespawnFX phát cột sáng chỗ Player xuất hiện

        Debug.Log("Da tai lai map va hoi sinh thanh cong tai Save Point!" + currentSceneName);
    }
    private void RestoreVirtualCameraForSavePoint()
    {
        CinemachineVirtualCamera[] allCams = FindObjectsOfType<CinemachineVirtualCamera>();

        if (allCams.Length == 0 || string.IsNullOrEmpty(currentRespawnCameraName)) return;

        bool found = false;

        foreach (CinemachineVirtualCamera cam in allCams)
        {
            if (cam.name == currentRespawnCameraName)
            {
                cam.Priority = 10;
                found = true;
                Debug.Log("Da khoi phuc Virtual Camera theo Save Point: " + cam.name);
            }
            else
            {
                cam.Priority = 0;
            }
        }

        if (!found)
        {
            Debug.LogWarning("Khong tim thay Virtual Camera ten: " + currentRespawnCameraName + " sau khi reload scene.");
        }
    }
    private void ScheduleRespawn(float delay)
    {
        if (respawnRoutine != null) return;                // đã hẹn rồi thì không hẹn lần hai
        respawnRoutine = StartCoroutine(RespawnAfter(delay));
    }

    private IEnumerator RespawnAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        respawnRoutine = null;
        RespawnAtSavePoint();
    }
    private void HandleAttackHit(UnityEngine.Transform target)
    {
        if (combat.TryRegisterHit())
        {
            Debug.Log($"Da chem trung");
            movement.ApplyRecoil(target,recoilForce,recoilTime);
            StartHitStop();
        }
    }
    private void StartHitStop()
    {
        // TODO 1: nếu game đang pause thì không làm gì
        if(PauseController.IsGamePause) return;
        // TODO 2: nếu đang có một hitstop chạy dở thì dừng nó lại
        //         (gợi ý: bạn đã làm việc này với hurtRoutine trong OnHit)
        if (hitStopRoutine != null) { StopCoroutine(hitStopRoutine); hitStopRoutine = null; }
        hitStopRoutine = StartCoroutine(HitStopRoutine());
    }
    private IEnumerator HitStopRoutine()
    {
        // TODO 3: dừng thời gian
        Time.timeScale = 0f;
        // TODO 4: chờ hitStopDuration theo thời gian THẬT
        yield return new WaitForSecondsRealtime(hitStopDuration);
        // TODO 5: trả thời gian về bình thường — nhưng chỉ khi không đang pause
        if(!PauseController.IsGamePause) Time.timeScale = 1f;
        else
        {
            Time.timeScale = 0f;
        }
        hitStopRoutine = null;
    }
    private IEnumerator HurtRoutine()
    {
        yield return new WaitForSeconds(0.5f);
        isHurt = false;
        hurtRoutine = null;
    }
    public void BeginTransition()
    {
        input.SetGameplayEnabled(false);
        controlLocked = true;
        interaction.ClearAll();              // cửa/NPC ở scene cũ sắp bị huỷ, không được giữ tham chiếu
        movement.StopFootStepIfPlaying();
        rb.velocity = Vector2.zero;
        rb.simulated = false;                // không rơi trong lúc scene đang load
    }
    public void EndTransition(Vector3 position, ExitDirection dir, Vector2 velocityBefore)
    {
        transform.position = position;
        rb.simulated = true;

        if (dir == ExitDirection.Left || dir == ExitDirection.Right)
        {
            float sign = dir == ExitDirection.Left ? -1f : 1f;
            transform.localScale = new Vector3(sign, 1f, 1f);          // giữ hướng nhìn
            rb.velocity = new Vector2(sign * Mathf.Abs(velocityBefore.x), 0f);
        }
        else if (dir == ExitDirection.Up)
        {
            rb.velocity = new Vector2(0f, jumpForce);                  // chui lên từ lỗ sàn → bật lên qua mép (không bị cắt nhảy nếu đã sửa theo A1 mục 3)
        }
        else // Down
        {
            rb.velocity = new Vector2(0f, Mathf.Min(velocityBefore.y, 0f)); // giữ đà rơi
        }
        input.SetGameplayEnabled(true);
        controlLocked = false;
    }
    private void OnDisable()
    {
        if (hitStopRoutine == null) return;              // không có hitstop → không phải việc của mình
        if (!PauseController.IsGamePause) Time.timeScale = 1f;
        hitStopRoutine = null;
    }
}

