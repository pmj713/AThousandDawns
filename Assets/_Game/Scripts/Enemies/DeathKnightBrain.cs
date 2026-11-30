using System.Collections.Generic;
using AThousandDawns.Combat;
using UnityEngine;

namespace AThousandDawns.Enemies
{
    // 데스나이트 (차원 겹침, 판타지 지역 보스): 철권 마웅 · 오우거와 같은 규칙 (보스 칸, 50%에서 2페이즈). 패턴은 겹치지 않게 저만의 것:
    //   대검 내려베기 (가까울 때): 대검을 머리 위로 들어 앞 직선으로 한 번 세로로 내려베요
    //   망령 기병 돌격 (거리 상관없이, 가까이서도 근접기와 섞어): deathknight.lane_interval마다 결투장을 가로지르는 줄 셋 예고 → 망령 기병이 지나가며 쳐요.
    //     2페이즈는 맞은편에서도 3갈래가 와서 X자로 엇갈려요 (p2_lane_tilt만큼 기울어진 두 묶음)
    //   어둠 걸음 (멀 때): 플레이어 곁 예고 원 → 그 자리에서 솟아오르며 베기
    //   죽은 자의 부름: 2페이즈에 들어설 때 스켈레톤을 deathknight.summon_count만큼 일으켜요 (부하는 지역 배율을 받아요)
    public sealed class DeathKnightBrain : IronFistBrain
    {
        public override EnemyKind Kind => EnemyKind.DeathKnight;
        protected override string Key => "deathknight";
        public override EnemyRank Rank => EnemyRank.Boss;
        protected override float DeathDelay => 1.5f;
        protected override string JabName => "대검 내려베기";
        protected override string FarLeapName => "어둠 걸음";
        protected override MeleeKind Melee => MeleeKind.Overhead; // 위에서 아래로 한 번 세로베기 (플레이테스트 9차)
        protected override SpecialKind Special => SpecialKind.None;
        protected override FarKind Far => FarKind.Leap;

        public static event System.Action<DeathKnightBrain, Vector3> CurseWave;              // 망령 기병 돌격 예고 (달리는 방향, 아트: 청록 유령불)
        public static event System.Action<DeathKnightBrain> Raise;                           // 죽은 자의 부름 (아트: 청록 룬 원)
        public static event System.Action<DeathKnightBrain, Vector3, Vector3> SpectralRide; // 줄 하나를 망령 기병이 지나감 (시작, 끝)

        struct Lane { public Vector3 From, Dir; public float Timer; public Telegraph Marker; }
        readonly List<Lane> _lanes = new List<Lane>();
        float _laneTimer = 2f, _laneWidth = 1.4f, _laneDelay = 1.1f, _laneRatio = 0.8f;

        public int LanesPending => _lanes.Count;

        protected override void ReadMoreTuning()
        {
            _laneWidth = Tuning("lane_width", 1.4f);
            _laneDelay = Tuning("lane_delay", 1.1f);
            _laneRatio = Tuning("lane_ratio", 0.8f);
        }

        float LaneLength => Mathf.Max(ZoneSize.x, ZoneSize.y) + 2f;

        protected override void TickMore(float dt)
        {
            if (_laneTimer > 0f) _laneTimer -= dt;
            if (_laneTimer <= 0f && ToPlayer().magnitude <= Tuning("lane_max_range", 12f)) Lanes(); // 가까이서도 섞어 써요
            float length = LaneLength;
            for (int i = _lanes.Count - 1; i >= 0; i--)
            {
                var lane = _lanes[i];
                lane.Timer -= dt;
                if (lane.Marker != null) lane.Marker.SetProgress(1f - Mathf.Clamp01(lane.Timer / Mathf.Max(0.01f, _laneDelay)));
                if (lane.Timer > 0f) { _lanes[i] = lane; continue; }
                if (lane.Marker != null) Destroy(lane.Marker.gameObject);
                _lanes.RemoveAt(i);
                SpectralRide?.Invoke(this, lane.From, lane.From + lane.Dir * length);
                if (HitShapes.InRect(lane.From, lane.Dir, length, _laneWidth, Player.transform.position, PlayerRadius))
                    Player.TryReceiveHit(AttackPower * _laneRatio, Player.transform.position - lane.Dir, Tuning("lane_knockback", 1.5f), Body);
            }
        }

