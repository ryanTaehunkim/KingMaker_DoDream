using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(GrabInteractableObject))]
public class PickupPromptView : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject promptRoot;

    [Header("Settings")]
    [SerializeField] private float heightOffset = 1.5f;
    [SerializeField] private float showDistance = 60f;          // [수정] 표시 거리 확대

    [Header("Distance Scaling")]                                // [추가]
    [SerializeField] private float baseScale = 1f;              // [추가] 가까울 때 기본 크기
    [SerializeField] private float scaleStartDistance = 10f;    // [추가] 이 거리부터 커지기 시작
    [SerializeField] private float maxScale = 6f;               // [추가] 최대 배율 (너무 커지는 것 방지)

    private GrabInteractableObject grab;
    private PlayerStateList localState;
    private Transform cam;
    private bool isVisible;

    private void Awake()
    {
        grab = GetComponent<GrabInteractableObject>();
        SetVisible(false);
    }

    private void LateUpdate()
    {
        if (!IsSpawned || promptRoot == null)
            return;

        bool show = ShouldShow();
        SetVisible(show);

        if (!show)
            return;

        promptRoot.transform.position = transform.position + Vector3.up * heightOffset;

        promptRoot.transform.rotation =
            Quaternion.LookRotation(promptRoot.transform.position - cam.position);

        UpdateScale();                                          // [추가]
    }

    // [추가] 카메라와의 거리에 비례해 키워서 화면상 크기를 유지한다
    private void UpdateScale()
    {
        float dist = Vector3.Distance(cam.position, promptRoot.transform.position);

        float factor = dist <= scaleStartDistance
            ? 1f
            : Mathf.Min(dist / scaleStartDistance, maxScale);

        promptRoot.transform.localScale = Vector3.one * (baseScale * factor);
    }

    private bool ShouldShow()
    {
        if (grab.isHeld.Value)
            return false;

        if (cam == null)
        {
            if (Camera.main == null) return false;
            cam = Camera.main.transform;
        }

        if (localState == null)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
                return false;

            localState = nm.LocalClient.PlayerObject.GetComponent<PlayerStateList>();
            if (localState == null) return false;
        }

        if (!localState.isAlive.Value )
            return false;

        float sqrDist = (localState.transform.position - transform.position).sqrMagnitude;
        return sqrDist <= showDistance * showDistance;
    }

    private void SetVisible(bool visible)
    {
        if (isVisible == visible)
            return;

        isVisible = visible;
        promptRoot.SetActive(visible);
    }
}