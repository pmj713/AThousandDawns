using System.Collections.Generic;
using AThousandDawns.Combat;
using UnityEngine;

namespace AThousandDawns.Enemies
{
    // 고블린 족장 (차원 겹침, 판타지 고수) — 플레이테스트 11-30: 근접 전사(철퇴 · 덫 · 점프 · 함성)에서 주술 족장으로 바꿨어요 (지루하다 · 주술사답게).
    // 고수 공통 규칙 (경직·넉백 없음, 빙결 1초 + 패턴 취소, 50%에서 1.5초 전환, 같은 패턴 연속 2번까지)은 다크 엘프와 같아요. 근접기는 없어요.
    //   저주 화염구 (중간 · 먼 거리): goblinchief.fire_interval마다 부채꼴로 화염구 fire_count발 (2페이즈 p2_fire_count발). 임프 화염구처럼 느리게 날다 가까이 오면 터져요
    //   연기 순간이동 (붙으면): 플레이어가 blink_distance 안이면 blink_cooldown마다 연기로 사라져 결투장 반대편에 나타나요 (피해 없음)
    //   저주 연쇄 (2페이즈): curse_interval마다 플레이어 발밑에 원 curse_count개가 curse_gap초 간격으로 깔리고, 저마다 curse_delay초 차오른 뒤 터져요 (맞으면 저주)
    //   대마법진 (2페이즈): sigil_interval마다 결투장을 네 칸으로 나눠 세 칸에 sigil_delay초 예고 → 터져요. 한 칸(플레이어가 서 있지 않은 칸 중 하나)만 안전해요
    // 이동: keep_min ~ keep_max칸 거리를 두려고 다가가거나 물러나요.
    public sealed class GoblinChiefBrain : EnemyBrain, IMasterBrain
    {
        enum Pattern { None, Fireball, Blink, CurseChain, Sigil }

        public override EnemyKind Kind => EnemyKind.GoblinChief;
        protected override string Key => "goblinchief";
        protected override bool UsesToken => false;
        protected override bool SuperArmor => true;
        protected override bool IsBoss => true;
        public override EnemyRank Rank => EnemyRank.Master;
        protected override bool FreezeBlocked => IsTransitioning;
        protected override float DeathDelay => 1f;
        protected override bool WindupTelegraph => _pattern == Pattern.Fireball || _pattern == Pattern.Blink; // 저주 연쇄 · 대마법진은 바닥에 저만의 예고를 따로 깔아요
        public override string VolleyName => "저주 화염구";
        protected override float ActiveTime => 0.1f; // 모두 순간 판정 (저주 원 · 마법진은 따로 시간을 재요)
        protected override void TickActive(float dt) { }

        public override string AttackName => _pattern switch
        {
            Pattern.Fireball => "저주 화염구", Pattern.Blink => "연기 순간이동", Pattern.CurseChain => "저주 연쇄", Pattern.Sigil => "대마법진", _ => null,
        };

        // 아트 신호
        public static event System.Action<GoblinChiefBrain, Vector3> Vanished;                 // 연기로 사라진 자리
        public static event System.Action<GoblinChiefBrain, Vector3> Emerged;                  // 나타난 자리
        public static event System.Action<GoblinChiefBrain, Vector3, int> FireballsCast;       // 화염구를 쏜 순간 (가운데 방향, 발 수)
        public static event System.Action<GoblinChiefBrain, Vector3, float> CurseMarked;       // 저주 원이 깔린 자리 · 반경 (예고 시작)
        public static event System.Action<GoblinChiefBrain, Vector3, float> CurseBurst;        // 저주 원이 터진 자리 · 반경
        public static event System.Action<GoblinChiefBrain, Vector3, Vector2, int> SigilDrawn; // 대마법진 (결투장 가운데, 크기, 안전한 칸 0~3: x−z− · x+z− · x−z+ · x+z+)
        public static event System.Action<GoblinChiefBrain> SigilBurst;                        // 대마법진이 터진 순간

