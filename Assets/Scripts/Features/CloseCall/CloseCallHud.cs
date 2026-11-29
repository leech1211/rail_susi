using TMPro;
using UnityEngine;

namespace Sushi.Features.CloseCall
{
    /// <summary>
    /// [기능 모듈: 충돌 직전 회피] 화면 표시 — "아슬아슬! +100", "콤보 x3", "콤보 끊김".
    /// 자기 전용 캔버스(Feature_CloseCall/HudCanvas)에 그린다 → 모듈을 지울 때 Feature_CloseCall 오브젝트와
    /// 이 폴더만 지우면 되고, 핵심 HUD(GameHud)는 이 모듈을 모른다.
    /// </summary>
    public class CloseCallHud : MonoBehaviour
    {
        [SerializeField] CloseCallCombo combo;
        [Tooltip("플레이 중이 아니면(결과 화면 등) 표시를 모두 숨김")]
        [SerializeField] GameManager game;
        [SerializeField] HudPopup awardPopup;
        [SerializeField] HudPopup brokenPopup;
        [SerializeField] TMP_Text comboText;

        static readonly Color AwardColor = new(1f, 0.85f, 0.2f);
        static readonly Color BrokenColor = new(1f, 0.45f, 0.4f);

        int shownCombo = -1;

        void OnEnable()
        {
            if (game != null) game.StateChanged += OnStateChanged;
            if (combo == null) return;
            combo.Awarded += OnAwarded;
            combo.ComboBroken += OnBroken;
        }

        void OnDisable()
        {
            if (game != null) game.StateChanged -= OnStateChanged;
            if (combo == null) return;
            combo.Awarded -= OnAwarded;
            combo.ComboBroken -= OnBroken;
        }

        void OnStateChanged(GameManager.State s)
        {
            if (s == GameManager.State.Playing) return;
            awardPopup?.Stop();
            brokenPopup?.Stop();
        }

        void OnAwarded(CloseCallAward a)
        {
            awardPopup?.Play(a.Combo > 1 ? $"아슬아슬! ×{a.Multiplier:0.#}  +{a.Points:N0}" : $"아슬아슬!  +{a.Points:N0}", AwardColor);
        }

        void OnBroken(int was, string reason)
        {
            if (was >= 2) brokenPopup?.Play($"콤보 {was} 끊김", BrokenColor);
        }

        void Update()
        {
            if (comboText == null || combo == null) return;
            int c = game != null && game.Current != GameManager.State.Playing ? 0 : combo.Combo;
            if (c == shownCombo) return;
            shownCombo = c;
            comboText.enabled = c >= 2;
            comboText.text = $"콤보 {c}";
        }
    }
}
