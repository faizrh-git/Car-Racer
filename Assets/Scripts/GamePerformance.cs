using UnityEngine;

/// <summary>
/// Phone performance basics. Runs by itself when the game starts:
/// no need to add it to any scene.
///
///  - Android runs games at 30 FPS unless told otherwise. This asks for 60,
///    which makes driving and steering feel much smoother.
///  - The screen won't dim or lock while someone is playing.
/// </summary>
public static class GamePerformance
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Setup()
    {
        QualitySettings.vSyncCount = 0;          // mobile ignores vSync; targetFrameRate is what counts
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
    }
}
