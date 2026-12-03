using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class SkillPickUp : MonoBehaviour
{
    [SerializeField] private SkillData skill;
    private string flagId => "pickup_" + skill.SkillID;

    private void Start()
    {
        if(skill == null) return;
        if (WorldProgress.HasFlag(flagId)) gameObject.SetActive(false);
    }
    private void OnTriggerEnter2D(Collider2D other)
    {
        if(skill == null) return;
        if (!other.CompareTag("Player")) return;
        Player player = other.GetComponentInParent<Player>();
        if (player == null) return;
        player.Skills.UnlockNewSkill(skill.SkillID);
        if (player.Skills.Owned.Contains(skill.SkillID))
        {
            WorldProgress.SetFlag(flagId);
            gameObject.SetActive(false);
        }           
    }
}