        Pattern _pattern, _lastPattern;
        int _repeat, _maxRepeat;
        float _decisionPause, _transitionTime, _phase2Ratio, _p2Windup, _keepMin, _keepMax;
        float _fireInterval, _fireWindup, _fireSpread, _fireSpeed, _fireRange, _fireRadius, _fireTrigger, _fireBlast, _fireRatio;
        float _blinkDistance, _blinkCooldown, _blinkWindup;
        float _curseInterval, _curseWindup, _curseGap, _curseDelay, _curseRadius, _curseRatio, _curseTime;
        float _sigilInterval, _sigilDelay, _sigilRatio;
        float _decisionTimer, _transitionTimer, _fireTimer, _blinkTimer, _curseTimer, _sigilTimer;
        Vector3 _zoneCenter;
        Vector2 _zoneSize;

        // 저주 연쇄: 아직 깔리지 않은 원 (남은 시간) · 차오르는 원 (자리, 남은 시간, 예고)
        readonly List<float> _cursePending = new List<float>();
        readonly List<(Vector3 at, float timer, Telegraph marker)> _curses = new List<(Vector3, float, Telegraph)>();
        // 대마법진: 위험한 세 칸 (시작 자리, 폭, 길이, 예고)
        readonly List<(Vector3 from, float width, float length, Telegraph marker)> _sigil = new List<(Vector3, float, float, Telegraph)>();

        public int Phase { get; private set; } = 1;
        public bool IsTransitioning => _transitionTimer > 0f;
        int FireCount => Mathf.Max(1, Mathf.RoundToInt(Phase >= 2 ? Tuning("p2_fire_count", 5f) : Tuning("fire_count", 3f)));

        public void SetZone(Vector3 center, Vector2 size)
        {
            _zoneCenter = new Vector3(center.x, 0f, center.z);
            _zoneSize = size;
        }

        protected override void ReadTuning()
        {
            AttackInterval = 0f;
            _decisionPause = Tuning("decision_pause", 0.4f);
            _transitionTime = Tuning("transition_time", 1.5f);
            _phase2Ratio = Tuning("phase2_hp_ratio", 0.5f);
            _p2Windup = Tuning("p2_windup_ratio", 0.8f);
            _maxRepeat = Mathf.RoundToInt(Tuning("max_repeat", 2f));
            _keepMin = Tuning("keep_min", 4.5f);
            _keepMax = Tuning("keep_max", 7f);
            _fireInterval = Tuning("fire_interval", 2.4f);
            _fireWindup = Tuning("fire_windup", 0.7f);
            _fireSpread = Tuning("fire_spread", 18f);
            _fireSpeed = Tuning("fire_speed", 6.5f);
            _fireRange = Tuning("fire_range", 11f);
            _fireRadius = Tuning("fire_radius", 0.35f);
            _fireTrigger = Tuning("fire_trigger", 0.6f);
            _fireBlast = Tuning("fire_blast", 0.9f);
            _fireRatio = Tuning("fire_ratio", 0.7f);
            _blinkDistance = Tuning("blink_distance", 2.8f);
            _blinkCooldown = Tuning("blink_cooldown", 5f);
            _blinkWindup = Tuning("blink_windup", 0.35f);
            _curseInterval = Tuning("curse_interval", 7f);
            _curseWindup = Tuning("curse_windup", 0.6f);
            _curseGap = Tuning("curse_gap", 0.45f);
            _curseDelay = Mathf.Max(0.05f, Tuning("curse_delay", 0.8f));
            _curseRadius = Tuning("curse_radius", 1.5f);
            _curseRatio = Tuning("curse_ratio", 0.6f);
            _curseTime = Tuning("curse_time", 3f);
            _sigilInterval = Tuning("sigil_interval", 12f);
            _sigilDelay = Mathf.Max(0.2f, Tuning("sigil_delay", 2f));
            _sigilRatio = Tuning("sigil_ratio", 1.2f);
            _fireTimer = 1f;
            _curseTimer = 2f;
            _sigilTimer = 5f;
        }

