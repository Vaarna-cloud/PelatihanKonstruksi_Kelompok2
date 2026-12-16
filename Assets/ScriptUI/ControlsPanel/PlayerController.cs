using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public Transform cam;
    public float speed = 3f, lookSpeed = 0.12f, turnKeys = 90f;
    CharacterController cc;
    float pitch, vy;

    void Awake() => cc = GetComponent<CharacterController>();

    void Update()
    {
        var kb = Keyboard.current; var ms = Mouse.current;
        if (kb == null) return;

        float yaw = 0f;
        if (kb.leftArrowKey.isPressed)  yaw   -= turnKeys * Time.deltaTime;
        if (kb.rightArrowKey.isPressed) yaw   += turnKeys * Time.deltaTime;
        if (kb.upArrowKey.isPressed)    pitch -= turnKeys * Time.deltaTime;
        if (kb.downArrowKey.isPressed)  pitch += turnKeys * Time.deltaTime;
        if (ms != null && ms.leftButton.isPressed)   // ini klik kiri buat nengok ya
        {
            Vector2 d = ms.delta.ReadValue();
            yaw += d.x * lookSpeed; pitch -= d.y * lookSpeed;
        }
        pitch = Mathf.Clamp(pitch, -80f, 80f);
        transform.Rotate(0f, yaw, 0f);
        if (cam) cam.localRotation = Quaternion.Euler(pitch, 0f, 0f);

        float x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
        float z = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
        Vector3 move = (transform.right * x + transform.forward * z).normalized * speed;
        vy = cc.isGrounded ? -1f : vy - 9.81f * Time.deltaTime;
        move.y = vy;
        cc.Move(move * Time.deltaTime);
    }
}