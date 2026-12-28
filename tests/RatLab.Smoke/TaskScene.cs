using System;
using System.Collections.Generic;
using UnityEngine;

// Return fresh arrays like the Unity scene scan. Deliver contacts explicitly for each bowl.
public static class TaskScene
{
    public static readonly MicrowaveTimerInteractable Kitchen = new(2), Storage = new(-2);
    public static ClogToiletInteractable[] Bowls = Array.Empty<ClogToiletInteractable>();
    public static Cloggable[] Paper = Array.Empty<Cloggable>();

    public static T[] Find<T>() =>
        typeof(T) == typeof(MicrowaveTimerInteractable) ? new[] { Storage, Kitchen } as T[] :
        typeof(T) == typeof(ClogToiletInteractable) ? Bowls as T[] :
        typeof(T) == typeof(Cloggable) ? Paper as T[] : throw new NotSupportedException(typeof(T).Name);

    // Dictionary.TryAdd is available in the game's runtime but absent from the CLR 4.8 reference assemblies.
    public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
    {
        if (dictionary.ContainsKey(key))
            return false;
        dictionary.Add(key, value);
        return true;
    }
}

public enum LevelId { Restaurant }
public class Level { public LevelId Id; }

public class MicrowaveTimerInteractable : Interactable
{
    public class Door : Behaviour { public V<bool> IsOpenVar = new(); }
    public Door MicrowaveDoor = new();
    public V<bool> IsOnVar = new();
    public MicrowaveTimerInteractable(float z) => transform.position.z = z;
}

public class Cloggable : Component
{
    public PickUpInteractable Item;
    public Collider Hit;
    public Cloggable(ulong id)
    {
        Item = new PickUpInteractable { ItemId = "paper", NetworkObjectId = id };
        Hit = new Collider { Parent = Item };
    }
    public bool TryGetComponent<T>(out T value) where T : class => (value = Item as T ?? Hit as T) != null;
}

public static class PhysicsExtensions
{
    public static int OverlapBoxNonAlloc(BoxCollider box, Collider[] results, int mask)
    {
        int n = Math.Min(results.Length, box.Contacts.Length);
        Array.Copy(box.Contacts, results, n);
        return n;
    }
}
