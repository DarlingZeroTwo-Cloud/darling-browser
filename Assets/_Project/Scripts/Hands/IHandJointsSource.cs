using UnityEngine;

namespace CardboardXR.Hands
{
    // A source of the tracked hand's 21 joints in world space, plus whether it is tracked right now.
    // HandMeshView draws whichever provider is wired into it, so the same mesh works from the 6DoF
    // HandTracker (ARCore camera) or the 3DoF PinchHandSource (plain rear-camera feed, no ARCore).
    public interface IHandJointsSource
    {
        bool IsTracking { get; }
        Vector3[] Joints { get; }
    }
}
