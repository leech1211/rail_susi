using UnityEngine;

namespace Sushi.Features.Survival
{
    /// <summary>
    /// [기능 모듈: 생존 점수] 살아서 플레이하는 동안 초당 점수를 쌓는다. 난이도 단계가 높을수록 배율이 올라간다.
    /// - 점수판(ScoreBoard)에 출처 "Survival"로 더할 뿐, 핵심 코드는 이 모듈을 모른다 → 폴더째 지워도 게임이 동작.
    /// - 소수점 점수는 모아 두었다가 1점 단위로 더함 (점수판 이벤트가 매 프레임 쏟아지지 않게).
    /// - 플레이 중(GameManager.State.Playing)이고 플레이어가 살아 있을 때만 쌓임 → 카운트다운·결과·먹히는 연출 중엔 멈춤.
    /// </summary>
    public class SurvivalScore : MonoBehaviour
    {
        public const string ScoreSource = "Survival";

        [SerializeField] GameManager game;
        [SerializeField] SushiMover player;
        [SerializeField] ScoreBoard scoreBoard;
        [Tooltip("없으면 배율 1로 고정")]
        [SerializeField] DifficultyDirector difficulty;

        [Tooltip("1초당 기본 점수")]
        [SerializeField] float pointsPerSecond = 10f;
        [Tooltip("난이도 단계별 배율 (1단계, 2단계, …). 마지막 값이 그 이후 단계에도 적용")]
        [SerializeField] float[] levelMultipliers = { 1f, 1.2f, 1.5f, 2f, 2.5f, 3f };

        float pending;

        public float CurrentMultiplier
        {
            get
            {
                if (difficulty == null || levelMultipliers == null || levelMultipliers.Length == 0) return 1f;
                return levelMultipliers[Mathf.Clamp(difficulty.LevelIndex, 0, levelMultipliers.Length - 1)];
            }
        }

        public float PointsPerSecondNow => pointsPerSecond * CurrentMultiplier;

        void OnEnable() { if (scoreBoard != null) scoreBoard.ScoreReset += OnScoreReset; }
        void OnDisable() { if (scoreBoard != null) scoreBoard.ScoreReset -= OnScoreReset; }

        void OnScoreReset() => pending = 0f;

        void Update()
        {
            if (game == null || player == null || scoreBoard == null) return;
            if (game.Current != GameManager.State.Playing || player.IsEliminated || !player.CanMove) return;

            pending += PointsPerSecondNow * Time.deltaTime;
            if (pending >= 1f)
            {
                int whole = Mathf.FloorToInt(pending);
                pending -= whole;
                scoreBoard.Add(ScoreSource, whole);
            }
        }
    }
}
