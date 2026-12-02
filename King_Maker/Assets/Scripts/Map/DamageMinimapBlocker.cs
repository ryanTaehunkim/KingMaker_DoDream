using Unity.Netcode;
using UnityEngine;

public class DamageMinimapBlocker : MonoBehaviour, IMinimapBlocker
{
    private PlayerStateList subscribesState;
    private int hitFrame = -10;
    public bool IsBlocking => Time.frameCount - hitFrame <= 1;
    private void Update()
    {
        PlayerStateList current = FindLocalState();
        if (current == subscribesState)
            return;
        if (subscribesState != null)
            subscribesState.health.OnValueChanged -= OnHealthChanged;
        subscribesState = current;
        if (subscribesState != null)
            subscribesState.health.OnValueChanged += OnHealthChanged;
    }
    private void OnDestroy()
    {
        if (subscribesState != null)
            subscribesState.health.OnValueChanged -= OnHealthChanged;
    }

    private void OnHealthChanged(float oldValue, float newValue)
    {
        if (newValue < oldValue)
            hitFrame = Time.frameCount;
    }

    private PlayerStateList FindLocalState()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
            return null;
        return nm.LocalClient.PlayerObject.GetComponent<PlayerStateList>();
    }
}
