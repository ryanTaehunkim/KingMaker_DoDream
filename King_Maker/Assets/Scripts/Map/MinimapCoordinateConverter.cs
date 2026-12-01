using UnityEngine;

public class MinimapCoordinateConverter
{
    //이미지의 왼쪽,오른쪽, 위쪽, 아래쪽이 월드의 어느 값인지
    private readonly float leftX, rightX, topZ, bottomZ;
    // 이미지의 오른쪽 위쪽이 월드의 +인지 -인지 기록
    private readonly float signX, signZ;

    
    public MinimapCoordinateConverter(float leftX, float rightX, float topZ, float bottomZ)
    {
        this.leftX = leftX;
        this.rightX = rightX;
        this.topZ = topZ;
        this.bottomZ = bottomZ;

        // 이미지의 오른쪽/위쪽이 월드 축의 + 방향인지 - 방향인지
        signX = rightX >= leftX ? 1f : -1f;
        signZ = topZ >= bottomZ ? 1f : -1f;
    }

    // 월드 위치 -> 이미지 기준 0~1 (0,0 = 좌하단)
    public Vector2 WorldToNormalized(Vector3 world)
    {
        //InverseLerp a와 b사이c값을 0~1로 반환 a가 0, b가 1
        return new Vector2(
            Mathf.InverseLerp(leftX, rightX, world.x),
            Mathf.InverseLerp(bottomZ, topZ, world.z)
        );
    }

    // 월드 forward -> 아이콘 Z 회전각 (스프라이트가 위쪽을 향한다고 가정)
    public float WorldForwardToIconAngle(Vector3 worldForward)
    {
        Vector2 dir = new Vector2(worldForward.x * signX, worldForward.z * signZ);

        if (dir.sqrMagnitude < 0.0001f)
            return 0f;

        return Mathf.Atan2(-dir.x, dir.y) * Mathf.Rad2Deg;
    }
}