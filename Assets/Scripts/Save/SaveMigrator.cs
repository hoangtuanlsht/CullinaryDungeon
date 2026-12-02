using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class SaveMigrator
{
    public const int CurrentVersion = 4;

    /// Nâng cấp tại chỗ lên CurrentVersion. false nếu không dùng được (hỏng, hoặc mới hơn bản game).
    public static bool TryUpgrade(SaveData d)
    {
        if (d == null || d.version <= 0) return false;
        if (d.version > CurrentVersion)
        {
            Debug.LogWarning($"Save phiên bản {d.version}, game chỉ hiểu tới {CurrentVersion}: không nạp.");
            return false;
        }
        while (d.version < CurrentVersion)
        {
            switch (d.version)
            {
                case 1:
                    Migrate_1_to_2(d); break;
                case 2:
                    Migrate_2_to_3(d); break;
                case 3:
                    Migrate_3_to_4(d); break;
                default:
                    Debug.LogError($"Thiếu bước nâng cấp từ phiên bản {d.version}");
                    return false;
            }
        }
        return true;
    }
    /// v1 chưa có thời gian chơi. JsonUtility đã để 0; ghi rõ ra đây để mọi bước nâng cấp đều có một hàm,
    /// kể cả bước mà giá trị mặc định tình cờ đã đúng.
    private static void Migrate_1_to_2(SaveData d)
    {
        d.playTimeSecond = 0f;
        d.version = 2;
    }
    private static void Migrate_2_to_3(SaveData d)
    {
        d.player.mana = float.MaxValue;
        d.version = 3;
    }
    private static void Migrate_3_to_4(SaveData d)
    {
        d.player.owned = new List<string>();
        d.player.equipped = new string[2];
        d.player.unlockedSlots = 1;
        if (((Ability)d.player.abilities & Ability.SwordWave) != 0)
        {
            d.player.owned.Add("skill_sword_wave");
            d.player.equipped[0] = "skill_sword_wave";
        }
        d.version = 4;
    }
    //MainMenu dùng để bật/tắt nút Continue.
    public static bool CanContinue() => SaveSystem.TryLoad(out SaveData d) && TryUpgrade(d);
}
