using UnityEngine;

namespace CardboardXR.Stereo
{
    // Whether this phone can run an AR session at all: ARCore with its "Google Play Services for AR"
    // installed, on Android; ARKit, on iOS. Phones without Google services, and phones ARCore doesn't
    // support, answer no. The app then runs in 3DoF, which needs nothing from Google: gyro head
    // tracking, the rear camera for pinches, the stereo view. Nothing here ever offers to install
    // Play Services for AR, so an ordinary phone never sees a Play Store dialog from this app.
    //
    // ARCore's Java API answers without starting a session, so asking costs a package-manager query
    // and shows no UI. The answer is asked once and kept: it can't change while the app runs.
    public static class ArSupport
    {
        // Retries for ARCore's transient "still checking" answers before giving up.
        const int k_Attempts = 4;
        const int k_AttemptDelayMs = 150;

        static bool? s_Available;

        // Whether AR is there to use. False means 6DoF, passthrough and hand tracking are all off:
        // everything that needs the AR session.
        public static bool Available
        {
            get
            {
                s_Available ??= Detect();
                return s_Available.Value;
            }
        }

        // ARCore's availability as its own name, for the log: SUPPORTED_INSTALLED, SUPPORTED_NOT_INSTALLED,
        // UNSUPPORTED_DEVICE_NOT_CAPABLE and so on. Empty where there's no such thing to ask.
        public static string AvailabilityName { get; private set; } = "";

        static bool Detect()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var arCoreApk = new AndroidJavaClass("com.google.ar.core.ArCoreApk");
                using var instance = arCoreApk.CallStatic<AndroidJavaObject>("getInstance");
                using var activity = new AndroidJavaClass("com.unity3d.player.UnityPlayer")
                    .GetStatic<AndroidJavaObject>("currentActivity");

                for (var attempt = 0; attempt < k_Attempts; attempt++)
                {
                    using var availability = instance.Call<AndroidJavaObject>("checkAvailability", activity);
                    if (availability == null)
                        break;
                    var name = availability.Call<string>("name");
                    AvailabilityName = name;
                    // Only an installed Play Services for AR can track. The others are: not installed,
                    // APK too old, device not capable, and the two transient "unknown"s, which are
                    // given a moment and then treated as no.
                    if (name == "SUPPORTED_INSTALLED")
                        return true;
                    if (name is "SUPPORTED_NOT_INSTALLED" or "SUPPORTED_APK_TOO_OLD" or "UNSUPPORTED_DEVICE_NOT_CAPABLE")
                        return false;
                    System.Threading.Thread.Sleep(k_AttemptDelayMs);
                }
            }
            catch (System.Exception e)
            {
                // No ARCore library at all in the build, a phone that rejects the query: either way
                // there's no AR to run, and 3DoF is still a working app.
                Debug.Log($"[AR] Availability unknown, so 3DoF only: {e.Message}");
            }
            Debug.Log($"[AR] Availability {AvailabilityName}, so 3DoF only");
            return false;
#else
            // iOS's ARKit and the editor's simulation provider are always there.
            return true;
#endif
        }
    }
}
