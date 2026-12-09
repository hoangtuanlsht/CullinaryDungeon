using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ItemClass : MonoBehaviour, IPoolable
{
    public ItemItem itemData; // Bạn kéo file ScriptableObject vật phẩm vào ô này trong Inspector
    public int amount = 1;
    public Rigidbody2D rb;
    private Collider2D col;
    public LayerMask groundLayer;
    
    public void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<Collider2D>();
    }
    public void OnSpawned()
    {
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.velocity = Vector2.zero;
    }
    public void OnDespawned() { }
    public void Update()
    {
        if (rb.bodyType == RigidbodyType2D.Dynamic && CheckGrounded())
        {
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.velocity = Vector2.zero;
        }
    }
    public void HaverstItem()
    {
        InventoryManager.Instance.AddItem(itemData,1);
        PoolManager.Despawn(gameObject);
    }
    
    private bool CheckGrounded()
    {
        Bounds b = col.bounds;
        // tia bắt đầu từ đáy collider, chỉ dò thêm một chút
        Vector2 origin = new Vector2(b.center.x, b.min.y);
        return Physics2D.Raycast(origin, Vector2.down, 0.05f, groundLayer);
    }

}
