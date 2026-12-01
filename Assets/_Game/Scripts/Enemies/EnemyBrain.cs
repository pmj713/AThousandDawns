using System.Collections.Generic;
using AThousandDawns.Combat;
using AThousandDawns.Core;
using AThousandDawns.Player;
using UnityEngine;

namespace AThousandDawns.Enemies
{
    public enum EnemyKind { Grunt, Boar, Archer, Hound, Shield, Horn, Bomber, Snake, Nokrim, Assassin, Qingzhu, IronFist, Wraith, Arhat, Moktak, Monk, Lantern, Hyegwang, BloodBuddha, Pirate, Harpooner, Anchor, Rattan, WaterGhost, FlagBearer, Takrang, IronDragon, Cultist, BloodArcher, BloodShaman, DemonGuard, BloodBomber, BloodShadow, HeavenlyDemon, Slime, Goblin, GoblinArcher, GoblinRogue, GoblinShaman, Orc, Skeleton, Imp, GoblinChief, Ogre, DarkElf, DeathKnight, Harpy, Werewolf, Gargoyle } // 망령부터 폐사찰 (혜광 고수 · 혈불 보스) · 수적 졸개부터 장강 수채 (탁랑객 고수 · 철룡 보스) · 마교도부터 천마총 (혈영검마 고수 · 천마 최종 보스) · 슬라임부터 차원 겹침으로 넘어온 판타지 적

    // 적 등급 (수련치 탭: 일반 1 · 정예 5 · 살수 5 · 고수 15 · 보스 30)
    public enum EnemyRank { Normal, Elite, Assassin, Master, Boss }

    // 일반 적 공통: 첫 공격 대기, 공격 토큰, 공격 간격, 예고 절반 규칙, 경직. 종류별 움직임과 공격은 하위 클래스가 정해요.
    [RequireComponent(typeof(CharacterController), typeof(Damageable))]
    public abstract partial class EnemyBrain : MonoBehaviour
    {
        protected Damageable Body;
        protected StatusEffects Status; // 화상·둔화·빙결·감전
        protected CharacterController Controller;
        protected EnemyDirector Director;
        protected PlayerController Player;
        protected Telegraph Telegraph;
        protected readonly EnemyAttackTimeline Attack = new EnemyAttackTimeline();

        protected float MoveSpeed, AttackPower, AttackRange, WindupTime, RecoveryTime, AttackInterval, TrackMoveRatio;
        protected Vector3 Facing = Vector3.back;
        protected Vector3 AimDirection = Vector3.back;
        protected float StrafeSign = 1f;

        Transform _visual;
        HitReaction _reaction;
        AttackTokenPool _tokens;
        float _cooldown, _stunTimer, _strafeFlipTimer;
        bool _initialized, _dead;

        public abstract EnemyKind Kind { get; }
        protected abstract string Key { get; }
        protected virtual bool IsRanged => false;
        protected abstract float ActiveTime { get; }
        protected virtual bool SuperArmor => false;
        protected virtual bool UsesToken => true;            // 나팔수 소환은 동시 공격 수에 안 들어가요
        protected virtual float TurnSpeed => 0f;             // 초당 회전 각도. 0이면 바로 돌아봐요 (방패 산적 180°)
        protected virtual bool InterruptibleWindup => false; // 예고 중에 맞으면 끊김 (나팔수 소환, 예고 중 경직 규칙의 유일한 예외)
        protected virtual bool RadialTelegraph => false;     // 원형 예고는 가운데부터 차올라요
        protected virtual bool WindupTelegraph => true;     // 예고 동안 바닥 예고를 띄워요 (고블린 궁수 곡사는 쏜 뒤 화살이 자기 원을 띄워요)
        protected virtual float HitKnockback => -1f;         // 플레이어를 미는 거리. 음수면 기본 넉백
        protected virtual float DeathDelay => 0.25f;         // 쓰러진 뒤 사라지기까지
        protected virtual bool IsBoss => false;              // 고수·보스: 둔화 효과 50%, 빙결 1초 + 면역 10초
        public virtual EnemyRank Rank => IsElite ? EnemyRank.Elite : EnemyRank.Normal; // 쓰러뜨리면 받는 수련치
        public bool NoXp { get; set; }                       // 보스·고수가 부른 부하: 쓰러뜨려도 수련치 없음 (EnemyDirector.SpawnSummon)
        protected virtual bool FreezeBlocked => false;       // 보스 페이즈 전환 연출 중엔 빙결이 안 걸림

