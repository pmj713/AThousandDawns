using System;
using System.Collections.Generic;
using AThousandDawns.Core;
using AThousandDawns.Enemies;
using AThousandDawns.Items;
using AThousandDawns.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AThousandDawns.Prototype
{
    // 시험판 맵: 넓은 죽림에 일반 적 8종을 한 마리씩, 북쪽 결투장에 녹림왕을 놓아 둬요.
    // 적은 플레이어가 가까이 오거나(enemy.wake_radius) 맞기 전까지 가만히 있어요.
    // 결투장에 들어가 녹림왕이 깨어나면 입구가 결계로 막히고, 녹림왕이 쓰러지면 열려요. 다 쓰러뜨리면 잠시 뒤 다시 놓아요.
    // 기물 (간이 방식, 경맥도 전): 들판의 무리나 녹림왕을 다 쓰러뜨리면 3개 중 하나 고르기 (1·2·3, Esc 넘기기, 고르는 동안 시간 정지).
    // E 경맥도 (MeridianScreen: 고른 기물은 경맥도 빈 칸에 왼쪽 위부터 놓이고, 가득 차면 보관함으로)
    // 시험 키(적 부르기 · 기세 · 키워드 단계 · F5 등)는 빌드 준비로 뺐어요 (12-03)
    public sealed class PrototypeArena : MonoBehaviour
    {
        [Serializable]
        public struct SpawnEntry
        {
            public EnemyKind kind;
            public Vector3 position;
        }

        // PlayMode 테스트는 이걸 끄고 필요한 적만 직접 불러요.
        public static bool AutoSpawn = true;

        [SerializeField] EnemyDirector director;
        [SerializeField] bool sandbox = true; // 끄면 판 구조 씬 (RoomRun이 적·보상을 맡고, 여기선 기물 고르기·녹림왕만)
        [SerializeField] GameObject bossGate;
        [SerializeField] Vector3 bossZoneCenter = new Vector3(0f, 0f, 16.5f);
        [SerializeField] float respawnDelay = 3f;
        [SerializeField] float minSpawnDistance = 4f;
        [SerializeField] float spawnRingRadius = 6f;

        // 일반 적 8종 한 마리씩 (깨어나는 거리가 서로 겹치지 않게 흩어 놓음)
        [SerializeField] SpawnEntry[] layout =
        {
            new SpawnEntry { kind = EnemyKind.Grunt, position = new Vector3(-12f, 0f, -1f) },
            new SpawnEntry { kind = EnemyKind.Boar, position = new Vector3(12f, 0f, -6f) },
            new SpawnEntry { kind = EnemyKind.Archer, position = new Vector3(-14f, 0f, -9f) },
            new SpawnEntry { kind = EnemyKind.Hound, position = new Vector3(14f, 0f, 3f) },
            new SpawnEntry { kind = EnemyKind.Shield, position = new Vector3(-7f, 0f, 7f) },
            new SpawnEntry { kind = EnemyKind.Horn, position = new Vector3(8f, 0f, 7f) },
            new SpawnEntry { kind = EnemyKind.Bomber, position = new Vector3(6f, 0f, -11f) },
            new SpawnEntry { kind = EnemyKind.Snake, position = new Vector3(-15f, 0f, 5f) },
        };

        float _respawnTimer = -1f;
        float _wakeRadius;
        int _archerLimit;
        EnemyBrain _boss; // 지역 보스 (녹림왕 · 혈불)

        int _choiceCount, _pendingOffers, _lastField;
        float[] _gradeWeights;
        bool _bossWasAlive;
        [System.NonSerialized] List<ItemDefinition> _offer; // null = 고르는 중 아님 (플레이 중 다시 컴파일돼도 빈 목록으로 되살아나지 않게)
        readonly Queue<float[]> _offerWeights = new Queue<float[]>(); // 짙은 길 보상처럼 등급표가 다른 고르기

        public int RoundNumber { get; private set; }
        public EnemyBrain Boss => _boss;
        public IMasterBrain BossInfo => _boss as IMasterBrain; // 페이즈 · 전환 중
        public bool IsChoosing => _offer != null;
        public IReadOnlyList<ItemDefinition> Offer => _offer;
        public int PendingOffers => _pendingOffers;
        public MeridianScreen Meridian => _meridian;
        public bool Blocked { get; set; }
        public int Luck { get; set; } // 영혼수련 오: 기물 등급 행운 // 갈림길 화면처럼 다른 창이 떠 있으면 시험 키를 받지 않아요
        MeridianScreen _meridian;

        void Start()
        {
            if (!TryGetComponent(out _meridian)) _meridian = gameObject.AddComponent<MeridianScreen>();
            _meridian.Init(director, this);
            _archerLimit = Mathf.RoundToInt(GameConfig.Get("archer.max_per_room", 2f));
            _wakeRadius = GameConfig.Get("enemy.wake_radius", 7f);
            _choiceCount = Mathf.Max(1, Mathf.RoundToInt(GameConfig.Get("item.choice_count", 3f)));
            _gradeWeights = new[]
            {
                GameConfig.Get("item_grade.common", 0.58f), GameConfig.Get("item_grade.uncommon", 0.3f),
                GameConfig.Get("item_grade.rare", 0.1f), GameConfig.Get("item_grade.legendary", 0.02f),
            };
            SetGate(false);
            if (AutoSpawn && sandbox) SpawnLayout();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (UpdateDiscard(keyboard)) return; // 둘 곳이 없는 새 기물: 버릴 기물 고르기 (갈림길·객잔·이벤트 위에도 떠요)
            if (Blocked) return;
            if (_meridian != null && _meridian.IsOpen) return; // 경맥도를 보는 동안은 다른 키를 받지 않아요
            if (UpdateItemChoice(keyboard)) return; // 기물을 고르는 동안은 다른 키를 받지 않아요
            // 시험 키(적 부르기 · 기세 · 레벨업 · 키워드 단계 · F5 다시 시작 등)는 빌드 준비로 모두 뺐어요 (12-03). 부르던 함수(…ForTest)는 테스트가 직접 써요

            // 녹림왕이 쓰러지면 결계가 풀려요
            if (bossGate != null && bossGate.activeSelf && (_boss == null || _boss.IsDead)) SetGate(false);

            if (!sandbox || !AutoSpawn || director == null) return;
            DetectClears();
            if (director.Enemies.Count > 0)
            {
                _respawnTimer = -1f;
                return;
            }
            if (_respawnTimer < 0f) _respawnTimer = respawnDelay;
            _respawnTimer -= Time.deltaTime;
            if (_respawnTimer <= 0f) SpawnLayout();
        }

        void SpawnLayout()
        {
            RoundNumber++;
            _respawnTimer = -1f;
            foreach (var entry in layout)
            {
                var enemy = director.Spawn(entry.kind, entry.position);
                enemy.WakeRadius = _wakeRadius;
            }
            SpawnBoss();
            if (director.Player != null) director.Player.EnterRoom(); // #금강 2단계: 방에 들어갈 때마다 보호막
        }

        // kind: 지역 보스 (죽림 녹림왕 · 폐사찰 혈불). 결투장은 같은 자리
        // zone: 판타지 보스 방처럼 다른 자리에서 (null이면 보스 방). 결투장 문(bossGate)은 보스 방에서만 닫혀요
        public EnemyBrain SpawnBoss(EnemyKind kind = EnemyKind.Nokrim, Vector3? zone = null)
        {
            if (_boss != null && !_boss.IsDead) return _boss;
            Vector3 center = zone ?? bossZoneCenter;
            _boss = director.Spawn(kind, center + new Vector3(0f, 0f, 2f));
            ((IMasterBrain)_boss).SetZone(center, new Vector2(GameConfig.Get("nokrim.arena_width", 16f), GameConfig.Get("nokrim.arena_depth", 12f)));
            _boss.WakeRadius = 1f; // SetZone이 있으면 결투장 안에 들어와야 깨어나요
            _boss.Woke += _ =>
            {
                if (zone == null) SetGate(true);
                if (director.Player != null) director.Player.EnterRoom(); // 결투장도 방
            };
            return _boss;
        }

        void SetGate(bool closed)
        {
            if (bossGate != null) bossGate.SetActive(closed);
        }

        // ── 기물 고르기 (간이 방식, 경맥도 전)

        // 들판의 무리(녹림왕 말고 전부)를 다 쓰러뜨리거나 녹림왕을 쓰러뜨리면 하나씩 쌓여요. 녹림왕과 싸우는 동안 부하는 세지 않아요.
        void DetectClears()
        {
            bool bossAlive = _boss != null && !_boss.IsDead;
            bool bossFight = bossAlive && _boss.IsAwake;
            int field = 0;
            foreach (var e in director.Enemies)
                if (e != null && e != _boss && !e.IsDead) field++;
            if (!bossFight && _lastField > 0 && field == 0) _pendingOffers++;
            _lastField = bossFight ? 0 : field;
            if (_bossWasAlive && !bossAlive) _pendingOffers++;
            _bossWasAlive = bossAlive;
        }

        // ── 버릴 기물 고르기 (경맥도도 주머니도 가득일 때 새 기물을 받으면)

        bool _discardPaused, _discardPrevEnabled;
        float _discardPrevScale;

        public ItemDefinition PendingItem => director != null && director.Player != null && director.Player.Items != null ? director.Player.Items.Pending : null;

        // 고르는 중이면 true. 1~9 가진 기물을 버리고 받기 · Esc 새 기물 포기
        bool UpdateDiscard(Keyboard keyboard)
        {
            var player = director != null ? director.Player : null;
            if (PendingItem == null)
            {
                if (_discardPaused)
                {
                    _discardPaused = false;
                    Time.timeScale = _discardPrevScale;
                    if (player != null) player.enabled = _discardPrevEnabled;
                }
                return false;
            }
            if (!_discardPaused)
            {
                _discardPaused = true;
                _discardPrevScale = Time.timeScale;
                _discardPrevEnabled = player.enabled;
                Time.timeScale = 0f;
                player.enabled = false;
            }
            DiscardCursor = AThousandDawns.Core.Pad.Step(DiscardCursor, player.Items.Items.Count); // 게임패드: 위아래 · A 버리고 받기 · B 새 기물 포기
            if (AThousandDawns.Core.Pad.Confirm) { Discard(DiscardCursor); return true; }
            if (AThousandDawns.Core.Pad.Back) { DeclinePending(); return true; }
            if (keyboard == null) return true;
            if (keyboard.escapeKey.wasPressedThisFrame) DeclinePending();
            else
                for (int i = 0; i < 9 && i < player.Items.Items.Count; i++)
                    if (((UnityEngine.InputSystem.Controls.KeyControl)keyboard[(Key)((int)Key.Digit1 + i)]).wasPressedThisFrame)
                    {
                        Discard(i);
                        break;
                    }
            return true;
        }

        public int DiscardCursor { get; private set; } // 게임패드로 고른 버릴 기물
        public int OfferCursor { get; private set; }   // 게임패드로 고른 기물 카드

        public void Discard(int index)
        {
            var items = director.Player.Items;
            if (items.Pending == null || index < 0 || index >= items.Items.Count) return;
            items.ResolvePending(items.Items[index]);
        }

        public void DeclinePending()
        {
            var items = director.Player.Items;
            if (items.Pending != null) items.ResolvePending(null);
        }

        // 판 구조: 방을 비우거나 녹림왕을 쓰러뜨리면 RoomRun이 불러요.
        // gradeWeights가 없으면 이 지역 등급표 (등급확률 시트)
        public void GrantOffer(float[] gradeWeights = null)
        {
            _offerWeights.Enqueue(gradeWeights ?? _gradeWeights);
            _pendingOffers++;
        }

        // 고르는 중이면 true. 1·2·3 (또는 화면 클릭) 고르기 · Esc 넘기기 · I 하나 열기
        bool UpdateItemChoice(Keyboard keyboard)
        {
            var player = director != null ? director.Player : null;
            if (player == null || player.Items == null) return false;

            if (IsChoosing)
            {
                OfferCursor = AThousandDawns.Core.Pad.Step(OfferCursor, Offer.Count, true); // 게임패드: 좌우 · A 고르기 · B 넘기기
                if (AThousandDawns.Core.Pad.Confirm && Offer.Count > 0) { Choose(OfferCursor); return true; }
                if (AThousandDawns.Core.Pad.Back) { HoldOffer(); return true; }
                if (AThousandDawns.Core.Pad.North) { Forfeit(); return true; } // 패드 Y: 포기 (보상)
                if (keyboard == null) return true;
                if (keyboard.digit1Key.wasPressedThisFrame) Choose(0);
                else if (keyboard.digit2Key.wasPressedThisFrame) Choose(1);
                else if (keyboard.digit3Key.wasPressedThisFrame) Choose(2);
                else if (keyboard.digit4Key.wasPressedThisFrame) Forfeit();
                else if (keyboard.escapeKey.wasPressedThisFrame) HoldOffer(); // Esc: 넘기지 않고 접어 둬요 (상호작용으로 같은 기물을 다시)
                return true;
            }

            if (_pendingOffers > 0 && !player.IsDead) OpenOffer(player);
            return IsChoosing;
        }

        void OpenOffer(PlayerController player)
        {
            var db = GameConfig.Items;
            var weights = RoomRun.ApplyLuck(_offerWeights.Count > 0 ? _offerWeights.Dequeue() : _gradeWeights, Luck);
            _offer = db == null ? null : ItemOffer.Roll(db.Available, player.Items.Has, _choiceCount, weights, () => UnityEngine.Random.value);
            OfferCursor = 0;
            if (_offer == null || _offer.Count == 0)
            {
                _offer = null;
                _pendingOffers = 0; // 더 얻을 기물이 없어요
                _offerWeights.Clear();
                return;
            }
            Time.timeScale = 0f;
            player.enabled = false; // 고르는 클릭이 평타로 남지 않게
        }

        public void Choose(int index)
        {
            if (!IsChoosing || index < 0 || index >= _offer.Count) return;
            director.Player.Items.Add(_offer[index]);
            Sfx.Play(SfxId.UiConfirm);
            CloseOffer();
            OfferResolved?.Invoke();
        }

        // 접어 둔 기물 고르기 (Esc): 같은 기물 그대로 상호작용으로 다시 열어요. 고르거나 포기할 때까지 남아요
        readonly Queue<List<ItemDefinition>> _held = new Queue<List<ItemDefinition>>();
        public bool HasHeldOffer => _held.Count > 0;
        public static event System.Action OfferResolved;  // 기물을 고르거나 포기했어요 (주머니를 치워요)
        public static event System.Action<int> Forfeited; // 포기: 보상 은자 (RoomRun이 받아요)

        public void HoldOffer()
        {
            if (!IsChoosing) return;
            _held.Enqueue(_offer);
            CloseOffer();
        }

        public void ReopenHeldOffer()
        {
            if (IsChoosing || _held.Count == 0 || director == null || director.Player == null) return;
            _offer = _held.Dequeue();
            _pendingOffers++;
            OfferCursor = 0;
            Time.timeScale = 0f;
            director.Player.enabled = false;
        }

        // 기물 포기: 고르지 않는 대신 은자 (offer.forfeit_silver)
        public int ForfeitSilver => Mathf.RoundToInt(GameConfig.GetOptional("offer.forfeit_silver", 30f));

        public void Forfeit()
        {
            if (!IsChoosing) return;
            int silver = ForfeitSilver;
            CloseOffer();
            Forfeited?.Invoke(silver);
            OfferResolved?.Invoke();
        }

        public void CloseOffer()
        {
            if (!IsChoosing) return;
            _offer = null;
            _pendingOffers = Mathf.Max(0, _pendingOffers - 1);
            Time.timeScale = 1f;
            if (director != null && director.Player != null) director.Player.enabled = true;
        }

        void OnDestroy()
        {
            if (IsChoosing) Time.timeScale = 1f;
        }

        // 고수 (청죽객·철권 마웅): 플레이어 둘레에 바로 깨어 있는 채로. 죽림섬·대나무 끝점은 지금 맵(넓은 죽림이면 들판) 안으로 당겨요.
        [SerializeField] Vector3 masterZoneCenter = new Vector3(0f, 0f, -2f);
        [SerializeField] Vector2 masterZoneSize = new Vector2(40f, 24f);

        public EnemyBrain SpawnMaster(EnemyKind kind)
        {
            foreach (var e in director.Enemies)
                if (e is IMasterBrain && !e.IsDead) return e; // 고수는 한 번에 하나
            var master = SpawnNearPlayer(kind);
            // 결투장이 멀면(수묵 시험판처럼 결투장이 화면 밖) 결투장 범위를 지금 자리에 둬요. 아니면 순간이동·돌진 끝자리가 그 먼 범위로 끌려가요
            Vector3 zone = masterZoneCenter;
            if (master != null)
            {
                Vector3 d = master.transform.position - masterZoneCenter; d.y = 0f;
                if (Mathf.Abs(d.x) > masterZoneSize.x * 0.5f || Mathf.Abs(d.z) > masterZoneSize.y * 0.5f) zone = director.Player.transform.position;
            }
            if (master is IMasterBrain info) info.SetZone(zone, masterZoneSize);
            return master;
        }

        // 플레이어 둘레(6칸)에서 벽·대나무와 겹치지 않는 자리에 바로 깨어 있는 채로 불러요.
        public EnemyBrain SpawnNearPlayer(EnemyKind kind)
        {
            if (director == null || director.Player == null) return null;
            if (kind == EnemyKind.Archer && director.Count(EnemyKind.Archer) >= _archerLimit) return null;
            Vector3 center = director.Player.transform.position;
            Vector3 p = director.FindFreeSpot(center, Mathf.Max(minSpawnDistance, spawnRingRadius));
            return director.Spawn(kind, p);
        }
    }
}
