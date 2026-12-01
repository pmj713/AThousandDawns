using System.Collections.Generic;
using AThousandDawns.Enemies;
using UnityEngine;

namespace AThousandDawns.Art
{
    // 주술 족장 (GoblinChiefBrain, 플레이테스트 11-30: 근접 전사 → 주술 족장) 주문 이펙트. 그림만 — 판정 · 수치 · 예고 띠는 게임 코드 그대로.
    //   지팡이 해골 (모델 뼈 StaffTip): 늘 녹색 눈빛이 희미하게 돌고, 주문 예고 동안 보랏빛 · 녹색 빛이 해골에 모여 커져요
    //   저주 화염구 (FireballsCast): 해골에서 보라 · 녹색 불티가 터지고 발 앞에 작은 마법진이 번쩍 (화염구는 InkProjectiles 저주색 불덩이)
    //   연기 순간이동: 예고 동안 발밑에 녹갈색 연기가 감돌고, 사라진 자리(Vanished) · 나타난 자리(Emerged)에서 녹갈색 연기가 펑
    //   저주 연쇄 (CurseMarked → CurseBurst): 예고 원 안에 마법진(GoblinChiefFx/Sigil)이 돌며 짙어지다가, 터지면 번쩍 + 보랏빛 연기 기둥 · 녹색 불티
    //   대마법진 (SigilDrawn → SigilBurst): 결투장 바닥에 큰 마법진을 네 칸으로 잘라 위험한 세 칸에만 그려요 — 안전한 칸은 문양이 비고 옅은 금빛이 감돌아요.
    //     터지면 세 칸에서 보랏빛 기둥 · 녹색 불티. 얼어 끊기거나(AttackName이 바뀜) 족장이 죽으면 조용히 사라져요
    // 그림: GoblinChiefFx/Sigil (Art/Env/BossFx/Tools~/goblin_sigil.py)
    public partial class InkBossPatternFx
    {
        static readonly Color CurseViolet = new Color(0.68f, 0.38f, 1f);
        static readonly Color CurseGreen = new Color(0.62f, 1f, 0.38f);
        static readonly Color Smog = new Color(0.42f, 0.44f, 0.28f);
        static readonly Color SafeGold = new Color(1f, 0.9f, 0.55f);
        static Sprite _sigilFull;
        static readonly Sprite[] _sigilQuarter = new Sprite[4];
        static bool _sigilLoaded;

        readonly Dictionary<GoblinChiefBrain, Transform> _chiefTips = new Dictionary<GoblinChiefBrain, Transform>();
        readonly List<GoblinChiefBrain> _chiefKeys = new List<GoblinChiefBrain>();
        readonly List<(GoblinChiefBrain chief, Vector3 at, SpriteRenderer sr)> _curseMarks = new List<(GoblinChiefBrain, Vector3, SpriteRenderer)>();
        readonly HashSet<GoblinChiefBrain> _sigilBursts = new HashSet<GoblinChiefBrain>();
        float _chiefScan;

        static void InitChief()
        {
            GoblinChiefBrain.FireballsCast -= OnChiefFire;
            GoblinChiefBrain.FireballsCast += OnChiefFire;
            GoblinChiefBrain.Vanished -= OnChiefVanished;
            GoblinChiefBrain.Vanished += OnChiefVanished;
            GoblinChiefBrain.Emerged -= OnChiefEmerged;
            GoblinChiefBrain.Emerged += OnChiefEmerged;
            GoblinChiefBrain.CurseMarked -= OnCurseMarked;
            GoblinChiefBrain.CurseMarked += OnCurseMarked;
            GoblinChiefBrain.CurseBurst -= OnCurseBurst;
            GoblinChiefBrain.CurseBurst += OnCurseBurst;
            GoblinChiefBrain.SigilDrawn -= OnSigilDrawn;
            GoblinChiefBrain.SigilDrawn += OnSigilDrawn;
            GoblinChiefBrain.SigilBurst -= OnSigilBurst;
            GoblinChiefBrain.SigilBurst += OnSigilBurst;
            // 지팡이 해골 빛은 첫 주문 전부터 돌아야 해서, 싸우는 씬이면 바로 깨어나요 (다른 신호를 기다리지 않고)
            if (FindAnyObjectByType<EnemyDirector>() != null) Host();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnChiefScene;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnChiefScene;
        }