        public string DisplayName { get; private set; }
        // 지금 쓰는 공격 이름 (결과 화면 사망 원인: "청죽객의 죽림섬에 쓰러짐"). 없으면 이름만 ("산적 졸개에게 쓰러짐")
        public virtual string AttackName => null;
        public Damageable Damageable => Body;
        public CharacterController BodyCollider => Controller;
        public float Height => Controller != null ? Controller.height : 1.6f;
        public EnemyAttackTimeline.Phase AttackPhase => Attack.Current;
        public float AttackWindupLeft => Attack.WindupLeft;   // 아트: 내려찍는 동작을 판정 순간에 맞춰 미리 휘둘러요
        public bool HasToken => _tokens != null && _tokens.Holds(this);
        public bool IsStunned => _stunTimer > 0f;
        public bool IsDead => _dead;
        public bool IsHidden { get; private set; }

        // 넓은 맵에 놓아 둔 적은 플레이어가 이 거리 안에 오거나 맞기 전까지 가만히 있어요. 0이면 바로 깨어 있어요.
        public float WakeRadius { get; set; }
        public bool IsAwake => _awake;
        public event System.Action<EnemyBrain> Woke;
        bool _awake;
        public bool TelegraphVisible => Telegraph != null && Telegraph.IsVisible;
        public StatusEffects Statuses => Status;

        protected float PlayerRadius => Player != null ? Player.BodyRadius : 0.3f;
        protected float BodyRadius => Body.BodyRadius;

        public void Init(EnemyDirector director, string displayName, Transform visual, Renderer flashRenderer, Telegraph telegraph)
        {
            Body = GetComponent<Damageable>();
            Controller = GetComponent<CharacterController>();
            Director = director;
            Player = director.Player;
            DisplayName = displayName;
            _visual = visual;
            Telegraph = telegraph;

            MoveSpeed = Tuning("move_speed", 3f);
            AttackPower = Tuning("atk", 8f);
            // 몬스터 시트에서 빈 칸인 적이 있는 값 (나팔수 사거리, 화약 산적 빈틈·공격 간격, 보스는 패턴마다 다름)
            WindupTime = GameConfig.GetOptional($"{Key}.windup", 0.6f);
            AttackRange = GameConfig.GetOptional($"{Key}.attack_range", 1.2f);
            RecoveryTime = GameConfig.GetOptional($"{Key}.recovery", 0f);
            AttackInterval = GameConfig.GetOptional($"{Key}.attack_interval", 2f);
            TrackMoveRatio = GameConfig.Get("enemy.track_move_ratio", 0.5f);
            ReadSteerTuning();
            ReadTuning();

            Body.Configure(Tuning("hp", 30f), Tuning("toughness", 0f), GameConfig.GetOptional($"{Key}.defense", 0f), Controller.radius, flashRenderer);
            Body.Damaged += OnDamaged;

            Status = StatusEffects.For(Body);
            Status.IsBoss = IsBoss;
            Status.FreezeBlocked = () => FreezeBlocked;
            Status.Frozen += OnFrozen;

            _reaction = new HitReaction(
                GameConfig.Get("enemy.hitstun", 0.2f),
                GameConfig.Get("enemy.hitstun_immunity", 0.4f),
                GameConfig.Get("enemy.windup_delay_on_hit", 0.2f));
            _tokens = IsRanged ? director.RangedTokens : director.MeleeTokens;
            _cooldown = GameConfig.Get("enemy.first_attack_delay", 1f);
            StrafeSign = Random.value < 0.5f ? -1f : 1f;
            _flankSign = (_flankCounter++ & 1) == 0 ? 1f : -1f; // 엄폐물 뒤의 플레이어에게 번갈아 양쪽으로 돌아와요
            _strafeFlipTimer = Random.Range(1.5f, 3f);

            Attack.ActiveStarted += () =>
            {
                Telegraph.Hide();
                HitRival(); // 다른 진영 적을 노리는 중이면 그 적이 맞아요 (EnemyBrain.Rival)
                OnActiveStarted();
            };
            Attack.Finished += () =>
            {
                _tokens.Release(this);
                OnAttackFinished();
            };

            if (Player != null) FaceToward(ToPlayer());
            _initialized = true;
            OnInitialized();
        }

