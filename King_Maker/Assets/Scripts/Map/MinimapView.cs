using UnityEngine;

public class MinimapView : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private RectTransform mapRect;   // MapImage
    [SerializeField] private RectTransform iconRect;  // PlayerIcon

    [Header("월드 경계 (이미지 기준)")]
    [SerializeField] private float leftX = 361.0639f;
    [SerializeField] private float rightX = -178.9361f;
    [SerializeField] private float topZ = -186.1256f;
    [SerializeField] private float bottomZ = 497f;

    [Header("표시 대상")]
    [SerializeField] private MonoBehaviour targetSource; // IMinimapTarget 구현체

    private MinimapCoordinateConverter converter;
    private IMinimapTarget target;

    private void Awake()
    {
        converter = new MinimapCoordinateConverter(leftX, rightX, topZ, bottomZ);
        target = targetSource as IMinimapTarget;

        if (target == null)
            Debug.LogError("[Minimap] targetSource가 IMinimapTarget을 구현하지 않았습니다.");
    }

    private void LateUpdate()
    {
        if (target == null || !target.TryGetPose(out Vector3 pos, out Vector3 fwd))
        {
            iconRect.gameObject.SetActive(false);
            return;
        }

        iconRect.gameObject.SetActive(true);

        Vector2 uv = converter.WorldToNormalized(pos);
        Vector2 size = mapRect.rect.size;

        iconRect.anchoredPosition = new Vector2(uv.x * size.x, uv.y * size.y);
        iconRect.localRotation = Quaternion.Euler(0f, 0f, converter.WorldForwardToIconAngle(fwd));
    }
}