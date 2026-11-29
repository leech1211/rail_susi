using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 간장 종지 배치 관리. 레일 위 "자리(slot)"마다 종지 하나를 두고, 먹히면 일정 시간 뒤 같은 자리 근처 다른 줄에 다시 놓는다.
/// - 자리 수로 "한 바퀴에 몇 개"를 정함 (기획: 소 4~5개, 대 1개)
/// - 좌우 위치는 레일 5줄 중 랜덤 → 매 바퀴 같은 길로만 다니면 못 먹도록
/// - 플레이어 바로 앞에서 갑자기 나타나지 않게, 가까우면 다시 놓기를 미룸
/// </summary>
public class SoySauceSpawner : MonoBehaviour
{
    [Serializable]
    public class Slot
    {
        public SoySaucePickup pickup;
        [Range(0f, 1f)] public float progress;
        [NonSerialized] public float timer;
    }

    [SerializeField] RailPath rail;
    [SerializeField] List<Slot> slots = new();

    [Tooltip("먹힌 뒤 다시 놓일 때까지 시간 (초)")]
    [SerializeField] float respawnDelay = 6f;
    [Tooltip("다시 놓을 때 자리 앞뒤로 흔드는 범위 (진행도)")]
    [SerializeField] float progressJitter = 0.02f;
    [Tooltip("레일을 몇 줄로 보고 좌우 위치를 고를지")]
    [SerializeField] int laneCount = 5;
    [Tooltip("신선도를 가진 초밥(플레이어)과 이 거리(m) 안이면 다시 놓기를 미룸")]
    [SerializeField] float minDistanceFromCollector = 6f;

    /// <summary>(종지, 실제 회복량) — HUD·점수 연동용</summary>
    public event Action<SoySaucePickup, float> ItemCollected;

    void OnEnable()
    {
        foreach (var s in slots) if (s.pickup != null) s.pickup.Collected += OnCollected;
    }

    void OnDisable()
    {
        foreach (var s in slots) if (s.pickup != null) s.pickup.Collected -= OnCollected;
    }

    // 초기화는 GameManager.NewGame()이 순서대로 호출

    public void ResetAll()
    {
        foreach (var s in slots)
        {
            if (s.pickup == null) continue;
            s.pickup.Hide();
            PlaceInSlot(s);
        }
    }

    void OnCollected(SoySaucePickup p, Freshness f, float gained)
    {
        foreach (var s in slots) if (s.pickup == p) s.timer = respawnDelay;
        ItemCollected?.Invoke(p, gained);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        foreach (var s in slots)
        {
            if (s.pickup == null || s.pickup.IsBusy) continue;
            s.timer -= dt;
            if (s.timer <= 0f && FarFromCollectors(s.progress * rail.Length)) PlaceInSlot(s);
        }
    }

    void PlaceInSlot(Slot s)
    {
        float len = rail.Length;
        float p = s.progress + UnityEngine.Random.Range(-progressJitter, progressJitter);
        s.pickup.Place(Mathf.Repeat(p, 1f) * len, LaneOffset(UnityEngine.Random.Range(0, laneCount)));
    }

    float LaneOffset(int lane)
    {
        if (laneCount <= 1) return 0f;
        float usable = rail.HalfWidth - 0.4f;   // 가장자리 난간에 붙지 않게
        return Mathf.Lerp(-usable, usable, lane / (float)(laneCount - 1));
    }

    bool FarFromCollectors(float railDistance)
    {
        foreach (var f in Freshness.All)
        {
            float d = Mathf.Abs(SushiMover.WrapDistance(railDistance - f.Mover.Distance, rail.Length));
            if (d < minDistanceFromCollector) return false;
        }
        return true;
    }
}