        static void OnChiefScene(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (FindAnyObjectByType<EnemyDirector>() != null) Host();
        }

        // 마법진 그림: 한 장(저주 원) + 가운데에서 네 칸으로 자른 넷 (대마법진, 칸 번호 = 게임과 같아요: 0 x−z− · 1 x+z− · 2 x−z+ · 3 x+z+)
        static bool LoadSigil()
        {
            if (_sigilLoaded && (_sigilFull != null || Resources.Load<Texture2D>("GoblinChiefFx/Sigil") == null)) return _sigilFull != null; // Play를 다시 눌러도 (도메인을 다시 읽지 않아 정적 값이 남아요) 지난 Play에서 만든 재질 · 그림은 지워져 있어요 → 다시 만들어요
            _sigilLoaded = true;
            var tex = Resources.Load<Texture2D>("GoblinChiefFx/Sigil");
            if (tex == null) return false;
            float w = tex.width, h = tex.height;
            _sigilFull = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
            for (int c = 0; c < 4; c++)
            {
                bool east = (c & 1) != 0, north = (c & 2) != 0;
                _sigilQuarter[c] = Sprite.Create(tex, new Rect(east ? w / 2f : 0f, north ? h / 2f : 0f, w / 2f, h / 2f), new Vector2(east ? 0f : 1f, north ? 0f : 1f), 100f);
            }
            return true;
        }

        // ── 지팡이 해골 빛 (늘) · 예고 동안 모이는 주문 빛 · 연기 순간이동 예고 연기

        void TickChiefs(float dt)
        {
            _chiefScan -= dt;
            if (_chiefScan <= 0f && _director != null && _director.Enemies != null)
            {
                _chiefScan = 0.5f;
                foreach (var e in _director.Enemies)
                    if (e is GoblinChiefBrain chief && !chief.IsDead && !_chiefTips.ContainsKey(chief)) _chiefTips[chief] = DressStaff(chief);
            }
            if (_chiefTips.Count == 0) return;
            _chiefKeys.Clear();
            _chiefKeys.AddRange(_chiefTips.Keys);
            foreach (var chief in _chiefKeys)
            {
                if (chief == null || chief.IsDead) { _chiefTips.Remove(chief); continue; }
                if (chief.AttackName == "연기 순간이동" && chief.AttackPhase == EnemyAttackTimeline.Phase.Windup && Random.value < dt * 18f)
                {
                    Vector2 r = Random.insideUnitCircle.normalized * 0.7f;
                    InkParticles.Burst(chief.transform.position + new Vector3(r.x, 0.3f, r.y), 3, new Color(Smog.r, Smog.g, Smog.b, 0.85f), new Color(0.25f, 0.24f, 0.18f, 0f), 0.8f, 0.5f, 0.6f, -0.6f);
                }
            }
        }

        // 모델 뼈 StaffTip에 해골 빛을 달아요 (없으면 null — 예전 모델)
        Transform DressStaff(GoblinChiefBrain chief)
        {
            Transform tip = null;
            foreach (var t in chief.GetComponentsInChildren<Transform>(true))
                if (t.name == "StaffTip") { tip = t; break; }
            if (tip == null || _glow == null) return tip;
            var holder = new GameObject("Chief Staff Glow").transform;
            holder.SetParent(tip, false);
            holder.gameObject.AddComponent<InkFaceCamera>();
            var halo = GlowOrb(holder, 0.5f, new Color(CurseViolet.r, CurseViolet.g, CurseViolet.b, 0.35f), 6);
            var core = GlowOrb(holder, 0.2f, new Color(CurseGreen.r, CurseGreen.g, CurseGreen.b, 0.9f), 7);
            var light = PointLight(holder, Color.Lerp(CurseViolet, CurseGreen, 0.4f), 2.5f, 0.6f);
            holder.gameObject.AddComponent<InkChiefStaffGlow>().Init(chief, halo, core, light);
            return tip;
        }

