using UnityEngine;

public class InputLockMinimapBlocker : MonoBehaviour, IMinimapBlocker
{
    public bool IsBlocking => !InputManager.IsPlayerControlsActive;
}
