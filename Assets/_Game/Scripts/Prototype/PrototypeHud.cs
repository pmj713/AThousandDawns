using AThousandDawns.Combat;
using AThousandDawns.Enemies;
using AThousandDawns.Fx;
using AThousandDawns.Items;
using AThousandDawns.Player;
using UnityEngine;

namespace AThousandDawns.Prototype
{
    // 시험판 화면 표시 (IMGUI). 나중에 진짜 HUD로 바꿀 자리예요.
    public sealed partial class PrototypeHud : MonoBehaviour
    {
        static readonly Color HealthColor = new Color(0.78f, 0.27f, 0.24f);   // 매화 홍 #C8463C
        static readonly Color EnemyHealthColor = new Color(0.92f, 0.85f, 0.7f);
        static readonly Color BarBack = new Color(0f, 0f, 0f, 0.55f);

        [SerializeField] PlayerController player;
        [SerializeField] TrainingDummy[] dummies;
        [SerializeField] EnemyDirector director;
        [SerializeField] PrototypeArena arena;
        [SerializeField] RoomRun run; // 판 구조 씬에만

        static readonly Color BurnDot = new Color(0.85f, 0.28f, 0.06f);  // 진한 주홍 (예고 #FF9A2E와 구분)
        static readonly Color SlowDot = new Color(0.55f, 0.82f, 0.98f);  // 하늘색
        static readonly Color ShockDot = new Color(1f, 0.89f, 0.3f);     // 노랑

        [System.NonSerialized] GUIStyle _hintLabel, _label, _wrapLabel, _popup, _dummy, _big, _bossLabel, _popupSmall, _popupBig, _statusLabel, _card, _cardTop, _cardLeft, _cardLeftSmall, _itemLine, _itemSmall;
        [System.NonSerialized] GUIStyle _pauseTitle, _pauseCard, _pauseHint; // 일시정지 화면 전용 (큰 글자)
        Camera _camera;
        int _lastLevel = 1;
        float _levelUpTimer;

        void Update()
        {
            DamagePopups.Tick(Time.deltaTime);
            if (_levelUpTimer > 0f) _levelUpTimer -= Time.unscaledDeltaTime;
            if (player != null && player.Level != null && player.Level.Level > _lastLevel)
            {
                _lastLevel = player.Level.Level;
                _levelUpTimer = 2f;
            }
        }

        void OnGUI()
        {
            UiScale.Apply(); // 기준 1920×1080, 어떤 창 크기에도 같은 비율
            DrawHud();
            DrawOffscreenEnemies();
            InkHud.Draw(player); // 수묵 HUD: 초식 · 체력 · 대시 · 금창약 (왼쪽 위, Fx/InkHud)
            if (run != null && !run.InVillage && !run.IsShowingResult) InkHud.DrawKarma(run.Karma); // 판 중 업보 단계 (위 가운데, 0이면 숨김)
            DrawMinimap();
            DrawFork();
            DrawShop();
            DrawEvent();
            DrawEnding(); // 천마 격파 엔딩 (결과 화면 전)
            DrawResult();
            DrawOffer(); // 기물 카드는 맨 위에
            DrawDiscard(); // 둘 곳이 없을 때 버릴 기물 고르기는 그보다 위에
            DrawPause(); // 일시정지는 맨 위
            DrawPadHints(); // 게임패드 커서가 있는 화면이면 A · B 안내 (PrototypeHud.Pad)
        }

