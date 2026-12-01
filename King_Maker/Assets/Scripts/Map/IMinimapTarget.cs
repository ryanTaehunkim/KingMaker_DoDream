using UnityEngine;

public interface IMinimapTarget
{
    bool TryGetPose(out Vector3 position, out Vector3 forward);
}