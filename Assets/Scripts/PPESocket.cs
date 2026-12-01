using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(XRSocketInteractor))]
public class PPESocket : MonoBehaviour
{
    public PPEType type;
    XRSocketInteractor socket;

    void Awake() => socket = GetComponent<XRSocketInteractor>();

    void OnEnable()
    {
        socket.selectEntered.AddListener(OnWear);
        socket.selectExited.AddListener(OnRemove);
    }

    void OnDisable()
    {
        socket.selectEntered.RemoveListener(OnWear);
        socket.selectExited.RemoveListener(OnRemove);
    }

    void OnWear(SelectEnterEventArgs a)  => PPEManager.Instance.Set(type, true);
    void OnRemove(SelectExitEventArgs a) => PPEManager.Instance.Set(type, false);
}