        // 화면 밖 적 (플레이테스트 11-27): 지금 방의 살아 있는 적이 화면 밖이면 그쪽 화면 가장자리에 붉은 화살표
        static readonly Color OffscreenArrow = new Color(0.85f, 0.12f, 0.08f, 0.9f);
        void DrawOffscreenEnemies()
        {
            if (director == null || _camera == null) return;
            if (run != null && (run.InVillage || run.IsShowingResult || run.IsPaused)) return;
            const float margin = 34f;
            var center = new Vector2(UiScale.Width * 0.5f, UiScale.Height * 0.5f);
            var oldColor = GUI.color;
            var oldMatrix = GUI.matrix;
            GUI.color = OffscreenArrow;
            foreach (var e in director.Enemies)
            {
                if (e == null || e.IsDead || e.Damageable == null || !e.Damageable.Targetable) continue;
                Vector3 sp = _camera.WorldToScreenPoint(e.transform.position + Vector3.up * (e.Height * 0.5f));
                if (sp.z < 0f) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; } // 카메라 뒤면 반대쪽
                var g = UiScale.FromScreen(sp);
                if (sp.z >= 0f && g.x >= 0f && g.x <= UiScale.Width && g.y >= 0f && g.y <= UiScale.Height) continue; // 화면 안
                var d = g - center;
                if (d.sqrMagnitude < 1f) continue;
                float sx = (center.x - margin) / Mathf.Max(0.001f, Mathf.Abs(d.x)), sy = (center.y - margin) / Mathf.Max(0.001f, Mathf.Abs(d.y));
                var p = center + d * Mathf.Min(sx, sy); // 가장자리 안쪽 테두리에 붙여요
                float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                GUI.matrix = oldMatrix;
                GUIUtility.RotateAroundPivot(angle, p);
                GUI.DrawTexture(new Rect(p.x - 22f, p.y - 4f, 18f, 8f), Texture2D.whiteTexture); // 화살 몸통
                GUIUtility.RotateAroundPivot(-45f, p); // 네모의 (+,+) 모서리를 화살 방향으로
                GUI.DrawTexture(new Rect(p.x - 9f, p.y - 9f, 13f, 13f), Texture2D.whiteTexture); // 화살촉
            }
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        void DrawHud()
        {
            EnsureStyles();
            if (_camera == null) _camera = Camera.main;

            GUILayout.BeginArea(new Rect(16, InkHud.Height, 700, 466), GUI.skin.box); // 왼쪽 위 수묵 HUD 아래
            GUILayout.Label("일조천회 시험판 · 전투", _label);
            GUILayout.Label($"{KeyName(AThousandDawns.Core.Bind.MoveUp)}{KeyName(AThousandDawns.Core.Bind.MoveLeft)}{KeyName(AThousandDawns.Core.Bind.MoveDown)}{KeyName(AThousandDawns.Core.Bind.MoveRight)} 이동 · {KeyName(AThousandDawns.Core.Bind.Attack)}(누르고 있기) 평타 · {KeyName(AThousandDawns.Core.Bind.Skill)} 초식 · {KeyName(AThousandDawns.Core.Bind.Ultimate)} 절초 · {KeyName(AThousandDawns.Core.Bind.Dash)} 대시 · {KeyName(AThousandDawns.Core.Bind.Potion)} 금창약(누르고 있기) · {KeyName(AThousandDawns.Core.Bind.Meridian)} 경맥도", _label);
            GUILayout.Label("부르기 (바로 옆): 1 졸개 · 2 멧돼지 · 3 궁수 · 4 들개 · 5 방패 · 6 나팔수 · 7 화약 · 8 청죽사 · 9 녹림왕 (결투장) · 0 살수 · - 청죽객 · = 철권 마웅 · [ 혜광 · ; 고블린 족장 · ' 다크 엘프 · , 철룡 · . 오우거 · ] 혈불 · Shift+숫자 정예", _label);
            GUILayout.Label("G 기세 채우기 · F5 처음부터 · 키워드 F1 열양 F2 빙백 F3 뇌정 F4 강기 F6 금강 F7 경공 F8 마도 F9 정종 · 기물 상태 F10 기 부족 F11 운기 F12 주화입마 · I 기물 고르기 · E 경맥도 · L 레벨업 · K 쓰러지기 · P 부품 셋 · O / Shift+O 무기 홈 1 / 2 바꾸기 · V 검 ↔ 비도 · H 비급 바꾸기 · T 천마총으로", _wrapLabel);
            if (player != null)
            {
                GUILayout.Label($"체력 {player.Health:0}/{player.MaxHealth:0}", _label);
                Rect bar = GUILayoutUtility.GetRect(300, 10);
                bar.width = 300;
                DrawBar(bar, player.MaxHealth > 0f ? player.Health / player.MaxHealth : 0f, HealthColor);
                int shield = player.Shields.Total;
                if (shield > 0) DrawBar(new Rect(bar.x, bar.y - 5f, bar.width, 4f), shield / Mathf.Max(1f, player.MaxHealth), Color.white); // 보호막: 체력바 위 흰 막대

                var combo = player.Combo;
                string slow = player.SlowLeft > 0f ? $"  · 둔화 {player.SlowRatio:0%} {player.SlowLeft:0.0}초" : "";
                if (player.BurnStacks > 0) slow += $"  · 화상 {player.BurnStacks}중첩";
                if (shield > 0) slow += $"  · 보호막 {shield}";
                if (player.PerfectBonusLeft > 0f) slow += $"  · 간파 다음 공격 +{player.PerfectBonusRatio:0%}";
                if (player.MadoPenaltyLeft > 0f) slow += $"  · 받는 피해 +30% {player.MadoPenaltyLeft:0.0}초";
                if (player.GanggiImprintLeft > 0f) slow += $"  · 강기 각인 {player.GanggiImprintLeft:0.0}초";
                if (player.NoDashLeft > 0f) slow += $"  · 대시 불가 {player.NoDashLeft:0.0}초";
                if (player.BladeStacks > 0) slow += $"  · 검날 {player.BladeStacks}중첩";
                if (player.TabletUsed) slow += "  · 불괴 호패 씀";
                GUILayout.Label($"대시 {player.Dash.Charges}/{player.Dash.MaxCharges}  {(player.IsInvulnerable ? "(무적)" : "")}{slow}", _label);
                string ultName = UltimateLabel(player);
                string ultimate = player.IsCastingUltimate ? $"  · {ultName}!" : player.UltimateReady ? $"  · {KeyName(AThousandDawns.Core.Bind.Ultimate)} {ultName} 준비" : $"  · {ultName}";
                GUILayout.Label($"기세 {player.Gauge:0}/{player.GaugeCap:0}{ultimate}", _label);
                string drink = player.IsDrinking ? $"  · 마시는 중 {player.PotionProgress:0%}" : "";
                GUILayout.Label($"금창약 {player.Potions}/{player.PotionMax}{drink}", _label);
                var level = player.Level;
                if (level != null) GUILayout.Label($"레벨 {level.Level} · 수련치 {level.Xp}/{level.NeedForNext}{(level.Pending > 0 ? $"  <color=#ffd27a>· 개혈 대기 {level.Pending}</color>" : "")}", _label);
                string skill = player.IsCastingSkill ? "베는 중" : player.SkillCooldownLeft > 0f ? $"{player.SkillCooldownLeft:0.0}초" : "준비";
                GUILayout.Label($"{player.SkillName} {skill}", _label);
                if (combo != null) GUILayout.Label($"평타 {combo.HitIndex + 1}타 · {combo.CurrentPhase}", _label);
                var keywords = player.Keywords;
                if (keywords != null)
                {
                    GUILayout.BeginHorizontal(); // 키워드마다 아이콘 + 개수
                    for (int i = 0; i < PlayerKeywords.KeywordCount; i++)
                    {
                        var k = (Keyword)i;
                        var tex = ItemIcons.Get(k);
                        if (tex != null) GUILayout.Label(tex, GUILayout.Width(22f), GUILayout.Height(22f));
                        GUILayout.Label($"{PlayerKeywords.Label(k)} {keywords.Count(k)}", _label, GUILayout.ExpandWidth(false));
                    }
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    if (player.Items != null && (player.Items.ForgeSlot(0).HasValue || player.Items.ForgeSlot(1).HasValue))
                    {
                        string Slot(int s) => player.Items.ForgeSlot(s) is Keyword fk ? PlayerKeywords.Label(fk) : "빈 홈";
                        GUILayout.Label($"무기 홈: {Slot(0)} · {Slot(1)}{(player.Items.ForgeSlot(0).HasValue && player.Items.ForgeSlot(0) == player.Items.ForgeSlot(1) ? " <color=#ffd27a>(강화판)</color>" : "")}", _label);
                    }
                    GUILayout.Label($"기물 상태: 기 부족 {keywords.Qi(QiState.Lacking)} · 운기 {keywords.Qi(QiState.Circulating)} · 주화입마 {keywords.Qi(QiState.Deviated)}   (2·4·6에서 단계 효과, 4면 절초 각인)", _label);
                }
            }
            if (director != null && director.MeleeTokens != null)
            {
                string wave = run != null ? $"{run.StatusText} · " : arena != null && arena.RoundNumber > 0 ? $"{arena.RoundNumber}번째 배치 · " : "";
                GUILayout.Label($"{wave}적 {director.Enemies.Count}  ·  공격 중 근접 {director.MeleeTokens.InUse}/{director.MeleeTokens.Capacity}, 원거리 {director.RangedTokens.InUse}/{director.RangedTokens.Capacity}", _label);
            }
            GUILayout.EndArea();

            DrawOwnedItems();

            // 레벨업 순간 (최대 체력 +5는 바로, 혈자리는 경맥도에서)
            if (_levelUpTimer > 0f) GUI.Label(new Rect(0, UiScale.Height * 0.22f, UiScale.Width, 50), "레벨 업! 최대 체력 +5 · 혈자리를 열 수 있어요", _big);

            string banner = run != null ? run.Banner : null;
            // 안내 글 속 키(KeyHint 표식)는 키캡 그림으로 그려요
            if (banner != null) KeyHint.Draw(new Rect(0, UiScale.Height * 0.3f, UiScale.Width, 50), banner, _big, _big.fontSize);
            var interact = KeyHint.Key(AThousandDawns.Core.Bind.Interact);
            if (run != null && run.AtCounter)
                KeyHint.Draw(new Rect(0, UiScale.Height * 0.62f, UiScale.Width, 50), $"{interact} 점소이에게 말 걸기", _big, _big.fontSize);
            // 튜토리얼: 조작 안내는 아래 가운데, 상황별 첫 안내는 오른쪽 위 한 줄
            if (run != null && !string.IsNullOrEmpty(run.Hint) && !run.IsPaused)
            {
                var hintRect = new Rect(UiScale.Width * 0.5f - 560f, UiScale.Height - 150f, 1120f, 52f);
                var oldHint = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(hintRect, Texture2D.whiteTexture);
                GUI.color = oldHint;
                KeyHint.Draw(hintRect, run.Hint, _hintLabel, 24);
            }
            if (run != null && !string.IsNullOrEmpty(run.HintNotice) && !run.IsPaused)
            {
                var noteRect = new Rect(UiScale.Width - 760f, 20f, 740f, 44f);
                var oldNote = GUI.color;
                GUI.color = new Color(0.1f, 0.08f, 0.05f, 0.7f);
                GUI.DrawTexture(noteRect, Texture2D.whiteTexture);
                GUI.color = oldNote;
                KeyHint.Draw(noteRect, $"<color=#ffd27a>안내</color>  {run.HintNotice}", _hintLabel, 18);
            }
            var prompt = new Rect(0, UiScale.Height * 0.62f, UiScale.Width, 50);
            if (run != null && run.InVillage && run.NearSpot != RoomRun.VillageSpot.None && (run.Book == null || !run.Book.IsOpen))
                KeyHint.Draw(prompt, run.SpotPrompt(run.NearSpot), _big, _big.fontSize);
            if (run != null && run.AtGate && !run.IsForking)
                KeyHint.Draw(prompt, $"{interact} 다음 층으로 · 남은 전투 방 {run.Map.FightsLeft()}", _big, _big.fontSize);
            if (run != null && run.NearCrack)
                KeyHint.Draw(prompt, $"벽에 금이 가 있어요 · {interact} 벽을 부수기", _big, _big.fontSize);
            if (run != null && run.NearPouch)
                KeyHint.Draw(prompt, $"{interact} {run.PouchPrompt}", _big, _big.fontSize);
            if (run != null && run.NearEvent)
                KeyHint.Draw(prompt, $"{interact} 이벤트 다시 보기", _big, _big.fontSize);
            if (run != null && arena != null && arena.HasHeldOffer && !arena.IsChoosing && !run.NearPouch)
                KeyHint.Draw(prompt, $"받지 않은 기물이 있어요 · {interact} 다시 열기", _big, _big.fontSize);

            if (player != null && player.IsDead && run == null) // 판 구조 씬은 결과 화면이 대신 떠요
                GUI.Label(new Rect(0, UiScale.Height * 0.4f, UiScale.Width, 60), "쓰러졌어요 · F5 키로 다시 시작", _big);

            // 녹림왕이 깨어나면 화면 아래쪽 가운데에 큰 체력바 (왼쪽 위 도움말과 겹치지 않게)
            // 보스·고수 체력바 (플레이테스트 5차: 보스도 고수 인터페이스라 같은 자리에 두 줄이 겹쳤어요 → 보스는 보스 줄 하나만,
            //   보스 아닌 고수가 같이 있으면 그 위 한 칸). 한 줄 = 왼쪽 이름 · 오른쪽 페이즈와 상태 / 아래 체력바 · 바 위 가운데 체력 숫자
            var boss = arena != null ? arena.Boss : null;
            bool bossShown = boss != null && !boss.IsDead && boss.IsAwake && boss.Damageable != null;
            EnemyBrain master = null; // 고수 (판 구조 결투장이든 샌드박스 - = 키든) — 보스는 빼요
            if (director != null)
                foreach (var e in director.Enemies)
                    if (e is IMasterBrain && !e.IsDead && e != boss)
                    {
                        master = e;
                        break;
                    }
            var masterInfo = master as IMasterBrain;
            if (bossShown)
            {
                var bossInfo = arena.BossInfo;
                bool transitioning = bossInfo != null && bossInfo.IsTransitioning;
                string state = transitioning ? "전환 중 (무적)" : boss is NokrimBrain nokrim && nokrim.Grove != null && nokrim.Grove.IsBurning ? "불타는 죽림" : "";
                var bossStatus = boss.Statuses;
                if (bossStatus != null && bossStatus.IsFrozen) state = Join(state, "빙결");
                else if (bossStatus != null && bossStatus.FreezeImmunityLeft > 0f) state = Join(state, $"서리 {bossStatus.FreezeImmunityLeft:0}초");
                BossBar(UiScale.Height - 70f, boss, boss.DisplayName, bossInfo != null ? bossInfo.Phase : 1, state);
            }
            if (master != null && masterInfo != null && master.IsAwake && master.Damageable != null)
            {
                string state = masterInfo.IsTransitioning ? "전환 중 (무적)" : master.Statuses != null && master.Statuses.IsFrozen ? "빙결"
                    : master is IronFistBrain fist && fist.IsWallStunned ? "기절!" : "";
                BossBar(UiScale.Height - (bossShown ? 130f : 70f), master, $"고수 {master.DisplayName}", masterInfo.Phase, state);
            }

            if (_camera == null) return;

            if (dummies != null)
            {
                foreach (var d in dummies)
                {
                    if (d == null) continue;
                    Vector3 sp = _camera.WorldToScreenPoint(d.transform.position + Vector3.up * 2.8f);
                    var g = UiScale.FromScreen(sp);
                    if (sp.z <= 0f) continue;
                    string state = d.IsMeasuring ? "측정 중" : "고정";
                    string text = $"{d.Label}\nDPS {d.Dps:0.0}  ({d.Elapsed:0.0}초, 합계 {d.Total}, {state})";
                    var rect = new Rect(g.x - 160, g.y - 40, 320, 44);
                    GUI.Label(rect, text, _dummy);
                    if (d.TryGetComponent(out StatusEffects dummyStatus)) DrawStatus(g.x, g.y + 18f, dummyStatus, true);
                }
            }

            if (director != null)
            {
                foreach (var e in director.Enemies)
                {
                    if (e == null || e.Damageable == null) continue;
                    if (!e.Damageable.Targetable) continue; // 숨은 수귀 · 은신한 살수는 안 보여요
                    Vector3 sp = _camera.WorldToScreenPoint(e.transform.position + Vector3.up * (e.Height + 0.4f));
                    var g = UiScale.FromScreen(sp);
                    if (sp.z <= 0f) continue;
                    var dmg = e.Damageable;
                    var bars = AThousandDawns.Core.GameSettings.Current.enemyBars; // 설정: 적 체력바
                    if (bars == AThousandDawns.Core.GameSettings.EnemyBars.Always || (bars == AThousandDawns.Core.GameSettings.EnemyBars.Damaged && dmg.Health < dmg.MaxHealth) || dmg.Ward > 0) // 가호가 걸리면 늘 보여요
                    {
                        var enemyBar = new Rect(g.x - 25, g.y, 50, 6);
                        DrawBar(enemyBar, dmg.MaxHealth > 0f ? dmg.Health / dmg.MaxHealth : 0f, EnemyHealthColor);
                        DrawWard(enemyBar, dmg);
                    }
                    if (e.IsElite || e.Rank == EnemyRank.Assassin) GUI.Label(new Rect(g.x - 90, g.y - 40, 180, 22), e.DisplayName, _statusLabel); // 정예: 이름 앞에 특성
                    AThousandDawns.Fx.InkStatusIcons.Enemy(new Rect(g.x - 25, g.y, 50, 6), e.Statuses, 26f); // 상태이상 아이콘 (체력바 오른쪽, 스택 숫자 · 플레이테스트 11-27: 18 → 26, 잘 안 보였어요)
                }
            }

            // 피해 숫자: 화상은 작고 흐리게, 방전은 크고 굵게 (상태이상 탭 표시 규칙)
            foreach (var p in DamagePopups.Current)
            {
                Vector3 sp = _camera.WorldToScreenPoint(p.Position);
                var g = UiScale.FromScreen(sp);
                if (sp.z <= 0f) continue;
                Color c = p.Style switch
                {
                    PopupStyle.Player => new Color(1f, 0.35f, 0.3f),
                    PopupStyle.Dot => new Color(1f, 0.6f, 0.4f, 0.75f),
                    PopupStyle.Burst => new Color(1f, 0.9f, 0.3f),
                    _ => new Color(1f, 0.95f, 0.8f),
                };
                c.a *= 1f - p.Age / DamagePopups.Lifetime;
                var style = p.Style == PopupStyle.Dot ? _popupSmall : p.Style == PopupStyle.Burst ? _popupBig : _popup;
                style.normal.textColor = c; UiStyle.Steady(style);
                GUI.Label(new Rect(g.x - 50, g.y - 20, 100, 40), p.Amount.ToString(), style);
            }
        }

        // 가진 기물 (오른쪽 위): 이름 · 키워드 · 기 (최소–최대) · 상태와 레벨. 보관함의 기물은 효과가 없어요 (E 경맥도에 놓기).
        void DrawOwnedItems()
        {
            var items = player != null ? player.Items : null;
            if (items == null) return;
            float width = 400f;
            int count = items.Items.Count;
            int bag = items.BagCount;
            GUILayout.BeginArea(new Rect(UiScale.Width - width - 16f, 16f, width, 64f + Mathf.Max(1, count) * 21f + (bag > 0 ? 24f : 0f)), GUI.skin.box);
            string pending = arena != null && arena.PendingOffers > 0 && !arena.IsChoosing ? $" · 고르기 {arena.PendingOffers}개 남음" : "";
            string bagText = !items.HasBag ? "주머니 없음" : items.BagCapacity < 0 ? $"주머니 {bag}" : $"주머니 {bag}/{items.BagCapacity}";
            GUILayout.Label($"기물 {count}개 ({PlayerItems.ScreenName} {count - bag} · {bagText}){pending}", _label);
            if (count == 0) GUILayout.Label(run != null ? "기물 길의 보상 방에서 3개 중 하나를 골라요 (I: 바로 고르기)" : "무리를 다 쓰러뜨리면 3개 중 하나를 골라요 (I: 바로 고르기)", _itemLine);
            if (bag > 0) GUILayout.Label($"<color=#ffd27a>주머니의 기물은 효과가 없어요 · E로 {PlayerItems.ScreenName}에 끼우기</color>", _itemSmall);
            foreach (var item in items.Items)
            {
                var def = item.Def;
                var state = PlayerItems.StateOf(item);
                int level = PlayerItems.LevelOf(item);
                string stateText = !item.OnBoard ? "<color=#9a9a9a>주머니</color>"
                    : state == QiState.Lacking ? "<color=#9a9a9a>기 부족</color>"
                    : state == QiState.Circulating ? $"운기 {level}레벨"
                    : $"<color=#ff6a5a>주화입마 {level}레벨</color>";
                string qi = item.OnBoard ? $"기 {item.Qi} " : "";
                GUILayout.BeginHorizontal();
                var iconTex = ItemIcons.Get(def);
                if (iconTex != null) GUILayout.Label(iconTex, GUILayout.Width(20f), GUILayout.Height(20f));
                GUILayout.Label($"<b>{def.name}</b> {Colored(def.keyword)} · {qi}({def.minQi}–{def.maxQi}) · {stateText}", _itemSmall);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        // 층 지도 (오른쪽 아래): 지금 방은 붉게, 가 본 방은 밝게, 옆방은 흐리게. 시작 방은 표시 없음 (플레이테스트 11-27), 주머니 = 보상 방, 순간이동 = 관문, 기 = 기연 방 (? = 느껴지는 기연), ! = 아직 싸우는 중
        static Texture2D _mapPouch, _mapGate;
        static bool _mapPouchTried, _mapGateTried;
        static Texture2D MapPouch { get { if (!_mapPouchTried) { _mapPouchTried = true; _mapPouch = Resources.Load<Texture2D>("HudArt/MapPouch"); } return _mapPouch; } } // 처음 한 번만 찾아요
        static Texture2D MapGate { get { if (!_mapGateTried) { _mapGateTried = true; _mapGate = Resources.Load<Texture2D>("HudArt/MapGate"); } return _mapGate; } }

        void DrawMinimap()
        {
            if (run == null || run.Map == null || run.CurrentPhase != RoomRun.Phase.Floor || run.IsForking) return;
            EnsureStyles();
            var map = run.Map;
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var r in map.Rooms)
            {
                if (!r.Revealed) continue;
                minX = Mathf.Min(minX, r.Cell.x); maxX = Mathf.Max(maxX, r.Cell.x);
                minY = Mathf.Min(minY, r.Cell.y); maxY = Mathf.Max(maxY, r.Cell.y);
            }
            if (minX > maxX) return;
            const float cell = 34f, gap = 6f;
            float w = (maxX - minX + 1) * (cell + gap) - gap, h = (maxY - minY + 1) * (cell + gap) - gap;
            float ox = UiScale.Width - w - 24f, oy = UiScale.Height - h - 24f;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(ox - 8f, oy - 8f, w + 16f, h + 16f), Texture2D.whiteTexture);
            foreach (var r in map.Rooms)
            {
                if (!r.Revealed) continue;
                var rect = new Rect(ox + (r.Cell.x - minX) * (cell + gap), oy + (maxY - r.Cell.y) * (cell + gap), cell, cell);
                bool here = r == run.Room;
                GUI.color = here ? new Color(0.78f, 0.27f, 0.24f) : r.Visited ? new Color(0.85f, 0.85f, 0.8f, r.Cleared || !r.HasFight ? 0.55f : 0.9f) : new Color(1f, 1f, 1f, 0.15f);
                if (!here && r.Kind == FloorRoomKind.Hidden && !r.Found) GUI.color = new Color(0.75f, 0.6f, 1f, 0.25f); // 느껴지는 기연 방
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = Color.white;
                // 플레이테스트 11-27: 보상 방은 주머니, 관문은 순간이동 그림 (HudArt/MapPouch · MapGate, 없으면 예전 글자)
                var icon = r.Kind == FloorRoomKind.Reward ? MapPouch : r.Kind == FloorRoomKind.Gate ? MapGate : null;
                if (icon != null)
                {
                    GUI.DrawTexture(new Rect(rect.x + 3f, rect.y + 3f, rect.width - 6f, rect.height - 6f), icon, ScaleMode.ScaleToFit);
                    continue;
                }
                string mark = r.Kind == FloorRoomKind.Start ? "" : r.Kind == FloorRoomKind.Reward ? "보" : r.Kind == FloorRoomKind.Gate ? "관" : r.Kind == FloorRoomKind.Event ? "사" : r.Kind == FloorRoomKind.Hidden ? (r.Found ? "기" : "?") : r.Visited && r.HasFight && !r.Cleared ? "!" : "";
                if (mark != "") GUI.Label(rect, mark, _statusLabel);
            }
            GUI.color = old;
        }

        // 일시정지 (Esc): 계속하기 · 설정 · 무공 요결 · 게임 포기 · 시작 화면으로
        void DrawPause()
        {
            if (run == null || !run.IsPaused) return;
            EnsureStyles();
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, UiScale.Width, UiScale.Height), Texture2D.whiteTexture);
            GUI.color = old;
            if (run.PauseSettingsOpen)
            {
                if (run.PauseSettings.Draw(new Rect((UiScale.Width - 900f) * 0.5f, (UiScale.Height - 760f) * 0.5f, 900f, 760f))) run.SetPauseSettings(false);
                return;
            }
            if (run.PauseBookOpen)
            {
                if (run.PauseBook.Draw(new Rect((UiScale.Width - 1200f) * 0.5f, (UiScale.Height - 760f) * 0.5f, 1200f, 760f))) run.SetPauseBook(false);
                return;
            }
            // 플레이테스트 11-27: 더 크게 (폭 420 → 640, 칸 58 → 84, 글자 Tiny → Body, 제목 Heading → Title)
            const float step = 100f, h = 84f;
            float w = 640f, x = (UiScale.Width - w) * 0.5f, y = UiScale.Height * 0.28f;
            _pauseTitle ??= new GUIStyle(_big) { fontSize = AThousandDawns.Fx.InkUi.Title };
            _pauseCard ??= new GUIStyle(_card) { fontSize = AThousandDawns.Fx.InkUi.Body };
            _pauseHint ??= new GUIStyle(_dummy) { fontSize = AThousandDawns.Fx.InkUi.Label };
            GUI.Label(new Rect(0, y - 96f, UiScale.Width, 70f), "일시정지", _pauseTitle);
            string[] labels =
            {
                "계속하기",
                "설정",
                "무공 요결",
                !run.CanGiveUp ? "게임 포기 (마을에서는 못 해요)" : run.ConfirmGiveUp ? "한 번 더 누르면 포기 (그 자리에서 쓰러져요)" : "게임 포기",
                run.ConfirmTitle ? "한 번 더 누르면 시작 화면으로 (이어하기는 마지막 저장부터)" : "시작 화면으로",
            };
            for (int i = 0; i < labels.Length; i++)
            {
                var rect = new Rect(x, y + i * step, w, h);
                bool on = run.PauseSelected == i;
                string text = on ? $"<b>▸ {labels[i]}</b>" : labels[i];
                if (GUI.Button(rect, text, _pauseCard)) run.ChoosePause((RoomRun.PauseItem)i);
            }
            GUI.Label(new Rect(0, y + labels.Length * step + 10f, UiScale.Width, 40f), "위아래 · Enter · Esc 돌아가기", _pauseHint);
        }

