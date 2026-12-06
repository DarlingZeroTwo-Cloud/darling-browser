using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Hands
{
    // Feeds the 3DoF hand mesh from the plain rear-camera feed (PinchSensor), which runs without
    // ARCore. PinchSensor already finds the hand's 21 landmarks in the camera image, in pixels and
    // upright on the screen; this turns each one into a world-space joint by unprojecting it through
    // the head's centre camera at a fixed distance. The distance is a stand-in for real depth, which
    // a single camera can't measure, but it is enough to draw a hand that follows the user's in front
    // of them while the phone is held up. It implements IHandJointsSource, so HandMeshView draws it
    // the same way it draws the 6DoF HandTracker's hand.
    public class PinchHandSource : MonoBehaviour, IHandJointsSource
    {
        [SerializeField] PinchSensor m_Sensor;
        [Tooltip("The head's centre camera, which the landmarks are unprojected through.")]
        [SerializeField] Camera m_HeadCamera;
        [Tooltip("How far in front of the camera the hand is drawn, in metres.")]
        [SerializeField] float m_HandDistance = 0.45f;

        public bool IsTracking { get; private set; }
        public Vector3[] Joints { get; } = new Vector3[HandGeometry.JointCount];

        // Holds the last seen pose briefly, so the mesh doesn't flicker between the sensor's results,
        // which arrive a few frames apart.
        const float k_HoldSeconds = 0.25f;
        float m_LastSeenTime;

        public void Configure(PinchSensor sensor, Camera headCamera)
        {
            m_Sensor = sensor;
            m_HeadCamera = headCamera;
        }

        void LateUpdate()
        {
            if (m_Sensor == null || m_HeadCamera == null)
            {
                IsTracking = false;
                return;
            }

            // The landmarks are in image pixels, x right and y down, upright on the screen. The
            // camera image spans the whole screen in 3DoF, so normalise by the image size and flip y
            // to Unity's y-up viewport space.
            if (m_Sensor.SeesHand)
            {
                var size = m_Sensor.ImageSize;
                if (size.x < 1f || size.y < 1f)
                {
                    IsTracking = false;
                    return;
                }
                var landmarks = m_Sensor.ImageLandmarks;
                for (var i = 0; i < HandGeometry.JointCount && i < landmarks.Count; i++)
                {
                    var p = landmarks[i];
                    var viewport = new Vector3(p.x / size.x, 1f - p.y / size.y, 0f);
                    var ray = m_HeadCamera.ViewportPointToRay(viewport);
                    Joints[i] = ray.origin + ray.direction * m_HandDistance;
                }
                IsTracking = true;
                m_LastSeenTime = Time.unscaledTime;
            }
            else if (IsTracking && Time.unscaledTime - m_LastSeenTime > k_HoldSeconds)
            {
                // Lost the hand: stop drawing after a short hold, so a single missed frame doesn't
                // make the mesh blink.
                IsTracking = false;
            }
        }
    }
}
