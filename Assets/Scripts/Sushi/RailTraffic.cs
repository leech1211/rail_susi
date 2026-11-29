using UnityEngine;

/// <summary>
/// "레일이 완전히 막히지 않게" 보장하는 규칙 모음.
/// 레일을 laneCount줄로 보고, 어느 지점이든 앞뒤 window(m) 구간에서 AI 초밥이 모든 줄을 차지하지 못하게 한다.
/// → 초밥이 아무리 많아져도 플레이어가 지나갈 줄이 최소 하나는 남음 (점프로 넘기는 한 개만 가능하므로 벽은 금지).
/// 쉐프가 초밥을 놓을 때, AI가 줄을 바꿀 때 이 검사를 통과해야 한다.
/// 플레이어(신선도를 가진 초밥)는 막는 쪽으로 세지 않는다.
/// </summary>
public static class RailTraffic
{
    public const int LaneCount = 5;
    public const float Window = 2f;

    public static int LaneOf(RailPath rail, float lateral, float sushiHalfWidth = 0.3f)
    {
        float m = rail.HalfWidth - sushiHalfWidth;
        if (m <= 0f) return 0;
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(-m, m, lateral) * (LaneCount - 1)), 0, LaneCount - 1);
    }

    /// <summary>
    /// railDistance 지점에 lateral 위치로 초밥 하나가 (더) 있을 때, 그 주변에 비어 있는 줄이 하나 이상 남는가.
    /// ignore: 줄을 옮기는 초밥 자신 (현재 위치는 세지 않음).
    /// </summary>
    public static bool LeavesOpenLane(RailPath rail, float railDistance, float lateral, SushiMover ignore = null)
    {
        int occupied = 1 << LaneOf(rail, lateral);
        float len = rail.Length;
        foreach (var o in SushiMover.All)
        {
            if (o == ignore || o.IsEliminated || o.Rail != rail || o.GetComponent<Freshness>() != null) continue;
            if (Mathf.Abs(SushiMover.WrapDistance(o.Distance - railDistance, len)) > Window) continue;
            occupied |= LaneMask(rail, o.Lateral);
        }
        return occupied != (1 << LaneCount) - 1;
    }

    /// <summary>초밥이 어느 줄을 차지하는지 (줄 사이에 걸쳐 있으면 두 줄 모두).</summary>
    static int LaneMask(RailPath rail, float lateral)
    {
        float m = rail.HalfWidth - 0.3f;
        float f = Mathf.InverseLerp(-m, m, lateral) * (LaneCount - 1);
        int a = Mathf.Clamp(Mathf.FloorToInt(f + 0.25f), 0, LaneCount - 1);
        int b = Mathf.Clamp(Mathf.CeilToInt(f - 0.25f), 0, LaneCount - 1);
        return (1 << a) | (1 << b);
    }

    /// <summary>지금 이 초밥 주변이 벽(모든 줄 차단)인지 — 속도 차로 우연히 일렬이 된 경우 감지용.</summary>
    public static bool IsWallAround(SushiMover s)
    {
        var rail = s.Rail;
        int occupied = 0;
        float len = rail.Length;
        foreach (var o in SushiMover.All)
        {
            if (o.IsEliminated || o.Rail != rail || o.GetComponent<Freshness>() != null) continue;
            if (Mathf.Abs(SushiMover.WrapDistance(o.Distance - s.Distance, len)) > Window) continue;
            occupied |= LaneMask(rail, o.Lateral);
        }
        return occupied == (1 << LaneCount) - 1;
    }

    /// <summary>s가 벽을 이루는 초밥들 중 가장 뒤에 있는가 (그 초밥이 감속해서 벽을 풀어 줌).</summary>
    public static bool IsRearmostInWall(SushiMover s)
    {
        float len = s.Rail.Length;
        foreach (var o in SushiMover.All)
        {
            if (o == s || o.IsEliminated || o.Rail != s.Rail || o.GetComponent<Freshness>() != null) continue;
            float d = SushiMover.WrapDistance(o.Distance - s.Distance, len);
            if (d < 0f && d >= -Window) return false;   // 나보다 뒤에 벽 구성원이 있음
        }
        return true;
    }
}
