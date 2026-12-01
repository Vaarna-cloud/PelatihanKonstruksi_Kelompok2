using System;
using System.Collections.Generic;
using UnityEngine;

public enum PPEType { Helmet, Goggles }

public class PPEManager : MonoBehaviour
{
    public static PPEManager Instance { get; private set; }
    readonly HashSet<PPEType> worn = new HashSet<PPEType>();
    public event Action OnChanged;   // dipakai HUD

    void Awake() => Instance = this;

    public bool IsWearing(PPEType t) => worn.Contains(t);

    public void Set(PPEType t, bool on)
    {
        if (on) worn.Add(t); else worn.Remove(t);
        OnChanged?.Invoke();
    }
}