        // ── 저주 화염구

        static void OnChiefFire(GoblinChiefBrain chief, Vector3 aim, int count)
        {
            if (chief == null) return;
            var h = Host();
            aim = Flat(aim);
            Vector3 from = h._chiefTips.TryGetValue(chief, out var tip) && tip != null ? tip.position : chief.transform.position + Vector3.up * 1.6f;
            InkParticles.Burst(from, 16, new Color(0.85f, 0.65f, 1f, 1f), new Color(CurseViolet.r, CurseViolet.g, CurseViolet.b, 0f), 2.4f, 0.16f, 0.45f, 0f);
            InkParticles.Burst(from, 10, new Color(0.8f, 1f, 0.6f, 1f), new Color(CurseGreen.r, CurseGreen.g, CurseGreen.b, 0f), 1.8f, 0.1f, 0.4f, 0.5f);
            Vector3 front = chief.transform.position + aim * 1.1f;
            if (LoadSigil()) h.SigilFlash(front, 1.4f, Yaw(aim), 0.5f, 0.9f);
            h.Flash(from, CurseViolet, 4f, 2.5f, 0.3f);
        }

        // 작은 마법진이 번쩍 커지며 사라져요
        void SigilFlash(Vector3 at, float size, float yaw, float life, float alpha)
        {
            var sr = FlatSprite(_sigilFull, at, size, yaw, 0.06f, 5, new Color(1f, 1f, 1f, alpha));
            Vector3 unit = sr.transform.localScale;
            float t = 0f;
            _live.Add(dt =>
            {
                if (sr == null) return false;
                t += dt;
                float k = t / life;
                sr.transform.localScale = unit * Mathf.Lerp(0.7f, 1.15f, Mathf.Sqrt(Mathf.Clamp01(k)));
                sr.color = new Color(1f, 1f, 1f, alpha * (1f - k * k));
                if (k < 1f) return true;
                Destroy(sr.gameObject);
                return false;
            });
        }

        // ── 연기 순간이동: 녹갈색 연기 펑

        static void OnChiefVanished(GoblinChiefBrain chief, Vector3 at) => Host().SmokePuff(at, false);
        static void OnChiefEmerged(GoblinChiefBrain chief, Vector3 at) => Host().SmokePuff(at, true);

        void SmokePuff(Vector3 at, bool emerge)
        {
            at.y = 0f;
            InkParticles.Burst(at + Vector3.up * 0.8f, 30, new Color(Smog.r, Smog.g, Smog.b, 0.95f), new Color(0.22f, 0.2f, 0.14f, 0f), 2.4f, 0.8f, 1f, -0.4f);
            InkParticles.Burst(at + Vector3.up * 0.4f, 14, new Color(0.55f, 0.6f, 0.32f, 0.9f), new Color(0.3f, 0.32f, 0.18f, 0f), 3.2f, 0.5f, 0.7f, 0.2f, false);
            InkParticles.Burst(at + Vector3.up * 1f, 8, new Color(0.8f, 1f, 0.55f, 1f), new Color(CurseGreen.r, CurseGreen.g, CurseGreen.b, 0f), 2.2f, 0.1f, 0.4f, 0f);
            if (emerge) GroundRing(at, 3f, 0.45f, new Color(0.6f, 0.7f, 0.35f, 0.8f), 0f);
            Flash(at + Vector3.up, new Color(0.6f, 0.8f, 0.35f), 3.5f, 1.8f, 0.25f);
        }

        // ── 저주 연쇄: 예고 원 안에서 마법진이 돌며 짙어졌다가 터져요