        protected override void TickAlways(float dt)
        {
            if (!IsAwake) return;
            if (_decisionTimer > 0f) _decisionTimer -= dt;
            if (_fireTimer > 0f) _fireTimer -= dt;
            if (_blinkTimer > 0f) _blinkTimer -= dt;
            if (Phase >= 2 && _curseTimer > 0f) _curseTimer -= dt;
            if (Phase >= 2 && _sigilTimer > 0f) _sigilTimer -= dt;
            TickCurses(dt);
            if (_pattern == Pattern.Sigil && Attack.Current == EnemyAttackTimeline.Phase.Windup)
                foreach (var s in _sigil) if (s.marker != null) s.marker.SetProgress(Attack.WindupProgress);
            if (_transitionTimer > 0f)
            {
                _transitionTimer -= dt;
                if (_transitionTimer <= 0f) EnterPhase2();
            }
        }

        // ── 고르기

        protected override bool WantsToAttack(float distance)
        {
            if (IsTransitioning || _decisionTimer > 0f) return false;
            Pattern next;
            if (distance <= _blinkDistance && _blinkTimer <= 0f) next = Pattern.Blink;
            else if (Phase >= 2 && _sigilTimer <= 0f && _zoneSize.x > 0f) next = Pattern.Sigil;
            else if (Phase >= 2 && _curseTimer <= 0f) next = Pattern.CurseChain;
            else if (_fireTimer <= 0f) next = Pattern.Fireball;
            else return false; // 거리를 맞춰요
            if (next == _lastPattern && _repeat >= _maxRepeat && next == Pattern.Fireball) { _repeat = 0; _lastPattern = Pattern.None; _decisionTimer = _decisionPause * 2f; return false; } // 한 번 쉬어요
            _repeat = next == _lastPattern ? _repeat + 1 : 1;
            _lastPattern = next;
            _pattern = next;
            float p2 = Phase >= 2 ? _p2Windup : 1f;
            RecoveryTime = Tuning("recovery", 0.5f);
            switch (next)
            {
                case Pattern.Fireball: WindupTime = _fireWindup * p2; _fireTimer = _fireInterval; break;
                case Pattern.Blink: WindupTime = _blinkWindup; RecoveryTime = 0.2f; _blinkTimer = _blinkCooldown; break;
                case Pattern.CurseChain: WindupTime = _curseWindup * p2; _curseTimer = _curseInterval; break;
                case Pattern.Sigil:
                    WindupTime = _sigilDelay;
                    RecoveryTime = Tuning("sigil_recovery", 1f);
                    _sigilTimer = _sigilInterval;
                    DrawSigil();
                    break;
            }
            return true;
        }

        protected override void TickMovement(float dt, bool canAttack)
        {
            if (IsTransitioning) return;
            Vector3 to = ToPlayer();
            to.y = 0f;
            FaceToward(to);
            float d = to.magnitude;
            if (d > _keepMax) Move(to.normalized * MoveSpeed, dt);
            else if (d < _keepMin && d > 1e-3f) Move(-to.normalized * MoveSpeed * 0.8f, dt); // 물러나며 거리를 벌려요
        }

        protected override List<Vector2> TelegraphShape() => _pattern switch
        {
            Pattern.Fireball => TelegraphShapes.Lunge(Mathf.Min(_fireRange, 6f), _fireSpread * (FireCount - 1) + 14f, 0f), // 화염구가 날아갈 부채꼴
            _ => TelegraphShapes.Circle(BodyRadius + 0.5f), // 연기 순간이동: 몸 둘레 연기
        };

        // ── 판정

        protected override void OnActiveStarted()
        {
            switch (_pattern)
            {
                case Pattern.Fireball: CastFireballs(); break;
                case Pattern.Blink: Blink(); break;
                case Pattern.CurseChain:
                    _cursePending.Clear();
                    for (int i = 0; i < Mathf.Max(1, Mathf.RoundToInt(Tuning("curse_count", 3f))); i++) _cursePending.Add(i * _curseGap);
                    break;
                case Pattern.Sigil: BurstSigil(); break;
            }
        }

