using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Draws no more often than there is something to see. A computer with simple graphics then keeps
/// its power for speech recognition, and a laptop its battery.
/// </summary>
public class FrameRate : MonoBehaviour
{
    [SerializeField] private VoicePanel panel;

    private const int Smooth = 1, Calm = 2, Still = 6; // draw every n-th frame of about 60 per second
    private const float StillAfter = 1.5f;             // long enough for the animations that a click starts

    private float lastInput;

    private void Awake()
    {
        // Vertical sync does not slow down the frames that are not drawn, and those would keep a core busy
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
    }

    private void Update()
    {
        if (HasInput()) lastInput = Time.unscaledTime;
        bool isStill = Time.unscaledTime - lastInput > StillAfter;
        OnDemandRendering.renderFrameInterval = !isStill ? Smooth : panel.IsMoving ? Calm : Still;
    }

    private static bool HasInput()
    {
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        return keyboard != null && keyboard.anyKey.isPressed
            || mouse != null && (mouse.delta.ReadValue() != Vector2.zero || mouse.scroll.ReadValue() != Vector2.zero || mouse.leftButton.isPressed);
    }

    private void OnDestroy() => OnDemandRendering.renderFrameInterval = 1;
}