        // 휘두르기 궤적 (아트 채색 호): 고수 · 보스의 부채꼴 근접 판정이 나는 순간 한 번 (철룡 · 혈불 · 천마는 제 Fx 신호를 써요)
        public static event System.Action<EnemyBrain, Vector3, Vector3, float, float> Swung; // 누가, 어디서, 방향, 반경, 각도
        public static event System.Action<EnemyBrain, Vector3, Vector3, float, float> Thrust; // 찌르기 (아트): 누가, 어디서, 방향, 길이, 폭
        protected void Thrusted(float length, float width) => Thrust?.Invoke(this, transform.position, AimDirection, length, width);
        public static event System.Action<EnemyBrain, Vector3, Vector3, float, float, int> RegularStrike; // 일반 적 근접 한 방: 누가, 어디서, 방향, 길이(반경), 폭(각도), 모양(0 부채꼴 · 1 직선 · 2 원)
        protected void SignalRegularStrike(Vector3 at, float length, float width, int shape) => RegularStrike?.Invoke(this, at, AimDirection, length, width, shape);

        protected bool SwingHit(Vector3 from, Vector3 dir, float radius, float angle)
        {
            Swung?.Invoke(this, from, dir, radius, angle);
            return HitShapes.InSector(from, dir, radius, angle, Player.transform.position, PlayerRadius);
        }

        protected float Tuning(string field, float fallback) => GameConfig.Get($"{Key}.{field}", fallback);

        protected virtual void ReadTuning() { }
        protected virtual void TickAlways(float dt) { } // 경직·공격 중에도 매 프레임 (살수 연막·패턴 간격)
        protected virtual void OnInitialized() { }
        protected virtual void OnWoke() { }

        protected virtual bool ShouldWake() => WakeRadius <= 0f || ToPlayer().magnitude <= WakeRadius;

        // 깨어나면 그때부터 첫 공격 대기(1초)를 세요.
        protected void Wake()
        {
            if (_awake) return;
            _awake = true;
            _cooldown = GameConfig.Get("enemy.first_attack_delay", 1f);
            OnWoke();
            Woke?.Invoke(this);
        }

        // 빙결: 모든 행동 정지 (소환·시전 포함). 하던 공격은 취소해요 (보스는 진행 중인 패턴 취소).
        void OnFrozen()
        {
            bool cancelled = Attack.IsAttacking;
            if (cancelled) CancelAttack();
            OnFreezeStarted(cancelled);
        }

        protected virtual void OnFreezeStarted(bool cancelledAttack) { }

        void Update()
        {
            if (!_initialized || _dead || Status.IsFrozen) return;
            // 둔화: 이동과 공격(예고·빈틈 포함)이 함께 느려져요 (1중첩당 10%, 보스는 효과 50%)
            if (_hasteTimer > 0f) _hasteTimer -= Time.deltaTime;
            float dt = Time.deltaTime * Status.SpeedMultiplier * (IsHastened ? 1f + _haste : 1f); // 깃발수 지휘: 이동과 공격(예고·빈틈)이 함께 빨라져요
            _reaction.Tick(dt);
            TickElite(Time.deltaTime);
            TickAlways(dt);
            if (_cooldown > 0f) _cooldown -= dt;
            TickStrafeFlip(dt);

            if (Player == null || Player.IsDead)
            {
                if (Attack.IsAttacking) CancelAttack();
                return;
            }

            if (!_awake)
            {
                if (!ShouldWake()) return;
                Wake();
            }

            TickRival(Time.deltaTime); // 적끼리 싸움: 노릴 다른 진영 적
            TickBossKit(Time.deltaTime); // 보스 공통 견제기 · 이동기 (EnemyBrain.BossKit)

            if (_stunTimer > 0f)
            {
                _stunTimer -= dt;
                return;
            }

            switch (Attack.Current)
            {
                case EnemyAttackTimeline.Phase.Ready:
                    bool canAttack = _cooldown <= 0f && (!UsesToken || Rival != null || _tokens.HasFree || HasToken); // 다른 적을 노릴 땐 토큰 없이
                    TickMovement(dt, canAttack);
                    if (canAttack && WantsToAttack(ToPlayer().magnitude) && (!UsesToken || Rival != null || _tokens.TryAcquire(this))) BeginAttack();
                    break;
                case EnemyAttackTimeline.Phase.Windup:
                    if (!Attack.IsPaused) TickWindup(dt, Attack.IsTracking);
                    UpdateTelegraph();
                    break;
                case EnemyAttackTimeline.Phase.Active:
                    TickActive(dt);
                    break;
            }

            Attack.Tick(dt);
            if (Attack.Current == EnemyAttackTimeline.Phase.Windup) Telegraph.SetProgress(Attack.WindupProgress);
        }