        // 객잔 진열대 (시간이 멈춰 있어요). 숫자 키 또는 클릭으로 사기, F·Esc 닫기
        void DrawShop()
        {
            if (run == null || !run.IsShopping || run.Shop == null) return;
            EnsureStyles();
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0, 0, UiScale.Width, UiScale.Height), Texture2D.whiteTexture);
            GUI.color = old;

            if (run.IsSelling)
            {
                DrawSell();
                return;
            }
            var slots = run.Shop.Slots;
            const float w = 760f, rowH = 64f;
            float h = 110f + slots.Count * (rowH + 6f);
            float x = (UiScale.Width - w) * 0.5f, y = (UiScale.Height - h) * 0.5f;
            GUI.Label(new Rect(0, y - 56f, UiScale.Width, 40f), $"객잔 진열대 · 은자 {run.Silver} · 숫자 키 또는 클릭 · {KeyName(AThousandDawns.Core.Bind.Interact)} 닫기", _big);
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                string blocker = run.Shop.Blocker(i, player, run.Silver);
                string price = s.Sold ? "<color=#9a9a9a>팔림</color>" : run.Silver < s.Price ? $"<color=#ff6a5a>{s.Price}</color>" : $"<color=#ffd27a>{s.Price}</color>";
                string body = s.Kind switch
                {
                    InnShop.SlotKind.Item => $"<b>{s.Item.name}</b>  {Colored(s.Item.keyword)} · {GradeColored(s.Item.grade)} · {ShopSlot(s.Item)}기 {s.Item.minQi}–{s.Item.maxQi}\n<size=13>{s.Item.effectText}</size>",
                    InnShop.SlotKind.Potion => $"<b>금창약</b>  최대 체력 40% 회복\n<size=13>지금 {player.Potions}/{player.PotionMax}개</size>",
                    InnShop.SlotKind.Part => $"<b>부품 {PlayerItems.PartLabel(s.Part)}</b>\n<size=13>경맥도 칸에 놓는 부품 (E · 부품 줄)</size>",
                    InnShop.SlotKind.Scroll => $"<b>비급 {PlayerController.SkillLabel(s.Skill)}</b>  우클릭 초식이 바뀌어요 (지금 {player.SkillName})\n<size=13>{PlayerController.SkillText(s.Skill)}</size>",
                    InnShop.SlotKind.MoveDanjeon => $"<b>이혈</b>  단전 하나를 다른 칸으로 옮겨요\n<size=13>산 뒤 경맥도(E)에서 옮길 단전 → 새 칸{(player.Items.DanjeonMoves > 0 ? $" · 남은 이혈 {player.Items.DanjeonMoves}" : "")}</size>",
                    InnShop.SlotKind.Rumor => $"<b>소문 듣기</b>  점소이에게 숨은 곳을 물어요\n<size=13>다음 층에 기연 방이 꼭 생기고 처음부터 지도에 보여요</size>",
                    InnShop.SlotKind.Sell => $"<b>매각</b>  가진 기물을 팔아요\n<size=13>객잔 판매가의 {Mathf.RoundToInt(AThousandDawns.Core.GameConfig.GetOptional("inn.sell_ratio", 0.4f) * 100f)}% · 누르면 가진 기물 목록</size>",
                    _ => "<b>숙박</b>  지금 바로 체력 30% 회복",
                };
                if (s.Kind == InnShop.SlotKind.Sell) price = "<color=#9a9a9a>—</color>";
                string text = $"<size=13>[{i + 1}]</size>  {body}\n<size=13>은자 {price}{(blocker != null && !s.Sold ? $"  <color=#9a9a9a>· {blocker}</color>" : "")}</size>";
                GUI.enabled = !s.Sold;
                bool itemRow = s.Kind == InnShop.SlotKind.Item && ItemIcons.Get(s.Item) != null;
                if (GUI.Button(new Rect(x, y + i * (rowH + 6f), w, rowH), text, itemRow ? _cardLeft : _card)) run.Buy(i);
                if (i == run.ShopCursor) PadMark(new Rect(x, y + i * (rowH + 6f), w, rowH));
                if (itemRow) ItemIcons.Draw(new Rect(x + 8f, y + i * (rowH + 6f) + 4f, rowH - 8f, rowH - 8f), s.Item, s.Sold ? 0.4f : 1f);
                GUI.enabled = true;
            }
            if (!string.IsNullOrEmpty(run.ShopNotice))
                GUI.Label(new Rect(0, y + slots.Count * (rowH + 6f) + 10f, UiScale.Width, 40f), run.ShopNotice, _big);
        }

        // 매각 목록: 가진 기물 (경맥도 위 · 주머니). 숫자 키 또는 클릭으로 팔기, F·Esc 진열대로
        Vector2 _sellScroll;

        void DrawSell()
        {
            var items = player.Items.Items;
            const float w = 760f, rowH = 52f;
            float listH = Mathf.Min(items.Count * (rowH + 6f), UiScale.Height - 220f);
            float x = (UiScale.Width - w) * 0.5f, y = (UiScale.Height - listH) * 0.5f;
            GUI.Label(new Rect(0, y - 56f, UiScale.Width, 40f), $"매각 · 은자 {run.Silver} · 숫자 키 또는 클릭 · {KeyName(AThousandDawns.Core.Bind.Interact)} 진열대로", _big);
            if (AThousandDawns.Core.Pad.Active) _sellScroll.y = Mathf.Clamp(_sellScroll.y, run.SellCursor * (rowH + 6f) + rowH - listH, run.SellCursor * (rowH + 6f)); // 패드 커서가 보이게
            _sellScroll = GUI.BeginScrollView(new Rect(x, y, w + 20f, listH), _sellScroll, new Rect(0, 0, w, items.Count * (rowH + 6f)));
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                string where = it.OnBoard ? PlayerItems.ScreenName : "주머니";
                string key = i < 9 ? $"[{i + 1}]  " : "";
                string text = $"<size=13>{key}</size><b>{it.Def.name}</b>  {Colored(it.Def.keyword)} · {GradeColored(it.Def.grade)} · {where}\n<size=13>은자 <color=#ffd27a>+{RoomRun.SellPrice(it.Def)}</color></size>";
                if (GUI.Button(new Rect(0, i * (rowH + 6f), w, rowH), text, _cardLeftSmall))
                {
                    run.Sell(i);
                    break;
                }
                if (i == run.SellCursor) PadMark(new Rect(0, i * (rowH + 6f), w, rowH));
                ItemIcons.Draw(new Rect(8f, i * (rowH + 6f) + 4f, rowH - 8f, rowH - 8f), it.Def);
            }
            GUI.EndScrollView();
            if (!string.IsNullOrEmpty(run.ShopNotice))
                GUI.Label(new Rect(0, y + listH + 10f, UiScale.Width, 40f), run.ShopNotice, _big);
        }

        // 이벤트 (시간이 멈춰 있어요): 제목 · 글 · 선택지. 🔒 선택지는 조건이 안 되면 흐리게 이유만.
        void DrawEvent()
        {
            if (run == null || !run.IsInEvent) return;
            EnsureStyles();
            var ev = run.CurrentEvent;
            if (AThousandDawns.Fx.InkLedgerUi.Draw(run, ev)) return; // 사당 장부 (유품록 · 업보): 한지 바탕 수묵 장부 화면 (아트 InkLedgerUi)
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0, 0, UiScale.Width, UiScale.Height), Texture2D.whiteTexture);
            GUI.color = old;

            const float w = 760f, rowH = 52f;
            int rows = ev.Result != null ? 1 : ev.Choices.Count;
            // 이벤트 그림: 전체 id (blood_pool) → 없으면 뒤 _부분을 떼어 가며 (smith_pick → smith). 선택지가 많으면 띠를 낮춰요
            string artId = ev.Art ?? ev.Id;
            Texture2D art = null;
            while (!string.IsNullOrEmpty(artId) && (art = AThousandDawns.Items.ItemIcons.EventArt(artId)) == null)
            {
                int cut = artId.LastIndexOf('_');
                artId = cut > 0 ? artId.Substring(0, cut) : null;
            }
            float artH = art == null ? 0f : rows > 5 ? 180f : 280f;
            float h = 150f + (artH > 0f ? artH + 10f : 0f) + rows * (rowH + 6f);
            float x = (UiScale.Width - w) * 0.5f, y = (UiScale.Height - h) * 0.5f;
            GUI.Label(new Rect(0, y - 56f, UiScale.Width, 40f), ev.Title, _big);
            if (art != null)
            {
                var artRect = AThousandDawns.Fx.InkEventFx.Shake(new Rect(x, y, w, artH), ev.Id);
                GUI.DrawTexture(artRect, art, ScaleMode.ScaleAndCrop);
                AThousandDawns.Fx.InkEventFx.Draw(artRect, ev.Id); // 고른 결과 연출 (피의 연못 · 마교 제단)
                y += artH + 10f;
            }
            GUI.Label(new Rect(x, y, w, 60f), $"<i>{ev.Text}</i>", _wrapLabel);
            float top = y + 70f;
            if (ev.Result != null)
            {
                if (GUI.Button(new Rect(x, top, w, rowH), $"{ev.Result}\n<size=13>[1] 닫기</size>", _card)) run.CloseEvent();
                return;
            }
            for (int i = 0; i < ev.Choices.Count; i++)
            {
                var c = ev.Choices[i];
                string text = c.Locked == null ? $"<size=13>[{i + 1}]</size>  {c.Label}" : $"<color=#8a8a8a><size=13>[{i + 1}]</size>  {c.Label}  · {c.Locked}</color>";
                GUI.enabled = c.Locked == null;
                if (GUI.Button(new Rect(x, top + i * (rowH + 6f), w, rowH), text, _card)) run.ChooseEvent(i);
                GUI.enabled = true;
                if (i == ev.Cursor) PadMark(new Rect(x, top + i * (rowH + 6f), w, rowH)); // 게임패드로 고른 선택지
            }
        }

        // 갈림길 카드 (시간이 멈춰 있어요). 1·2·3 또는 클릭
        void DrawFork()
        {
            if (run == null || !run.IsForking) return;
            EnsureStyles();
            var options = run.ForkOptions;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0, 0, UiScale.Width, UiScale.Height), Texture2D.whiteTexture);
            GUI.color = old;

            // 먹선 지도 (아트 InkForkMap): 아래 가운데(지금 자리)에서 갈래마다 길이 그어지고, 카드는 그 길 끝에
            const float cardW = 300f, cardH = 190f;
            var mapRect = new Rect(UiScale.Width * 0.5f - 640f, 230f, 1280f, Mathf.Min(720f, UiScale.Height - 260f));
            GUI.Label(new Rect(0, 24f, UiScale.Width, 40f), $"{run.RegionName} {run.Floor}층 갈림길 · 1 2 3 또는 클릭", _big);
            var dense = new System.Collections.Generic.List<bool>();
            foreach (var p in options) dense.Add(p.Dense);
            int hover = -1;
            var mouse = Event.current.mousePosition;
            for (int i = 0; i < options.Count; i++) // 카드 자리는 지도의 길 끝과 같은 식 (그리기 전에 마우스가 어느 길 위인지)
            {
                var end = new Vector2(mapRect.x + mapRect.width * (i + 1f) / (options.Count + 1f), mapRect.y + mapRect.height * 0.2f);
                if (ForkCard(end, cardW, cardH).Contains(mouse)) hover = i;
            }
            if (hover < 0 && AThousandDawns.Core.Pad.Active) hover = run.ForkCursor; // 게임패드로 고른 갈래도 같은 강조
            var ends = AThousandDawns.Fx.InkForkMap.Draw(mapRect, dense, hover);
            for (int i = 0; i < options.Count; i++)
            {
                var p = options[i];
                string qi = p.Dense ? "<color=#ff6a5a>기운 짙음</color>" : "<color=#bfe3c0>기운 옅음</color>";
                string text = $"<size=13>[{i + 1}]</size>  <b><size=21>{RoomRun.RewardLabel(p.Reward)}</size></b>\n{qi}\n\n{run.PathDetail(p)}";
                var card = ForkCard(ends[i], cardW, cardH);
                if (GUI.Button(card, text, _card)) run.ChooseFork(i, GUIUtility.GUIToScreenPoint(ends[i])); // 고른 길 끝에서 먹이 번져요
                if (i == run.ForkCursor) PadMark(card);
            }
        }

        // 길 끝 위에 얹는 카드 (아래 가장자리가 길 끝 조금 아래)
        static Rect ForkCard(Vector2 end, float w, float h) => new Rect(end.x - w * 0.5f, end.y - h + 30f, w, h);

        // 버릴 기물 고르기: 경맥도도 주머니도 가득일 때 새 기물을 받으려면 가진 기물 하나를 버려요 (그 자리에 새 기물). Esc 포기
        void DrawDiscard()
        {
            var pending = arena != null ? arena.PendingItem : null;
            if (pending == null || player == null || player.Items == null) return;
            EnsureStyles();
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(0, 0, UiScale.Width, UiScale.Height), Texture2D.whiteTexture);
            GUI.color = old;

            var items = player.Items;
            string why = items.HasBag ? $"{PlayerItems.ScreenName}도 주머니({items.BagCapacity}칸)도 가득해요" : $"{PlayerItems.ScreenName}이 가득하고 주머니가 없어요 (회귀록에서 열어요)";
            float w = 760f, rowH = 40f;
            float x = (UiScale.Width - w) * 0.5f, y = UiScale.Height * 0.12f;
            GUI.Label(new Rect(0, y, UiScale.Width, 44f), $"새 기물: {pending.name}  {Colored(pending.keyword)} · {GradeColored(pending.grade)}", _big);
            GUI.Label(new Rect(0, y + 46f, UiScale.Width, 28f), $"<color=#cfcfcf>{why} · 버릴 기물을 고르면 그 자리에 놓여요 · Esc 포기</color>", _bossLabel);
            float row = y + 92f;
            for (int i = 0; i < items.Items.Count; i++)
            {
                var it = items.Items[i];
                string where = it.OnBoard ? (items.Board.EquipMode ? AThousandDawns.Items.EquipSlots.Label(AThousandDawns.Items.EquipSlots.Kinds[it.Cell.x]) : $"경맥도 ({it.Cell.x + 1},{it.Cell.y + 1})") : "주머니";
                string text = $"<size=13>[{(i < 9 ? (i + 1).ToString() : "-")}]</size>  버리기 · <b>{it.Def.name}</b>  {Colored(it.Def.keyword)} · {GradeColored(it.Def.grade)} · {where}";
                if (GUI.Button(new Rect(x, row, w, rowH), text, _cardLeftSmall)) arena.Discard(i);
                if (i == arena.DiscardCursor) PadMark(new Rect(x, row, w, rowH));
                ItemIcons.Draw(new Rect(x + 10f, row + 3f, rowH - 6f, rowH - 6f), it.Def);
                row += rowH + 4f;
            }
            if (GUI.Button(new Rect(x, row + 8f, w, rowH), "포기 · 새 기물을 받지 않아요 (Esc)", _card)) arena.DeclinePending();
        }

        float _offerOpenedAt = -1f; // 기물 고르기가 열린 때 (족자 연출)

        // 기물 고르기 카드 3장 (시간이 멈춰 있어요). 1·2·3 또는 클릭, Esc 넘기기
        // 기물 카드의 자리 줄: 장비 칸이면 끼는 부위, 경맥도(격자)면 빈 칸에
        string SlotLine(ItemDefinition def)
        {
            bool equip = player != null && player.Items != null && player.Items.Board.EquipMode;
            if (!equip) return $"기 {def.minQi}–{def.maxQi} · 경맥도 빈 칸에 놓여요 (가득 차면 주머니)";
            string slot = def.slot == AThousandDawns.Items.EquipSlot.None ? "아무 부위" : AThousandDawns.Items.EquipSlots.Label(def.slot);
            return $"{slot}에 끼워요 · 기 {def.minQi}–{def.maxQi}\n{SlotState(def)}";
        }

        // 객잔 진열: 부위 (비었는지)
        string ShopSlot(ItemDefinition def)
        {
            if (player == null || player.Items == null || !player.Items.Board.EquipMode) return "";
            string slot = def.slot == AThousandDawns.Items.EquipSlot.None ? "아무 부위" : AThousandDawns.Items.EquipSlots.Label(def.slot);
            bool empty = false;
            for (int x = 0; x < AThousandDawns.Items.EquipSlots.Count; x++)
                if (AThousandDawns.Items.EquipSlots.Fits(x, def.slot) && player.Items.At(new Vector2Int(x, 0)) == null) empty = true;
            return empty ? $"<color=#8fe08f>{slot} (빔)</color> · " : $"{slot} · ";
        }

        // 그 부위 칸에 지금 무엇이 끼워져 있는지 (비었으면 바로 끼워져요, 차 있으면 주머니로)
        string SlotState(ItemDefinition def)
        {
            var items = player != null ? player.Items : null;
            if (items == null || !items.Board.EquipMode) return "";
            var names = new System.Collections.Generic.List<string>();
            bool empty = false;
            for (int x = 0; x < AThousandDawns.Items.EquipSlots.Count; x++)
            {
                if (!AThousandDawns.Items.EquipSlots.Fits(x, def.slot)) continue;
                var worn = items.At(new Vector2Int(x, 0));
                if (worn == null) empty = true;
                else names.Add(worn.Def.name);
            }
            if (empty) return "<color=#8fe08f>지금 이 부위가 비어 있어요 → 바로 끼워져요</color>";
            return names.Count > 0 ? $"<color=#ffb36a>지금 낀 것: {string.Join(" · ", names)} (주머니로 들어가요)</color>" : "";
        }

        void DrawOffer()
        {
            if (arena == null || !arena.IsChoosing) { _offerOpenedAt = -1f; return; }
            if (_offerOpenedAt < 0f) _offerOpenedAt = Time.unscaledTime;
            EnsureStyles();
            var offer = arena.Offer;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, UiScale.Width, UiScale.Height), Texture2D.whiteTexture);
            GUI.color = old;

            const float cardW = 320f, cardH = 360f, gap = 20f, icon = 96f;
            float total = offer.Count * cardW + (offer.Count - 1) * gap;
            float x = (UiScale.Width - total) * 0.5f, y = (UiScale.Height - cardH) * 0.5f;
            GUI.Label(new Rect(0, y - 56f, UiScale.Width, 40f), $"기물 고르기 · 1 2 3 또는 클릭 · 4 포기 (은자 +{arena.ForfeitSilver}) · Esc 접어 두기 (패드: 좌우 · A · Y 포기 · B 접기)", _big);
            for (int i = 0; i < offer.Count; i++)
            {
                var def = offer[i];
                string aux = string.IsNullOrEmpty(def.aux) ? "" : $" · 보조 #{def.aux}";
                string text = $"<size=13>[{i + 1}]</size>  <b><size=19>{def.name}</size></b>\n" +
                              $"{Colored(def.keyword)} · {GradeColored(def.grade)}{aux}\n" +
                              $"{SlotLine(def)}\n\n" +
                              $"{def.effectText}\n\n" +
                              $"<color=#ff8a7a>주화입마 부작용: {def.sideText}</color>";
                float cx = x + i * (cardW + gap);
                bool hasIcon = ItemIcons.Get(def) != null;
                // 족자가 위에서 내려와 펼쳐지며 글이 드러나요 (Fx/InkScrollCard). 다 펼쳐진 뒤에 클릭돼요
                if (!InkScrollCard.Begin(new Rect(cx, y, cardW, cardH), Time.unscaledTime - _offerOpenedAt, i, out bool opened)) continue;
                if (GUI.Button(new Rect(0f, 0f, cardW, cardH), InkScrollCard.Ink(text), InkScrollCard.Style(hasIcon ? _cardTop : _card)) && opened) arena.Choose(i);
                ItemIcons.Draw(new Rect((cardW - icon) * 0.5f, 18f, icon, icon), def);
                InkScrollCard.End();
            }
            if (arena.OfferCursor < offer.Count) PadMark(new Rect(x + arena.OfferCursor * (cardW + gap), y, cardW, cardH)); // 게임패드로 고른 카드
            // 포기: 고르지 않는 대신 은자
            if (GUI.Button(new Rect((UiScale.Width - 360f) * 0.5f, y + cardH + 24f, 360f, 48f), $"[4] 포기 · 은자 +{arena.ForfeitSilver}", _card)) arena.Forfeit();
        }

        static string KeyName(AThousandDawns.Core.Bind bind) => AThousandDawns.Core.KeyBindings.Label(bind); // 설정에서 바꾼 키 이름

        // 절초 이름 (무기) + 진전 (예: 만검귀종 · 진전 검진)
        static string UltimateLabel(PlayerController p)
        {
            string name = (p.UsesDagger ? "만천화우" : "만검귀종") + (p.UltimateStage > 0 ? $" ({p.UltimateStageName})" : ""); // 경지가 오르면 표시
            var form = p.ActiveUltimateForm;
            return form == AThousandDawns.Combat.UltimateForm.None ? name : $"{name} <color=#ffd27a>· 진전 {AThousandDawns.Combat.UltimateForms.Name(form)}</color>";
        }

        static string Colored(Keyword keyword)
        {
            string color = keyword switch
            {
                Keyword.Yeolyang => "#ff9a4a",
                Keyword.Bingbaek => "#8fd3ff",
                Keyword.Noejeong => "#ffe45c",
                Keyword.Ganggi => "#cdeeff",
                Keyword.Geumgang => "#e8c46a",
                Keyword.Gyeonggong => "#9be0a0",
                _ => "#dddddd",
            };
            return $"<color={color}>{PlayerKeywords.Label(keyword)}</color>";
        }

        static string GradeColored(ItemGrade grade)
        {
            string color = grade switch
            {
                ItemGrade.Common => "#d8d8d8",
                ItemGrade.Uncommon => "#7fd67f",
                ItemGrade.Rare => "#6fa8ff",
                _ => "#ffb347",
            };
            return $"<color={color}>{ItemDefinition.GradeLabel(grade)}</color>";
        }

        // 상태이상 점 (상태이상 탭 표시): 화상 = 진한 주홍 점 (중첩 수만큼), 둔화 = 하늘색 점 3개, 감전 = 노란 점 5개, 빙결 = 글자.
        // below면 y 아래로, 아니면 y 위로 쌓아요.
        void DrawStatus(float centerX, float y, StatusEffects s, bool below)
        {
            if (s == null) return;
            float step = below ? 8f : -8f;
            float row = below ? y : y - 8f;
            bool onModel = !below; // 적: 화상·빙결은 모델에 직접 보여요 (아트 InkStatusFx 불꽃·그을음·서리 + InkEnemyAnimator 몸빛). 허수아비는 점 그대로
            if (s.BurnStacks > 0 && !onModel) { DrawDots(centerX, row, s.BurnStacks, s.BurnStacks, BurnDot); row += step; }
            if (s.SlowStacks > 0) { DrawDots(centerX, row, s.SlowStacks, s.SlowMax, SlowDot); row += step; }
            if (s.ShockStacks > 0) { DrawDots(centerX, row, s.ShockStacks, s.ShockMax, ShockDot); row += step; }
            if (s.IsFrozen && !onModel) GUI.Label(new Rect(centerX - 40f, below ? row : row - 14f, 80f, 20f), "빙결", _statusLabel);
        }

        static void DrawDots(float centerX, float y, int filled, int slots, Color color)
        {
            const float size = 5f, gap = 2f;
            float x = centerX - (slots * (size + gap) - gap) * 0.5f;
            var old = GUI.color;
            for (int i = 0; i < slots; i++)
            {
                GUI.color = i < filled ? color : new Color(color.r, color.g, color.b, 0.3f);
                GUI.DrawTexture(new Rect(x + i * (size + gap), y, size, size), Texture2D.whiteTexture);
            }
            GUI.color = old;
        }

        static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : $"{a} · {b}";

        // 보스·고수 체력바 한 칸 (y = 이름 줄 위): 왼쪽 이름 (굵게) · 오른쪽 페이즈와 상태 (작게, 상태는 주홍) / 바로 아래 체력바, 바 가운데에 체력 숫자.
        //   판타지 진영이면 이름 왼쪽에 문장 (InkHud.FactionCrest). 글자 크기 · 색은 InkUi 규칙.
        void BossBar(float y, EnemyBrain e, string name, int phase, string state)
        {
            float width = Mathf.Min(560f, UiScale.Width - 40f);
            var area = new Rect((UiScale.Width - width) * 0.5f, y, width, 26f);
            GUI.Label(area, name, AThousandDawns.Fx.InkUi.Text(AThousandDawns.Fx.InkUi.Body, AThousandDawns.Fx.InkUi.PaperText, TextAnchor.MiddleLeft, true));
            string right = string.IsNullOrEmpty(state) ? $"{phase}페이즈" : $"{phase}페이즈 · <color=#FF8C6B>{state}</color>";
            GUI.Label(area, right, AThousandDawns.Fx.InkUi.Text(AThousandDawns.Fx.InkUi.Small, AThousandDawns.Fx.InkUi.MutedOnDark, TextAnchor.MiddleRight));
            AThousandDawns.Fx.InkHud.FactionCrest(area, e);
            var bar = new Rect(area.x, area.yMax + 2f, area.width, 16f);
            DrawBar(bar, e.Damageable.Health / Mathf.Max(1f, e.Damageable.MaxHealth), HealthColor);
            DrawWard(bar, e.Damageable);
            AThousandDawns.Fx.InkStatusIcons.Enemy(bar, e.Statuses, 22f); // 보스 · 고수 상태이상
            GUI.Label(new Rect(bar.x, bar.y - 1f, bar.width, bar.height + 2f), $"{e.Damageable.Health:0} / {e.Damageable.MaxHealth:0}",
                AThousandDawns.Fx.InkUi.Text(AThousandDawns.Fx.InkUi.Tiny, AThousandDawns.Fx.InkUi.PaperText, TextAnchor.MiddleCenter, true));
        }

        // 가호 (목탁승 가호 등, Damageable.Ward): 체력바 위에 하얀 코팅 (플레이테스트 5차). 길이 = 가호 / 최대 체력 × 바 폭, 왼쪽 끝에서 시작 (줄면 왼쪽으로, 늘면 오른쪽으로).
        //   반투명 흰 막 + 위아래 가장자리 흰 선. 매 프레임 Ward만 읽어요.
        static void DrawWard(Rect bar, AThousandDawns.Combat.Damageable d)
        {
            if (d == null || d.Ward <= 0 || d.MaxHealth <= 0f) return;
            float w = bar.width * Mathf.Clamp01(d.Ward / d.MaxHealth);
            float edge = bar.height >= 10f ? 2f : 1f;
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, w, bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(bar.x, bar.y, w, edge), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bar.x, bar.yMax - edge, w, edge), Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void DrawBar(Rect rect, float ratio, Color fill, float alpha = 1f)
        {
            var old = GUI.color;
            GUI.color = new Color(BarBack.r, BarBack.g, BarBack.b, BarBack.a * alpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(fill.r, fill.g, fill.b, fill.a * alpha);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(ratio), rect.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        void EnsureStyles()
        {
            if (_label != null) return;
            _label = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Small, richText = true }; UiStyle.Steady(_label);
            _label.normal.textColor = Color.white; UiStyle.Steady(_label);
            _wrapLabel = new GUIStyle(_label) { wordWrap = true }; UiStyle.Steady(_wrapLabel);
            _popup = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Body, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_popup);
            _dummy = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Tiny, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_dummy);
            _dummy.normal.textColor = Color.black; UiStyle.Steady(_dummy);
            _big = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Heading, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_big);
            _big.normal.textColor = _big.hover.textColor = _big.active.textColor = Color.white; UiStyle.Steady(_big); // 마우스를 올려도 색이 그대로
            _bossLabel = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Small, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_bossLabel);
            _bossLabel.normal.textColor = Color.white; UiStyle.Steady(_bossLabel);
            _popupSmall = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Tiny, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_popupSmall);
            _popupBig = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Heading, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_popupBig);
            _statusLabel = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Tiny, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; UiStyle.Steady(_statusLabel);
            _hintLabel = new GUIStyle(GUI.skin.label) { fontSize = AThousandDawns.Fx.InkUi.Label, alignment = TextAnchor.MiddleCenter, richText = true }; UiStyle.Steady(_hintLabel);
            _statusLabel.normal.textColor = SlowDot; UiStyle.Steady(_statusLabel);
            _card = new GUIStyle(GUI.skin.button) { fontSize = AThousandDawns.Fx.InkUi.Tiny, wordWrap = true, richText = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(14, 14, 12, 12) }; UiStyle.Steady(_card);
            _card.normal.textColor = _card.hover.textColor = Color.white; UiStyle.Steady(_card);
            AThousandDawns.Fx.InkMeridianArt.Restyle(_card); // UI 규칙: 모든 카드 · 줄 버튼이 같은 남빛 붓 버튼 (마우스 = 주홍, 글자 한지색)
            // 기물 아이콘 자리를 비운 카드 (위 · 왼쪽)
            _cardTop = new GUIStyle(_card) { padding = new RectOffset(14, 14, 112, 12) }; UiStyle.Steady(_cardTop);
            _cardLeft = new GUIStyle(_card) { padding = new RectOffset(72, 14, 12, 12) }; UiStyle.Steady(_cardLeft);
            _cardLeftSmall = new GUIStyle(_card) { padding = new RectOffset(54, 14, 10, 10) }; UiStyle.Steady(_cardLeftSmall);
            _itemLine = new GUIStyle(_label) { fontSize = AThousandDawns.Fx.InkUi.Tiny, richText = true, wordWrap = true }; UiStyle.Steady(_itemLine);
            _itemSmall = new GUIStyle(_label) { fontSize = AThousandDawns.Fx.InkUi.Tiny, richText = true, wordWrap = false, margin = new RectOffset(4, 4, 0, 0), padding = new RectOffset(0, 0, 1, 1) }; UiStyle.Steady(_itemSmall);
        }
    }
}
