using Unity.Netcode;
using UnityEngine;

public class LocalPlayerMinimapTarget : MonoBehaviour, IMinimapTarget
{
    public bool TryGetPose(out Vector3 position, out Vector3 forward)
    {
        position = default;
        forward = default;

        NetworkManager nm = NetworkManager.Singleton;

        if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
            return false;

        Transform t = nm.LocalClient.PlayerObject.transform;
        position = t.position;
        forward = t.forward;
        return true;
    }
}