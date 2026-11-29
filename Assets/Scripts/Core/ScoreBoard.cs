using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 범용 점수판 (핵심). 점수는 "출처(source) 문자열"별로 쌓인다.
/// 출처를 enum이 아니라 문자열로 둔 이유: 점수 기능(충돌 직전 회피, 생존 시간, 젓가락 회피 등)을
/// 추가·삭제해도 이 파일은 바뀌지 않는다. 각 기능 모듈이 자기 출처 이름으로 Add만 호출한다.
/// </summary>
public class ScoreBoard : MonoBehaviour
{
    readonly Dictionary<string, int> bySource = new();

    public int Total { get; private set; }
    public IReadOnlyDictionary<string, int> BySource => bySource;

    /// <summary>(출처, 이번에 더한 점수, 새 총점)</summary>
    public event Action<string, int, int> ScoreAdded;
    public event Action ScoreReset;

    public void Add(string source, int points)
    {
        if (points == 0) return;
        bySource.TryGetValue(source, out int cur);
        bySource[source] = cur + points;
        Total += points;
        ScoreAdded?.Invoke(source, points, Total);
    }

    public int Get(string source) => bySource.TryGetValue(source, out int v) ? v : 0;

    public void ResetScore()
    {
        bySource.Clear();
        Total = 0;
        ScoreReset?.Invoke();
    }
}