        protected override void TryMidRange() => Lanes();

        // 거리와 상관없이 (가까이서도 근접기와 섞어) lane_interval마다. 2페이즈는 반대쪽에서도 3갈래가 와서 X자로 엇갈려요
        void Lanes()
        {
            if (_laneTimer > 0f || Attack.IsAttacking || IsTransitioning) return;
            _laneTimer = Tuning(Phase >= 2 ? "p2_lane_interval" : "lane_interval", Phase >= 2 ? 7f : 6f);
            Vector3 to = ToPlayer();
            to.y = 0f;
            Vector3 aim = to.sqrMagnitude > 1e-4f ? to.normalized : Facing;
            if (Phase >= 2)
            {
                float tilt = Tuning("p2_lane_tilt", 45f);
                LaneSet(aim, Quaternion.Euler(0f, 90f - tilt, 0f) * aim, 0f);
                LaneSet(aim, Quaternion.Euler(0f, -90f + tilt, 0f) * -aim, Tuning("p2_lane_delay", 0.3f)); // 맞은편에서, 조금 늦게
            }
            else LaneSet(aim, Quaternion.Euler(0f, 90f, 0f) * aim, 0f);
            FaceToward(aim);
        }

        // dir 방향으로 달리는 줄 셋 (플레이어를 지나는 줄 하나 + 양옆)
        void LaneSet(Vector3 aim, Vector3 dir, float extra)
        {
            Vector3 side = new Vector3(dir.z, 0f, -dir.x);
            int count = Mathf.Max(1, Mathf.RoundToInt(Tuning("lane_count", 3f)));
            float gap = Tuning("lane_gap", 3f), stagger = Tuning("lane_stagger", 0.15f), length = LaneLength;
            Vector3 p = Player.transform.position;
            p.y = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 from = p + side * ((i - (count - 1) * 0.5f) * gap) - dir * (length * 0.5f);
                // 플레이테스트 11-30: 빨간 예고 띠는 안 보이게 (투명 재질). 띠 자체는 남겨서 아트의 청록 유령 안개 · 유령불 알갱이(InkBossPatternFx.LaneMist)가
                //   이 띠가 떠 있는 동안 줄 위에 깔려 예고 역할을 해요. 판정 · 시간은 그대로
                var clear = ClearMaterial(Director.Visuals.telegraphBase);
                var marker = Telegraph.Create(null, clear, clear, clear);
                marker.Show(TelegraphShapes.Rect(_laneWidth, length));
                marker.SetPose(from, dir);
                marker.SetProgress(0f);
                _lanes.Add(new Lane { From = from, Dir = dir, Timer = _laneDelay + extra + i * stagger, Marker = marker });
            }
            CurseWave?.Invoke(this, dir);
        }

        // 투명한 예고 재질 (바탕 재질을 한 번 복사해 색 알파 0). 처음 한 번만 만들어요
        static Material _clear;
        static Material ClearMaterial(Material source)
        {
            if (_clear != null || source == null) return _clear != null ? _clear : source;
            _clear = new Material(source) { name = "Telegraph_Clear (데스나이트 망령 기병)" };
            if (_clear.HasProperty("_BaseColor")) { var c = _clear.GetColor("_BaseColor"); c.a = 0f; _clear.SetColor("_BaseColor", c); }
            if (_clear.HasProperty("_Color")) { var c = _clear.GetColor("_Color"); c.a = 0f; _clear.SetColor("_Color", c); }
            return _clear;
        }

        protected override void OnEnterPhase2()
        {
            Raise?.Invoke(this);
            int count = Mathf.RoundToInt(Tuning("summon_count", 3f));
            for (int i = 0; i < count; i++)
            {
                var at = Director.FindFreeSpot(transform.position + Quaternion.Euler(0f, i * 360f / Mathf.Max(1, count), 0f) * Vector3.forward * 2.5f, 0.5f);
                Director.SpawnSummon(EnemyKind.Skeleton, at);
            }
        }

        protected override void OnDiedMore()
        {
            foreach (var l in _lanes) if (l.Marker != null) Destroy(l.Marker.gameObject);
            _lanes.Clear();
        }
    }
}
