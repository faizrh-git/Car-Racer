using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Kid-friendly steering: hold anywhere on the LEFT half of the screen to steer
/// left, anywhere on the RIGHT half to steer right. Let go to drive straight.
///
/// Works with touch on phones, the mouse in the Editor / Simulator, and the
/// A/D or arrow keys for quick testing. Put it on the car next to CarAutoDrive.
/// </summary>
[RequireComponent(typeof(CarAutoDrive))]
public class TapSteering : MonoBehaviour
{
    private CarAutoDrive car;

    private void Awake()
    {
        car = GetComponent<CarAutoDrive>();
    }

    private void Update()
    {
        // No steering while paused, or while the pause button is being pressed.
        car.SteerInput = PauseMenu.IsPaused || PauseMenu.PointerOnButton ? 0f : ReadSteer();
    }

    /// <returns>-1 = left, 0 = straight, 1 = right.</returns>
    private static float ReadSteer()
    {
        float steer = 0f;
        float middle = Screen.width * 0.5f;

        // Phone: every finger on the screen counts. Left and right together cancel out.
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (var touch in touchscreen.touches)
            {
                if (!touch.press.isPressed) continue;
                steer += touch.position.ReadValue().x < middle ? -1f : 1f;
            }
        }

        // Editor / Simulator: hold the left mouse button.
        Mouse mouse = Mouse.current;
        if (steer == 0f && mouse != null && mouse.leftButton.isPressed)
        {
            steer = mouse.position.ReadValue().x < middle ? -1f : 1f;
        }

        // Keyboard for quick testing.
        Keyboard keyboard = Keyboard.current;
        if (steer == 0f && keyboard != null)
        {
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) steer -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) steer += 1f;
        }

        return Mathf.Clamp(steer, -1f, 1f);
    }
}
