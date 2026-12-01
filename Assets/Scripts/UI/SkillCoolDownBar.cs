using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkillCoolDownBar : MonoBehaviour
{
    [SerializeField] private Image skillCanvas;
    [SerializeField] private Image imageFill;
    [SerializeField] private TextMeshProUGUI textRemaining;
    [SerializeField] private Image skillImage;
    [SerializeField] private CanvasGroup canvasGroup;

    private Coroutine flashRoutine;
    
    [SerializeField] private int slot;


    [SerializeField]private Player player;
    private bool wasReady = true;   // true: vào game không bị tính là "vừa hồi xong"
    private Color originalColor;
    private int lastTenths = -1;
    private void Awake()
    {
        originalColor = skillCanvas.color;
    }
    private void Start()
    { 
        Refresh();
        RefreshSlot();
        SaveManager.Instance.OnGameStateRestored += Refresh;
        SaveManager.Instance.OnGameStateRestored += RefreshSlot;

        player.Skills.OnEquippedChanged += HandleEquippedChange;
        player.Skills.OnSlotsChanged += HandleSlotsChange;
    }
    private void Update()
    {
        if(canvasGroup.alpha <= 0) return;

        SkillCoolDownChanged(player.Combat.GetRemaining(slot),player.Combat.GetProgress(slot));
        
        bool ready = player.Combat.GetProgress(slot) >= 1f;
        if (ready && !wasReady)
        {
            StartFlash();
        }
        wasReady = ready;
    }
    private void OnEnable()
    {
        player.PlayerMana.OnManaLevelChanged += HandleManaLevelChanged;

    }
    private void OnDisable()
    {
        player.PlayerMana.OnManaLevelChanged -= HandleManaLevelChanged;
        
    }
    private void HandleEquippedChange(int slotChanged)
    {
        if (slotChanged != slot) return;
        RefreshSlot();
    }
    private void HandleSlotsChange(int slots)
    {
        RefreshSlot();
    }
    private void HandleManaLevelChanged(float current,float max)
    {
        Refresh();
    }
    public void SkillCoolDownChanged(float remaining,float progress)
    {
        imageFill.fillAmount = progress;
        if(remaining == 0) { textRemaining.gameObject.SetActive(false); lastTenths = -1; return; }
        else
        {
            int tenths = Mathf.CeilToInt(remaining * 10f);
            if(tenths != lastTenths)
            {
                lastTenths = tenths;
                textRemaining.gameObject.SetActive(true);
                textRemaining.text = tenths == 0 ? "" : (tenths / 10f).ToString("0.0");
            }
        }
    }
    private void Refresh()
    {    
        
        if (player.PlayerMana.ManaLevel < player.Combat.CostOf(slot))
        {
            skillCanvas.color = Color.red;
            Color color = skillCanvas.color;
            color.a = 0.5f;
            skillCanvas.color = color;
        }
        else
        {
            skillCanvas.color = originalColor;
            Color color = skillCanvas.color;
            color.a = 0f;
            skillCanvas.color = color;
        }
        

    }
    private void RefreshSlot()
    {
        SkillData skill = player.Skills.GetEquipped(slot);
        if (slot >= player.Skills.UnlockedSlots || skill == null)
        {
            Debug.Log("SkillCoolDownBar: Slot " + slot + " is not unlocked or has no skill equipped.");
            canvasGroup.alpha = 0;
            return;
        }

        canvasGroup .alpha = 1;
        if (skill.SkillIcon != null) skillImage.sprite = skill.SkillIcon;
        wasReady = player.Combat.GetProgress(slot) >= 1f;
        lastTenths = -1;
    }
    private void StartFlash()
    {
        if (flashRoutine != null){
            StopCoroutine(flashRoutine);
        }
        flashRoutine = StartCoroutine(FlashRoutine());
    }
    private IEnumerator FlashRoutine()
    {
        float flashDuration = 0.25f;
        float elapsed = 0f;
        while (elapsed < flashDuration)
        {
            elapsed += Time.deltaTime;
            float alpha = 1f - elapsed / flashDuration;
            Color color = skillCanvas.color;
            color.a = alpha;
            skillCanvas.color = color;
            yield return null;
        }
        Refresh();
    }
    private void OnDestroy()
    {
        if (SaveManager.Instance != null)
        {
            SaveManager.Instance.OnGameStateRestored -= Refresh;
            SaveManager.Instance.OnGameStateRestored -= RefreshSlot;
        }
        player.Skills.OnEquippedChanged -= HandleEquippedChange;
        player.Skills.OnSlotsChanged -= HandleSlotsChange;
    }
}
