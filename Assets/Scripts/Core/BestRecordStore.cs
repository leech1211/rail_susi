using System;
using UnityEngine;

/// <summary>
/// 최고 기록 저장 (맵별). GameManager.GameEnded를 받아 최고 점수·최고 생존 시간을 비교·저장한다.
/// 저장소는 PlayerPrefs → WebGL에서는 브라우저 로컬 저장소(IndexedDB)에 남는다.
/// 키 형식: "best.{mapId}.score" / "best.{mapId}.time" → 맵마다 기록이 따로.
/// 결과 화면은 이 컴포넌트의 RecordChecked 이벤트를 받아 "NEW BEST" 등을 표시 (저장과 표시 분리).
/// </summary>
public class BestRecordStore : MonoBehaviour
{
    public struct RecordInfo
    {
        public int bestScore;           // 이번 판 반영 후 최고 점수
        public float bestTime;          // 이번 판 반영 후 최고 생존 시간
        public int previousBestScore;
        public float previousBestTime;
        public bool newBestScore;
        public bool newBestTime;
        public bool firstPlay;          // 이 맵 첫 기록
    }

    [Tooltip("맵 식별자 (비우면 씬 이름)")]
    [SerializeField] string mapId;
    [SerializeField] GameManager game;

    public string MapId => string.IsNullOrEmpty(mapId) ? gameObject.scene.name : mapId;
    string ScoreKey => $"best.{MapId}.score";
    string TimeKey => $"best.{MapId}.time";

    public int BestScore => PlayerPrefs.GetInt(ScoreKey, 0);
    public float BestTime => PlayerPrefs.GetFloat(TimeKey, 0f);
    public bool HasRecord => PlayerPrefs.HasKey(ScoreKey) || PlayerPrefs.HasKey(TimeKey);

    /// <summary>(이번 판 결과, 기록 비교 정보)</summary>
    public event Action<GameManager.GameResult, RecordInfo> RecordChecked;

    void OnEnable() { if (game != null) game.GameEnded += OnGameEnded; }
    void OnDisable() { if (game != null) game.GameEnded -= OnGameEnded; }

    void OnGameEnded(GameManager.GameResult r)
    {
        var info = new RecordInfo
        {
            firstPlay = !HasRecord,
            previousBestScore = BestScore,
            previousBestTime = BestTime,
        };
        info.newBestScore = info.firstPlay || r.totalScore > info.previousBestScore;
        info.newBestTime = info.firstPlay || r.survivalTime > info.previousBestTime;
        if (info.newBestScore) PlayerPrefs.SetInt(ScoreKey, r.totalScore);
        if (info.newBestTime) PlayerPrefs.SetFloat(TimeKey, r.survivalTime);
        if (info.newBestScore || info.newBestTime) PlayerPrefs.Save();   // WebGL은 Save를 불러야 바로 기록됨
        info.bestScore = BestScore;
        info.bestTime = BestTime;
        RecordChecked?.Invoke(r, info);
    }

    /// <summary>이 맵의 기록 삭제 (테스트·설정 화면용).</summary>
    [ContextMenu("Clear Best Record")]
    public void ClearRecord()
    {
        PlayerPrefs.DeleteKey(ScoreKey);
        PlayerPrefs.DeleteKey(TimeKey);
        PlayerPrefs.Save();
    }
}
