using UnityEngine;
using UnityEngine.InputSystem;

public class PPEDebugKeys : MonoBehaviour
{
    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || PPEManager.Instance == null) return;

        if (kb.hKey.wasPressedThisFrame)
        {
            bool now = !PPEManager.Instance.IsWearing(PPEType.Helmet);
            PPEManager.Instance.Set(PPEType.Helmet, now);
            Debug.Log("Helm dipakai: " + now);
        }
        if (kb.gKey.wasPressedThisFrame)
        {
            bool now = !PPEManager.Instance.IsWearing(PPEType.Goggles);
            PPEManager.Instance.Set(PPEType.Goggles, now);
            Debug.Log("Kacamata dipakai: " + now);
        }
    }
}