        void BeginAttack()
        {
            _cooldown = AttackInterval;
            Vector3 to = ToPlayer();
            if (TurnSpeed <= 0f && to.sqrMagnitude > 1e-4f) FaceToward(to); // 천천히 도는 적은 지금 보는 방향 그대로
            AimDirection = Facing;
            Attack.Start(WindupTime + Status.WindupExtra, ActiveTime, RecoveryTime); // 눈송이 수정: 둔화 3중첩이면 예고가 길어짐
            OnAttackStarted();
            if (WindupTelegraph)
            {
                var shape = TelegraphShape();
                Telegraph.Show(shape, RadialTelegraph || IsRing(shape)); // 원형 예고는 모두 가운데부터 차올라 다 차면 판정 (플레이테스트 12-01: 앞쪽으로 차던 원이 있었어요)
            }
            if (Rank != EnemyRank.Normal) Sfx.Play(SfxId.Telegraph, 0.6f); // 예고 소리는 정예·살수·고수·보스만 (졸개가 여럿이면 겹쳐서)
            UpdateTelegraph();
        }

        protected void CancelAttack()
        {
            Attack.Cancel();
            Telegraph.Hide();
            _tokens.Release(this);
        }

        // ── 하위 클래스가 정하는 부분

        // 공격하지 않을 때 움직임. canAttack이면 토큰과 공격 간격이 준비된 상태예요.
        protected abstract void TickMovement(float dt, bool canAttack);
        protected abstract bool WantsToAttack(float distanceToPlayer);
        protected abstract List<Vector2> TelegraphShape();
        protected abstract void TickActive(float dt);
        protected virtual void OnAttackStarted() { }
        protected virtual void OnActiveStarted() { }
        protected virtual void OnAttackFinished() { }
        protected virtual void OnAttackInterrupted() { } // InterruptibleWindup인 적의 예고가 끊겼을 때
        protected virtual void OnHitTaken() { }          // 쓰러지지 않고 맞았을 때 (경직 처리 뒤)
        protected virtual void OnDied() { }

        // 예고 앞 절반: 플레이어 쪽으로 방향을 맞추며 이동속도 50%로 따라와요. 뒤 절반은 멈춰서 고정.
        protected virtual void TickWindup(float dt, bool tracking)
        {
            if (!tracking) return;
            Vector3 to = ToPlayer();
            TurnToward(to, dt);
            AimDirection = Facing;
            if (to.magnitude > TrackStopDistance) Move(AimDirection * (MoveSpeed * TrackMoveRatio), dt);
        }

        protected virtual float TrackStopDistance => AttackRange;

        protected virtual void UpdateTelegraph() => Telegraph.SetPose(transform.position, AimDirection);

        // 예고 모양이 예고 자리(원점)를 가운데로 한 원인가 (TelegraphShapes.Circle)
        static bool IsRing(List<Vector2> shape)
        {
            if (shape == null || shape.Count < 8) return false;
            float r = shape[0].magnitude;
            if (r < 1e-3f) return false;
            foreach (var p in shape) if (Mathf.Abs(p.magnitude - r) > r * 0.02f) return false;
            return true;
        }

