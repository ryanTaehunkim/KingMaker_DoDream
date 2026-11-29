using Unity.Netcode;
using UnityEngine;

public class DeathBodyColor : NetworkBehaviour
{
    // 서버만 쓰고 모두 읽음 (늦게 접속한 클라이언트도 초기값으로 받음)
    public NetworkVariable<int> slot = new NetworkVariable<int>(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    // PlayerSlotId의 colorMaterials와 순서를 똑같이 맞출 것
    [SerializeField] private Material[] colorMaterials;

    private Renderer[] renderers;

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
    }

    public override void OnNetworkSpawn()
    {
        slot.OnValueChanged += OnSlotChanged;
        ApplyColor(slot.Value);
    }

    public override void OnNetworkDespawn()
    {
        slot.OnValueChanged -= OnSlotChanged;
    }

    private void OnSlotChanged(int oldValue, int newValue)
    {
        ApplyColor(newValue);
    }

    private void ApplyColor(int index)
    {
        if (colorMaterials == null || index < 0 || index >= colorMaterials.Length) return;

        foreach (var r in renderers)
            r.sharedMaterial = colorMaterials[index];
    }
}