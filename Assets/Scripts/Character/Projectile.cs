using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public abstract class Projectile: MonoBehaviour ,IPoolable
{
    public virtual void Launch(Vector2 dir) { }
    public virtual void OnSpawned()
    {
        
    }

    public virtual void OnDespawned()
    {
        
    }
}