        // ── 공용 도우미

        protected Vector3 ToPlayer()
        {
            Vector3 d = (Rival != null ? Rival.transform.position : Player.transform.position) - transform.position; // 다른 진영 적을 노리면 그쪽으로
            d.y = 0f;
            return d;
        }

        // 맞히기 판정용: 노리는 적이 있어도 언제나 진짜 플레이어까지 (ToPlayer는 Rival 쪽이라, 다른 적을 들이받을 때 멀리 있는 플레이어가 맞던 것)
        protected Vector3 ToRealPlayer()
        {
            Vector3 d = Player.transform.position - transform.position;
            d.y = 0f;
            return d;
        }

        protected Vector3 Strafe(Vector3 toPlayerDir) => Vector3.Cross(Vector3.up, toPlayerDir) * StrafeSign;

        // 사선이 막혔을 때 쏠 자리로 옮기는 옆 방향: 옆걸음처럼 때마다 뒤집히지 않고 한쪽으로 꾸준히 (벽에 막히면 그때 뒤집어요)
        protected Vector3 Reposition(Vector3 toPlayerDir) => Vector3.Cross(Vector3.up, toPlayerDir) * _flankSign;
        protected void FlipReposition() => _flankSign = -_flankSign;

        protected void FaceToward(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return;
            Facing = direction.normalized;
            if (_visual != null) _visual.rotation = Quaternion.LookRotation(Facing);
        }

        // TurnSpeed만큼만 돌아요 (0이면 바로). 방패 산적은 이 때문에 옆·뒤가 열려요.
        protected void TurnToward(Vector3 direction, float dt)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return;
            if (TurnSpeed <= 0f)
            {
                FaceToward(direction);
                return;
            }
            FaceToward(Vector3.RotateTowards(Facing, direction.normalized, TurnSpeed * Mathf.Deg2Rad * dt, 0f));
        }

        // 깃발수 지휘: duration 동안 이동과 공격 (예고·빈틈 포함)이 ratio만큼 빨라져요
        float _haste, _hasteTimer;
        public bool IsHastened => _hasteTimer > 0f;

        public void Hasten(float ratio, float duration)
        {
            if (_dead || ratio <= 0f || duration <= 0f) return;
            _haste = Mathf.Max(IsHastened ? _haste : 0f, ratio);
            _hasteTimer = Mathf.Max(_hasteTimer, duration);
        }

        // 숨으면 보이지 않고 맞힐 수도 없어요 (청죽사 풀숲). 충돌체는 그대로 둬요.
        protected void SetHidden(bool hidden)
        {
            IsHidden = hidden;
            Body.Targetable = !hidden;
            if (_visual != null) _visual.gameObject.SetActive(!hidden);
        }

        // 제자리에 묶여 밀리지도 않을 때 (스켈레톤이 다시 맞춰지는 동안)
        protected virtual bool IsAnchored => false;

        // 기물이 적을 밀거나 끌어요 (금강저 넉백, 잔영 가면). 보스·숨은 적·빙결된 적·묶인 적은 그대로예요. 벽에는 막혀요.
        public void Displace(Vector3 offset)
        {
            if (!_initialized || _dead || IsBoss || IsHidden || Status.IsFrozen || IsAnchored) return;
            offset.y = 0f;
            Controller.Move(offset);
        }

        // CharacterController는 위치를 직접 바꾸려면 잠깐 꺼야 해요.
        // 껐다 켜면 Physics.IgnoreCollision이 풀리니까 EnemyDirector.Spawn 전(OnInitialized)에만 써요.
        protected void Teleport(Vector3 position)
        {
            Controller.enabled = false;
            transform.position = new Vector3(position.x, 0f, position.z);
            Controller.enabled = true;
            if (_initialized) Director.RestoreIgnores(this); // 충돌체를 껐다 켜면 서로 무시하던 것이 풀려요
        }

