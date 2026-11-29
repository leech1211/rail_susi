using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AI 초밥 오브젝트 풀. 초밥을 새로 만들고 지우는 대신 꺼 두었다가 재사용 → WebGL에서 가비지·끊김 최소화.
/// - 쉐프(ChefSpawner)가 Get으로 꺼내 레일에 놓고
/// - 손님 젓가락이 다 먹으면(ChopstickHazard.AnySushiEaten) 자동으로 Release
/// </summary>
public class SushiPool : MonoBehaviour
{
    [SerializeField] SushiMover prefab;
    [SerializeField] RailPath rail;
    [Tooltip("시작할 때 미리 만들어 둘 개수")]
    [SerializeField] int prewarm = 16;

    readonly Stack<SushiMover> free = new();
    readonly List<SushiMover> active = new();

    public IReadOnlyList<SushiMover> Active => active;
    public int ActiveCount => active.Count;

    void Awake()
    {
        for (int i = 0; i < prewarm; i++) free.Push(Create());
    }

    void OnEnable() => ChopstickHazard.AnySushiEaten += OnEaten;
    void OnDisable() => ChopstickHazard.AnySushiEaten -= OnEaten;

    SushiMover Create()
    {
        var s = Instantiate(prefab, transform);
        s.name = prefab.name + "_" + (free.Count + active.Count + 1).ToString("00");
        s.Rail = rail;
        s.gameObject.SetActive(false);
        return s;
    }

    public SushiMover Get(float railDistance, float lateral)
    {
        var s = free.Count > 0 ? free.Pop() : Create();
        s.gameObject.SetActive(true);
        s.SpawnAt(railDistance, lateral);
        active.Add(s);
        return s;
    }

    public void Release(SushiMover s)
    {
        if (!active.Remove(s)) return;
        s.gameObject.SetActive(false);
        free.Push(s);
    }

    public void ReleaseAll()
    {
        for (int i = active.Count - 1; i >= 0; i--) Release(active[i]);
    }

    void OnEaten(SushiMover s) => Release(s);   // 풀 소속이 아니면(플레이어) 무시됨
}
