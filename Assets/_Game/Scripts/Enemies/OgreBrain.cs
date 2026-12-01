using AThousandDawns.Combat;
using UnityEngine;

namespace AThousandDawns.Enemies
{
    // 오우거 (차원 겹침, 판타지 지역 보스): 철권 마웅과 같은 규칙에 덩치만 커요 (보스 칸, 50%에서 2페이즈). 패턴은 겹치지 않게 저만의 것:
    //   몽둥이 내려찍기 (가까울 때, 플레이테스트 12-01): 몸 앞 star_reach칸을 내려찍어 그 자리에서 star_rays갈래(6) 직선이 star_length칸씩 갈라져요
    //   바위 뿌리기 (거리와 상관없이 ogre.scatter_interval마다, 플레이테스트 11-30: 땅울림 도약 · 바위 던지기를 대신해요):
    //     몽둥이로 땅을 내리쳐 둘레 scatter_radius칸이 울리고 (가까이 견제), 하늘로 흩뿌린 바위 scatter_rocks개가
    //     플레이어 자리와 그 둘레에 떨어져요 (멀리 견제). 내리친 뒤 잠깐 숨을 골라요
    //   지친 타이밍 (2페이즈, 플레이테스트 11-30: 분노 대신): 큰 공격 뒤 빈틈이 ogre.tired_recovery배로 길어지는 대신 한 방이 ogre.tired_damage배로 세져요
    public sealed class OgreBrain : IronFistBrain
    {
        public override EnemyKind Kind => EnemyKind.Ogre;
        protected override string Key => "ogre";
        public override EnemyRank Rank => EnemyRank.Boss;
        protected override float DeathDelay => 1.5f;
        protected override string JabName => "몽둥이 내려찍기";
        protected override MeleeKind Melee => MeleeKind.Star; // 찍은 자리에서 6갈래 땅 가르기 (플레이테스트 12-01)
        protected override SpecialKind Special => SpecialKind.None;
        protected override FarKind Far => FarKind.None; // 땅울림 도약은 뺐어요
        protected override float RecoveryP2 => _tiredRecovery;
        public override string AttackName => _scatterLeft > 0f ? "바위 뿌리기" : base.AttackName;

        public static event System.Action<OgreBrain> RockThrown;  // 바위가 흩뿌려지는 순간 (아트: 새로 뜬 바위 예고 원마다 바위가 날아가요)
        public static event System.Action<OgreBrain> GroundSlam;  // 땅을 내리친 순간 (아트: 둘레 충격)
        public static event System.Action<OgreBrain> Enraged;     // 2페이즈 (아트)

        float _scatterTimer = 3f, _scatterInterval, _scatterWindup, _scatterRadius, _scatterRatio, _scatterKnockback, _scatterRecovery, _spreadMin, _spreadMax;
        float _tiredRecovery = 1.6f, _tiredDamage = 1.3f;
        int _scatterRocks;
        float _scatterLeft, _restLeft; // 내리치기까지 남은 예고 · 숨 고르는 시간
        Telegraph _ring;

        public float SlamLeft => _scatterLeft; // 아트: 바위 뿌리기 예고 동안 몽둥이를 치켜들었다가 내리치는 순간에 맞춰 휘둘러요
        public bool IsTired => Phase >= 2;
        public bool IsEnraged => IsTired; // 아트(머리 김)가 읽는 이름 — 지친 타이밍도 2페이즈라 그대로 둬요

        protected override void ReadMoreTuning()
        {
            _scatterInterval = Tuning("scatter_interval", 6f);
            _scatterWindup = Mathf.Max(0.1f, Tuning("scatter_windup", 1f));
            _scatterRadius = Tuning("scatter_radius", 2.5f);
            _scatterRatio = Tuning("scatter_ratio", 1f);
            _scatterKnockback = Tuning("scatter_knockback", 2f);
            _scatterRecovery = Tuning("scatter_recovery", 1f);
            _scatterRocks = Mathf.Max(1, Mathf.RoundToInt(Tuning("scatter_rocks", 5f)));
            _spreadMin = Tuning("scatter_spread_min", 2f);
            _spreadMax = Tuning("scatter_spread_max", 5f);
            _tiredRecovery = Tuning("tired_recovery", 1.6f);
            _tiredDamage = Tuning("tired_damage", 1.3f);
            _scatterTimer = _scatterInterval * 0.5f;
        }