        // 다른 적과 겹치지 않게 살짝 밀어내면서 움직여요. 벽에 막히면 옆걸음 방향을 바꿔요.
        // 다가오기 · 옆걸음 · 예고 중 따라오기는 모두 여기서 장애물을 돌아가요 (돌진 · 전진 베기 · 넉백은 MoveRaw라 곧장).
        protected CollisionFlags Move(Vector3 velocity, float dt)
        {
            velocity += Separation() * MoveSpeed;
            velocity.y = 0f;
            velocity = SteerAround(velocity, dt);
            var flags = Controller.Move(velocity * dt);
            if ((flags & CollisionFlags.Sides) != 0) StrafeSign = -StrafeSign;
            return flags;
        }

        // 앞이 막혔으면 돌아가요 (기둥 · 석불 · 바위 · 엄폐물 · 탁자에 비비거나 걸려 서지 않게).
        // 가려던 쪽으로 steer_lookahead칸 안에 장애물이 있으면 ±25° · ±50° · ±75° · ±100° 중 가려던 쪽에 가장 가까운 트인 방향으로 틀어요.
        // 한 번 고른 쪽은 steer_hold초 유지하고 (좌우로 떨지 않게), 그쪽이 다 막혔으면 반대쪽으로 바꿔요 (벽 모서리에 갇히지 않게).
        // 검사는 steer_interval초마다 한 번이고, 그 사이엔 고른 각도를 그대로 써요. 플레이어 · 적은 장애물로 치지 않아요 (ObstacleProbe).
        float _avoidSign, _avoidTimer, _flankSign = 1f;
        float _steerAngle, _steerTimer, _steerLook = 1.8f, _steerHold = 0.5f, _steerInterval = 0.12f;
        Vector3 _steerFor;
        static readonly float[] DetourAngles = { 25f, 50f, 75f, 100f }; // 매 프레임 새로 만들지 않게
        static int _flankCounter;

        public bool IsDetouring => _avoidTimer > 0f; // 테스트용
        public bool IsFlanking { get; private set; } // 엄폐물 너머 플레이어를 못 봐서 정해진 쪽으로 돌아오는 중 (적마다 번갈아 왼쪽 · 오른쪽)

        void ReadSteerTuning()
        {
            _steerLook = GameConfig.GetOptional("enemy.steer_lookahead", 1.8f);
            _steerHold = GameConfig.GetOptional("enemy.steer_hold", 0.5f);
            _steerInterval = GameConfig.GetOptional("enemy.steer_interval", 0.12f);
        }

        // 가려는 속도를 장애물을 피하는 쪽으로 틀어요 (빠르기는 그대로).
        protected Vector3 SteerAround(Vector3 velocity, float dt)
        {
            if (_avoidTimer > 0f) _avoidTimer -= dt;
            if (_steerTimer > 0f) _steerTimer -= dt;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            if (speed < 0.05f) return velocity;
            Vector3 dir = velocity / speed;
            if (_steerTimer <= 0f || Vector3.Dot(dir, _steerFor) < 0.87f) // 가려는 쪽이 30° 넘게 바뀌면 바로 다시 봐요
            {
                _steerFor = dir;
                _steerTimer = _steerInterval;
                _steerAngle = PickDetour(dir);
            }
            return _steerAngle == 0f ? velocity : Quaternion.Euler(0f, _steerAngle, 0f) * dir * speed;
        }