        static void OnCurseMarked(GoblinChiefBrain chief, Vector3 at, float radius)
        {
            if (!LoadSigil()) return;
            var h = Host();
            at.y = 0f;
            var sr = h.FlatSprite(_sigilFull, at, radius * 2f, Random.Range(0f, 360f), 0.055f, 5, new Color(1f, 1f, 1f, 0f));
            h._curseMarks.Add((chief, at, sr));
            Vector3 unit = sr.transform.localScale;
            float t = 0f;
            h._live.Add(dt =>
            {
                if (sr == null) return false;
                t += dt;
                if (t > 2.5f || chief == null) { h.DropMark(sr); Destroy(sr.gameObject); return false; } // 족장이 죽어 터지지 않은 원
                float k = Mathf.Clamp01(t / 0.8f);
                sr.transform.localScale = unit * Mathf.Lerp(0.55f, 1f, Mathf.Sqrt(k));
                sr.transform.Rotate(0f, 0f, 90f * dt, Space.Self);
                sr.color = new Color(1f, 1f, 1f, 0.25f + 0.65f * k);
                return true;
            });
        }

        void DropMark(SpriteRenderer sr)
        {
            for (int i = _curseMarks.Count - 1; i >= 0; i--) if (_curseMarks[i].sr == sr) _curseMarks.RemoveAt(i);
        }

        static void OnCurseBurst(GoblinChiefBrain chief, Vector3 at, float radius)
        {
            var h = Host();
            at.y = 0f;
            int best = -1;
            float bestD = 0.25f;
            for (int i = 0; i < h._curseMarks.Count; i++)
            {
                var m = h._curseMarks[i];
                float d = (m.at - at).sqrMagnitude;
                if (m.chief == chief && d < bestD) { bestD = d; best = i; }
            }
            if (best >= 0)
            {
                var sr = h._curseMarks[best].sr;
                h._curseMarks.RemoveAt(best);
                if (sr != null) Destroy(sr.gameObject);
            }
            if (LoadSigil()) h.SigilFlash(at, radius * 2.1f, Random.Range(0f, 360f), 0.45f, 1f);
            InkParticles.Burst(at + Vector3.up * 0.4f, 24, new Color(0.7f, 0.45f, 1f, 0.95f), new Color(0.25f, 0.08f, 0.4f, 0f), radius * 1.2f, 0.55f, 0.8f, -1.6f);
            InkParticles.Burst(at + Vector3.up * 0.3f, 12, new Color(0.8f, 1f, 0.55f, 1f), new Color(CurseGreen.r, CurseGreen.g, CurseGreen.b, 0f), radius * 1.6f, 0.12f, 0.5f, -0.5f);
            h.GroundRing(at, radius * 2.4f, 0.4f, new Color(CurseViolet.r, CurseViolet.g, CurseViolet.b, 0.9f), 0f);
            h.Flash(at + Vector3.up, CurseViolet, radius * 3f, 2.5f, 0.3f);
        }

        // ── 대마법진: 위험한 세 칸에만 마법진 조각, 안전한 칸은 비우고 옅은 금빛

