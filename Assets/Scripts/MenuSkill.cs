using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MenuSkill : MonoBehaviour
{
    [SerializeField] private SkillData[] SkillList;
    [SerializeField] private TextMeshProUGUI skillNameText;
    [SerializeField] private TextMeshProUGUI skillCostText;
    [SerializeField] private TextMeshProUGUI skillCoolDownText;
    [SerializeField] private TextMeshProUGUI skillDescriptionText;
    [SerializeField] private GameObject equipButton1;
    [SerializeField] private GameObject equipButton2;
    [SerializeField] private GameObject unequipButton;

    [SerializeField] private MenuSkillSlot slotPrefab;
    [SerializeField] private Transform slotContainer;
    [SerializeField] private Player player;
    private string selectedSkillId;

    private void OnEnable()
    {
        ReBuildList();
        PauseController.SetPause(true);
    }
    private void OnDisable()
    {
        PauseController.SetPause(false);
    }
    public void OnSkillClicked(SkillData skill)
    {
        selectedSkillId = skill.SkillID;
        ShowSkillInfo(skill.SkillID);
        foreach(MenuSkillSlot slot in slotContainer.GetComponentsInChildren<MenuSkillSlot>())
        {
            slot.SetSelected(slot.CurrentData.SkillID == selectedSkillId);
        }
    }
    public void ShowSkillInfo(string skillId)
    {
        SkillData skill = player.Skills.GetSkillData(skillId);
        if (skill == null)
        {
            return;
        }
        skillNameText.text = skill.SkillName;
        skillCostText.text = "Mana:     " + skill.ManaSpend.ToString();
        skillCoolDownText.text = "Hồi chiêu:  " + skill.CoolDown.ToString() + "s";
        skillDescriptionText.text = "Mô tả: " + skill.Description;
        equipButton1.SetActive(true);
        if(player.Skills.UnlockedSlots >= 2)
        {
            equipButton2.SetActive(true);
        }
        int slot = player.Skills.GetSkillSlot(skillId);
        unequipButton.SetActive(slot >= 0);

        
    }   
    public void HideSkillInfo()
    {
        skillNameText.text = "";
        skillCostText.text = "";
        skillCoolDownText.text = "";
        skillDescriptionText.text = "";
        equipButton1.SetActive(false);
        equipButton2.SetActive(false);
        unequipButton.SetActive(false);
    }
    public void ReBuildList()
    {
        if (slotPrefab == null)
        {
            Debug.LogError("Slot Prefab is not assigned in the inspector.");
            return;
        }
        if (slotContainer == null)
        {
            Debug.LogError("Slot Container is not assigned in the inspector.");
            return;
        }
        HideSkillInfo();
        foreach (Transform child in slotContainer)
        {
            Destroy(child.gameObject);
        }
        foreach (string s in player.Skills.Owned)
        {
            SkillData skill = player.Skills.GetSkillData(s);
            if (skill != null)
            {
                
                
                MenuSkillSlot slot = Instantiate(slotPrefab, slotContainer);
                slot.ConfigureCell(this, skill);
            }
        }
        equipButton1.SetActive(false);
        equipButton2.SetActive(false);
        unequipButton.SetActive(false);
        selectedSkillId = null;
    }
    public void EquipSkillToSlot(int slot)
    {

        if(slot < 0 || slot >= player.Skills.UnlockedSlots)
        {
            Debug.LogWarning($"Invalid slot index: {slot}. Cannot equip skill.");
            return;
        }   
        if (string.IsNullOrEmpty(selectedSkillId))
        {
            Debug.LogWarning("No skill selected to equip.");
            return;
        }
        if (!player.Skills.EquipSkill(slot, selectedSkillId))
        {
            Debug.LogWarning($"Failed to equip skill {selectedSkillId} to slot {slot}. It may already be equipped in another slot."); return;
        }
        ShowSkillInfo(selectedSkillId);
    }
    public void UnEquipSkillToSlot()
    {     
        int slot = player.Skills.GetSkillSlot(selectedSkillId);
        if (player.Skills.GetEquipped(slot).SkillID == selectedSkillId)
        {
            player.Skills.UnequipSkill(slot);
            ShowSkillInfo(selectedSkillId);
        }   
        
    }
}