        // 틀 각도 (0이면 곧장). 오른쪽이 +예요.
        float PickDetour(Vector3 dir)
        {
            Vector3 toPlayer = ToPlayer();
            float far = toPlayer.magnitude;
            float look = Mathf.Min(_steerLook, far - 0.3f); // 플레이어 너머의 벽은 보지 않아요 (벽에 붙은 플레이어에게도 다가가게)
            if (look < 0.15f) return 0f;
            float radius = Controller != null ? Controller.radius * 0.9f : 0.35f;
            Vector3 origin = transform.position + Vector3.up * 0.5f;
            if (ObstacleProbe.Distance(origin, dir, radius, look) >= look) // 앞이 트였으면 (플레이어가 바로 보이면) 곧장
            {
                if (_avoidTimer <= 0f) IsFlanking = false;
                return 0f;
            }

            bool held = _avoidTimer > 0f && _avoidSign != 0f;
            if (!held) // 새로 막혔으면: 플레이어가 엄폐물 뒤면 정해진 쪽 (둘이면 양쪽으로 갈라져요), 아니면 더 트인 쪽
            {
                IsFlanking = far > 0.5f && ObstacleProbe.Distance(origin, toPlayer / far, radius, far) < far - 0.3f;
                if (IsFlanking) _avoidSign = _flankSign;
                else
                {
                    float left = ObstacleProbe.Distance(origin, Quaternion.Euler(0f, -60f, 0f) * dir, radius, look * 2f);
                    float right = ObstacleProbe.Distance(origin, Quaternion.Euler(0f, 60f, 0f) * dir, radius, look * 2f);
                    _avoidSign = right >= left ? 1f : -1f;
                }
            }
            _avoidTimer = _steerHold;

            // 새로 고를 땐 작은 각도부터 양쪽을 번갈아 봐요 (같으면 고른 쪽). 유지 중이면 고른 쪽을 다 보고, 다 막혔을 때만 반대쪽으로 바꿔요.
            float sign = _avoidSign, best = -1f, bestAngle = 90f * sign;
            for (int i = 0; i < DetourAngles.Length; i++)
            {
                float a = DetourAngles[i] * sign;
                if (DetourClear(origin, dir, radius, look, a, ref best, ref bestAngle)) return a;
                if (!held && DetourClear(origin, dir, radius, look, -a, ref best, ref bestAngle))
                {
                    _avoidSign = -sign;
                    return -a;
                }
            }
            if (held)
                for (int i = 0; i < DetourAngles.Length; i++)
                {
                    float a = -DetourAngles[i] * sign;
                    if (!DetourClear(origin, dir, radius, look, a, ref best, ref bestAngle)) continue;
                    _avoidSign = -sign;
                    return a;
                }
            if (bestAngle * _avoidSign < 0f) _avoidSign = -_avoidSign;
            return bestAngle; // 다 막혔으면 가장 멀리까지 트인 쪽으로
        }

        // 이 각도로 look칸이 트였나요. 막혔으면 가장 멀리까지 트인 각도를 기억해요.
        static bool DetourClear(Vector3 origin, Vector3 dir, float radius, float look, float angle, ref float best, ref float bestAngle)
        {
            float free = ObstacleProbe.Distance(origin, Quaternion.Euler(0f, angle, 0f) * dir, radius, look);
            if (free >= look) return true;
            if (free > best)
            {
                best = free;
                bestAngle = angle;
            }
            return false;
        }

        // 분리 없이 그대로 움직여요 (돌진·전진 베기).
        protected CollisionFlags MoveRaw(Vector3 displacement)
        {
            displacement.y = 0f;
            return Controller.Move(displacement);
        }

        protected bool HasClearLine(float distance, float radius, float height)
        {
            Vector3 to = ToPlayer();
            if (to.sqrMagnitude < 1e-4f) return true;
            float free = ObstacleProbe.Distance(transform.position + Vector3.up * height, to.normalized, radius, distance);
            return free >= distance - 0.05f;
        }

        // 다른 진영 적을 노리는 중이면 (Rival) 거리 판정이 그 적 기준이라, 플레이어가 실제로 곁에 있을 때만 맞아요
        // (멀리 있는 플레이어가 슬라임이 무협 적을 덮칠 때 같이 맞던 것)
        protected bool TryHitPlayer()
        {
            if (Rival != null)
            {
                Vector3 d = Player.transform.position - transform.position;
                d.y = 0f;
                if (d.magnitude > BodyRadius + PlayerRadius + Mathf.Max(1f, AttackRange) + 0.3f) return false;
            }
            return Player.TryReceiveHit(AttackPower, transform.position, HitKnockback, Body);
        }

        // 지역 배율 (폐사찰 ×1.3): 나온 직후 한 번
        public void ScaleAttack(float multiplier) => AttackPower *= multiplier;

        // 혈인 부활: 쓰러진 적의 공격력을 그대로 되살려요 · 되살아난 적은 다시 되살리지 않아요
        public float AttackStat => AttackPower;
        public bool Revived { get; set; }
        public static event System.Action<EnemyBrain> AnyDied; // 쓰러진 순간 (혈인이 시체를 기억해요)