        static void OnSigilDrawn(GoblinChiefBrain chief, Vector3 center, Vector2 size, int safe)
        {
            if (chief == null || !LoadSigil()) return;
            var h = Host();
            center.y = 0f;
            h._sigilBursts.Remove(chief);
            float cw = size.x * 0.5f, cl = size.y * 0.5f;
            var parts = new List<SpriteRenderer>();
            var cells = new List<Vector3>();
            for (int c = 0; c < 4; c++)
            {
                Vector3 mid = center + new Vector3(((c & 1) != 0 ? 1f : -1f) * cw * 0.5f, 0f, ((c & 2) != 0 ? 1f : -1f) * cl * 0.5f);
                if (c == safe) continue;
                var q = _sigilQuarter[c];
                var sr = h.FlatSprite(q, center, 1f, 0f, 0.05f, 5, new Color(1f, 1f, 1f, 0f));
                sr.transform.localScale = new Vector3(cw / q.bounds.size.x, cl / q.bounds.size.y, 1f);
                parts.Add(sr);
                cells.Add(mid);
            }
            Vector3 safeMid = center + new Vector3(((safe & 1) != 0 ? 1f : -1f) * cw * 0.5f, 0f, ((safe & 2) != 0 ? 1f : -1f) * cl * 0.5f);
            var calm = _glow != null ? h.FlatSprite(_glow, safeMid, Mathf.Min(cw, cl) * 1.25f, 0f, 0.045f, 4, new Color(SafeGold.r, SafeGold.g, SafeGold.b, 0f)) : null;
            var units = new List<Vector3>();
            foreach (var p in parts) units.Add(p.transform.localScale);
            float t = 0f, end = -1f, mote = 0f;
            h._live.Add(dt =>
            {
                t += dt;
                bool burst = h._sigilBursts.Remove(chief);
                if (end < 0f && burst) // 터져요: 세 칸에서 보랏빛 기둥 · 녹색 불티, 조각이 번쩍 밝아졌다 사라져요
                {
                    end = t;
                    foreach (var m in cells)
                    {
                        InkParticles.Burst(m + Vector3.up * 0.5f, 30, new Color(0.72f, 0.45f, 1f, 1f), new Color(0.25f, 0.08f, 0.4f, 0f), Mathf.Min(cw, cl) * 0.6f, 0.7f, 0.9f, -2f);
                        InkParticles.Burst(m + Vector3.up * 0.3f, 16, new Color(0.8f, 1f, 0.55f, 1f), new Color(CurseGreen.r, CurseGreen.g, CurseGreen.b, 0f), Mathf.Min(cw, cl) * 0.8f, 0.14f, 0.6f, -0.6f);
                        h.Flash(m + Vector3.up, CurseViolet, Mathf.Max(cw, cl) * 1.5f, 3f, 0.35f);
                        if (_glow != null) // 칸 위에 흰 빛판이 번쩍했다 걷혀요 (보라 마법진 위 보라 연기라 안 읽혔어요 — 흰빛으로 대비)
                        {
                            var white = h.FlatSprite(_glow, m, Mathf.Max(cw, cl) * 1.3f, 0f, 0.07f, 7, new Color(1f, 0.95f, 1f, 0.85f));
                            white.transform.localScale = new Vector3(cw * 1.2f / _glow.bounds.size.x, cl * 1.2f / _glow.bounds.size.y, 1f);
                            h.FadeSprite(white, 0.35f);
                        }
                        // 플레이테스트 11-30: 칸이 넓어(약 20×12) 가운데 한 점만 터지면 듬성듬성했어요 — 칸 바닥 3×3 자리마다 보랏빛 기둥과 녹색 불티가 솟아요
                        for (int gx = -1; gx <= 1; gx++)
                            for (int gz = -1; gz <= 1; gz++)
                            {
                                Vector3 at = m + new Vector3(gx * cw * 0.32f + Random.Range(-0.6f, 0.6f), 0.2f, gz * cl * 0.32f + Random.Range(-0.6f, 0.6f));
                                InkParticles.Burst(at, 16, new Color(1f, 0.92f, 1f, 1f), new Color(0.62f, 0.25f, 1f, 0f), 1.2f, 0.5f, 0.7f, -9f); // 위로 빠르게 솟는 흰보라 기둥 (캡처: 보라 연기는 보라 마법진 선에 묻혔어요 — 흰 속으로 대비)
                                InkParticles.Burst(at, 10, new Color(0.78f, 0.5f, 1f, 0.9f), new Color(0.3f, 0.08f, 0.45f, 0f), 2.2f, 0.7f, 0.6f, -2f); // 둘레 보랏빛 연기
                                InkParticles.Burst(at, 10, new Color(0.95f, 1f, 0.7f, 1f), new Color(CurseGreen.r, CurseGreen.g, CurseGreen.b, 0f), 4f, 0.2f, 0.6f, -2.5f); // 튀는 녹색 불티 (더 크고 빠르게)
                            }
                    }
                    AThousandDawns.Fx.ScreenShake.Kick(0.35f, 0.4f); // 땅이 울려요
                }
                else if (end < 0f && (chief == null || chief.IsDead || chief.AttackName != "대마법진")) end = t - 0.2f; // 끊겼어요: 터지지 않고 사라져요
                float fade = end < 0f ? 1f : 1f - Mathf.Clamp01((t - end) / 0.5f);
                float draw = Mathf.Clamp01(t / 0.6f);
                float flare = end >= 0f && burst ? 1f : 0f;
                for (int i = 0; i < parts.Count; i++)
                {
                    var p = parts[i];
                    if (p == null) continue;
                    p.transform.localScale = units[i] * Mathf.Lerp(0.6f, 1f, Mathf.Sqrt(draw)) * (end >= 0f ? 1f + 0.08f * (t - end) : 1f);
                    float a = draw * (0.75f + 0.2f * Mathf.Sin(t * 6f)) * fade;
                    p.color = new Color(1f, 1f, 1f, Mathf.Max(a, flare));
                }
                if (calm != null) calm.color = new Color(SafeGold.r, SafeGold.g, SafeGold.b, draw * (0.32f + 0.1f * Mathf.Sin(t * 3f)) * fade);
                if (end < 0f && (mote -= dt) <= 0f && cells.Count > 0) // 차오르는 동안 위험한 칸에서 녹색 불티가 올라와요
                {
                    mote = 0.08f;
                    var m = cells[Random.Range(0, cells.Count)];
                    Vector3 off = new Vector3(Random.Range(-0.45f, 0.45f) * cw, 0.1f, Random.Range(-0.45f, 0.45f) * cl);
                    InkParticles.Burst(m + off, 2, new Color(0.7f, 1f, 0.5f, 0.9f), new Color(0.6f, 0.35f, 1f, 0f), 0.3f, 0.12f, 0.8f, -1.5f);
                }
                if (fade > 0f && t < 6f) return true;
                foreach (var p in parts) if (p != null) Destroy(p.gameObject);
                if (calm != null) Destroy(calm.gameObject);
                return false;
            });
        }

