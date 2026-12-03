using Unity.Netcode;
using UnityEngine;

public class PlayerDeathItemDropper : NetworkBehaviour
{
    private PlayerStateList state;

    private void Awake()
    {
        state = GetComponent<PlayerStateList>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        state.isAlive.OnValueChanged += OnAliveChanged;
    }

    public override void OnNetworkDespawn()
    {
        if (!IsServer) return;
        state.isAlive.OnValueChanged -= OnAliveChanged;
    }

    private void OnAliveChanged(bool oldValue, bool newValue)
    {
        if (newValue) return;   // 사망 시에만
        DropHeldItem();
    }

    private void DropHeldItem()
    {
        if (!state.isHoldingItem.Value) return;

        ulong itemId = state.heldItemNetworkId.Value;

        if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(itemId, out NetworkObject itemObj)
            && itemObj.TryGetComponent(out IDroppable droppable))
        {
            droppable.ServerDrop(state);
            return;
        }

        // 아이템이 이미 사라졌다면 상태만 정리
        state.isHoldingItem.Value = false;
        state.heldItemNetworkId.Value = 0;
    }
}