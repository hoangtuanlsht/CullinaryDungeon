using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerSkills
{
    private List<string> owned = new List<string>();       
    private string[] equipped = new string[MaxSlots]; 
    private int unlockedSlots = 1;
    private const int MaxSlots = 2;
    private Player player;
    private SkillDatabase skillDatabase;

    public IReadOnlyList<string> Owned => owned.AsReadOnly();
    public int UnlockedSlots => unlockedSlots;

    public event Action<int> OnEquippedChanged; 
    public event Action<int> OnSlotsChanged; 
    public event Action<string> OnOwnedChanged;

    public PlayerSkills(Player player, SkillDatabase skillDatabase)
    {
        this.player = player;
        this.skillDatabase = skillDatabase;
    }
    private void NotifyEquippedChanged(int slotIndex)
    {
        OnEquippedChanged?.Invoke(slotIndex);
    }
    public bool UnlockNewSkill(string skillId)
    {
        if (!skillDatabase.TryGet(skillId, out SkillData _))
        {
            Debug.LogWarning("Id không có trong database");
            return false;
        }
        if (!owned.Contains(skillId))
        {
            owned.Add(skillId);
            
            OnOwnedChanged?.Invoke(skillId);
            return true;
        }
        return false;
    }
    // Từ chối trang bị skill nếu skill đó đã được trang bị ở ô khác
    public bool EquipSkill(int slotIndex, string skillId)
    {
        
        if (slotIndex < 0 || slotIndex >= equipped.Length)
        {
            Debug.LogWarning("Invalid slot index.");
            return false;
        }
        if (slotIndex >= unlockedSlots)
        {
            Debug.LogWarning("Ô này đang khóa");
            return false;
        }
        if (!owned.Contains(skillId))
        {
            Debug.LogWarning("Skill chưa được sở hữu");
            return false;
        }
        if(player.Combat.IsCasting)
        {
            Debug.LogWarning("Skill này đang được thi triển.");
            return false;
        }
        if (equipped[slotIndex] == skillId) return true;
        //Từ chối đổi skill khi đổi ô khác
        for (int i = 0; i < equipped.Length; i++)
        {
            if (equipped[i] == skillId && i != slotIndex)
            {
                Debug.LogWarning("Skill này đã được trang bị ở ô khác.");
                return false;
            }
        }
        equipped[slotIndex] = skillId;
        NotifyEquippedChanged(slotIndex);
        return true;
    }
    public bool UnequipSkill(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= equipped.Length)
        {
            Debug.LogWarning("Invalid slot index.");
            return false;
        }
        if(player.Combat.IsCasting)
        {
            Debug.LogWarning("Skill này đang được thi triển.");
            return false;
        }
        if(string.IsNullOrEmpty(equipped[slotIndex]))
        {
            Debug.LogWarning("Ô này chưa được trang bị skill.");
            return false;
        }
        equipped[slotIndex] = null;
        NotifyEquippedChanged(slotIndex);
        return true;
    }
    public bool AddSlot()
    {
        if (unlockedSlots >= equipped.Length)
        {
            Debug.LogWarning("All slots are already unlocked.");
            return false;
        }
        unlockedSlots++;
        OnSlotsChanged?.Invoke(unlockedSlots);
        return true;
    }
    public SkillData GetSkillData(string skillId)
    {
        if(skillDatabase.TryGet(skillId, out SkillData skillData))
        {   
            return skillData;
        }
        else
        {
            Debug.LogWarning($"Skill data not found for skill ID: {skillId}");
        }
        return null;
    }
    public SkillData GetEquipped(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= equipped.Length)
        {
            Debug.LogError("Invalid slot index.");
            return null;
        }
        string id = equipped[slotIndex];
        if(string.IsNullOrEmpty(id))
        {
            return null;
        }
        return GetSkillData(id);
    }
    public int GetSkillSlot(string skillId)
    {
        for (int i = 0; i < equipped.Length; i++)
        {
            if (equipped[i] == skillId)
            {
                return i;
            }
        }
        return -1; // Skill not found in any slot
    }

    public void CaptureTo(PlayerSave playerSave)
    {
        playerSave.owned = new List<string>(owned);
        playerSave.equipped = (string[])equipped.Clone();
        playerSave.unlockedSlots = unlockedSlots;
    }
    public void RestoreFrom(PlayerSave playerSave)
    {
        Clear();
        if(playerSave.owned != null)
        {
            foreach (var skillId in playerSave.owned)
            {
                if (!skillDatabase.TryGet(skillId, out SkillData _))
                {
                    Debug.LogWarning($"Skill ID {skillId} not found in database. Skipping.");
                    continue;
                }
                if(!owned.Contains(skillId))
                {
                    owned.Add(skillId);
                }
                
            }
        }
        
        unlockedSlots = Mathf.Clamp(playerSave.unlockedSlots, 1, MaxSlots);
        if (playerSave.equipped != null)
        {
            int count = Mathf.Min(MaxSlots, playerSave.equipped.Length);
            for (int i = 0; i < count && i < unlockedSlots; i++)
            {
                string id = playerSave.equipped[i];
                if(string.IsNullOrEmpty(id)) continue;
                if (!owned.Contains(id)) continue;
                if(Array.IndexOf(equipped,id) >=0) continue;
                equipped[i] = id;
            }
        }
        
    }
    public void Clear()
    {
        owned.Clear();
        Array.Clear(equipped, 0, equipped.Length);
        unlockedSlots = 1;
    }
}