        Vector3 Separation()
        {
            Vector3 push = Vector3.zero;
            foreach (var other in Director.Enemies)
            {
                if (other == this || other == null) continue;
                Vector3 d = transform.position - other.transform.position;
                d.y = 0f;
                float min = BodyRadius + other.BodyRadius + 0.3f;
                float dist = d.magnitude;
                if (dist >= min) continue;
                push += dist > 1e-3f ? d / dist * (1f - dist / min) : Random.insideUnitSphere;
            }
            // 플레이어 몸 안으로는 걸어 들어가지 않아요 (돌진·전진 베기는 MoveRaw라 예외)
            Vector3 fromPlayer = -ToPlayer();
            float pd = fromPlayer.magnitude;
            float pmin = BodyRadius + PlayerRadius + 0.2f;
            if (pd < pmin && pd > 1e-3f) push += fromPlayer / pd * (1f - pd / pmin) * 2f;
            push.y = 0f;
            return push;
        }

        void TickStrafeFlip(float dt)
        {
            _strafeFlipTimer -= dt;
            if (_strafeFlipTimer > 0f) return;
            _strafeFlipTimer = Random.Range(1.5f, 3f);
            StrafeSign = -StrafeSign;
        }

        // 잠시 꼼짝 못 하게 (스켈레톤이 다시 맞춰지는 동안 등). 경직과 같은 타이머예요
        protected void HoldStill(float seconds) => _stunTimer = Mathf.Max(_stunTimer, seconds);

        void OnDamaged(Damageable _, int amount)
        {
            if (_dead) return;
            _sinceHit = 0f; // 회춘: 맞으면 회복이 멈춰요 (화상 같은 지속 피해도)
            if (Body.IsDead)
            {
                Die();
                return;
            }

            Wake(); // 멀리서 맞아도 깨어나요

            // 화상·번개 같은 파생 피해는 경직·늦춰짐·나팔 끊기를 일으키지 않아요 (맞은 것으로는 쳐요)
            if (!Body.LastHitReacts)
            {
                OnHitTaken();
                return;
            }

            if (InterruptibleWindup && !IsIronShirt && Attack.Current == EnemyAttackTimeline.Phase.Windup)
            {
                CancelAttack();
                HoldStill(_reaction.Hitstun);
                OnAttackInterrupted();
                OnHitTaken();
                return;
            }

            switch (_reaction.OnHit(Attack.Current, SuperArmor || IsIronShirt)) // 철포삼: 경직·늦춰짐 없음
            {
                case HitResponse.Stun:
                    HoldStill(_reaction.Hitstun); // 더 긴 멈춤(스켈레톤 다시 맞춰지기 · 보스 도약)을 짧은 경직으로 덮지 않아요
                    break;
                case HitResponse.DelayWindup:
                    Attack.Delay(_reaction.WindupDelay);
                    break;
                case HitResponse.ExtendRecovery:
                    Attack.ExtendRecovery(_reaction.Hitstun);
                    break;
            }
            OnHitTaken();
        }

        // 쓰러짐. 화약 산적은 자폭할 때도 이걸 불러요.
        protected void Die()
        {
            if (_dead) return;
            _dead = true;
            CancelAttack();
            CleanupBossKit();
            CleanupFantasyTraits(); // 분노 목록에서 빼요
            Director.Unregister(this);
            Controller.enabled = false;
            if (_visual != null) _visual.localScale = new Vector3(1.1f, 0.3f, 1.1f);
            OnEliteDied();
            OnDied();
            AnyDied?.Invoke(this);
            if (Rank == EnemyRank.Boss) AThousandDawns.Fx.ScreenShake.Kick(GameConfig.GetOptional("shake.boss", 0.4f), 0.6f); // 보스가 쓰러질 때
            Destroy(gameObject, DeathDelay);
        }

        void OnDestroy()
        {
            if (Body != null) Body.Damaged -= OnDamaged;
            if (_tokens != null) _tokens.Release(this);
            if (Director != null) Director.Unregister(this);
        }
    }
}
