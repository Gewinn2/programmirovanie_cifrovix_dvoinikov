using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour {

    public Transform cameraPivot;
    public float walkSpeed = 4f;
    public float runSpeed = 8f;
    public float jumpHeight = 1.2f;
    public float gravity = -20f;
    public float lookSensitivity = 0.1f;

    private CharacterController controller;
    private float pitch;
    private float verticalVelocity;

    private void Awake() {
        controller = GetComponent<CharacterController>();
    }

    private void OnEnable() {
        SetCursorLocked(true);
    }

    private void Update() {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null) {
            return;
        }

        if (keyboard.escapeKey.wasPressedThisFrame) {
            SetCursorLocked(false);
        }
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) {
            SetCursorLocked(true);
        }

        if (mouse != null && cameraPivot != null && Cursor.lockState == CursorLockMode.Locked) {
            Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
            transform.Rotate(0f, delta.x, 0f);
            pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
            cameraPivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }

        float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        float z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        Vector3 move = Vector3.ClampMagnitude(transform.right * x + transform.forward * z, 1f);
        float speed = keyboard.leftShiftKey.isPressed ? runSpeed : walkSpeed;

        if (controller.isGrounded && verticalVelocity < 0f) {
            verticalVelocity = -2f;
        }
        if (controller.isGrounded && keyboard.spaceKey.wasPressedThisFrame) {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        verticalVelocity += gravity * Time.deltaTime;

        CollisionFlags flags = controller.Move((move * speed + Vector3.up * verticalVelocity) * Time.deltaTime);
        // удар головой о потолок: гасим скорость вверх, иначе персонаж "прилипает" и висит, пока она не истратится
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) {
            verticalVelocity = 0f;
        }
    }

    private static void SetCursorLocked(bool locked) {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
