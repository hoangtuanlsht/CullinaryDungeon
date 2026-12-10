using System.Collections;
using System.Collections.Generic;
using UnityEngine;


[RequireComponent(typeof(Collider2D))]
public class AbilityPickup : MonoBehaviour, Interact
{
    [SerializeField] private Ability ability;
    private Player player;

    private string FlagId => "ability_" + ability;
    private void Start()
    {
        if (WorldProgress.HasFlag(FlagId)) gameObject.SetActive(false);   // đã nhặt, scene vừa load lại
    }
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.gameObject.CompareTag("Player"))
        {
            player = collision.gameObject.GetComponent<Player>();
        }
    }
    private void OnTriggerExit2D(Collider2D collision)
    {
        if(collision.gameObject.CompareTag("Player"))
        {
            player = null;
        }
    }
    public void InteractWithObject()
    {
        if(player == null) return;
        player.Abilities.Unlock(ability);
        WorldProgress.SetFlag(FlagId);
        gameObject.SetActive(false);
    }
}