        // 예고한 부채꼴 방향 그대로 (AimDirection은 예고 앞부분만 플레이어를 따라가다 고정돼요). 플레이테스트 11-30: 쏘는 순간 플레이어 쪽을 다시 재서
        //   예고 뒤에 옮겨 간 자리로 날아왔어요
        void CastFireballs()
        {
            Vector3 aim = AimDirection;
            aim.y = 0f;
            aim = aim.sqrMagnitude > 1e-4f ? aim.normalized : transform.forward;
            int count = FireCount;
            Vector3 origin = transform.position + Vector3.up * 1.1f + aim * (BodyRadius + 0.3f);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, (i - (count - 1) * 0.5f) * _fireSpread, 0f) * aim;
                ImpFireball.Launch(Director, origin, dir, _fireSpeed, _fireRange, _fireRadius, _fireTrigger, _fireBlast, AttackPower * _fireRatio, 0, Body);
            }
            FireballsCast?.Invoke(this, aim, count);
        }

        // 결투장에서 플레이어 반대편 (결투장을 모르면 플레이어 반대 방향 6칸)
        void Blink()
        {
            Vector3 from = transform.position;
            Vector3 p = Player.transform.position;
            p.y = 0f;
            Vector3 target;
            if (_zoneSize.x > 0f)
            {
                Vector3 away = _zoneCenter - p;
                away.y = 0f;
                if (away.sqrMagnitude < 0.25f) away = -Player.Facing;
                float reach = Mathf.Min(_zoneSize.x, _zoneSize.y) * 0.35f;
                target = _zoneCenter + away.normalized * reach;
            }
            else
            {
                Vector3 away = from - p;
                away.y = 0f;
                target = p + (away.sqrMagnitude > 1e-4f ? away.normalized : -Player.Facing) * 6f;
            }
            Vanished?.Invoke(this, from);
            Teleport(Director.FindFreeSpot(target, BodyRadius + 0.2f));
            Vector3 to = ToPlayer();
            to.y = 0f;
            if (to.sqrMagnitude > 1e-4f) { AimDirection = to.normalized; FaceToward(AimDirection); }
            Emerged?.Invoke(this, transform.position);
            _fireTimer = Mathf.Min(_fireTimer, 0.3f); // 나타나자마자 화염구로 이어가요
        }

        void TickCurses(float dt)
        {
            for (int i = _cursePending.Count - 1; i >= 0; i--) // 깔릴 차례가 된 원: 그때 플레이어 발밑에
            {
                float t = _cursePending[i] - dt;
                if (t > 0f) { _cursePending[i] = t; continue; }
                _cursePending.RemoveAt(i);
                if (Player == null || IsDead) continue;
                Vector3 at = Player.transform.position;
                at.y = 0f;
                var marker = Telegraph.Create(null, Director.Visuals.telegraphBase, Director.Visuals.telegraphFill, Director.Visuals.telegraphOutline);
                marker.Show(TelegraphShapes.Circle(_curseRadius), true);
                marker.SetPose(at, Vector3.forward);
                marker.SetProgress(0f);
                _curses.Add((at, _curseDelay, marker));
                CurseMarked?.Invoke(this, at, _curseRadius);
            }
            for (int i = _curses.Count - 1; i >= 0; i--)
            {
                var (at, timer, marker) = _curses[i];
                timer -= dt;
                if (marker != null) marker.SetProgress(1f - Mathf.Clamp01(timer / _curseDelay));
                if (timer > 0f) { _curses[i] = (at, timer, marker); continue; }
                if (marker != null) Destroy(marker.gameObject);
                _curses.RemoveAt(i);
                CurseBurst?.Invoke(this, at, _curseRadius);
                if (Player == null || IsDead) continue;
                Vector3 d = Player.transform.position - at;
                d.y = 0f;
                if (d.magnitude <= _curseRadius + PlayerRadius && Player.TryReceiveHit(AttackPower * _curseRatio, at, 0f, Body)) Player.Curse(_curseTime);
            }
        }

        // 결투장 네 칸 중 플레이어가 서 있지 않은 칸 하나를 안전하게 남기고, 나머지 세 칸에 예고
        void DrawSigil()
        {
            ClearSigil();
            // 결투장 밖에 있으면 (마을 · 시험장에서 불러 쫓아다니면 처음 부른 자리가 결투장이에요) 이번 마법진은 플레이어 자리를 가운데로 (플레이테스트 11-30: 화면 밖에 깔려 안 나온 것처럼 보였어요)
            Vector3 center = _zoneCenter;
            Vector3 fromCenter = Player.transform.position - center;
            if (Mathf.Abs(fromCenter.x) > _zoneSize.x * 0.5f || Mathf.Abs(fromCenter.z) > _zoneSize.y * 0.5f)
            {
                center = Player.transform.position;
                center.y = 0f;
            }
            Vector3 p = Player.transform.position - center;
            int playerCell = (p.x >= 0f ? 1 : 0) + (p.z >= 0f ? 2 : 0);
            int safe = (playerCell + 1 + Random.Range(0, 3)) % 4;
            float w = _zoneSize.x * 0.5f, l = _zoneSize.y * 0.5f;
            for (int c = 0; c < 4; c++)
            {
                if (c == safe) continue;
                float sx = (c & 1) == 0 ? -1f : 1f;
                bool north = (c & 2) != 0;
                Vector3 from = center + new Vector3(sx * w * 0.5f, 0f, north ? 0f : -l);
                var marker = Telegraph.Create(null, Director.Visuals.telegraphBase, Director.Visuals.telegraphFill, Director.Visuals.telegraphOutline);
                marker.Show(TelegraphShapes.Rect(w, l));
                marker.SetPose(from, Vector3.forward);
                marker.SetProgress(0f);
                _sigil.Add((from, w, l, marker));
            }
            SigilDrawn?.Invoke(this, center, _zoneSize, safe);
        }

        void BurstSigil()
        {
            bool hit = false;
            foreach (var s in _sigil)
                if (!hit && HitShapes.InRect(s.from, Vector3.forward, s.length, s.width, Player.transform.position, PlayerRadius)) hit = true;
            ClearSigil();
            SigilBurst?.Invoke(this);
            if (hit) Player.TryReceiveHit(AttackPower * _sigilRatio, Player.transform.position, 0f, Body);
        }

        void ClearSigil()
        {
            foreach (var s in _sigil) if (s.marker != null) Destroy(s.marker.gameObject);
            _sigil.Clear();
        }

        void ClearCurses()
        {
            foreach (var c in _curses) if (c.marker != null) Destroy(c.marker.gameObject);
            _curses.Clear();
            _cursePending.Clear();
        }

        protected override void OnAttackFinished() => _decisionTimer = _decisionPause;

        protected override void OnFreezeStarted(bool cancelledAttack)
        {
            if (_pattern == Pattern.Sigil) ClearSigil(); // 얼면 그리던 마법진이 흩어져요
            _pattern = Pattern.None;
            _decisionTimer = _decisionPause;
        }

        // ── 페이즈

        protected override void OnHitTaken()
        {
            if (Phase == 1 && !IsTransitioning && Body.Health <= Body.MaxHealth * _phase2Ratio) StartTransition();
        }

        void StartTransition()
        {
            if (Attack.IsAttacking) CancelAttack();
            ClearSigil();
            _pattern = Pattern.None;
            _transitionTimer = _transitionTime;
            Body.Targetable = false;
        }

        void EnterPhase2()
        {
            Phase = 2;
            Body.Targetable = true;
            _decisionTimer = _decisionPause;
            _repeat = 0;
        }

        protected override void OnDied() // (OnDestroy는 EnemyBrain 것이 등록을 풀어요 — 여기서 같은 이름으로 가리지 않아요)
        {
            ClearSigil();
            ClearCurses();
        }
    }
}
