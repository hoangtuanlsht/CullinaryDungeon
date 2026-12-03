using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;


public class MenuSkillSlot : MonoBehaviour, IPointerClickHandler
{
    [Header("UI References")]
    [SerializeField] private Image itemIcon;

    private MenuSkill _manager;
    private SkillData _currentData; 
    public SkillData CurrentData => _currentData;

    public void ConfigureCell(MenuSkill manager, SkillData data)
    {
        _manager = manager;
        _currentData = data;
        if (data != null)
        {
            itemIcon.sprite = data.SkillIcon;
            itemIcon.enabled = true;
        }
        else
        {
            itemIcon.sprite = null;
            itemIcon.enabled = false;
        }
    }
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            if (_manager != null && _currentData != null)
            {
                _manager.OnSkillClicked(_currentData);
            }
        }
    }
    public void SetSelected(bool selectSkill)
    {
        itemIcon.color = selectSkill ? Color.green : Color.white;
    }
}