        protected override void TickMore(float dt)
        {
            if (_restLeft > 0f) _restLeft -= dt;
            if (_scatterLeft > 0f)
            {
                _scatterLeft -= dt;
                if (_ring != null)
                {
                    _ring.SetPose(new Vector3(transform.position.x, 0f, transform.position.z), Vector3.forward);
                    _ring.SetProgress(1f - Mathf.Clamp01(_scatterLeft / _scatterWindup));
                }
                if (_scatterLeft <= 0f) Slam();
                return;
            }
            if (_scatterTimer > 0f) _scatterTimer -= dt;
            if (_scatterTimer <= 0f && !Attack.IsAttacking && !IsTransitioning && _restLeft <= 0f && Player != null) StartScatter();
        }

        // 바위 뿌리기 예고: 몸 둘레 원이 차올라요. 예고 동안은 멈춰 서서 다른 수를 쓰지 않아요
        void StartScatter()
        {
            _scatterTimer = _scatterInterval;
            _scatterLeft = _scatterWindup;
            Vector3 to = ToPlayer();
            to.y = 0f;
            if (to.sqrMagnitude > 1e-4f) FaceToward(to.normalized);
            ClearRing();
            _ring = Telegraph.Create(null, Director.Visuals.telegraphBase, Director.Visuals.telegraphFill, Director.Visuals.telegraphOutline);
            _ring.Show(TelegraphShapes.Circle(_scatterRadius), true);
            _ring.SetPose(new Vector3(transform.position.x, 0f, transform.position.z), Vector3.forward);
            _ring.SetProgress(0f);
        }

        void Slam()
        {
            ClearRing();
            Vector3 at = new Vector3(transform.position.x, 0f, transform.position.z);
            Director.SpawnBurst(at, _scatterRadius, BurstKind.Quake);
            GroundSlam?.Invoke(this);
            Vector3 d = Player.transform.position - at;
            d.y = 0f;
            if (d.magnitude <= _scatterRadius + PlayerRadius) Player.TryReceiveHit(AttackPower * _scatterRatio, at, _scatterKnockback, Body);
            RockThrown?.Invoke(this);
            DropRocks(_scatterRocks, _spreadMin, _spreadMax);
            _restLeft = _scatterRecovery * (IsTired ? _tiredRecovery : 1f); // 2페이즈: 더 오래 숨을 골라요
        }

        void ClearRing()
        {
            if (_ring != null) Destroy(_ring.gameObject);
            _ring = null;
        }

        protected override bool WantsToAttack(float distance) => _scatterLeft > 0f || _restLeft > 0f ? false : base.WantsToAttack(distance);

        protected override void TickMovement(float dt, bool canAttack)
        {
            if (_scatterLeft > 0f || _restLeft > 0f) return; // 예고 · 숨 고르기 동안은 서 있어요
            base.TickMovement(dt, canAttack);
        }

        protected override void TryMidRange() { } // 바위 던지기는 바위 뿌리기로 합쳤어요 (다가가기만)

        protected override void OnFreezeStarted(bool cancelledAttack)
        {
            base.OnFreezeStarted(cancelledAttack);
            if (_scatterLeft > 0f) { _scatterLeft = 0f; ClearRing(); } // 얼면 내리치기가 취소돼요
        }

        protected override void OnEnterPhase2()
        {
            ScaleAttack(_tiredDamage); // 지친 대신 한 방이 세져요
            Enraged?.Invoke(this);
        }

        protected override void OnDiedMore()
        {
            ClearRing();
            _scatterLeft = 0f;
        }
    }
}
