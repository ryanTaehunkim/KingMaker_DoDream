using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class PlayerDamageEffect : NetworkBehaviour
{
    PlayerStateList state;

    private void Awake()
    {
        state = GetComponent<PlayerStateList>();

    }
    public override void OnNetworkSpawn()
    {
        state.health.OnValueChanged += OnHealthChanged;
    }
    public override void OnNetworkDespawn()
    {
        state.health.OnValueChanged -= OnHealthChanged;
    }

    private void OnHealthChanged(float oldValue,float newValue)
    {
        if (newValue >= oldValue) return;

        if (!IsOwner) return;
        if(DamagedScreenEffect.Instance == null)
        {
            return;
        }
        if(newValue <= 0f)
        {
            DamagedScreenEffect.Instance.PlayDeath();
        }
        else
        {
            DamagedScreenEffect.Instance.PlayHurt();
        }
    }
  
}