        static void OnSigilBurst(GoblinChiefBrain chief) { if (chief != null) Host()._sigilBursts.Add(chief); }
    }

    // 주술 족장 지팡이 해골 빛: 늘 희미하게, 주문 예고 동안 모이며 커지고, 주문 순간 번쩍
    public class InkChiefStaffGlow : MonoBehaviour
    {
        GoblinChiefBrain _chief;
        SpriteRenderer _halo, _core;
        Light _light;
        Vector3 _haloUnit, _coreUnit;
        Color _haloColor, _coreColor;
        float _power;

        public void Init(GoblinChiefBrain chief, SpriteRenderer halo, SpriteRenderer core, Light light)
        {
            _chief = chief; _halo = halo; _core = core; _light = light;
            _haloUnit = halo.transform.localScale; _coreUnit = core.transform.localScale;
            _haloColor = halo.color; _coreColor = core.color;
        }

        void LateUpdate()
        {
            if (_chief == null || _chief.IsDead) { Destroy(gameObject); return; }
            var phase = _chief.AttackPhase;
            float goal = phase == EnemyAttackTimeline.Phase.Windup ? 1f : phase == EnemyAttackTimeline.Phase.Active ? 1.3f : 0f;
            _power = Mathf.MoveTowards(_power, goal, Time.deltaTime * (goal > _power ? 2.5f : 3f));
            float flicker = 0.9f + 0.1f * Mathf.Sin(Time.time * 13f);
            _halo.transform.localScale = _haloUnit * (1f + 1.4f * _power) * flicker;
            _core.transform.localScale = _coreUnit * (1f + 0.9f * _power);
            _halo.color = new Color(_haloColor.r, _haloColor.g, _haloColor.b, Mathf.Min(1f, _haloColor.a + 0.5f * _power));
            _core.color = new Color(_coreColor.r, _coreColor.g, _coreColor.b, _coreColor.a);
            _light.intensity = (0.6f + 3f * _power) * flicker;
        }
    }
}
