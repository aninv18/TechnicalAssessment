using UnityEngine;

namespace TechnicalAssessment.Simulation.Platform
{
    /// <summary>
    /// Runtime settings for phones, applied once before the first scene loads: 60 fps (Android
    /// defaults to 30, which makes dragging feel laggy) and no screen dimming while the learner
    /// is reading the task.
    /// </summary>
    public static class MobileRuntimeSettings
    {
        private const int TargetFrameRate = 60;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = TargetFrameRate;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }
    }
}
